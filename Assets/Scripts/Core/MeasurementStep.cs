namespace TechnicalAssessment.Core
{
    /// <summary>One required measurement: red probe on one wire, black on another, expected resistance.</summary>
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

        /// <summary>True if the probes sit on this step's wires (optionally either way round).</summary>
        public bool Matches(WireId red, WireId black, bool allowReversed)
        {
            if (red == RedWire && black == BlackWire) return true;
            return allowReversed && red == BlackWire && black == RedWire;
        }
    }
}
