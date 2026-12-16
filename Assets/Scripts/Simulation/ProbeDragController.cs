using System.Collections.Generic;
using TechnicalAssessment.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.EnhancedTouch;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

namespace TechnicalAssessment.Simulation
{
    // Multi-touch probe dragging: pick a probe, carry it over obstacles, snap to a terminal, detect contact.
    [DisallowMultipleComponent]
    public sealed class ProbeDragController : MonoBehaviour
    {
        private const int NoPointer = int.MinValue;
        private const float FallbackDpi = 160f;

        [Header("Scene references")]
        [SerializeField] private Camera viewCamera;
        [SerializeField] private ProbeView[] probes = new ProbeView[0];
        [SerializeField] private WireContactPoint[] contacts = new WireContactPoint[0];

        [Header("Layers")]
        [SerializeField] private LayerMask probeLayers;
        [SerializeField] private LayerMask contactLayers;

        [Header("Touch feel (inches, converted with the screen's DPI)")]
        [Tooltip("Extra reach around a probe's on-screen body when picking it up.")]
        [SerializeField, Min(0f)] private float pickToleranceInches = 0.18f;

        [Tooltip("The tip is held this far above the finger so it stays visible.")]
        [SerializeField, Min(0f)] private float fingerOffsetInches = 0.3f;

        [Tooltip("How close (on screen) the tip must come to a terminal to be drawn onto it.")]
        [SerializeField, Min(0f)] private float snapRadiusInches = 0.2f;

        [Header("Drag space")]
        [Tooltip("Height of the tip above the table while it is being carried over open table.")]
        [SerializeField] private float carryHeight = 0.06f;

        [Tooltip("Objects a carried tip slides over instead of going through.")]
        [SerializeField] private LayerMask obstacleLayers;

        [Tooltip("Gap kept between a carried tip and an obstacle's surface (m).")]
        [SerializeField, Min(0f)] private float obstacleClearance = 0.012f;

        [Tooltip("The carried tip is kept inside this box (world space).")]
        [SerializeField] private Bounds dragArea = new Bounds(new Vector3(0f, 0.1f, 0.05f), new Vector3(0.7f, 0.4f, 0.5f));

        [Tooltip("Radius of the physics check at the probe tip.")]
        [SerializeField, Min(0.0005f)] private float tipSenseRadius = 0.003f;

        [Header("Probe angles (x = camera right, y = world up, z = level towards the viewer)")]
        [Tooltip("Probe angle on the top row (leans up and away from the rows below).")]
        [SerializeField] private Vector3 topRowLean = new Vector3(0.45f, 1f, 0.55f);

        [Tooltip("Probe angle on lower rows (leans down and away from the rows above).")]
        [SerializeField] private Vector3 lowerRowLean = new Vector3(0.55f, 0.25f, 1f);

        [Tooltip("Body direction while carried: the same hand pose, held a little more upright.")]
        [SerializeField] private Vector3 redCarryLean = new Vector3(0.35f, 1f, 0.5f);
        [SerializeField] private Vector3 blackCarryLean = new Vector3(0.45f, 0.7f, 0.9f);

        private sealed class ProbeSlot
        {
            public ProbeView View;
            public int PointerId = NoPointer;
            public WireContactPoint SnapTarget;
            public WireContactPoint Connected;
            public bool AwaitingContactCheck;

            public bool IsHeld => PointerId != NoPointer;

            public WireContactPoint Occupied => Connected != null ? Connected : SnapTarget;
        }

        private readonly PointerInputReader input = new PointerInputReader();
        private readonly List<RaycastResult> uiHits = new List<RaycastResult>(8);
        private ProbeSlot[] slots;
        private ProbePicker picker;
        private ContactSnapper snapper;
        private ContactSensor sensor;
        private PointerEventData uiPointer;
        private EventSystem uiPointerOwner;
        private float pixelsPerInch;
        private float topRowY;            // height of the highest terminal row (cached in Awake)
        private float topRowTolerance;

