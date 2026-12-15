using System.Globalization;
using TechnicalAssessment.Core;
using UnityEngine;

namespace TechnicalAssessment.Simulation.Measurement
{
    /// <summary>Shared wording for readings (meter, notepad and instructions say it the same way).</summary>
    public static class ReadingText
    {
        public const string Ohm = "Ω";

        public static string WireName(WireId wire) => wire == WireId.None ? "-" : "Wire " + wire;

        /// <summary>"300" for whole values, otherwise one decimal ("12.5").</summary>
        public static string FormatOhms(float ohms)
        {
            return Mathf.Approximately(ohms, Mathf.Round(ohms))
                ? Mathf.RoundToInt(ohms).ToString(CultureInfo.InvariantCulture)
                : ohms.ToString("0.0", CultureInfo.InvariantCulture);
        }

        /// <summary>"700 Ω", or "OL" for an open circuit.</summary>
        public static string FormatReading(MeterReading reading)
        {
            return reading.HasValue ? FormatOhms(reading.Ohms) + " " + Ohm : "OL";
        }

        /// <summary>Notepad line, e.g. "Wire A + Wire B - 300 Ω".</summary>
        public static string NotepadLine(MeasurementStep step)
        {
            return WireName(step.RedWire) + " + " + WireName(step.BlackWire) + " - " + FormatOhms(step.Ohms) + " " + Ohm;
        }
    }
}
