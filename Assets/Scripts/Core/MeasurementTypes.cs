using System;

namespace TechnicalAssessment.Core
{
    public enum WireId
    {
        None = 0,
        A = 1,
        B = 2,
        C = 3,
    }

    public enum ProbePolarity
    {
        Red = 0,   // V/Ω socket
        Black = 1, // COM socket
    }

    public readonly struct MeasurementStep
    {
        public MeasurementStep(WireId redWire, WireId blackWire, float ohms)
        {
            RedWire = redWire;
            BlackWire = blackWire;
            Ohms = ohms;
        }

        public WireId RedWire { get; }
        public WireId BlackWire { get; }
        public float Ohms { get; }

        public bool Matches(WireId red, WireId black, bool allowReversed)
        {
            if (red == RedWire && black == BlackWire) return true;
            return allowReversed && red == BlackWire && black == RedWire;
        }
    }

    public readonly struct MeterReading : IEquatable<MeterReading>
    {
        private MeterReading(bool hasValue, float ohms)
        {
            HasValue = hasValue;
            Ohms = ohms;
        }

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

    public sealed class ProbeConnections
    {
        private WireId red = WireId.None;
        private WireId black = WireId.None;

        public event Action<ProbePolarity, WireId> ConnectionChanged;

        public WireId Red => red;
        public WireId Black => black;
        public bool BothConnected => red != WireId.None && black != WireId.None;

        public WireId Get(ProbePolarity polarity) => polarity == ProbePolarity.Red ? red : black;

        public bool Set(ProbePolarity polarity, WireId wire)
        {
            if (Get(polarity) == wire) return false;

            if (polarity == ProbePolarity.Red) red = wire;
            else black = wire;

            ConnectionChanged?.Invoke(polarity, wire);
            return true;
        }

        public void Clear()
        {
            Set(ProbePolarity.Red, WireId.None);
            Set(ProbePolarity.Black, WireId.None);
        }
    }
}