        public ProbeConnections Connections { get; } = new ProbeConnections();

        // A quick touch that didn't pick up a probe (screen position).
        public event System.Action<Vector2> SceneTapped;

        // Touches this returns true for are treated as taps, never as grabbing a probe (e.g. the meter dial).
        public System.Func<Vector2, bool> TapPriority { get; set; }

        private int tapPointer = NoPointer;
        private Vector2 tapStart;
        private float tapTime;

        private void Awake()
        {
            if (viewCamera == null) viewCamera = Camera.main;

            slots = new ProbeSlot[probes.Length];
            for (int i = 0; i < probes.Length; i++) slots[i] = new ProbeSlot { View = probes[i] };

            picker = new ProbePicker(viewCamera, probes, probeLayers);
            snapper = new ContactSnapper(viewCamera, contacts);
            sensor = new ContactSensor(contacts, contactLayers, tipSenseRadius);

            topRowY = float.MinValue;
            float bottomY = float.MaxValue;
            foreach (WireContactPoint c in contacts)
            {
                if (c == null) continue;
                topRowY = Mathf.Max(topRowY, c.SnapPosition.y);
                bottomY = Mathf.Min(bottomY, c.SnapPosition.y);
            }
            topRowTolerance = Mathf.Max(0.001f, (topRowY - bottomY) * 0.25f);
            pixelsPerInch = Screen.dpi > 1f ? Screen.dpi : FallbackDpi;
        }

        private void OnEnable() => input.Enable();

        private void OnDisable()
        {
            input.Disable();
            ReleaseAll();
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus) ReleaseAll();
        }

        private void Update()
        {
            int count = input.Poll(out PointerSample[] samples);
            for (int i = 0; i < count; i++)
            {
                HandlePointer(samples[i]);
            }

            for (int i = 0; i < slots.Length; i++)
            {
                ProbeSlot slot = slots[i];
                if (slot.AwaitingContactCheck && slot.View.IsSettled) CompleteContactCheck(slot);
            }
        }

        public void HandlePointer(in PointerSample sample)
        {
            ProbeSlot slot = FindSlotByPointer(sample.Id);
            switch (sample.Kind)
            {
                case PointerEventKind.Down:
                    if (slot == null) TryBeginDrag(sample.Id, sample.Position);
                    break;
                case PointerEventKind.Move:
                    if (slot != null) UpdateDrag(slot, sample.Position);
                    break;
                case PointerEventKind.Up:
                    if (slot != null) EndDrag(slot);
                    else if (sample.Id == tapPointer)
                    {
                        // a short touch that picked no probe is a tap on the scene (e.g. the meter dial)
                        bool still = (sample.Position - tapStart).sqrMagnitude < Mathf.Pow(0.15f * pixelsPerInch, 2f);
                        if (still && Time.unscaledTime - tapTime < 0.5f) SceneTapped?.Invoke(sample.Position);
                        tapPointer = NoPointer;
                    }
                    break;
            }
        }

        public void ResetProbes()
        {
            for (int i = 0; i < slots.Length; i++)
            {
                ProbeSlot slot = slots[i];
                slot.PointerId = NoPointer;
                slot.SnapTarget = null;
                slot.Connected = null;
                slot.AwaitingContactCheck = false;
                slot.View.SettleTo(slot.View.RestPose);
            }
            Connections.Clear();
        }

        private void TryBeginDrag(int pointerId, Vector2 screenPosition)
        {
            if (IsOverUi(pointerId, screenPosition)) return;

            bool tapFirst = TapPriority != null && TapPriority(screenPosition);
            ProbeView picked = tapFirst ? null : picker.Pick(screenPosition, pickToleranceInches * pixelsPerInch);
            ProbeSlot slot = FindSlot(picked);
            if (slot == null)
            {
                tapPointer = pointerId;
                tapStart = screenPosition;
                tapTime = Time.unscaledTime;
                return;
            }
            if (slot.IsHeld) return; // one finger per probe

            slot.PointerId = pointerId;
            slot.AwaitingContactCheck = false;
            if (slot.Connected != null)
            {
                slot.Connected = null; // lifting the probe breaks contact immediately
                Connections.Set(slot.View.Polarity, WireId.None);
            }

            UpdateDrag(slot, screenPosition);
        }

