using System.Collections.Generic;
using UnityEngine;

namespace TechnicalAssessment.Simulation.Probes
{
    /// <summary>
    /// Decides which probe (if any) a touch lands on. A physics raycast restricted to the
    /// probe layer is tried first; if it misses, a probe whose on-screen body passes within a
    /// small tolerance of the finger is accepted, because probes are thin on a phone screen.
    /// Nothing outside the probe list can ever be selected.
    /// </summary>
    public sealed class ProbePicker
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

        /// <param name="screenPosition">Touch position in pixels.</param>
        /// <param name="tolerancePixels">Extra on-screen reach around each probe body.</param>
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
}
