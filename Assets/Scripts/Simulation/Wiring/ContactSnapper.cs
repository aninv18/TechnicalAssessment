using System.Collections.Generic;
using UnityEngine;

namespace TechnicalAssessment.Simulation.Wiring
{
    /// <summary>
    /// While a probe is dragged, finds the terminal its tip should be drawn to: the nearest
    /// contact (in screen space) within a radius. Screen space is used because the terminals
    /// are a few millimetres apart in the world but the finger works on the screen.
    /// </summary>
    public sealed class ContactSnapper
    {
        private readonly Camera camera;
        private readonly IReadOnlyList<WireContactPoint> contacts;

        public ContactSnapper(Camera camera, IReadOnlyList<WireContactPoint> contacts)
        {
            this.camera = camera;
            this.contacts = contacts;
        }

        /// <param name="tipScreenPosition">Where the probe tip is on screen, in pixels.</param>
        /// <param name="radiusPixels">How close the tip must be to be drawn in.</param>
        /// <param name="occupied">A contact already used by the other probe (skipped), or null.</param>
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
}
