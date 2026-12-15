using TechnicalAssessment.Core;
using TMPro;
using UnityEngine;

namespace TechnicalAssessment.Simulation.Measurement
{
    /// <summary>
    /// Draws the reading on the multimeter's LCD (a TextMeshPro placed over the blank digit area
    /// of the meter texture). "OL" for an open circuit, otherwise the value in ohms with one
    /// decimal, like a real 4-digit meter.
    ///
    /// The value appears the moment the probes connect (it comes from the measurement logic).
    /// While connected, the display refreshes a few times a second like a real meter, and the
    /// last digit wanders slightly around the true value (probe contact noise). The noise is
    /// purely cosmetic and never more than a few tenths of an ohm.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MultimeterDisplayView : MonoBehaviour
    {
        // {0:1} = one decimal place. SetText with a format and a float does not allocate.
        private const string ValueFormat = "{0:1}<size={1}%> " + ReadingText.Ohm + "</size>";

        [SerializeField] private TMP_Text valueText;

        [Tooltip("Shown when there is no valid measurement (open leads).")]
        [SerializeField] private string openText = "OL";

        [Tooltip("Size of the Ω symbol relative to the digits.")]
        [SerializeField, Range(0.2f, 1f)] private float unitScale = 0.42f;

        [Header("Live display")]
        [Tooltip("Display updates per second while measuring (real meters: 2-3).")]
        [SerializeField, Range(1f, 10f)] private float refreshRate = 2.5f;

        [Tooltip("How far the shown value may wander from the true value (ohms).")]
        [SerializeField, Min(0f)] private float contactNoiseOhms = 0.25f;

        private MeterReading reading = MeterReading.Open;
        private float noise;
        private float nextRefresh;

        private void Awake()
        {
            Show(MeterReading.Open);
        }

        public void Show(MeterReading newReading)
        {
            reading = newReading;
            if (valueText == null) return;

            if (!reading.HasValue)
            {
                // Built only when the reading changes, never per frame.
                valueText.text = openText + "<size=" + Mathf.RoundToInt(unitScale * 100f) + "%> " + ReadingText.Ohm + "</size>";
                return;
            }

            // A fresh contact settles at its own small offset.
            noise = Random.Range(-contactNoiseOhms, contactNoiseOhms) * 0.5f;
            DrawValue();
        }

        private void Update()
        {
            if (!reading.HasValue || valueText == null || Time.unscaledTime < nextRefresh) return;

            // Small random walk, kept within the noise band.
            noise = Mathf.Clamp(noise + Random.Range(-0.4f, 0.4f) * contactNoiseOhms, -contactNoiseOhms, contactNoiseOhms);
            DrawValue();
        }

        private void DrawValue()
        {
            nextRefresh = Time.unscaledTime + 1f / refreshRate;
            float shown = Mathf.Max(0f, reading.Ohms + noise);
            valueText.SetText(ValueFormat, shown, Mathf.Round(unitScale * 100f));
        }
    }
}
