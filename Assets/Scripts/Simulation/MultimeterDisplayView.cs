using TechnicalAssessment.Core;
using TMPro;
using UnityEngine;

namespace TechnicalAssessment.Simulation
{
    [DisallowMultipleComponent]
    public sealed class MultimeterDisplayView : MonoBehaviour
    {
        // {0:1} = one decimal; SetText with floats doesn't allocate
        private const string ValueFormat = "{0:1}<size={1}%> Ω</size>";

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

        public bool IsSettling => settling;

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
                valueText.text = openText + "<size=" + Mathf.RoundToInt(unitScale * 100f) + "%> Ω</size>";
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
                    float eased = 1f - (1f - t) * (1f - t) * (1f - t);
                    Draw(Mathf.Lerp(settleFrom, reading.Ohms, eased));
                    return;
                }
                settling = false;
                Draw(reading.Ohms);
                return;
            }

            // only flicker upwards so it never reads below the real value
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
