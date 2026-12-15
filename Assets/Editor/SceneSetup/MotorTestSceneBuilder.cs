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
        // Meter sits in front of the motor, to the right of the terminal block (offset from the block).
        private static readonly Vector3 MeterOffsetFromBlock = new Vector3(0.21f, 0f, -0.06f);
        private const float MeterTilt = 62f;        // propped on its stand, face turned up towards the camera
        private const float MeterYaw = 20f;         // face turned slightly towards the camera and block
        private const float CameraPitch = 38f;
        private const float CameraFov = 34f;
        private const float BlockFramePadding = 0.035f; // space kept around the terminal block when framing

        private const string PostProcessProfilePath = "Assets/Settings/MotorTestPostProcess.asset";
        private const string EnvironmentTextures = "Assets/Art/Textures/Environment";
        private const float TargetAspect = 2400f / 1080f;

        // Terminal block rows -> wires, in reading order: A top, B middle, C bottom.
        private static readonly (WireId wire, string screw, string insert)[] Terminals =
        {
            (WireId.A, "polySurface8", "polySurface12"),
            (WireId.B, "polySurface7", "polySurface14"),
            (WireId.C, "polySurface9", "polySurface16"),
        };

        // Blanked digit area of the LCD in the multimeter texture (UV), measured from the base colour map.
        private static readonly Vector2 LcdDigitsUvMin = new Vector2(0.3535f, 0.3447f);
        private static readonly Vector2 LcdDigitsUvMax = new Vector2(0.4878f, 0.4448f);

        private const string ProcedurePath = "Assets/Data/MotorWindingProcedure.asset";
        private const string BeepPath = "Assets/Audio/MeterBeep.wav";
        private const string ErrorBuzzPath = "Assets/Audio/MeterError.wav";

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
            FaceTerminalsTowards(motor, new Vector3(0.3f, 0f, -1f).normalized);
            RestOnTable(motor);
            AddMotorColliders(motor);

            // --- Multimeter lying back on the table, face up towards the camera
            var meter = (GameObject)PrefabUtility.InstantiatePrefab(meterPrefab);
            meter.transform.rotation =
                Quaternion.AngleAxis(MeterYaw, Vector3.up) *
                Quaternion.AngleAxis(MeterTilt, Vector3.right) *
                Quaternion.AngleAxis(180f, Vector3.up);
            Vector3 blockCentre = Center(FindDeep(motor.transform, Terminals[1].screw));
            meter.transform.position = new Vector3(blockCentre.x, 0f, blockCentre.z) + MeterOffsetFromBlock;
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

            // --- Wire tags (they face the camera's fixed view angle, so they can be built first and framed)
            Transform labels = BuildLabels(contacts, Quaternion.Euler(CameraPitch, 0f, 0f), unlit);

            // --- Camera: the terminal block (the work area), its tags and the meter fill the part of
            // the screen the UI leaves free; the rest of the motor may run off the edges.
            List<Vector3> framePoints = WorldVertices(meter, labels.gameObject);
            // The parts standing up around the block (stem, capacitor, wiring) must not run under the banner.
            Vector3 blockAt = contacts[1].transform.position;
            foreach (Vector3 v in WorldVertices(motor))
            {
                if (v.y > blockAt.y - 0.03f && (v - blockAt).sqrMagnitude < 0.11f * 0.11f) framePoints.Add(v);
            }
            foreach (WireContactPoint c in contacts)
            {
                for (int i = 0; i < 8; i++)
                {
                    var corner = new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f);
                    framePoints.Add(c.transform.position + corner * BlockFramePadding);
                }
            }
            // Probes resting on the table in front of the meter, between it and the motor, back ends
            // towards the meter sockets so the leads run straight. They are part of the framed area.
            Bounds meterBounds = Bounds(meter);
            var meterFrontLeft = new Vector3(meterBounds.min.x, 0f, meterBounds.min.z);
            // Black (COM, left socket) further back, red (V-Ohm, right socket) in front: leads don't cross.
            ProbeView red = PlaceProbe(redPrefab, meterFrontLeft + new Vector3(-0.095f, 0f, -0.1f), -36f);
            ProbeView black = PlaceProbe(blackPrefab, meterFrontLeft + new Vector3(-0.115f, 0f, -0.06f), -30f);
            framePoints.AddRange(WorldVertices(red.gameObject, black.gameObject));

            Camera cam = BuildCamera(SceneViewportArea, framePoints);

            Material cableRed = Load<Material>(ModelAssetSetup.MaterialsFolder + "/Probes/M_Cable_Red.mat");
            Material cableBlack = Load<Material>(ModelAssetSetup.MaterialsFolder + "/Probes/M_Cable_Black.mat");
            CreateLead("Lead_Red", socketVOhm, red.LeadAnchor, cableRed);
            CreateLead("Lead_Black", socketCom, black.LeadAnchor, cableBlack);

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
            key.intensity = 2.1f;
            key.color = new Color(1f, 0.93f, 0.82f);
            key.shadows = LightShadows.Soft;
            key.shadowStrength = 0.88f;
            key.shadowBias = 0.02f;
            key.shadowNormalBias = 0.25f;
            key.transform.rotation = Quaternion.Euler(50f, -35f, 0f);

            var fill = new GameObject("Fill Light").AddComponent<Light>();
            fill.type = LightType.Directional;
            fill.intensity = 0.55f;
            fill.color = new Color(0.78f, 0.86f, 1f);
            fill.shadows = LightShadows.None;
            fill.transform.rotation = Quaternion.Euler(30f, 145f, 0f);

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.78f, 0.78f, 0.8f);
            RenderSettings.ambientEquatorColor = new Color(0.6f, 0.54f, 0.47f);
            RenderSettings.ambientGroundColor = new Color(0.3f, 0.25f, 0.2f);

            var probeGo = new GameObject("Reflection Probe");
            probeGo.transform.position = new Vector3(0f, 0.3f, 0.05f);
            var probe = probeGo.AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.OnAwake;  // rendered once at start
            probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.AllFacesAtOnce;
            probe.resolution = 128;
            probe.size = new Vector3(2.5f, 1.2f, 2.5f);
            probe.clearFlags = ReflectionProbeClearFlags.SolidColor;
            probe.backgroundColor = new Color(0.7f, 0.65f, 0.58f); // warm, bright room tone
            probe.intensity = 0.9f;
        }

        private static void BuildTable(Shader lit)
        {
            Material wood = ModelAssetSetup.GetOrCreateMaterial(ModelAssetSetup.MaterialsFolder + "/Environment/M_Table_Wood.mat", lit);
            ModelAssetSetup.ConfigureTexture(EnvironmentTextures + "/T_TableWood_Albedo.png", isNormalMap: false, isSRGB: true, anisoLevel: 8);
            ModelAssetSetup.ConfigureTexture(EnvironmentTextures + "/T_TableWood_Normal.png", isNormalMap: true, isSRGB: false, anisoLevel: 8);
            ModelAssetSetup.ConfigureTexture(EnvironmentTextures + "/T_TableWood_MetallicSmoothness.png", isNormalMap: false, isSRGB: false, anisoLevel: 8);

            wood.SetTexture("_BaseMap", Load<Texture2D>(EnvironmentTextures + "/T_TableWood_Albedo.png"));
            wood.SetColor("_BaseColor", new Color(0.8f, 0.68f, 0.56f)); // deepens the light oak to a warm mid tone
            wood.SetTexture("_BumpMap", Load<Texture2D>(EnvironmentTextures + "/T_TableWood_Normal.png"));
            wood.SetFloat("_BumpScale", 0.6f);
            wood.EnableKeyword("_NORMALMAP");
            wood.SetTexture("_MetallicGlossMap", Load<Texture2D>(EnvironmentTextures + "/T_TableWood_MetallicSmoothness.png"));
            wood.SetFloat("_Smoothness", 1f);
            wood.EnableKeyword("_METALLICSPECGLOSSMAP");
            // 3 m x 2 m top, one texture tile per metre: six oak planks ~17 cm wide running away
            // from the camera, each with an end joint.
            wood.SetTextureScale("_BaseMap", new Vector2(3f, 2f));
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
            color.postExposure.Override(0.4f);
            color.contrast.Override(10f);
            color.saturation.Override(-6f);

            Vignette vignette = GetOrAdd<Vignette>(profile);
            vignette.intensity.Override(0.14f);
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

        /// <summary>
        /// Screen area (viewport) the 3D content is framed into: the UI uses the left column
        /// (notepad, PASS / FAIL) and the top band (instructions, toolbar).
        /// </summary>
        private static readonly Rect SceneViewportArea = new Rect(0.25f, 0.15f, 0.72f, 0.62f);

        /// <summary>
        /// Camera at a fixed angle, positioned so the framed objects fill <see cref="SceneViewportArea"/>
        /// (iteratively: project the bounds, then move sideways / forward to correct size and centre).
        /// </summary>
        private static Camera BuildCamera(Rect area, List<Vector3> points)
        {
            var go = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = go.AddComponent<Camera>();
            go.AddComponent<AudioListener>();
            cam.fieldOfView = CameraFov;
            cam.aspect = TargetAspect; // so viewport-based placement below matches a landscape phone
            cam.nearClipPlane = 0.02f;
            cam.farClipPlane = 30f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.12f, 0.1f, 0.09f);
            cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;

            // Fit to actual points (mesh vertices): a bounding box's empty corners would make the
            // content look much taller on screen than it is and leave it framed too small.
            var b = new Bounds(points[0], Vector3.zero);
            foreach (Vector3 p in points) b.Encapsulate(p);

            Quaternion rotation = Quaternion.Euler(CameraPitch, 0f, 0f);
            Vector3 forward = rotation * Vector3.forward, right = rotation * Vector3.right, up = rotation * Vector3.up;
            float tanV = Mathf.Tan(CameraFov * 0.5f * Mathf.Deg2Rad), tanH = tanV * TargetAspect;
            Vector3 position = b.center - forward * 0.8f;

            for (int iteration = 0; iteration < 12; iteration++)
            {
                float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
                foreach (Vector3 c in points)
                {
                    Vector3 local = Quaternion.Inverse(rotation) * (c - position);
                    float vx = 0.5f + 0.5f * local.x / (local.z * tanH);
                    float vy = 0.5f + 0.5f * local.y / (local.z * tanV);
                    minX = Mathf.Min(minX, vx); maxX = Mathf.Max(maxX, vx);
                    minY = Mathf.Min(minY, vy); maxY = Mathf.Max(maxY, vy);
                }

                float depth = Vector3.Dot(b.center - position, forward);
                float scale = Mathf.Max((maxX - minX) / area.width, (maxY - minY) / area.height);
                float offX = (minX + maxX) * 0.5f - area.center.x;
                float offY = (minY + maxY) * 0.5f - area.center.y;

                position += right * (offX * 2f * depth * tanH);
                position += up * (offY * 2f * depth * tanV);
                position += forward * (depth * (1f - scale) * 0.8f);
            }

            go.transform.SetPositionAndRotation(position, rotation);
            Debug.Log($"[MotorTestSceneBuilder] Framed bounds {b.center:F3} size {b.size:F3}; camera at {position:F3}");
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
            beepSo.FindProperty("errorBuzz").objectReferenceValue = Load<AudioClip>(ErrorBuzzPath);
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

        /// <summary>
        /// "Wire A/B/C" tags in a column to the right of the terminal block, one per row (A top),
        /// each joined to its terminal by a thin leader line. Rows and tags share the same order,
        /// so the lines run side by side and never cross. Dark tag, white text, a chip in the
        /// colour of the wire on that terminal. Tags face the camera's view direction.
        /// </summary>
        private static Transform BuildLabels(List<WireContactPoint> contacts, Quaternion viewRotation, Shader unlit)
        {
            string folder = ModelAssetSetup.MaterialsFolder + "/UI";
            Material tag = UnlitColor(folder + "/M_LabelTag.mat", unlit, ModelAssetSetup.Hex("1B2129"));
            Material leader = UnlitColor(folder + "/M_LabelLeader.mat", unlit, ModelAssetSetup.Hex("D9DEE4"));
            Material ring = UnlitColor(folder + "/M_LabelChipRing.mat", unlit, ModelAssetSetup.Hex("F2F4F6"));

            var root = new GameObject("WireLabels").transform;
            Vector3 right = viewRotation * Vector3.right;

            var ordered = new List<WireContactPoint>(contacts);
            ordered.Sort((a, b) => b.transform.position.y.CompareTo(a.transform.position.y)); // top row first
            float midY = ordered[ordered.Count / 2].SnapPosition.y;
            const float spacing = 0.023f;       // tag pitch (terminal rows are ~0.014 apart)
            const float columnOffset = 0.062f;  // terminal -> tag centre
            const float tagWidth = 0.05f, tagHeight = 0.016f;

            for (int i = 0; i < ordered.Count; i++)
            {
                WireContactPoint c = ordered[i];
                Vector3 anchor = c.SnapPosition;
                Vector3 pos = anchor + right * columnOffset;
                pos.y = midY + ((ordered.Count - 1) * 0.5f - i) * spacing;

                var label = new GameObject("Label_Wire" + c.WireId).transform;
                label.SetParent(root, false);
                label.SetPositionAndRotation(pos, viewRotation);

                Quad("Tag", label, tag, new Vector3(0f, 0f, 0.0006f), new Vector2(tagWidth, tagHeight));
                Material chip = UnlitColor(folder + "/M_LabelChip_" + c.WireId + ".mat", unlit, WireColor(c.WireId));
                Vector3 chipPos = new Vector3(-tagWidth * 0.5f + 0.0068f, 0f, 0.0004f);
                Quad("ChipRing", label, ring, chipPos, new Vector2(0.0082f, 0.0082f));
                Quad("Chip", label, chip, chipPos + new Vector3(0f, 0f, -0.0002f), new Vector2(0.0064f, 0.0064f));

                var textGo = new GameObject("Text");
                textGo.transform.SetParent(label, false);
                textGo.transform.localPosition = new Vector3(0.005f, 0f, 0f);
                var text = textGo.AddComponent<TextMeshPro>();
                text.text = "Wire " + c.WireId;
                text.color = Color.white;
                text.alignment = TextAlignmentOptions.MidlineLeft;
                text.fontStyle = FontStyles.Bold;
                text.rectTransform.sizeDelta = new Vector2(tagWidth - 0.016f, tagHeight * 0.95f);
                text.enableAutoSizing = true;
                text.fontSizeMin = 0.001f;
                text.fontSizeMax = 50f;

                var line = new GameObject("Leader").AddComponent<LineRenderer>();
                line.transform.SetParent(label, false);
                line.useWorldSpace = true;
                line.positionCount = 2;
                line.SetPosition(0, pos - right * (tagWidth * 0.5f));
                line.SetPosition(1, anchor + right * 0.004f);
                line.startWidth = line.endWidth = 0.0009f;
                line.sharedMaterial = leader;
                line.shadowCastingMode = ShadowCastingMode.Off;
                line.receiveShadows = false;
            }
            return root;
        }

        /// <summary>Colour of the motor wire on each terminal row (A top: black, B middle: red, C bottom: green).</summary>
        private static Color WireColor(WireId wire)
        {
            switch (wire)
            {
                case WireId.A: return ModelAssetSetup.Hex("111111"); // white ring keeps it visible
                case WireId.B: return ModelAssetSetup.Hex("D7262E");
                case WireId.C: return ModelAssetSetup.Hex("23A047");
                default: return Color.gray;
            }
        }

        private static Material UnlitColor(string path, Shader unlit, Color color)
        {
            Material mat = ModelAssetSetup.GetOrCreateMaterial(path, unlit);
            mat.SetColor("_BaseColor", color);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void Quad(string name, Transform parent, Material material, Vector3 localPosition, Vector2 size)
        {
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Object.DestroyImmediate(quad.GetComponent<Collider>());
            quad.name = name;
            quad.transform.SetParent(parent, false);
            quad.transform.localPosition = localPosition;
            quad.transform.localScale = new Vector3(size.x, size.y, 1f);
            var renderer = quad.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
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
            // Out of the socket, then down over the meter's bottom edge (socket up = meter's top).
            so.FindProperty("startDirection").vector3Value = new Vector3(0f, -0.75f, 0.65f);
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

        /// <summary>
        /// World bounds of the solid meshes under the objects. Text and line renderers are skipped:
        /// in the editor their bounds are not valid until they have been drawn once.
        /// </summary>
        private static Bounds Bounds(params GameObject[] objects)
        {
            bool init = false;
            Bounds bounds = default;
            foreach (GameObject go in objects)
            {
                foreach (Renderer r in go.GetComponentsInChildren<Renderer>())
                {
                    if (!(r is MeshRenderer) || r.GetComponent<TMP_Text>() != null) continue;
                    if (!init) { bounds = r.bounds; init = true; }
                    else bounds.Encapsulate(r.bounds);
                }
            }
            return bounds;
        }

        private static List<Vector3> WorldVertices(params GameObject[] objects)
        {
            var points = new List<Vector3>(16384);
            foreach (GameObject go in objects)
            {
                foreach (MeshFilter mf in go.GetComponentsInChildren<MeshFilter>())
                {
                    if (mf.sharedMesh == null || mf.GetComponent<TMP_Text>() != null) continue;
                    Matrix4x4 toWorld = mf.transform.localToWorldMatrix;
                    foreach (Vector3 v in mf.sharedMesh.vertices) points.Add(toWorld.MultiplyPoint3x4(v));
                }
            }
            return points;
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
