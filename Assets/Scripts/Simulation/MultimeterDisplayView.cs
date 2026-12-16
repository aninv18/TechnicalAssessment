using TechnicalAssessment.Core;
using TMPro;
using UnityEngine;

namespace TechnicalAssessment.Simulation
{
    // The meter's LCD and its range dial. The dial starts at OFF (display blank); turning it to Ω
    // switches the meter on, after which the display shows readings from the measurement logic.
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

        [Header("Range dial")]
        [SerializeField] private Transform knob;

        [Tooltip("Knob turn from its modelled position (Ω range) to OFF, in degrees.")]
        [SerializeField] private float offAngle = 45f;

        [SerializeField, Min(0.05f)] private float turnSeconds = 0.35f;

        [Tooltip("How close (on screen) a tap must land to the dial to turn it.")]
        [SerializeField, Min(0.05f)] private float tapRadiusInches = 0.45f;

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

        private bool powered = true;
        private Vector3 knobBasePosition;
        private Quaternion knobBaseRotation;
        private Vector3 knobCentre;    // local to the knob's parent
        private float knobAngle;
        private float knobFrom;
        private float knobTarget;
        private float knobTurnStart = -1f;

        private void Awake()
        {
            if (knob != null)
            {
                knobBasePosition = knob.localPosition;
                knobBaseRotation = knob.localRotation;
                var r = knob.GetComponent<Renderer>();
                Vector3 centre = r != null ? r.bounds.center : knob.position;
                knobCentre = knob.parent != null ? knob.parent.InverseTransformPoint(centre) : centre;
            }
            Show(MeterReading.Open);
        }

        // OFF: dial at OFF, display blank. ON: dial on Ω, display shows the latest reading.
        public void SetPower(bool on, bool animate)
        {
            powered = on;
            TurnKnob(on ? 0f : offAngle, animate);
            if (on) Show(reading);
            else if (valueText != null)
            {
                settling = false;
                valueText.text = string.Empty;
            }
        }

        public bool IsDialTap(Camera cam, Vector2 screenPosition)
        {
            if (knob == null || cam == null) return false;
            var r = knob.GetComponent<Renderer>();
            Vector3 screen = cam.WorldToScreenPoint(r != null ? r.bounds.center : knob.position);
            if (screen.z <= 0f) return false;
            float dpi = Screen.dpi > 1f ? Screen.dpi : 160f;
            return ((Vector2)screen - screenPosition).sqrMagnitude <= Mathf.Pow(tapRadiusInches * dpi, 2f);
        }

        public void Show(MeterReading newReading)
        {
            reading = newReading;
            if (valueText == null || !powered) return;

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
            if (knobTurnStart >= 0f)
            {
                float t = Mathf.Clamp01((Time.unscaledTime - knobTurnStart) / turnSeconds);
                ApplyKnob(Mathf.Lerp(knobFrom, knobTarget, 1f - (1f - t) * (1f - t)));
                if (t >= 1f) knobTurnStart = -1f;
            }

            if (!powered || !reading.HasValue || valueText == null || Time.unscaledTime < nextRefresh) return;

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

        private void TurnKnob(float angle, bool animate)
        {
            if (knob == null) return;
            if (!animate)
            {
                knobTurnStart = -1f;
                ApplyKnob(angle);
                return;
            }
            knobFrom = knobAngle;
            knobTarget = angle;
            knobTurnStart = Time.unscaledTime;
        }

        // rotate about the dial's centre, around the face normal (the LCD looks into the meter)
        private void ApplyKnob(float angle)
        {
            knobAngle = angle;
            knob.localPosition = knobBasePosition;
            knob.localRotation = knobBaseRotation;
            Vector3 centre = knob.parent != null ? knob.parent.TransformPoint(knobCentre) : knobCentre;
            knob.RotateAround(centre, -transform.forward, angle);
        }

        private void Draw(float ohms)
        {
            shownOhms = Mathf.Max(0f, ohms);
            nextRefresh = Time.unscaledTime + 1f / (settling ? settleRefreshRate : refreshRate);
            valueText.SetText(ValueFormat, shownOhms, Mathf.Round(unitScale * 100f));
        }
    }
}
