using System.Collections.Generic;
using UnityEngine;

namespace TechnicalAssessment.Simulation.Wiring
{
    /// <summary>
    /// Physical contact test for a probe tip: overlaps a small sphere at the tip against the
    /// terminal trigger colliders. This is what decides whether a probe is connected, not where
    /// the probe happens to be drawn. Uses a fixed hit buffer, so it never allocates.
    /// </summary>
    public sealed class ContactSensor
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

        /// <summary>The terminal the tip is touching, or null. Closest wins if several overlap.</summary>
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
