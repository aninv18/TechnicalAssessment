using TechnicalAssessment.Core;
using UnityEngine;

namespace TechnicalAssessment.Simulation
{
    // A draggable probe: its tip / lead anchor points, and smooth movement towards a target pose.
    [DisallowMultipleComponent]
    public sealed class ProbeView : MonoBehaviour
    {
        [SerializeField] private ProbePolarity polarity = ProbePolarity.Red;

        [Tooltip("Point that touches the terminal. Defaults to this transform.")]
        [SerializeField] private Transform tipPoint;

        [Tooltip("Point at the back of the probe where the lead cable leaves.")]
        [SerializeField] private Transform leadAnchor;

        [Header("Movement")]
        [Tooltip("How tightly the probe tracks the finger. Higher = less lag.")]
        [SerializeField, Min(1f)] private float followSharpness = 24f;

        [Tooltip("How quickly the probe settles onto a terminal or back onto the table.")]
        [SerializeField, Min(1f)] private float settleSharpness = 14f;

        [Tooltip("Distance (m) and angle (deg) at which a settling probe counts as arrived.")]
        [SerializeField, Min(0f)] private float arriveDistance = 0.0004f;
        [SerializeField, Min(0f)] private float arriveAngle = 0.5f;

        private Pose restPose;
        private Pose target;
        private bool moving;
        private bool following;

        public ProbePolarity Polarity => polarity;
        public Transform TipPoint => tipPoint != null ? tipPoint : transform;
        public Transform LeadAnchor => leadAnchor != null ? leadAnchor : transform;
        public Pose RestPose => restPose;
        public bool IsSettled => !moving;

        private void Awake()
        {
            restPose = new Pose(transform.position, transform.rotation);
        }

        public void Follow(Pose pose)
        {
            target = pose;
            moving = true;
            following = true;
        }

        public void SettleTo(Pose pose)
        {
            target = pose;
            moving = true;
            following = false;
        }

        private void Update()
        {
            if (!moving) return;

            float sharpness = following ? followSharpness : settleSharpness;
            float blend = 1f - Mathf.Exp(-sharpness * Time.deltaTime);

            Vector3 position = Vector3.Lerp(transform.position, target.position, blend);
            Quaternion rotation = Quaternion.Slerp(transform.rotation, target.rotation, blend);

            if (!following
                && (position - target.position).sqrMagnitude <= arriveDistance * arriveDistance
                && Quaternion.Angle(rotation, target.rotation) <= arriveAngle)
            {
                position = target.position;
                rotation = target.rotation;
                moving = false;
            }

            transform.SetPositionAndRotation(position, rotation);
        }
    }
}
