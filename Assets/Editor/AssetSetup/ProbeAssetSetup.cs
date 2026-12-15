using System.Collections.Generic;
using TechnicalAssessment.Core;
using TechnicalAssessment.Simulation;
using TechnicalAssessment.Simulation.Probes;
using UnityEditor;
using UnityEngine;

namespace TechnicalAssessment.EditorTools
{
    /// <summary>
    /// Builds the red and black probe prefabs from Probe.fbx (a lathed probe modelled for this
    /// project: tip at the origin, body along +Y, "TipPoint" and "LeadAnchor" child markers).
    /// </summary>
    internal static class ProbeAssetSetup
    {
        private const string ProbeModelPath = ModelAssetSetup.ModelsFolder + "/Probe.fbx";
        private const float ProbeLength = 0.13f;

        internal static void Build(Shader lit)
        {
            string folder = ModelAssetSetup.MaterialsFolder + "/Probes";
            Material red = ModelAssetSetup.Solid(folder, "M_Probe_Red", lit, ModelAssetSetup.Hex("C3141B"), metallic: 0f, smoothness: 0.58f);
            Material black = ModelAssetSetup.Solid(folder, "M_Probe_Black", lit, ModelAssetSetup.Hex("171717"), metallic: 0f, smoothness: 0.52f);
            Material tip = ModelAssetSetup.Solid(folder, "M_Probe_Tip", lit, ModelAssetSetup.Hex("CDD0D4"), metallic: 1f, smoothness: 0.82f);
            ModelAssetSetup.Solid(folder, "M_Cable_Red", lit, ModelAssetSetup.Hex("B3121A"), metallic: 0f, smoothness: 0.45f);
            ModelAssetSetup.Solid(folder, "M_Cable_Black", lit, ModelAssetSetup.Hex("141414"), metallic: 0f, smoothness: 0.42f);

            ModelAssetSetup.ConfigureModel(ProbeModelPath, ProbeLength, ("ProbeBody", red), ("ProbeTip", tip));

            BuildProbePrefab("RedProbe", ProbePolarity.Red, red, tip);
            BuildProbePrefab("BlackProbe", ProbePolarity.Black, black, tip);
        }

        private static void BuildProbePrefab(string name, ProbePolarity polarity, Material body, Material tip)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ProbeModelPath);
            if (model == null)
            {
                Debug.LogError("[ProbeAssetSetup] Missing " + ProbeModelPath);
                return;
            }

            int probeLayer = LayerMask.NameToLayer(SimulationLayers.Probe);
            if (probeLayer < 0)
            {
                Debug.LogError($"[ProbeAssetSetup] Add a '{SimulationLayers.Probe}' layer in Tags & Layers first.");
                return;
            }

            var instance = (GameObject)PrefabUtility.InstantiatePrefab(model);
            try
            {
                instance.name = name;

                foreach (Renderer renderer in instance.GetComponentsInChildren<Renderer>(true))
                {
                    Material[] slots = renderer.sharedMaterials;
                    for (int i = 0; i < slots.Length; i++)
                    {
                        slots[i] = slots[i] == tip ? tip : body;
                    }
                    renderer.sharedMaterials = slots;
                }

                Transform tipPoint = FindChild(instance.transform, "TipPoint");
                Transform leadAnchor = FindChild(instance.transform, "LeadAnchor");

                var view = instance.AddComponent<ProbeView>();
                instance.AddComponent<ProbeMover>();
                var so = new SerializedObject(view);
                so.FindProperty("polarity").enumValueIndex = (int)polarity;
                so.FindProperty("tipPoint").objectReferenceValue = tipPoint;
                so.FindProperty("leadAnchor").objectReferenceValue = leadAnchor;
                so.ApplyModifiedPropertiesWithoutUndo();

                // Generous pick volume along the probe body; the tip itself is excluded so a
                // finger on a terminal does not grab the probe sitting on it by accident.
                var capsule = instance.AddComponent<CapsuleCollider>();
                capsule.direction = 1; // Y
                capsule.center = new Vector3(0f, ProbeLength * 0.58f, 0f);
                capsule.height = ProbeLength * 0.84f;
                capsule.radius = 0.009f;

                SetLayerRecursively(instance, probeLayer);

                PrefabUtility.SaveAsPrefabAsset(instance, ModelAssetSetup.PrefabsFolder + "/" + name + ".prefab");
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }

        private static Transform FindChild(Transform root, string childName)
        {
            var stack = new Stack<Transform>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                Transform t = stack.Pop();
                if (t.name == childName) return t;
                for (int i = 0; i < t.childCount; i++) stack.Push(t.GetChild(i));
            }
            Debug.LogWarning($"[ProbeAssetSetup] '{childName}' not found under {root.name}");
            return null;
        }

        private static void SetLayerRecursively(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform child in go.transform) SetLayerRecursively(child.gameObject, layer);
        }
    }
}
