using TechnicalAssessment.Core;
using TMPro;
using UnityEngine;

namespace TechnicalAssessment.Simulation.Measurement
{
    /// <summary>
    /// Draws the reading on the multimeter's LCD (a TextMeshPro placed over the blank digit area
    /// of the meter texture). Shows "OL" for an open circuit, otherwise the value with Ω.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MultimeterDisplayView : MonoBehaviour
    {
        [SerializeField] private TMP_Text valueText;

        [Tooltip("Shown when there is no valid measurement (open leads / wrong wires).")]
        [SerializeField] private string openText = "OL";

        [Tooltip("Size of the Ω symbol relative to the digits.")]
        [SerializeField, Range(0.2f, 1f)] private float unitScale = 0.42f;

        private void Awake()
        {
            Show(MeterReading.Open);
        }

        public void Show(MeterReading reading)
        {
            if (valueText == null) return;

            // Built only when the reading changes, never per frame.
            int unitPercent = Mathf.RoundToInt(unitScale * 100f);
            valueText.text = reading.HasValue
                ? ReadingText.FormatOhms(reading.Ohms) + "<size=" + unitPercent + "%> " + ReadingText.Ohm + "</size>"
                : openText + "<size=" + unitPercent + "%> " + ReadingText.Ohm + "</size>";
        }
    }
}
