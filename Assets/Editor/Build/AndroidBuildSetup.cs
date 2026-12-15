using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace TechnicalAssessment.EditorTools
{
    /// <summary>
    /// Android configuration and APK build in one place, so the settings are reviewable in code and
    /// reproducible: landscape-only, IL2CPP ARM64, ASTC textures, no forced internet permission
    /// (the app is fully offline), and mobile URP quality tuned for this small table-top scene.
    /// </summary>
    public static class AndroidBuildSetup
    {
        private const string ProductName = "Motor Multimeter Simulation";
        private const string ApplicationId = "com.technicalassessment.motormultimetersim";
        private const string Version = "1.0.0";
        private const int VersionCode = 1;

        private const string MobilePipelineAssetPath = "Assets/Settings/Mobile_RPAsset.asset";
        private const string PcPipelineAssetPath = "Assets/Settings/PC_RPAsset.asset";
        private const string ApkPath = "Builds/Android/MotorMultimeterSim.apk";

        private static readonly System.TimeSpan RepeatGuard = System.TimeSpan.FromMinutes(2);
        private static System.DateTime lastBuildFinishedUtc = System.DateTime.MinValue;

        [MenuItem("Tools/Motor Sim/Android/Apply Player Settings")]
        public static void ApplyPlayerSettings()
        {
            NamedBuildTarget android = NamedBuildTarget.Android;

            PlayerSettings.productName = ProductName;
            PlayerSettings.SetApplicationIdentifier(android, ApplicationId);
            PlayerSettings.bundleVersion = Version;
            PlayerSettings.Android.bundleVersionCode = VersionCode;

            // Landscape only (either way up), never portrait.
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;

            // 64-bit IL2CPP (required for Play-distributed apps and fastest at runtime).
            PlayerSettings.SetScriptingBackend(android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel26;
            PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;

            // Offline app: never request INTERNET just in case.
            PlayerSettings.Android.forceInternetPermission = false;

            PlayerSettings.SetManagedStrippingLevel(android, ManagedStrippingLevel.Low);
            PlayerSettings.stripEngineCode = true;

            EditorUserBuildSettings.buildAppBundle = false; // a directly installable .apk
            EditorUserBuildSettings.androidBuildSubtarget = MobileTextureSubtarget.ASTC;

            TuneMobilePipeline();
            AssetDatabase.SaveAssets();
            Debug.Log("[AndroidBuildSetup] Player settings applied for Android.");
        }

        /// <summary>
        /// Quality for a ~1 m scene viewed up close on a phone: full render scale so the LCD digits
        /// and terminals stay sharp, 4x MSAA for the thin cables and probe tips (cheap on tiled
        /// mobile GPUs), short shadow distance for crisp shadows, no HDR.
        /// </summary>
        private static void TuneMobilePipeline()
        {
            var urp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(MobilePipelineAssetPath);
            if (urp == null)
            {
                Debug.LogWarning("[AndroidBuildSetup] Mobile URP asset not found at " + MobilePipelineAssetPath);
                return;
            }

            urp.renderScale = 1f;
            urp.msaaSampleCount = 4;
            urp.supportsHDR = false;
            EditorUtility.SetDirty(urp);

            // Shadows for both pipeline assets (the editor previews through the PC one).
            TuneShadows(urp);
            TuneShadows(AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PcPipelineAssetPath));
        }

        /// <summary>
        /// The whole scene fits in ~1 m: a 3 m shadow distance with a single 2048 cascade gives
        /// ~1.5 mm shadow texels, and small biases keep contact shadows attached (no gaps).
        /// </summary>
        private static void TuneShadows(UniversalRenderPipelineAsset urp)
        {
            if (urp == null) return;
            urp.shadowDistance = 1.2f; // the whole scene is within ~1 m of the camera: denser shadow texels
            urp.shadowCascadeCount = 1;
            urp.shadowDepthBias = 0.4f;
            urp.shadowNormalBias = 0.4f;
            var so = new SerializedObject(urp);
            SerializedProperty resolution = so.FindProperty("m_MainLightShadowmapResolution");
            if (resolution != null) resolution.intValue = 2048;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(urp);
        }

        /// <summary>
        /// Applies the settings and builds the APK. Repeat requests that arrive while a build runs,
        /// or within a short time after one finished (e.g. a remote command being retried), are ignored.
        /// </summary>
        [MenuItem("Tools/Motor Sim/Android/Build APK")]
        public static void BuildApk()
        {
            if (BuildPipeline.isBuildingPlayer || System.DateTime.UtcNow - lastBuildFinishedUtc < RepeatGuard)
            {
                Debug.LogWarning("[AndroidBuildSetup] A build is running or just finished; request ignored.");
                return;
            }
            RunBuild();
        }

        private static void RunBuild()
        {
            try
            {
                if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
                {
                    Debug.LogError("[AndroidBuildSetup] Switch the active platform to Android first.");
                    return;
                }

                ApplyPlayerSettings();

                string[] scenes = EnabledScenes();
                if (scenes.Length == 0)
                {
                    Debug.LogError("[AndroidBuildSetup] No enabled scenes in Build Settings.");
                    return;
                }

                Directory.CreateDirectory(Path.GetDirectoryName(ApkPath));
                var options = new BuildPlayerOptions
                {
                    scenes = scenes,
                    locationPathName = ApkPath,
                    target = BuildTarget.Android,
                    targetGroup = BuildTargetGroup.Android,
                    options = BuildOptions.None,
                };

                BuildReport report = BuildPipeline.BuildPlayer(options);
                BuildSummary summary = report.summary;
                if (summary.result == BuildResult.Succeeded)
                {
                    Debug.Log($"[AndroidBuildSetup] Build succeeded: {Path.GetFullPath(ApkPath)} " +
                              $"({summary.totalSize / (1024f * 1024f):0.0} MB, {summary.totalTime.TotalMinutes:0.0} min)");
                }
                else
                {
                    Debug.LogError($"[AndroidBuildSetup] Build {summary.result}: {summary.totalErrors} error(s). See the console for details.");
                }
            }
            finally
            {
                lastBuildFinishedUtc = System.DateTime.UtcNow;
            }
        }

        private static string[] EnabledScenes()
        {
            var scenes = new List<string>();
            foreach (EditorBuildSettingsScene scene in EditorBuildSettings.scenes)
            {
                if (scene.enabled) scenes.Add(scene.path);
            }
            return scenes.ToArray();
        }
    }
}
