using System.Collections.Generic;
using TechnicalAssessment.Core;
using TechnicalAssessment.Simulation.Input;
using TechnicalAssessment.Simulation.Wiring;
using UnityEngine;
using UnityEngine.EventSystems;

namespace TechnicalAssessment.Simulation.Probes
{
    /// <summary>
    /// Lets the learner drag each probe with its own finger. Each touch that starts on a probe
    /// owns that probe until the finger lifts, so the red and black probes move independently.
    /// While dragging, the tip floats over the table (shown slightly above the finger so it is
    /// not hidden) and is drawn onto a terminal when it comes close. On release the probe
    /// settles, and a physics check at the tip decides which wire (if any) it is connected to.
    /// </summary>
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

        [Tooltip("Solid scene objects (motor, meter). A carried tip slides over their surface instead of passing behind or through them.")]
        [SerializeField] private LayerMask obstacleLayers;

        [Tooltip("Gap kept between a carried tip and an obstacle's surface (m).")]
        [SerializeField, Min(0f)] private float obstacleClearance = 0.012f;

        [Tooltip("The carried tip is kept inside this box (world space).")]
        [SerializeField] private Bounds dragArea = new Bounds(new Vector3(0f, 0.1f, 0.05f), new Vector3(0.7f, 0.4f, 0.5f));

        [Tooltip("Radius of the physics check at the probe tip.")]
        [SerializeField, Min(0.0005f)] private float tipSenseRadius = 0.003f;

        [Header("Probe angles (x = camera right, y = world up, z = level towards the viewer)")]
        [Tooltip("Body direction of a probe on the top terminal row: held steeply, so on screen it rises up and to the right, away from the rows below. Turned towards the meter so the lead runs straight to it.")]
        [SerializeField] private Vector3 topRowLean = new Vector3(0.45f, 1f, 0.55f);

        [Tooltip("Body direction of a probe on any lower row: held low towards the viewer, so on screen it drops down and to the right, away from the rows above. A probe never hides the row above it, so which terminal it is on stays clear.")]
        [SerializeField] private Vector3 lowerRowLean = new Vector3(0.55f, 0.25f, 1f);

        [Tooltip("Body direction while carried: the same hand pose, held a little more upright.")]
        [SerializeField] private Vector3 redCarryLean = new Vector3(0.35f, 1f, 0.5f);
        [SerializeField] private Vector3 blackCarryLean = new Vector3(0.45f, 0.7f, 0.9f);

        private sealed class ProbeSlot
        {
            public ProbeView View;
            public ProbeMover Mover;
            public int PointerId = NoPointer;
            public WireContactPoint SnapTarget;
            public WireContactPoint Connected;
            public bool AwaitingContactCheck;

            public bool IsHeld => PointerId != NoPointer;

            /// <summary>The terminal this probe is on or heading to.</summary>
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

        /// <summary>Which wire each probe is on. Measurement logic subscribes to this.</summary>
        public ProbeConnections Connections { get; } = new ProbeConnections();

        /// <summary>How far above the finger the carried tip is drawn, in pixels.</summary>
        public float FingerOffsetPixels => fingerOffsetInches * pixelsPerInch;

        /// <summary>True while any probe is held, moving, or waiting for its contact check.</summary>
        public bool IsBusy
        {
            get
            {
                for (int i = 0; i < slots.Length; i++)
                {
                    if (slots[i].IsHeld || slots[i].AwaitingContactCheck || !slots[i].Mover.IsSettled) return true;
                }
                return false;
            }
        }

        private void Awake()
        {
            if (viewCamera == null) viewCamera = Camera.main;

            slots = new ProbeSlot[probes.Length];
            for (int i = 0; i < probes.Length; i++)
            {
                ProbeView view = probes[i];
                ProbeMover mover = view.GetComponent<ProbeMover>();
                if (mover == null) mover = view.gameObject.AddComponent<ProbeMover>();
                slots[i] = new ProbeSlot { View = view, Mover = mover };
            }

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
                if (slot.AwaitingContactCheck && slot.Mover.IsSettled) CompleteContactCheck(slot);
            }
        }

        /// <summary>
        /// Feeds one pointer event into the drag logic. Called by the input reader each frame;
        /// public so other input sources (or automated checks) can drive the same logic.
        /// </summary>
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
                    break;
            }
        }

        /// <summary>Lifts both probes off and puts them back on the table.</summary>
        public void ResetProbes()
        {
            for (int i = 0; i < slots.Length; i++)
            {
                ProbeSlot slot = slots[i];
                slot.PointerId = NoPointer;
                slot.SnapTarget = null;
                slot.Connected = null;
                slot.AwaitingContactCheck = false;
                slot.Mover.SettleTo(slot.View.RestPose);
            }
            Connections.Clear();
        }

        // ---------------------------------------------------------------- drag lifecycle

        private void TryBeginDrag(int pointerId, Vector2 screenPosition)
        {
            if (IsOverUi(pointerId, screenPosition)) return;

            ProbeView picked = picker.Pick(screenPosition, pickToleranceInches * pixelsPerInch);
            ProbeSlot slot = FindSlot(picked);
            if (slot == null || slot.IsHeld) return; // one finger per probe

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
                slot.Mover.Follow(ContactPose(slot.SnapTarget));
            }
            else if (TryProjectToCarryPlane(tipScreen, out Vector3 tipWorld))
            {
                Vector3 lean = slot.View.Polarity == ProbePolarity.Red ? redCarryLean : blackCarryLean;
                slot.Mover.Follow(new Pose(tipWorld, LeanRotation(lean)));
            }
        }

        private void EndDrag(ProbeSlot slot)
        {
            slot.PointerId = NoPointer;

            if (slot.SnapTarget != null)
            {
                slot.Mover.SettleTo(ContactPose(slot.SnapTarget));
                slot.AwaitingContactCheck = true;
            }
            else
            {
                slot.Mover.SettleTo(slot.View.RestPose); // dropped in empty space: back to the table
            }
            slot.SnapTarget = null;
        }

        private void CompleteContactCheck(ProbeSlot slot)
        {
            slot.AwaitingContactCheck = false;

            WireContactPoint touched = sensor.Detect(slot.View.TipPoint.position);
            slot.Connected = touched;
            Connections.Set(slot.View.Polarity, touched != null ? touched.WireId : WireId.None);

            if (touched == null) slot.Mover.SettleTo(slot.View.RestPose);
        }

        private void ReleaseAll()
        {
            if (slots == null) return;
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i].IsHeld) EndDrag(slots[i]);
            }
        }

        // ---------------------------------------------------------------- helpers

        /// <summary>
        /// Where the carried tip goes for a screen point: on the carry plane over open table, or on
        /// the surface of the motor / meter if that surface is in front of the plane point (so the
        /// probe rides over objects rather than disappearing behind or inside them).
        /// </summary>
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

        /// <summary>Tip on the terminal's screw head, body leaning away from the other rows.</summary>
        private Pose ContactPose(WireContactPoint contact)
        {
            bool topRow = contact.SnapPosition.y >= topRowY - topRowTolerance;
            return new Pose(contact.SnapPosition, LeanRotation(topRow ? topRowLean : lowerRowLean));
        }

        /// <summary>
        /// Turns a lean (x camera right, y world up, z level towards the viewer) into the probe's
        /// rotation (its local up axis runs from the tip to the back of the probe).
        /// </summary>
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
}
