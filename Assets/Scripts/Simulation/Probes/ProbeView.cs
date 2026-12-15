using TechnicalAssessment.Core;
using UnityEngine;

namespace TechnicalAssessment.Simulation.Probes
{
    /// <summary>
    /// Scene representation of one test probe. The transform's origin is the tip point and
    /// its local up axis runs from the tip towards the back of the probe, so a contact pose
    /// can be applied directly. Remembers its starting pose so it can be put back on the table.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ProbeView : MonoBehaviour
    {
        [SerializeField] private ProbePolarity polarity = ProbePolarity.Red;

        [Tooltip("Point that touches the terminal. Defaults to this transform.")]
        [SerializeField] private Transform tipPoint;

        [Tooltip("Point at the back of the probe where the lead cable leaves.")]
        [SerializeField] private Transform leadAnchor;

        private Pose restPose;

        public ProbePolarity Polarity => polarity;

        public Transform TipPoint => tipPoint != null ? tipPoint : transform;

        public Transform LeadAnchor => leadAnchor != null ? leadAnchor : transform;

        public Pose RestPose => restPose;

        private void Awake()
        {
            restPose = new Pose(transform.position, transform.rotation);
        }

        /// <summary>Instantly puts the probe back where it started.</summary>
        public void ReturnToRest()
        {
            transform.SetPositionAndRotation(restPose.position, restPose.rotation);
        }
    }
}
