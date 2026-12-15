namespace TechnicalAssessment.Simulation
{
    /// <summary>Physics layer names used by the simulation (defined in Tags &amp; Layers).</summary>
    public static class SimulationLayers
    {
        /// <summary>Draggable probes. Touch raycasts only ever hit this layer.</summary>
        public const string Probe = "Probe";

        /// <summary>Wire terminal trigger zones the probe tips are tested against.</summary>
        public const string WireContact = "WireContact";

        /// <summary>Solid parts a carried probe must not pass through but cables may ignore (motor stem/terminal block).</summary>
        public const string ProbeObstacle = "ProbeObstacle";
    }
}
