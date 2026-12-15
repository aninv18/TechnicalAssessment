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
    /// What is shown always comes from the measurement logic: a new reading is triggered only by
    /// a probe touching or leaving a wire. When it arrives, the digits sweep quickly up from the
    /// previous value (0 after OL) to the new one, as a real meter's display catches up after
    /// contact. Once there, the last digit flickers slightly above the true value (probe contact
    /// noise), never below it.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MultimeterDisplayView : MonoBehaviour
    {
        // {0:1} = one decimal place. SetText with a format and floats does not allocate.
        private const string ValueFormat = "{0:1}<size={1}%> " + ReadingText.Ohm + "</size>";

        [SerializeField] private TMP_Text valueText;

        [Tooltip("Shown when there is no valid measurement (open leads).")]
        [SerializeField] private string openText = "OL";

        [Tooltip("Size of the Ω symbol relative to the digits.")]
        [SerializeField, Range(0.2f, 1f)] private float unitScale = 0.42f;

        [Header("Settling after contact")]
        [Tooltip("Time for the digits to sweep from the previous value to the new reading.")]
        [SerializeField, Min(0f)] private float settleSeconds = 0.55f;

        [Tooltip("Display updates per second while settling.")]
        [SerializeField, Range(5f, 60f)] private float settleRefreshRate = 20f;

        [Header("Steady reading")]
        [Tooltip("Display updates per second once settled (real meters: 2-3).")]
        [SerializeField, Range(1f, 10f)] private float refreshRate = 2.5f;

        [Tooltip("How far above the true value the last digit may flicker (ohms).")]
        [SerializeField, Min(0f)] private float contactNoiseOhms = 0.2f;

        private MeterReading reading = MeterReading.Open;
        private float shownOhms;       // value currently on the display (0 after OL)
        private float settleFrom;
        private float settleStart;
        private bool settling;
        private float nextRefresh;

        /// <summary>True while the digits are still sweeping to a new reading.</summary>
        public bool IsSettling => settling;

        /// <summary>What the LCD shows right now (for tools and tests).</summary>
        public string ShownText => valueText != null ? valueText.GetParsedText() : string.Empty;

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
                settling = false;
                shownOhms = 0f;
                // Built only when the reading changes, never per frame.
                valueText.text = openText + "<size=" + Mathf.RoundToInt(unitScale * 100f) + "%> " + ReadingText.Ohm + "</size>";
                return;
            }

            settleFrom = shownOhms;
            settleStart = Time.unscaledTime;
            settling = settleSeconds > 0f;
            Draw(settling ? settleFrom : reading.Ohms);
        }

        private void Update()
        {
            if (!reading.HasValue || valueText == null || Time.unscaledTime < nextRefresh) return;

            if (settling)
            {
                float t = (Time.unscaledTime - settleStart) / settleSeconds;
                if (t < 1f)
                {
                    // Ease out: fast at first, slowing into the final value.
                    float eased = 1f - (1f - t) * (1f - t) * (1f - t);
                    Draw(Mathf.Lerp(settleFrom, reading.Ohms, eased));
                    return;
                }
                settling = false;
                Draw(reading.Ohms);
                return;
            }

            // Steady: flicker only upwards, so the display never reads below the true value.
            Draw(reading.Ohms + Random.Range(0f, contactNoiseOhms));
        }

        private void Draw(float ohms)
        {
            shownOhms = Mathf.Max(0f, ohms);
            nextRefresh = Time.unscaledTime + 1f / (settling ? settleRefreshRate : refreshRate);
            valueText.SetText(ValueFormat, shownOhms, Mathf.Round(unitScale * 100f));
        }
    }
}
