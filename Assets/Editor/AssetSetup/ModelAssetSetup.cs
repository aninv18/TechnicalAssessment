using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace TechnicalAssessment.EditorTools
{
    /// <summary>
    /// One-click, re-runnable setup for the supplied FBX models (and the probe model).
    /// The supplied files ship with no usable materials (the motor has one empty "FAN" slot,
    /// the multimeter embeds its textures), so this builds URP materials and prefabs
    /// that assign them, leaving the original FBX files untouched.
    /// </summary>
    public static class ModelAssetSetup
    {
        internal const string ModelsFolder = "Assets/Art/Models";
        private const string TexturesFolder = "Assets/Art/Textures/Multimeter";
        internal const string MaterialsFolder = "Assets/Art/Materials";
        internal const string PrefabsFolder = "Assets/Art/Prefabs";

        private const string MotorModelPath = ModelsFolder + "/CEILING_FAN_01.fbx";
        private const string MultimeterModelPath = ModelsFolder + "/Multimeter.fbx";

        // Real-world sizes the models are normalised to (largest dimension, metres).
        private const float MotorTargetSize = 0.27f;
        private const float MultimeterTargetSize = 0.18f;

        private const string LitShaderName = "Universal Render Pipeline/Lit";

        [MenuItem("Tools/Motor Sim/Build Model Materials")]
        public static void BuildAll()
        {
            Shader lit = Shader.Find(LitShaderName);
            if (lit == null)
            {
                Debug.LogError($"[ModelAssetSetup] Shader '{LitShaderName}' not found. Is URP active?");
                return;
            }

            EnsureFolder(MaterialsFolder);
            EnsureFolder(PrefabsFolder);

            ConfigureMultimeterTextures();
            Material multimeter = BuildMultimeterMaterial(lit);
            Dictionary<string, Material> motorMaterials = BuildMotorMaterials(lit);

            ConfigureModel(MotorModelPath, "FAN", motorMaterials["Housing"], MotorTargetSize);
            ConfigureModel(MultimeterModelPath, "Multimeter", multimeter, MultimeterTargetSize);

            BuildPrefab(MotorModelPath, PrefabsFolder + "/Motor.prefab", "Motor", r => ResolveMotorMaterial(r.name, motorMaterials));
            BuildPrefab(MultimeterModelPath, PrefabsFolder + "/Multimeter.prefab", "Multimeter", _ => multimeter);

            ProbeAssetSetup.Build(lit);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[ModelAssetSetup] Materials and prefabs built in " + MaterialsFolder + " and " + PrefabsFolder);
        }

        // ---------------------------------------------------------------- textures

        private static void ConfigureMultimeterTextures()
        {
            // "_blank" variants have the printed "1888" digits removed; the live reading is drawn there.
            ConfigureTexture(TexturesFolder + "/MULTIMETER_base_color_blank.png", isNormalMap: false, isSRGB: true);
            ConfigureTexture(TexturesFolder + "/MULTIMETER_emission_color_blank.png", isNormalMap: false, isSRGB: true);
            ConfigureTexture(TexturesFolder + "/MULTIMETER_metallic_smoothness.png", isNormalMap: false, isSRGB: false);
            ConfigureTexture(TexturesFolder + "/MULTIMETER_normal.png", isNormalMap: true, isSRGB: false);
        }

        internal static void ConfigureTexture(string path, bool isNormalMap, bool isSRGB, int anisoLevel = 1)
        {
            if (!(AssetImporter.GetAtPath(path) is TextureImporter importer))
            {
                Debug.LogWarning("[ModelAssetSetup] Texture missing: " + path);
                return;
            }

            importer.textureType = isNormalMap ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.sRGBTexture = isSRGB;
            importer.mipmapEnabled = true;
            importer.maxTextureSize = 2048;
            importer.anisoLevel = anisoLevel; // > 1 keeps surfaces seen at grazing angles sharp

            TextureImporterPlatformSettings android = importer.GetPlatformTextureSettings("Android");
            android.overridden = true;
            android.maxTextureSize = 2048;
            android.format = TextureImporterFormat.ASTC_6x6;
            importer.SetPlatformTextureSettings(android);

            importer.SaveAndReimport();
        }

        // ---------------------------------------------------------------- materials

        private static Material BuildMultimeterMaterial(Shader lit)
        {
            Material mat = GetOrCreateMaterial(MaterialsFolder + "/Multimeter/M_Multimeter.mat", lit);

            mat.SetTexture("_BaseMap", LoadTexture("MULTIMETER_base_color_blank.png"));
            mat.SetColor("_BaseColor", Color.white);

            mat.SetTexture("_MetallicGlossMap", LoadTexture("MULTIMETER_metallic_smoothness.png"));
            mat.SetFloat("_Metallic", 1f);
            mat.SetFloat("_Smoothness", 1f); // multiplier on the packed smoothness (alpha) channel
            mat.SetFloat("_SmoothnessTextureChannel", 0f); // 0 = metallic map alpha
            mat.EnableKeyword("_METALLICSPECGLOSSMAP");

            mat.SetTexture("_BumpMap", LoadTexture("MULTIMETER_normal.png"));
            mat.SetFloat("_BumpScale", 1f);
            mat.EnableKeyword("_NORMALMAP");

            mat.SetTexture("_EmissionMap", LoadTexture("MULTIMETER_emission_color_blank.png"));
            mat.SetColor("_EmissionColor", new Color(0.55f, 0.55f, 0.55f));
            mat.EnableKeyword("_EMISSION");
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeIndirectEmission;

            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Dictionary<string, Material> BuildMotorMaterials(Shader lit)
        {
            string folder = MaterialsFolder + "/Motor";
            var mats = new Dictionary<string, Material>(StringComparer.Ordinal)
            {
                ["Housing"] = Solid(folder, "M_Motor_Housing", lit, Hex("3B1D15"), metallic: 0f, smoothness: 0.7f),
                ["Shaft"] = Solid(folder, "M_Motor_Shaft", lit, Hex("4B4F55"), metallic: 0.85f, smoothness: 0.55f),
                ["Brass"] = Solid(folder, "M_Motor_Brass", lit, Hex("B8913F"), metallic: 1f, smoothness: 0.55f),
                ["Nickel"] = Solid(folder, "M_Motor_Nickel", lit, Hex("B9BCC0"), metallic: 1f, smoothness: 0.7f),
                ["TerminalBlock"] = Solid(folder, "M_Motor_TerminalBlock", lit, Hex("DCD2BC"), metallic: 0f, smoothness: 0.35f),
                ["Capacitor"] = Solid(folder, "M_Motor_Capacitor", lit, Hex("A4A8AD"), metallic: 0.6f, smoothness: 0.45f),
                ["WireRed"] = Solid(folder, "M_Wire_Red", lit, Hex("B5161B"), metallic: 0f, smoothness: 0.45f),
                ["WireBlack"] = Solid(folder, "M_Wire_Black", lit, Hex("161616"), metallic: 0f, smoothness: 0.45f),
                ["WireGreen"] = Solid(folder, "M_Wire_Green", lit, Hex("1E7F37"), metallic: 0f, smoothness: 0.45f),
                ["WireYellow"] = Solid(folder, "M_Wire_Yellow", lit, Hex("D4AC16"), metallic: 0f, smoothness: 0.45f),
            };
            return mats;
        }

        /// <summary>Maps a motor sub-mesh (named in the FBX) to its material.</summary>
        private static Material ResolveMotorMaterial(string partName, IReadOnlyDictionary<string, Material> mats)
        {
            switch (partName)
            {
                case "HOUSING_DARK_BROWN": return mats["Housing"];
                case "BRASS_HOLDER": return mats["Shaft"];        // the vertical stem the wires exit from
                case "RED_WIRE": return mats["WireRed"];
                case "BLACK_WIRE": return mats["WireBlack"];
                case "GREEN_WIRE": return mats["WireGreen"];
                case "YELLOW_WIRE_01":
                case "YELLOW_WIRE_02": return mats["WireYellow"];
                case "polySurface11": return mats["TerminalBlock"]; // terminal block + capacitor bracket
                case "polySurface20": return mats["Capacitor"];
                case "polySurface18":
                case "polySurface19": return mats["Nickel"];        // capacitor terminals
            }

            if (partName.StartsWith("BRASS_SCREW", StringComparison.Ordinal)) return mats["Brass"];

            // polySurface5-10: terminal screw collars, polySurface12-17: brass inserts inside the block
            if (partName.StartsWith("polySurface", StringComparison.Ordinal)) return mats["Brass"];

            return null;
        }

        internal static Material Solid(string folder, string name, Shader lit, Color color, float metallic, float smoothness)
        {
            Material mat = GetOrCreateMaterial(folder + "/" + name + ".mat", lit);
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Metallic", metallic);
            mat.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        internal static Material GetOrCreateMaterial(string path, Shader shader)
        {
            EnsureFolder(System.IO.Path.GetDirectoryName(path).Replace('\\', '/'));
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }
            return mat;
        }

        private static Texture2D LoadTexture(string fileName)
        {
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(TexturesFolder + "/" + fileName);
            if (tex == null) Debug.LogWarning("[ModelAssetSetup] Missing texture " + fileName);
            return tex;
        }

        // ---------------------------------------------------------------- models

        private static void ConfigureModel(string path, string sourceMaterialName, Material remap, float targetSize)
        {
            ConfigureModel(path, targetSize, (sourceMaterialName, remap));
        }

        /// <summary>Import settings shared by all models, material remaps, and scale normalisation.</summary>
        internal static void ConfigureModel(string path, float targetSize, params (string source, Material material)[] remaps)
        {
            if (!(AssetImporter.GetAtPath(path) is ModelImporter importer))
            {
                Debug.LogError("[ModelAssetSetup] Model missing: " + path);
                return;
            }

            importer.importCameras = false;
            importer.importLights = false;
            importer.importAnimation = false;
            importer.animationType = ModelImporterAnimationType.None;
            importer.isReadable = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            foreach ((string source, Material material) in remaps)
            {
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), source), material);
            }
            importer.SaveAndReimport();

            // Normalise scale so both models sit at real-world size next to each other.
            float size = MeasureLargestDimension(path);
            if (size > 0f && Mathf.Abs(size / targetSize - 1f) > 0.02f)
            {
                importer.globalScale *= targetSize / size;
                importer.SaveAndReimport();
                Debug.Log($"[ModelAssetSetup] {path}: rescaled from {size:0.###} m to {targetSize:0.###} m (globalScale {importer.globalScale:0.#####})");
            }
        }

        private static float MeasureLargestDimension(string modelPath)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            if (model == null) return 0f;

            GameObject probe = UnityEngine.Object.Instantiate(model);
            try
            {
                probe.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                probe.transform.localScale = Vector3.one;
                Renderer[] renderers = probe.GetComponentsInChildren<Renderer>(true);
                if (renderers.Length == 0) return 0f;

                Bounds bounds = renderers[0].bounds;
                for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
                Vector3 s = bounds.size;
                return Mathf.Max(s.x, Mathf.Max(s.y, s.z));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(probe);
            }
        }

        private static void BuildPrefab(string modelPath, string prefabPath, string rootName, Func<Renderer, Material> resolve)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            if (model == null) return;

            var instance = (GameObject)PrefabUtility.InstantiatePrefab(model);
            try
            {
                instance.name = rootName;
                foreach (Renderer renderer in instance.GetComponentsInChildren<Renderer>(true))
                {
                    Material mat = resolve(renderer);
                    if (mat == null)
                    {
                        Debug.LogWarning($"[ModelAssetSetup] No material mapped for '{renderer.name}' in {rootName}");
                        continue;
                    }
                    renderer.sharedMaterial = mat;
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                }
                PrefabUtility.SaveAsPrefabAsset(instance, prefabPath);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(instance);
            }
        }

        // ---------------------------------------------------------------- helpers

        internal static Color Hex(string hex)
        {
            return ColorUtility.TryParseHtmlString("#" + hex, out Color c) ? c : Color.magenta;
        }

        internal static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
        }
    }
}