        private void UpdateDrag(ProbeSlot slot, Vector2 fingerPosition)
        {
            Vector2 tipScreen = fingerPosition + Vector2.up * (fingerOffsetInches * pixelsPerInch);

            WireContactPoint occupiedByOther = OtherSlot(slot)?.Occupied;
            slot.SnapTarget = snapper.FindTarget(tipScreen, snapRadiusInches * pixelsPerInch, occupiedByOther);

            if (slot.SnapTarget != null)
            {
                slot.View.Follow(ContactPose(slot.SnapTarget));
            }
            else if (TryProjectToCarryPlane(tipScreen, out Vector3 tipWorld))
            {
                Vector3 lean = slot.View.Polarity == ProbePolarity.Red ? redCarryLean : blackCarryLean;
                slot.View.Follow(new Pose(tipWorld, LeanRotation(lean)));
            }
        }

        private void EndDrag(ProbeSlot slot)
        {
            slot.PointerId = NoPointer;

            if (slot.SnapTarget != null)
            {
                slot.View.SettleTo(ContactPose(slot.SnapTarget));
                slot.AwaitingContactCheck = true;
            }
            else
            {
                slot.View.SettleTo(slot.View.RestPose); // dropped in empty space: back to the table
            }
            slot.SnapTarget = null;
        }

        private void CompleteContactCheck(ProbeSlot slot)
        {
            slot.AwaitingContactCheck = false;

            WireContactPoint touched = sensor.Detect(slot.View.TipPoint.position);
            slot.Connected = touched;
            Connections.Set(slot.View.Polarity, touched != null ? touched.WireId : WireId.None);

            if (touched == null) slot.View.SettleTo(slot.View.RestPose);
        }

