using TechnicalAssessment.Core;
using UnityEngine;

namespace TechnicalAssessment.Simulation.Wiring
{
    /// <summary>
    /// A place on the motor where a probe tip makes electrical contact with one wire.
    /// The trigger collider defines the contact zone; the snap point marks where the tip
    /// rests (on the screw head) and its forward axis points out of the terminal face.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(SphereCollider))]
    public sealed class WireContactPoint : MonoBehaviour
    {
        [Tooltip("Which motor wire this terminal belongs to.")]
        [SerializeField] private WireId wireId = WireId.None;

        [Tooltip("Where the probe tip rests; its forward axis points out of the terminal.")]
        [SerializeField] private Transform snapPoint;

        public WireId WireId => wireId;

        public Vector3 SnapPosition => SnapTransform.position;

        /// <summary>Direction pointing out of the terminal face.</summary>
        public Vector3 Outward => SnapTransform.forward;

        private Transform SnapTransform => snapPoint != null ? snapPoint : transform;

        private void Reset()
        {
            var sphere = GetComponent<SphereCollider>();
            sphere.isTrigger = true;
            sphere.radius = 0.006f;
        }

#if UNITY_EDITOR
        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, 0.85f, 0.1f, 0.9f);
            Gizmos.DrawWireSphere(SnapPosition, 0.003f);
            Gizmos.DrawLine(SnapPosition, SnapPosition + Outward * 0.02f);
        }
#endif
    }
}
