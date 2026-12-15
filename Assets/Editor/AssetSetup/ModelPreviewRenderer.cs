using System.IO;
using UnityEditor;
using UnityEngine;

namespace TechnicalAssessment.EditorTools
{
    /// <summary>
    /// Development aid: renders the model prefabs side by side into Temp/ModelPreview.png
    /// so materials can be checked without entering Play mode. Nothing is left in the scene.
    /// </summary>
    public static class ModelPreviewRenderer
    {
        private const string OutputPath = "Temp/ModelPreview.png";
        private static readonly Vector3 Origin = new Vector3(500f, 0f, 500f); // away from scene content

        [MenuItem("Tools/Motor Sim/Debug/Render Model Preview")]
        public static void Render()
        {
            var motorPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Prefabs/Motor.prefab");
            var meterPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Prefabs/Multimeter.prefab");
            if (motorPrefab == null || meterPrefab == null)
            {
                Debug.LogError("[ModelPreviewRenderer] Run Tools/Motor Sim/Build Model Materials first.");
                return;
            }

            GameObject root = new GameObject("__ModelPreview") { hideFlags = HideFlags.DontSave };
            RenderTexture rt = null;
            try
            {
                root.transform.position = Origin;
                GameObject motor = Object.Instantiate(motorPrefab, root.transform);
                motor.transform.localPosition = new Vector3(-0.17f, 0f, 0f);
                GameObject meter = Object.Instantiate(meterPrefab, root.transform);
                meter.transform.localPosition = new Vector3(0.17f, 0f, 0f);
                meter.transform.localRotation = Quaternion.Euler(0f, 180f, 0f); // model faces +Z

                Bounds b = CombinedBounds(root);

                var lightGo = new GameObject("PreviewLight");
                lightGo.transform.SetParent(root.transform, false);
                var light = lightGo.AddComponent<Light>();
                light.type = LightType.Directional;
                light.intensity = 1.3f;
                light.shadows = LightShadows.Soft;
                lightGo.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

                var camGo = new GameObject("PreviewCamera");
                camGo.transform.SetParent(root.transform, false);
                var cam = camGo.AddComponent<Camera>();
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.32f, 0.33f, 0.35f);
                cam.fieldOfView = 30f;
                cam.nearClipPlane = 0.01f;
                cam.farClipPlane = 20f;
                Vector3 viewDir = new Vector3(0f, 0.55f, -1f).normalized;
                float distance = b.extents.magnitude / Mathf.Sin(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * 0.9f;
                cam.transform.position = b.center + viewDir * distance;
                cam.transform.LookAt(b.center);

                rt = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
                cam.targetTexture = rt;
                cam.Render();

                RenderTexture previous = RenderTexture.active;
                RenderTexture.active = rt;
                var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                tex.Apply();
                RenderTexture.active = previous;

                File.WriteAllBytes(OutputPath, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                cam.targetTexture = null;
                Debug.Log("[ModelPreviewRenderer] Wrote " + Path.GetFullPath(OutputPath));
            }
            finally
            {
                Object.DestroyImmediate(root);
                if (rt != null) Object.DestroyImmediate(rt);
            }
        }

        [MenuItem("Tools/Motor Sim/Debug/Render Scene Camera")]
        public static void RenderSceneCamera()
        {
            Camera cam = Camera.main;
            if (cam == null)
            {
                Debug.LogError("[ModelPreviewRenderer] No MainCamera in the open scene.");
                return;
            }
            Capture(cam, 2400, 1080, "Temp/ScenePreview.png");
        }

        /// <summary>
        /// Renders the main camera, including screen-space UI, to a PNG (debug tools, also in Play
        /// mode). Overlay canvases are not part of a camera render, so they are switched to
        /// camera space for the capture and restored afterwards.
        /// </summary>
        internal static void CaptureMain(string path)
        {
            Camera cam = Camera.main;
            if (cam == null) return;

            var overlays = new System.Collections.Generic.List<Canvas>();
            foreach (Canvas canvas in Object.FindObjectsByType<Canvas>())
            {
                if (canvas.isRootCanvas && canvas.renderMode == RenderMode.ScreenSpaceOverlay) overlays.Add(canvas);
            }

            try
            {
                foreach (Canvas canvas in overlays)
                {
                    canvas.renderMode = RenderMode.ScreenSpaceCamera;
                    canvas.worldCamera = cam;
                    canvas.planeDistance = cam.nearClipPlane + 0.01f;
                }
                Canvas.ForceUpdateCanvases();
                Capture(cam, 2400, 1080, path);
            }
            finally
            {
                foreach (Canvas canvas in overlays)
                {
                    canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                    canvas.worldCamera = null;
                }
            }
        }

        private static void Capture(Camera cam, int width, int height, string path)
        {
            var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            RenderTexture previousTarget = cam.targetTexture;
            try
            {
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture previous = RenderTexture.active;
                RenderTexture.active = rt;
                var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                tex.Apply();
                RenderTexture.active = previous;
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                Debug.Log("[ModelPreviewRenderer] Wrote " + Path.GetFullPath(path));
            }
            finally
            {
                cam.targetTexture = previousTarget;
                Object.DestroyImmediate(rt);
            }
        }

        private static Bounds CombinedBounds(GameObject root)
        {
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>();
            Bounds bounds = renderers.Length > 0 ? renderers[0].bounds : new Bounds(root.transform.position, Vector3.one * 0.3f);
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
            return bounds;
        }
    }
}