        private void ReleaseAll()
        {
            if (slots == null) return;
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i].IsHeld) EndDrag(slots[i]);
            }
        }

        private bool TryProjectToCarryPlane(Vector2 screenPosition, out Vector3 world)
        {
            Ray ray = viewCamera.ScreenPointToRay(screenPosition);
            var plane = new Plane(Vector3.up, new Vector3(0f, carryHeight, 0f));
            bool hitPlane = plane.Raycast(ray, out float planeDistance);

            float maxDistance = hitPlane ? planeDistance : viewCamera.farClipPlane;
            if (obstacleLayers.value != 0
                && Physics.Raycast(ray, out RaycastHit hit, maxDistance, obstacleLayers, QueryTriggerInteraction.Ignore))
            {
                world = hit.point + (hit.normal + Vector3.up).normalized * obstacleClearance;
                return true;
            }

            if (!hitPlane)
            {
                world = default;
                return false;
            }

            world = dragArea.ClosestPoint(ray.GetPoint(planeDistance));
            return true;
        }

        private Pose ContactPose(WireContactPoint contact)
        {
            bool topRow = contact.SnapPosition.y >= topRowY - topRowTolerance;
            return new Pose(contact.SnapPosition, LeanRotation(topRow ? topRowLean : lowerRowLean));
        }

        private Quaternion LeanRotation(Vector3 lean)
        {
            Transform cam = viewCamera.transform;
            Vector3 right = Vector3.ProjectOnPlane(cam.right, Vector3.up).normalized;
            Vector3 toViewer = Vector3.ProjectOnPlane(-cam.forward, Vector3.up).normalized;
            Vector3 body = right * lean.x + Vector3.up * lean.y + toViewer * lean.z;
            if (body.sqrMagnitude < 1e-6f) body = Vector3.up;
            return Quaternion.FromToRotation(Vector3.up, body.normalized);
        }

        private bool IsOverUi(int pointerId, Vector2 screenPosition)
        {
            EventSystem eventSystem = EventSystem.current;
            if (eventSystem == null) return false;

            if (uiPointer == null || uiPointerOwner != eventSystem)
            {
                uiPointer = new PointerEventData(eventSystem); // only when the EventSystem changes
                uiPointerOwner = eventSystem;
            }
            uiPointer.pointerId = pointerId;
            uiPointer.position = screenPosition;
            uiHits.Clear();
            eventSystem.RaycastAll(uiPointer, uiHits);
            return uiHits.Count > 0;
        }

        private ProbeSlot FindSlotByPointer(int pointerId)
        {
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i].PointerId == pointerId) return slots[i];
            }
            return null;
        }

        private ProbeSlot FindSlot(ProbeView view)
        {
            if (view == null) return null;
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i].View == view) return slots[i];
            }
            return null;
        }

        private ProbeSlot OtherSlot(ProbeSlot slot)
        {
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i] != slot) return slots[i];
            }
            return null;
        }
    }

    public enum PointerEventKind
    {
        Down,
        Move,
        Up,
    }

    public struct PointerSample
    {
        public int Id;
        public Vector2 Position;
        public PointerEventKind Kind;

        public PointerSample(int id, Vector2 position, PointerEventKind kind)
        {
            Id = id;
            Position = position;
            Kind = kind;
        }
    }

    internal sealed class PointerInputReader
    {
        public const int MousePointerId = -1;

        private readonly PointerSample[] samples;
        private bool enabledTouchSupport;

        public PointerInputReader(int maxPointers = 10)
        {
            samples = new PointerSample[Mathf.Max(1, maxPointers)];
        }

        public void Enable()
        {
            if (EnhancedTouchSupport.enabled) return;
            EnhancedTouchSupport.Enable();
            enabledTouchSupport = true;
        }

        public void Disable()
        {
            if (!enabledTouchSupport) return;
            EnhancedTouchSupport.Disable();
            enabledTouchSupport = false;
        }

        public int Poll(out PointerSample[] buffer)
        {
            buffer = samples;
            int count = 0;

            var touches = Touch.activeTouches;
            for (int i = 0; i < touches.Count && count < samples.Length; i++)
            {
                Touch touch = touches[i];
                if (!TryMap(touch.phase, out PointerEventKind kind)) continue;
                samples[count++] = new PointerSample(touch.touchId, touch.screenPosition, kind);
            }

            // Mouse only when no finger is down, so a touchscreen never produces both.
            if (count == 0 && Mouse.current != null)
            {
                var mouse = Mouse.current;
                Vector2 pos = mouse.position.ReadValue();
                if (mouse.leftButton.wasPressedThisFrame) samples[count++] = new PointerSample(MousePointerId, pos, PointerEventKind.Down);
                else if (mouse.leftButton.wasReleasedThisFrame) samples[count++] = new PointerSample(MousePointerId, pos, PointerEventKind.Up);
                else if (mouse.leftButton.isPressed) samples[count++] = new PointerSample(MousePointerId, pos, PointerEventKind.Move);
            }

            return count;
        }

        private static bool TryMap(TouchPhase phase, out PointerEventKind kind)
        {
            switch (phase)
            {
                case TouchPhase.Began: kind = PointerEventKind.Down; return true;
                case TouchPhase.Moved:
                case TouchPhase.Stationary: kind = PointerEventKind.Move; return true;
                case TouchPhase.Ended:
                case TouchPhase.Canceled: kind = PointerEventKind.Up; return true;
                default: kind = PointerEventKind.Move; return false;
            }
        }
    }

    internal sealed class ProbePicker
    {
        private readonly Camera camera;
        private readonly IReadOnlyList<ProbeView> probes;
        private readonly LayerMask probeLayers;
        private readonly Dictionary<Collider, ProbeView> colliderToProbe = new Dictionary<Collider, ProbeView>();

        public ProbePicker(Camera camera, IReadOnlyList<ProbeView> probes, LayerMask probeLayers)
        {
            this.camera = camera;
            this.probes = probes;
            this.probeLayers = probeLayers;

            for (int i = 0; i < probes.Count; i++)
            {
                foreach (Collider c in probes[i].GetComponentsInChildren<Collider>(true))
                {
                    colliderToProbe[c] = probes[i];
                }
            }
        }

        public ProbeView Pick(Vector2 screenPosition, float tolerancePixels)
        {
            Ray ray = camera.ScreenPointToRay(screenPosition);
            if (Physics.Raycast(ray, out RaycastHit hit, camera.farClipPlane, probeLayers, QueryTriggerInteraction.Ignore)
                && colliderToProbe.TryGetValue(hit.collider, out ProbeView direct))
            {
                return direct;
            }

            ProbeView best = null;
            float bestDistance = tolerancePixels;
            for (int i = 0; i < probes.Count; i++)
            {
                ProbeView probe = probes[i];
                if (!TryProject(probe.TipPoint.position, out Vector2 a) || !TryProject(probe.LeadAnchor.position, out Vector2 b))
                {
                    continue;
                }

                float distance = DistanceToSegment(screenPosition, a, b);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = probe;
                }
            }
            return best;
        }

        private bool TryProject(Vector3 world, out Vector2 screen)
        {
            Vector3 p = camera.WorldToScreenPoint(world);
            screen = p;
            return p.z > 0f;
        }

        private static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float lengthSq = ab.sqrMagnitude;
            float t = lengthSq > 1e-6f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / lengthSq) : 0f;
            return Vector2.Distance(p, a + ab * t);
        }
    }

    internal sealed class ContactSnapper
    {
        private readonly Camera camera;
        private readonly IReadOnlyList<WireContactPoint> contacts;

        public ContactSnapper(Camera camera, IReadOnlyList<WireContactPoint> contacts)
        {
            this.camera = camera;
            this.contacts = contacts;
        }

        public WireContactPoint FindTarget(Vector2 tipScreenPosition, float radiusPixels, WireContactPoint occupied)
        {
            WireContactPoint best = null;
            float bestDistanceSq = radiusPixels * radiusPixels;

            for (int i = 0; i < contacts.Count; i++)
            {
                WireContactPoint contact = contacts[i];
                if (contact == occupied) continue;

                Vector3 screen = camera.WorldToScreenPoint(contact.SnapPosition);
                if (screen.z <= 0f) continue;

                float distanceSq = ((Vector2)screen - tipScreenPosition).sqrMagnitude;
                if (distanceSq < bestDistanceSq)
                {
                    bestDistanceSq = distanceSq;
                    best = contact;
                }
            }
            return best;
        }
    }

    internal sealed class ContactSensor
    {
        private readonly Collider[] hits;
        private readonly Dictionary<Collider, WireContactPoint> colliderToContact = new Dictionary<Collider, WireContactPoint>();
        private readonly LayerMask contactLayers;
        private readonly float tipRadius;

        public ContactSensor(IReadOnlyList<WireContactPoint> contacts, LayerMask contactLayers, float tipRadius, int bufferSize = 8)
        {
            this.contactLayers = contactLayers;
            this.tipRadius = tipRadius;
            hits = new Collider[Mathf.Max(1, bufferSize)];

            for (int i = 0; i < contacts.Count; i++)
            {
                foreach (Collider c in contacts[i].GetComponents<Collider>())
                {
                    colliderToContact[c] = contacts[i];
                }
            }
        }

        public WireContactPoint Detect(Vector3 tipPosition)
        {
            int count = Physics.OverlapSphereNonAlloc(tipPosition, tipRadius, hits, contactLayers, QueryTriggerInteraction.Collide);

            WireContactPoint best = null;
            float bestDistanceSq = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                if (!colliderToContact.TryGetValue(hits[i], out WireContactPoint contact)) continue;

                float distanceSq = (contact.SnapPosition - tipPosition).sqrMagnitude;
                if (distanceSq < bestDistanceSq)
                {
                    bestDistanceSq = distanceSq;
                    best = contact;
                }
            }
            return best;
        }
    }
}
