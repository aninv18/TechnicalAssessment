using UnityEngine;

namespace TechnicalAssessment.Simulation.Probes
{
    /// <summary>
    /// Moves a probe smoothly towards a target pose with frame-rate independent exponential
    /// smoothing. Two modes: following a finger (snappy) and settling onto a final pose
    /// (softer, then reports <see cref="IsSettled"/> once it has arrived exactly).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ProbeMover : MonoBehaviour
    {
        [Tooltip("How tightly the probe tracks the finger. Higher = less lag.")]
        [SerializeField, Min(1f)] private float followSharpness = 24f;

        [Tooltip("How quickly the probe settles onto a terminal or back onto the table.")]
        [SerializeField, Min(1f)] private float settleSharpness = 14f;

        [Tooltip("Distance (m) and angle (deg) at which a settling probe counts as arrived.")]
        [SerializeField, Min(0f)] private float arriveDistance = 0.0004f;
        [SerializeField, Min(0f)] private float arriveAngle = 0.5f;

        private Pose target;
        private bool moving;
        private bool following;

        /// <summary>True when a settle move has finished (or nothing is in progress).</summary>
        public bool IsSettled => !moving;

        /// <summary>Track a moving target (called every frame while dragging).</summary>
        public void Follow(Pose pose)
        {
            target = pose;
            moving = true;
            following = true;
        }

        /// <summary>Glide to a final pose and stop there.</summary>
        public void SettleTo(Pose pose)
        {
            target = pose;
            moving = true;
            following = false;
        }

        /// <summary>Jump to a pose immediately.</summary>
        public void Teleport(Pose pose)
        {
            transform.SetPositionAndRotation(pose.position, pose.rotation);
            target = pose;
            moving = false;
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
