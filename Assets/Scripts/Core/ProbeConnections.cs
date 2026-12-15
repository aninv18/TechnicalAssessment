using System;

namespace TechnicalAssessment.Core
{
    /// <summary>
    /// Which wire each probe is currently touching. Pure state with no engine dependency:
    /// the drag/contact code writes to it and the measurement logic listens to it.
    /// </summary>
    public sealed class ProbeConnections
    {
        private WireId red = WireId.None;
        private WireId black = WireId.None;

        /// <summary>Raised whenever one probe's wire changes (WireId.None = lifted off).</summary>
        public event Action<ProbePolarity, WireId> ConnectionChanged;

        public WireId Red => red;

        public WireId Black => black;

        public bool BothConnected => red != WireId.None && black != WireId.None;

        public WireId Get(ProbePolarity polarity) => polarity == ProbePolarity.Red ? red : black;

        /// <summary>Updates one probe's wire. Returns false (and raises nothing) if unchanged.</summary>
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
