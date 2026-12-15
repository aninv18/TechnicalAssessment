using System;

namespace TechnicalAssessment.Core
{
    /// <summary>What the multimeter shows: an open circuit ("OL") or a resistance value.</summary>
    public readonly struct MeterReading : IEquatable<MeterReading>
    {
        private MeterReading(bool hasValue, float ohms)
        {
            HasValue = hasValue;
            Ohms = ohms;
        }

        /// <summary>No valid measurement (probes not both placed, or on a wrong combination).</summary>
        public static MeterReading Open => default;

        public static MeterReading Resistance(float ohms) => new MeterReading(true, ohms);

        public bool HasValue { get; }

        public float Ohms { get; }

        public bool Equals(MeterReading other) => HasValue == other.HasValue && Ohms.Equals(other.Ohms);

        public override bool Equals(object obj) => obj is MeterReading other && Equals(other);

        public override int GetHashCode() => HasValue ? Ohms.GetHashCode() : -1;

        public static bool operator ==(MeterReading a, MeterReading b) => a.Equals(b);

        public static bool operator !=(MeterReading a, MeterReading b) => !a.Equals(b);
    }
}
