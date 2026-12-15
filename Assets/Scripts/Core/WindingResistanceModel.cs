using System;
using System.Collections.Generic;

namespace TechnicalAssessment.Core
{
    /// <summary>
    /// What an ohmmeter really reads between two motor wires. The procedure's steps give the
    /// winding resistances between wire pairs (A-B, A-C). Any other pair is measured through the
    /// wire they share, i.e. both windings in series (B-C = A-B + A-C). Both probes on the same
    /// wire read only the contact resistance. Resistance has no polarity, so probe order doesn't
    /// change the value. Pure logic, allocation-free after construction.
    /// </summary>
    public sealed class WindingResistanceModel
    {
        private readonly MeasurementStep[] windings;
        private readonly float contactOhms;

        public WindingResistanceModel(IReadOnlyList<MeasurementStep> windings, float contactOhms)
        {
            if (windings == null) throw new ArgumentNullException(nameof(windings));
            if (contactOhms < 0f) throw new ArgumentOutOfRangeException(nameof(contactOhms));

            this.windings = new MeasurementStep[windings.Count];
            for (int i = 0; i < windings.Count; i++) this.windings[i] = windings[i];
            this.contactOhms = contactOhms;
        }

        /// <summary>Resistance between two wires; false if no circuit joins them (meter shows OL).</summary>
        public bool TryGetResistance(WireId first, WireId second, out float ohms)
        {
            ohms = 0f;
            if (first == WireId.None || second == WireId.None) return false;

            if (first == second)
            {
                ohms = contactOhms;
                return true;
            }

            if (TryDirect(first, second, out ohms)) return true;

            // Through a shared wire: the two windings in series.
            for (int i = 0; i < windings.Length; i++)
            {
                WireId shared = OtherEnd(windings[i], first);
                if (shared == WireId.None || shared == second) continue;
                if (TryDirect(shared, second, out float rest))
                {
                    ohms = windings[i].Ohms + rest;
                    return true;
                }
            }

            ohms = 0f;
            return false;
        }

        private bool TryDirect(WireId a, WireId b, out float ohms)
        {
            for (int i = 0; i < windings.Length; i++)
            {
                MeasurementStep w = windings[i];
                if ((w.RedWire == a && w.BlackWire == b) || (w.RedWire == b && w.BlackWire == a))
                {
                    ohms = w.Ohms;
                    return true;
                }
            }
            ohms = 0f;
            return false;
        }

        /// <summary>The far end of a winding that has <paramref name="wire"/> on one end, else None.</summary>
        private static WireId OtherEnd(MeasurementStep winding, WireId wire)
        {
            if (winding.RedWire == wire) return winding.BlackWire;
            if (winding.BlackWire == wire) return winding.RedWire;
            return WireId.None;
        }
    }
}
