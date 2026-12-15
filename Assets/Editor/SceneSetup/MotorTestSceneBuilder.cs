using System.Collections.Generic;
using TechnicalAssessment.Core;
using TechnicalAssessment.Simulation;
using TechnicalAssessment.Simulation.Audio;
using TechnicalAssessment.Simulation.Measurement;
using TechnicalAssessment.Simulation.Probes;
using TechnicalAssessment.Simulation.Wiring;
using TMPro;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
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
        private static readonly Vector3 MotorPosition = new Vector3(-0.12f, 0f, 0.09f);
        private static readonly Vector3 MeterPosition = new Vector3(0.17f, 0f, 0.05f);
        private const float MeterTilt = 90f;        // lying flat on its back, face up (as on a bench)
        private const float MeterYaw = 10f;         // turn towards the motor
        private const float CameraPitch = 44f;      // steeper, so the flat meter face reads well
        private const float CameraFov = 34f;

        private const string PostProcessProfilePath = "Assets/Settings/MotorTestPostProcess.asset";
        private const string EnvironmentTextures = "Assets/Art/Textures/Environment";
        private const float TargetAspect = 2400f / 1080f;

        // Terminal block rows -> wires (measured from the model: black top, red middle, green bottom).
        private static readonly (WireId wire, string screw, string insert, string colorName)[] Terminals =
        {
            (WireId.A, "polySurface7", "polySurface14", "Red"),
            (WireId.B, "polySurface8", "polySurface12", "Black"),
            (WireId.C, "polySurface9", "polySurface16", "Green"),
        };

        // Blanked digit area of the LCD in the multimeter texture (UV), measured from the base colour map.
        private static readonly Vector2 LcdDigitsUvMin = new Vector2(0.3535f, 0.3447f);
        private static readonly Vector2 LcdDigitsUvMax = new Vector2(0.4878f, 0.4448f);

        private const string ProcedurePath = "Assets/Data/MotorWindingProcedure.asset";
        private const string BeepPath = "Assets/Audio/MeterBeep.wav";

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
            BuildPostProcessing();

            // --- Motor, turned so the terminal block faces the camera (slightly towards the meter)
            var motor = (GameObject)PrefabUtility.InstantiatePrefab(motorPrefab);
            motor.transform.SetPositionAndRotation(MotorPosition, Quaternion.identity);
            FaceTerminalsTowards(motor, new Vector3(0.4f, 0f, -1f).normalized);
            RestOnTable(motor);
            AddMotorColliders(motor);

            // --- Multimeter lying back on the table, face up towards the camera
            var meter = (GameObject)PrefabUtility.InstantiatePrefab(meterPrefab);
            meter.transform.rotation =
                Quaternion.AngleAxis(MeterYaw, Vector3.up) *
                Quaternion.AngleAxis(MeterTilt, Vector3.right) *
                Quaternion.AngleAxis(180f, Vector3.up);
            meter.transform.position = MeterPosition;
            RestOnTable(meter);
            AddMeterCollider(meter);

            Material contactShadow = ContactShadowMaterial(unlit);
            AddContactShadow("Contact Shadow (motor)", motor, contactShadow, 1.12f, 0.6f);
            AddContactShadow("Contact Shadow (meter)", meter, contactShadow, 1.18f, 0.55f);

            Transform socketVOhm = CreateSocket(meter, "Socket_VOhm (red)", SocketUvVOhm);
            Transform socketCom = CreateSocket(meter, "Socket_COM (black)", SocketUvCom);
            MultimeterDisplayView lcd = CreateLcdDisplay(meter);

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

            // Probes resting on open table in front of the meter, clear of the motor, tips pointing left.
            ProbeView red = PlaceProbeInView(redPrefab, cam, new Vector2(0.60f, 0.24f), 22f);
            ProbeView black = PlaceProbeInView(blackPrefab, cam, new Vector2(0.62f, 0.12f), 12f);

            Material cableRed = Load<Material>(ModelAssetSetup.MaterialsFolder + "/Probes/M_Cable_Red.mat");
            Material cableBlack = Load<Material>(ModelAssetSetup.MaterialsFolder + "/Probes/M_Cable_Black.mat");
            CreateLead("Lead_Red", socketVOhm, red.LeadAnchor, cableRed);
            CreateLead("Lead_Black", socketCom, black.LeadAnchor, cableBlack);

            BuildLabels(contacts, cam, unlit);
            ProbeDragController controller = BuildInteraction(cam, new[] { red, black }, contacts);
            BuildSimulation(controller, lcd);

            EditorSceneManager.SaveScene(scene, ScenePath);
            RegisterInBuildSettings();
            Debug.Log("[MotorTestSceneBuilder] Built " + ScenePath);
        }

        // ---------------------------------------------------------------- environment

        /// <summary>
        /// Indoor-style lighting: warm key light with soft shadows (window), weak cool fill from
        /// the opposite side, warm/neutral gradient ambient, and a reflection probe so metal parts
        /// (brass, meter, probe tips) reflect the surroundings instead of looking flat.
        /// </summary>
        private static void BuildLighting()
        {
            var key = new GameObject("Key Light").AddComponent<Light>();
            key.type = LightType.Directional;
            key.intensity = 1.6f;
            key.color = new Color(1f, 0.93f, 0.82f);
            key.shadows = LightShadows.Soft;
            key.shadowStrength = 0.88f;
            key.shadowBias = 0.02f;
            key.shadowNormalBias = 0.25f;
            key.transform.rotation = Quaternion.Euler(50f, -35f, 0f);

            var fill = new GameObject("Fill Light").AddComponent<Light>();
            fill.type = LightType.Directional;
            fill.intensity = 0.32f;
            fill.color = new Color(0.78f, 0.86f, 1f);
            fill.shadows = LightShadows.None;
            fill.transform.rotation = Quaternion.Euler(30f, 145f, 0f);

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.56f, 0.56f, 0.58f);
            RenderSettings.ambientEquatorColor = new Color(0.42f, 0.37f, 0.32f);
            RenderSettings.ambientGroundColor = new Color(0.2f, 0.16f, 0.12f);

            var probeGo = new GameObject("Reflection Probe");
            probeGo.transform.position = new Vector3(0f, 0.3f, 0.05f);
            var probe = probeGo.AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.OnAwake;  // rendered once at start
            probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.AllFacesAtOnce;
            probe.resolution = 128;
            probe.size = new Vector3(2.5f, 1.2f, 2.5f);
            probe.clearFlags = ReflectionProbeClearFlags.SolidColor;
            probe.backgroundColor = new Color(0.52f, 0.47f, 0.42f); // warm room tone
            probe.intensity = 0.9f;
        }

        private static void BuildTable(Shader lit)
        {
            Material wood = ModelAssetSetup.GetOrCreateMaterial(ModelAssetSetup.MaterialsFolder + "/Environment/M_Table_Wood.mat", lit);
            ModelAssetSetup.ConfigureTexture(EnvironmentTextures + "/T_TableWood_Albedo.png", isNormalMap: false, isSRGB: true);
            ModelAssetSetup.ConfigureTexture(EnvironmentTextures + "/T_TableWood_Normal.png", isNormalMap: true, isSRGB: false);
            ModelAssetSetup.ConfigureTexture(EnvironmentTextures + "/T_TableWood_MetallicSmoothness.png", isNormalMap: false, isSRGB: false);

            wood.SetTexture("_BaseMap", Load<Texture2D>(EnvironmentTextures + "/T_TableWood_Albedo.png"));
            wood.SetColor("_BaseColor", Color.white);
            wood.SetTexture("_BumpMap", Load<Texture2D>(EnvironmentTextures + "/T_TableWood_Normal.png"));
            wood.SetFloat("_BumpScale", 0.35f);
            wood.EnableKeyword("_NORMALMAP");
            wood.SetTexture("_MetallicGlossMap", Load<Texture2D>(EnvironmentTextures + "/T_TableWood_MetallicSmoothness.png"));
            wood.SetFloat("_Smoothness", 1f);
            wood.EnableKeyword("_METALLICSPECGLOSSMAP");
            // 3 m x 2 m top with one texture tile per 0.5 m (planks ~17 cm wide, running away from the camera).
            wood.SetTextureScale("_BaseMap", new Vector2(6f, 4f));
            EditorUtility.SetDirty(wood);

            var table = GameObject.CreatePrimitive(PrimitiveType.Cube);
            table.name = "Table";
            table.transform.position = new Vector3(0f, -0.02f, 0.3f);
            table.transform.localScale = new Vector3(3f, 0.04f, 2f);
            table.GetComponent<Renderer>().sharedMaterial = wood;
            table.isStatic = true;
        }

        /// <summary>
        /// Film-like tone response instead of the default linear clip: ACES tonemapping, a little
        /// exposure/contrast, soft vignette and faint bloom (picks up the lit LCD).
        /// </summary>
        private static void BuildPostProcessing()
        {
            VolumeProfile profile = Load<VolumeProfile>(PostProcessProfilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, PostProcessProfilePath);
            }

            Tonemapping tonemapping = GetOrAdd<Tonemapping>(profile);
            tonemapping.mode.Override(TonemappingMode.ACES);

            ColorAdjustments color = GetOrAdd<ColorAdjustments>(profile);
            color.postExposure.Override(0.45f);
            color.contrast.Override(10f);
            color.saturation.Override(-6f);

            Vignette vignette = GetOrAdd<Vignette>(profile);
            vignette.intensity.Override(0.22f);
            vignette.smoothness.Override(0.45f);

            Bloom bloom = GetOrAdd<Bloom>(profile);
            bloom.threshold.Override(1.1f);
            bloom.intensity.Override(0.15f);
            bloom.highQualityFiltering.Override(false);

            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();

            var volumeGo = new GameObject("Post Processing");
            var volume = volumeGo.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = profile;
        }

        private static T GetOrAdd<T>(VolumeProfile profile) where T : VolumeComponent
        {
            if (!profile.TryGet(out T component))
            {
                component = profile.Add<T>(true);
                component.name = typeof(T).Name;
                AssetDatabase.AddObjectToAsset(component, profile);
            }
            component.active = true;
            return component;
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
            cam.backgroundColor = new Color(0.12f, 0.1f, 0.09f);
            cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;

            Bounds b = Bounds(framed);
            float halfVertical = CameraFov * 0.5f * Mathf.Deg2Rad;
            float halfHorizontal = Mathf.Atan(Mathf.Tan(halfVertical) * TargetAspect);
            float distance = b.extents.x * 1.06f / Mathf.Tan(halfHorizontal) + b.extents.z;

            Quaternion rotation = Quaternion.Euler(CameraPitch, 0f, 0f);
            Vector3 target = b.center + new Vector3(0f, -0.01f, 0f);
            go.transform.SetPositionAndRotation(target - rotation * Vector3.forward * distance, rotation);
            return cam;
        }

        // ---------------------------------------------------------------- interaction

        private static ProbeDragController BuildInteraction(Camera cam, ProbeView[] probes, List<WireContactPoint> contacts)
        {
            var go = new GameObject("Probe Interaction");
            var controller = go.AddComponent<ProbeDragController>();
            var so = new SerializedObject(controller);
            so.FindProperty("viewCamera").objectReferenceValue = cam;

            SerializedProperty probeArray = so.FindProperty("probes");
            probeArray.arraySize = probes.Length;
            for (int i = 0; i < probes.Length; i++) probeArray.GetArrayElementAtIndex(i).objectReferenceValue = probes[i];

            SerializedProperty contactArray = so.FindProperty("contacts");
            contactArray.arraySize = contacts.Count;
            for (int i = 0; i < contacts.Count; i++) contactArray.GetArrayElementAtIndex(i).objectReferenceValue = contacts[i];

            so.FindProperty("probeLayers").intValue = 1 << LayerMask.NameToLayer(SimulationLayers.Probe);
            // Carried probes ride over the motor and meter (Default) and the motor's upper parts.
            so.FindProperty("obstacleLayers").intValue = (1 << 0) | (1 << LayerMask.NameToLayer(SimulationLayers.ProbeObstacle));
            so.FindProperty("contactLayers").intValue = 1 << LayerMask.NameToLayer(SimulationLayers.WireContact);
            so.ApplyModifiedPropertiesWithoutUndo();

            // UI event system (uGUI + Input System) so screen buttons can block probe picking.
            var events = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            events.transform.SetAsLastSibling();
            return controller;
        }

        /// <summary>Procedure asset, beep, UI and the bootstrap that connects them.</summary>
        private static void BuildSimulation(ProbeDragController controller, MultimeterDisplayView lcd)
        {
            MeasurementProcedure procedure = Load<MeasurementProcedure>(ProcedurePath);
            if (procedure == null)
            {
                ModelAssetSetup.EnsureFolder("Assets/Data");
                procedure = ScriptableObject.CreateInstance<MeasurementProcedure>();
                AssetDatabase.CreateAsset(procedure, ProcedurePath);
            }

            var beepGo = new GameObject("Meter Beep", typeof(AudioSource));
            var beep = beepGo.AddComponent<BeepPlayer>();
            var beepSo = new SerializedObject(beep);
            beepSo.FindProperty("beep").objectReferenceValue = Load<AudioClip>(BeepPath);
            beepSo.ApplyModifiedPropertiesWithoutUndo();

            MotorTestUiBuilder.Result ui = MotorTestUiBuilder.Build(notepadRows: 4);

            var root = new GameObject("Simulation");
            var bootstrap = root.AddComponent<SimulationBootstrap>();
            var so = new SerializedObject(bootstrap);
            so.FindProperty("procedure").objectReferenceValue = procedure;
            so.FindProperty("probeController").objectReferenceValue = controller;
            so.FindProperty("meterDisplay").objectReferenceValue = lcd;
            so.FindProperty("beepPlayer").objectReferenceValue = beep;
            so.FindProperty("notepad").objectReferenceValue = ui.Notepad;
            so.FindProperty("instructions").objectReferenceValue = ui.Instructions;
            so.FindProperty("assessmentPanel").objectReferenceValue = ui.Assessment;
            so.FindProperty("resultPanel").objectReferenceValue = ui.ResultCard;
            so.FindProperty("toolbar").objectReferenceValue = ui.Toolbar;
            so.ApplyModifiedPropertiesWithoutUndo();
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

            // Tip rests on the screw head; forward points out of the terminal face.
            var snap = new GameObject("SnapPoint").transform;
            snap.SetParent(go.transform, false);
            snap.rotation = Quaternion.LookRotation(outward, Vector3.up);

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

            // Stack the tags in a column above and to the right of the terminal block (clear of
            // both probes: red rests up-left, black down-right), ordered top to bottom by terminal
            // height so the leader lines never cross.
            contacts.Sort((a, b) => b.transform.position.y.CompareTo(a.transform.position.y));
            Vector3 columnTop = contacts[0].transform.position + right * 0.048f + Vector3.up * 0.058f;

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
        /// Finds the point on the meter body whose texture coordinate is <paramref name="uv"/>.
        /// UV islands can be mirrored or shared, so of the matching triangles the one facing most
        /// along the dial face (the meter root's forward axis) wins. Returns false if none match.
        /// </summary>
        private static bool TryUvToWorld(GameObject meter, Vector2 uv, out Vector3 position, out Vector3 normal)
        {
            Vector3 faceNormal = meter.transform.forward;
            position = meter.transform.position;
            normal = faceNormal;

            MeshFilter body = null;
            foreach (MeshFilter mf in meter.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.name == "BODY") body = mf;
            }
            if (body == null)
            {
                Debug.LogError("[MotorTestSceneBuilder] Multimeter BODY mesh not found.");
                return false;
            }

            Mesh mesh = body.sharedMesh;
            Vector3[] verts = mesh.vertices;
            Vector2[] uvs = mesh.uv;
            int[] tris = mesh.triangles;
            Transform t = body.transform;
            float bestScore = float.NegativeInfinity;
            for (int i = 0; i < tris.Length; i += 3)
            {
                Vector2 a = uvs[tris[i]], b = uvs[tris[i + 1]], c = uvs[tris[i + 2]];
                if (!Barycentric(uv, a, b, c, out Vector3 w)) continue;

                Vector3 pa = t.TransformPoint(verts[tris[i]]);
                Vector3 pb = t.TransformPoint(verts[tris[i + 1]]);
                Vector3 pc = t.TransformPoint(verts[tris[i + 2]]);
                Vector3 n = Vector3.Cross(pb - pa, pc - pa).normalized;
                if (Vector3.Dot(n, faceNormal) < 0f) n = -n;
                float score = Vector3.Dot(n, faceNormal);
                if (score > bestScore)
                {
                    bestScore = score;
                    position = pa * w.x + pb * w.y + pc * w.z;
                    normal = n;
                }
            }

            if (float.IsNegativeInfinity(bestScore))
            {
                Debug.LogWarning($"[MotorTestSceneBuilder] UV {uv} not found on the meter.");
                return false;
            }
            return true;
        }

        /// <summary>Child transform on the meter at a socket, facing out of it.</summary>
        private static Transform CreateSocket(GameObject meter, string name, Vector2 uv)
        {
            TryUvToWorld(meter, uv, out Vector3 position, out Vector3 normal);
            var socket = new GameObject(name).transform;
            socket.SetParent(meter.transform, false);
            socket.position = position;
            socket.rotation = Quaternion.LookRotation(normal, meter.transform.up);
            return socket;
        }

        /// <summary>
        /// Places a TextMeshPro over the blanked digit area of the LCD, sized and oriented from the
        /// UV rectangle's edges so it lines up with the printed display.
        /// </summary>
        private static MultimeterDisplayView CreateLcdDisplay(GameObject meter)
        {
            Vector2 min = LcdDigitsUvMin, max = LcdDigitsUvMax, mid = (min + max) * 0.5f;
            TryUvToWorld(meter, new Vector2(min.x, mid.y), out Vector3 left, out Vector3 normal);
            TryUvToWorld(meter, new Vector2(max.x, mid.y), out Vector3 right, out _);
            TryUvToWorld(meter, new Vector2(mid.x, min.y), out Vector3 bottom, out _);
            TryUvToWorld(meter, new Vector2(mid.x, max.y), out Vector3 top, out _);

            var go = new GameObject("LCD Reading");
            go.transform.SetParent(meter.transform, false);
            go.transform.position = (left + right) * 0.5f + normal * 0.0004f;
            // TextMeshPro is read looking along its +Z, so +Z points into the meter.
            go.transform.rotation = Quaternion.LookRotation(-normal, (top - bottom).normalized);

            var text = go.AddComponent<TextMeshPro>();
            // Auto-size fits the font's full line height (ascender + descender), so the box is made
            // taller than the digit area for the numerals themselves to fill it.
            text.rectTransform.sizeDelta = new Vector2(Vector3.Distance(left, right) * 0.96f, Vector3.Distance(bottom, top) * 1.4f);
            text.alignment = TextAlignmentOptions.MidlineRight;
            text.color = new Color(0.07f, 0.07f, 0.08f);
            text.fontStyle = FontStyles.Bold;
            text.enableAutoSizing = true;
            text.fontSizeMin = 0.001f;
            text.fontSizeMax = 50f;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.text = "OL";
            go.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;

            var view = go.AddComponent<MultimeterDisplayView>();
            var so = new SerializedObject(view);
            so.FindProperty("valueText").objectReferenceValue = text;
            so.ApplyModifiedPropertiesWithoutUndo();
            return view;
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
            so.FindProperty("obstacleLayers").intValue = 1 << 0; // Default layer: table + motor housing
            so.ApplyModifiedPropertiesWithoutUndo();
            cable.Refresh();
        }

        // ---------------------------------------------------------------- helpers

        /// <summary>
        /// Drops an object so its lowest vertex touches the table (y = 0). Uses the real mesh
        /// vertices: renderer bounds are boxes around rotated meshes and leave visible gaps.
        /// </summary>
        private static void RestOnTable(GameObject go)
        {
            float lowest = float.PositiveInfinity;
            foreach (MeshFilter mf in go.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.sharedMesh == null || mf.GetComponent<TextMeshPro>() != null) continue;
                Matrix4x4 toWorld = mf.transform.localToWorldMatrix;
                foreach (Vector3 v in mf.sharedMesh.vertices)
                {
                    float y = toWorld.MultiplyPoint3x4(v).y;
                    if (y < lowest) lowest = y;
                }
            }
            if (float.IsPositiveInfinity(lowest)) lowest = Bounds(go).min.y;
            go.transform.position += Vector3.up * (0f - lowest);
        }

        /// <summary>
        /// Housing: mesh collider (leads drape over it, probes ride over it). Stem, capacitor and
        /// terminal block: one box on the ProbeObstacle layer (probes only; leads ignore it).
        /// </summary>
        private static void AddMotorColliders(GameObject motor)
        {
            Transform housing = FindDeep(motor.transform, "HOUSING_DARK_BROWN");
            if (housing != null) housing.gameObject.AddComponent<MeshCollider>();

            bool init = false;
            Bounds upper = default;
            foreach (Renderer r in motor.GetComponentsInChildren<Renderer>())
            {
                if (housing != null && r.transform == housing) continue;
                if (r.bounds.max.y < 0.1f) continue; // screws on the housing rim
                if (!init) { upper = r.bounds; init = true; }
                else upper.Encapsulate(r.bounds);
            }
            if (!init) return;

            var go = new GameObject("Upper Parts Collider") { layer = LayerMask.NameToLayer(SimulationLayers.ProbeObstacle) };
            go.transform.SetParent(motor.transform, false);
            go.transform.position = upper.center;
            go.transform.rotation = Quaternion.identity;
            var box = go.AddComponent<BoxCollider>();
            box.size = new Vector3(upper.size.x / motor.transform.lossyScale.x, upper.size.y / motor.transform.lossyScale.y, upper.size.z / motor.transform.lossyScale.z) * 0.92f;
        }

        /// <summary>Box fitted to the meter body (BoxCollider sizes itself to the mesh bounds).</summary>
        private static void AddMeterCollider(GameObject meter)
        {
            foreach (MeshFilter mf in meter.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.name == "BODY") mf.gameObject.AddComponent<BoxCollider>();
            }
        }

        private static Material ContactShadowMaterial(Shader unlit)
        {
            ModelAssetSetup.ConfigureTexture(EnvironmentTextures + "/T_ContactShadow.png", isNormalMap: false, isSRGB: false);
            Material mat = ModelAssetSetup.GetOrCreateMaterial(ModelAssetSetup.MaterialsFolder + "/Environment/M_ContactShadow.mat", unlit);
            mat.SetTexture("_BaseMap", Load<Texture2D>(EnvironmentTextures + "/T_ContactShadow.png"));
            mat.SetColor("_BaseColor", new Color(0.05f, 0.03f, 0.02f, 1f));
            // URP Unlit, transparent alpha blend, no depth write.
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f);
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent - 10;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>
        /// Soft darkening on the table under an object (ambient occlusion where it touches), which
        /// is what makes objects read as resting on a surface. Sized from the object's footprint.
        /// </summary>
        private static void AddContactShadow(string name, GameObject target, Material material, float scale, float opacity)
        {
            Bounds b = Bounds(target);
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Object.DestroyImmediate(quad.GetComponent<Collider>());
            quad.name = name;
            quad.transform.position = new Vector3(b.center.x, 0.0006f, b.center.z);
            quad.transform.rotation = Quaternion.Euler(90f, target.transform.eulerAngles.y, 0f);
            quad.transform.localScale = new Vector3(b.size.x * scale, b.size.z * scale, 1f);
            var renderer = quad.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            var block = new MaterialPropertyBlock();
            block.SetColor("_BaseColor", new Color(0.05f, 0.03f, 0.02f, opacity));
            renderer.SetPropertyBlock(block);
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
