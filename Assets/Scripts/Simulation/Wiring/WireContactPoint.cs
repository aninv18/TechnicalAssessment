using TechnicalAssessment.Core;
using UnityEngine;

namespace TechnicalAssessment.Simulation.Wiring
{
    /// <summary>
    /// A place on the motor where a probe tip makes electrical contact with one wire.
    /// The trigger collider defines the contact zone; the snap point defines the exact
    /// pose a probe takes when it is placed here (tip on the terminal, body angled out).
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(SphereCollider))]
    public sealed class WireContactPoint : MonoBehaviour
    {
        [Tooltip("Which motor wire this terminal belongs to.")]
        [SerializeField] private WireId wireId = WireId.None;

        [Tooltip("Pose a probe snaps to: position = tip on the terminal, up axis = probe body direction.")]
        [SerializeField] private Transform snapPoint;

        public WireId WireId => wireId;

        public Vector3 SnapPosition => SnapTransform.position;

        public Quaternion SnapRotation => SnapTransform.rotation;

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
            Gizmos.DrawLine(SnapPosition, SnapPosition + SnapRotation * Vector3.up * 0.03f);
        }
#endif
    }
}
