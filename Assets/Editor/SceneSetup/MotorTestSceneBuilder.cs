using System.Collections.Generic;
using TechnicalAssessment.Core;
using TechnicalAssessment.Simulation;
using TechnicalAssessment.Simulation.Probes;
using TechnicalAssessment.Simulation.Wiring;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace TechnicalAssessment.EditorTools
{
    /// <summary>
    /// Lays out the MotorTest scene: placeholder table, motor, multimeter, probes, leads,
    /// wire contact points and labels, camera and light. Positions that depend on the models
    /// (terminal screws, meter sockets) are measured from the meshes rather than hard-coded.
    /// Re-running rebuilds the scene from scratch.
    /// </summary>
    public static class MotorTestSceneBuilder
    {
        private const string ScenePath = "Assets/Scenes/MotorTest.unity";
        private const string PrefabsFolder = ModelAssetSetup.PrefabsFolder;

        // Layout (metres, table top at y = 0, camera looks along +Z).
        private static readonly Vector3 MotorPosition = new Vector3(-0.11f, 0f, 0.07f);
        private static readonly Vector3 MeterPosition = new Vector3(0.13f, 0f, 0.06f);
        private const float MeterTilt = 62f;        // degrees back from upright
        private const float MeterYaw = 14f;         // turn towards the motor
        private const float CameraPitch = 36f;
        private const float CameraFov = 36f;
        private const float TargetAspect = 2400f / 1080f;

        // Terminal block rows -> wires (measured from the model: black top, red middle, green bottom).
        private static readonly (WireId wire, string screw, string insert, string colorName)[] Terminals =
        {
            (WireId.A, "polySurface7", "polySurface14", "Red"),
            (WireId.B, "polySurface8", "polySurface12", "Black"),
            (WireId.C, "polySurface9", "polySurface16", "Green"),
        };

        // Socket centres in the multimeter texture (UV), measured from the base colour map.
        private static readonly Vector2 SocketUvVOhm = new Vector2(0.7385f, 0.0469f);
        private static readonly Vector2 SocketUvCom = new Vector2(0.6724f, 0.0471f);

        [MenuItem("Tools/Motor Sim/Build Motor Test Scene")]
        public static void Build()
        {
            int contactLayer = LayerMask.NameToLayer(SimulationLayers.WireContact);
            if (contactLayer < 0 || LayerMask.NameToLayer(SimulationLayers.Probe) < 0)
            {
                Debug.LogError("[MotorTestSceneBuilder] Add the Probe and WireContact layers first.");
                return;
            }

            var motorPrefab = Load<GameObject>(PrefabsFolder + "/Motor.prefab");
            var meterPrefab = Load<GameObject>(PrefabsFolder + "/Multimeter.prefab");
            var redPrefab = Load<GameObject>(PrefabsFolder + "/RedProbe.prefab");
            var blackPrefab = Load<GameObject>(PrefabsFolder + "/BlackProbe.prefab");
            if (motorPrefab == null || meterPrefab == null || redPrefab == null || blackPrefab == null)
            {
                Debug.LogError("[MotorTestSceneBuilder] Run Tools/Motor Sim/Build Model Materials first.");
                return;
            }

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");

            BuildLighting();
            BuildTable(lit);

            // --- Motor, turned so the terminal block faces the camera (slightly towards the meter)
            var motor = (GameObject)PrefabUtility.InstantiatePrefab(motorPrefab);
            motor.transform.SetPositionAndRotation(MotorPosition, Quaternion.identity);
            FaceTerminalsTowards(motor, new Vector3(0.4f, 0f, -1f).normalized);

            // --- Multimeter lying back on the table, face up towards the camera
            var meter = (GameObject)PrefabUtility.InstantiatePrefab(meterPrefab);
            meter.transform.rotation =
                Quaternion.AngleAxis(MeterYaw, Vector3.up) *
                Quaternion.AngleAxis(MeterTilt, Vector3.right) *
                Quaternion.AngleAxis(180f, Vector3.up);
            meter.transform.position = MeterPosition;
            RestOnTable(meter);

            Transform socketVOhm = CreateSocket(meter, "Socket_VOhm (red)", SocketUvVOhm);
            Transform socketCom = CreateSocket(meter, "Socket_COM (black)", SocketUvCom);

            // --- Wire contacts and labels
            var contactsRoot = new GameObject("WireContacts").transform;
            contactsRoot.SetParent(motor.transform, true);
            var contacts = new List<WireContactPoint>();
            foreach (var t in Terminals)
            {
                contacts.Add(CreateContact(motor, contactsRoot, t.wire, t.screw, t.insert, contactLayer));
            }

            // --- Camera framing the motor and meter; probes are then laid out in view
            Camera cam = BuildCamera(motor, meter);

            // Probes resting on the table below the meter, tips pointing towards the motor.
            ProbeView red = PlaceProbeInView(redPrefab, cam, new Vector2(0.56f, 0.20f), 16f);
            ProbeView black = PlaceProbeInView(blackPrefab, cam, new Vector2(0.55f, 0.10f), 8f);

            Material cableRed = Load<Material>(ModelAssetSetup.MaterialsFolder + "/Probes/M_Cable_Red.mat");
            Material cableBlack = Load<Material>(ModelAssetSetup.MaterialsFolder + "/Probes/M_Cable_Black.mat");
            CreateLead("Lead_Red", socketVOhm, red.LeadAnchor, cableRed);
            CreateLead("Lead_Black", socketCom, black.LeadAnchor, cableBlack);

            BuildLabels(contacts, cam, unlit);

            EditorSceneManager.SaveScene(scene, ScenePath);
            RegisterInBuildSettings();
            Debug.Log("[MotorTestSceneBuilder] Built " + ScenePath);
        }

        // ---------------------------------------------------------------- environment

        private static void BuildLighting()
        {
            var sun = new GameObject("Key Light").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.25f;
            sun.color = new Color(1f, 0.96f, 0.9f);
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.75f;
            sun.transform.rotation = Quaternion.Euler(52f, -28f, 0f);

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.62f, 0.6f, 0.58f);
            RenderSettings.ambientEquatorColor = new Color(0.45f, 0.4f, 0.35f);
            RenderSettings.ambientGroundColor = new Color(0.25f, 0.2f, 0.16f);
        }

        private static void BuildTable(Shader lit)
        {
            Material wood = ModelAssetSetup.Solid(ModelAssetSetup.MaterialsFolder + "/Environment",
                "M_Placeholder_Table", lit, ModelAssetSetup.Hex("B07A45"), metallic: 0f, smoothness: 0.35f);

            var table = GameObject.CreatePrimitive(PrimitiveType.Cube);
            table.name = "Table (placeholder)";
            table.transform.position = new Vector3(0f, -0.02f, 0.3f);
            table.transform.localScale = new Vector3(3f, 0.04f, 2f);
            table.GetComponent<Renderer>().sharedMaterial = wood;
            table.isStatic = true;
        }

        private static Camera BuildCamera(params GameObject[] framed)
        {
            var go = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = go.AddComponent<Camera>();
            go.AddComponent<AudioListener>();
            cam.fieldOfView = CameraFov;
            cam.nearClipPlane = 0.02f;
            cam.farClipPlane = 30f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.16f, 0.15f, 0.15f);

            Bounds b = Bounds(framed);
            float halfVertical = CameraFov * 0.5f * Mathf.Deg2Rad;
            float halfHorizontal = Mathf.Atan(Mathf.Tan(halfVertical) * TargetAspect);
            float distance = b.extents.x * 1.06f / Mathf.Tan(halfHorizontal) + b.extents.z;

            Quaternion rotation = Quaternion.Euler(CameraPitch, 0f, 0f);
            Vector3 target = b.center + new Vector3(0f, -0.01f, 0f);
            go.transform.SetPositionAndRotation(target - rotation * Vector3.forward * distance, rotation);
            return cam;
        }

        // ---------------------------------------------------------------- motor

        private static void FaceTerminalsTowards(GameObject motor, Vector3 desiredFlat)
        {
            Transform screw = FindDeep(motor.transform, Terminals[0].screw);
            Transform insert = FindDeep(motor.transform, Terminals[0].insert);
            Vector3 outward = Center(screw) - Center(insert);
            outward.y = 0f;
            float yaw = Vector3.SignedAngle(outward.normalized, desiredFlat, Vector3.up);
            motor.transform.rotation = Quaternion.AngleAxis(yaw, Vector3.up) * motor.transform.rotation;
        }

        private static WireContactPoint CreateContact(GameObject motor, Transform parent, WireId wire,
            string screwName, string insertName, int layer)
        {
            Vector3 screw = Center(FindDeep(motor.transform, screwName));
            Vector3 insert = Center(FindDeep(motor.transform, insertName));
            Vector3 outward = (screw - insert).normalized;

            var go = new GameObject("Contact_Wire" + wire) { layer = layer };
            go.transform.SetParent(parent, false);
            go.transform.position = screw + outward * 0.0022f;

            var sphere = go.AddComponent<SphereCollider>();
            sphere.isTrigger = true;
            sphere.radius = 0.006f;

            // Probe pose on this terminal: tip on the screw head, body leaning out and up.
            var snap = new GameObject("SnapPoint").transform;
            snap.SetParent(go.transform, false);
            Vector3 body = (outward + Vector3.up * 0.75f).normalized;
            snap.rotation = Quaternion.FromToRotation(Vector3.up, body);

            var contact = go.AddComponent<WireContactPoint>();
            var so = new SerializedObject(contact);
            so.FindProperty("wireId").enumValueIndex = (int)wire;
            so.FindProperty("snapPoint").objectReferenceValue = snap;
            so.ApplyModifiedPropertiesWithoutUndo();
            return contact;
        }

        private static void BuildLabels(List<WireContactPoint> contacts, Camera cam, Shader unlit)
        {
            string folder = ModelAssetSetup.MaterialsFolder + "/UI";
            Material tag = ModelAssetSetup.GetOrCreateMaterial(folder + "/M_LabelTag.mat", unlit);
            tag.SetColor("_BaseColor", ModelAssetSetup.Hex("F4E46A"));
            Material leader = ModelAssetSetup.GetOrCreateMaterial(folder + "/M_LabelLeader.mat", unlit);
            leader.SetColor("_BaseColor", ModelAssetSetup.Hex("F8F4E3"));

            var root = new GameObject("WireLabels").transform;
            Vector3 right = Vector3.ProjectOnPlane(cam.transform.right, Vector3.up).normalized;

            // Stack the tags in a column to the right of the terminal block, ordered top to bottom
            // by terminal height so the leader lines never cross.
            contacts.Sort((a, b) => b.transform.position.y.CompareTo(a.transform.position.y));
            Vector3 columnTop = contacts[0].transform.position + right * 0.06f + Vector3.up * 0.02f;

            for (int i = 0; i < contacts.Count; i++)
            {
                WireContactPoint c = contacts[i];
                Vector3 pos = columnTop + Vector3.down * (0.022f * i);

                var label = new GameObject("Label_Wire" + c.WireId).transform;
                label.SetParent(root, false);
                label.position = pos;
                label.rotation = Quaternion.LookRotation(pos - cam.transform.position, Vector3.up);

                var bg = GameObject.CreatePrimitive(PrimitiveType.Quad);
                Object.DestroyImmediate(bg.GetComponent<Collider>());
                bg.name = "Tag";
                bg.transform.SetParent(label, false);
                bg.transform.localPosition = new Vector3(0f, 0f, 0.0004f);
                bg.transform.localScale = new Vector3(0.05f, 0.016f, 1f);
                var bgRenderer = bg.GetComponent<MeshRenderer>();
                bgRenderer.sharedMaterial = tag;
                bgRenderer.shadowCastingMode = ShadowCastingMode.Off;

                var textGo = new GameObject("Text");
                textGo.transform.SetParent(label, false);
                var text = textGo.AddComponent<TextMeshPro>();
                text.text = "Wire " + c.WireId;
                text.color = new Color(0.1f, 0.09f, 0.08f);
                text.alignment = TextAlignmentOptions.Center;
                text.fontStyle = FontStyles.Bold;
                text.rectTransform.sizeDelta = new Vector2(0.046f, 0.013f);
                text.enableAutoSizing = true;
                text.fontSizeMin = 0.001f;
                text.fontSizeMax = 50f;

                var line = new GameObject("Leader").AddComponent<LineRenderer>();
                line.transform.SetParent(label, false);
                line.useWorldSpace = true;
                line.positionCount = 2;
                line.SetPosition(0, pos - right * 0.025f);
                line.SetPosition(1, c.SnapPosition + right * 0.004f);
                line.startWidth = line.endWidth = 0.0012f;
                line.sharedMaterial = leader;
                line.shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        // ---------------------------------------------------------------- multimeter

        /// <summary>
        /// Finds the point on the meter body whose texture coordinate is <paramref name="uv"/>
        /// (front-facing triangles only) and creates a child transform there, facing out of the socket.
        /// </summary>
        private static Transform CreateSocket(GameObject meter, string name, Vector2 uv)
        {
            MeshFilter body = null;
            foreach (MeshFilter mf in meter.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.name == "BODY") body = mf;
            }
            if (body == null)
            {
                Debug.LogError("[MotorTestSceneBuilder] Multimeter BODY mesh not found.");
                return meter.transform;
            }

            Mesh mesh = body.sharedMesh;
            Vector3[] verts = mesh.vertices;
            Vector2[] uvs = mesh.uv;
            int[] tris = mesh.triangles;
            Transform t = body.transform;
            // The dial face points along the meter root's forward axis; UV islands can be mirrored
            // or shared, so pick the matching triangle that faces most along it.
            Vector3 faceNormal = meter.transform.forward;
            float bestScore = float.NegativeInfinity;
            Vector3 bestPos = Vector3.zero, bestNormal = faceNormal;
            for (int i = 0; i < tris.Length; i += 3)
            {
                Vector2 a = uvs[tris[i]], b = uvs[tris[i + 1]], c = uvs[tris[i + 2]];
                if (!Barycentric(uv, a, b, c, out Vector3 w)) continue;

                Vector3 pa = t.TransformPoint(verts[tris[i]]);
                Vector3 pb = t.TransformPoint(verts[tris[i + 1]]);
                Vector3 pc = t.TransformPoint(verts[tris[i + 2]]);
                Vector3 n = Vector3.Cross(pb - pa, pc - pa).normalized;
                float score = Vector3.Dot(n, faceNormal);
                if (score > bestScore)
                {
                    bestScore = score;
                    bestPos = pa * w.x + pb * w.y + pc * w.z;
                    bestNormal = n;
                }
            }

            if (float.IsNegativeInfinity(bestScore))
            {
                Debug.LogWarning($"[MotorTestSceneBuilder] UV {uv} not found on the meter; socket placed at meter origin.");
            }
            if (Vector3.Dot(bestNormal, faceNormal) < 0f) bestNormal = -bestNormal;

            var socket = new GameObject(name).transform;
            socket.SetParent(meter.transform, false);
            socket.position = bestPos;
            socket.rotation = Quaternion.LookRotation(bestNormal, meter.transform.up);
            return socket;
        }

        private static bool Barycentric(Vector2 p, Vector2 a, Vector2 b, Vector2 c, out Vector3 weights)
        {
            Vector2 v0 = b - a, v1 = c - a, v2 = p - a;
            float d00 = Vector2.Dot(v0, v0), d01 = Vector2.Dot(v0, v1), d11 = Vector2.Dot(v1, v1);
            float d20 = Vector2.Dot(v2, v0), d21 = Vector2.Dot(v2, v1);
            float denom = d00 * d11 - d01 * d01;
            weights = Vector3.zero;
            if (Mathf.Abs(denom) < 1e-12f) return false;
            float v = (d11 * d20 - d01 * d21) / denom;
            float w = (d00 * d21 - d01 * d20) / denom;
            float u = 1f - v - w;
            weights = new Vector3(u, v, w);
            return u >= -1e-4f && v >= -1e-4f && w >= -1e-4f;
        }

        // ---------------------------------------------------------------- probes and leads

        /// <summary>Lays a probe on the table with its tip under the given viewport point.</summary>
        private static ProbeView PlaceProbeInView(GameObject prefab, Camera cam, Vector2 viewportTip, float yaw)
        {
            Ray ray = cam.ViewportPointToRay(new Vector3(viewportTip.x, viewportTip.y, 0f));
            var table = new Plane(Vector3.up, Vector3.zero);
            Vector3 tipOnTable = table.Raycast(ray, out float enter) ? ray.GetPoint(enter) : Vector3.zero;
            return PlaceProbe(prefab, tipOnTable, yaw);
        }

        private static ProbeView PlaceProbe(GameObject prefab, Vector3 tipOnTable, float yaw)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            // Lying flat: probe body (+Y) points to +X (away from the motor), tip towards the motor.
            go.transform.rotation = Quaternion.AngleAxis(yaw, Vector3.up) * Quaternion.FromToRotation(Vector3.up, Vector3.right);
            go.transform.position = tipOnTable;
            RestOnTable(go);
            return go.GetComponent<ProbeView>();
        }

        private static void CreateLead(string name, Transform socket, Transform probeAnchor, Material material)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            var cable = go.AddComponent<CableMeshRenderer>();
            var so = new SerializedObject(cable);
            so.FindProperty("start").objectReferenceValue = socket;
            so.FindProperty("startDirection").vector3Value = Vector3.forward;
            so.FindProperty("end").objectReferenceValue = probeAnchor;
            so.FindProperty("endDirection").vector3Value = Vector3.up;
            so.FindProperty("tangentLength").floatValue = 0.05f;
            so.FindProperty("sag").floatValue = 0.3f;
            so.FindProperty("floorHeight").floatValue = 0f;
            so.ApplyModifiedPropertiesWithoutUndo();
            cable.Refresh();
        }

        // ---------------------------------------------------------------- helpers

        private static void RestOnTable(GameObject go)
        {
            Bounds b = Bounds(go);
            go.transform.position += Vector3.up * (0f - b.min.y);
        }

        private static Bounds Bounds(params GameObject[] objects)
        {
            bool init = false;
            Bounds bounds = default;
            foreach (GameObject go in objects)
            {
                foreach (Renderer r in go.GetComponentsInChildren<Renderer>())
                {
                    if (!init) { bounds = r.bounds; init = true; }
                    else bounds.Encapsulate(r.bounds);
                }
            }
            return bounds;
        }

        private static Vector3 Center(Transform t)
        {
            var r = t != null ? t.GetComponent<Renderer>() : null;
            return r != null ? r.bounds.center : (t != null ? t.position : Vector3.zero);
        }

        private static Transform FindDeep(Transform root, string name)
        {
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform found = FindDeep(root.GetChild(i), name);
                if (found != null) return found;
            }
            return null;
        }

        private static T Load<T>(string path) where T : Object => AssetDatabase.LoadAssetAtPath<T>(path);

        private static void RegisterInBuildSettings()
        {
            var scenes = new List<EditorBuildSettingsScene> { new EditorBuildSettingsScene(ScenePath, true) };
            foreach (EditorBuildSettingsScene s in EditorBuildSettings.scenes)
            {
                if (s.path != ScenePath) scenes.Add(new EditorBuildSettingsScene(s.path, false));
            }
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
