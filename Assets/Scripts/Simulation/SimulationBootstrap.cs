using System;
using System.Collections.Generic;
using System.Globalization;
using TechnicalAssessment.Core;
using UnityEngine;

namespace TechnicalAssessment.Simulation
{
    // Owns the task data and connects everything: meter dial -> probe connections -> measurement
    // session -> meter, sounds, notepad, guidance rings and instructions; finished readings ->
    // PASS / FAIL / SUBMIT -> result report. Every attempt is the same motor, so the outcome is
    // the same each time.
    // The rules themselves live in MeasurementSession and AssessmentSession.
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-50)]
    public sealed class SimulationBootstrap : MonoBehaviour
    {
        [Serializable]
        private sealed class StepDefinition
        {
            public WireId redWire = WireId.A;
            public WireId blackWire = WireId.B;
            [Min(0f)] public float ohms = 300f;
            [TextArea(2, 4)] public string instruction = "Place the RED probe on Wire A and the BLACK probe on Wire B.";
        }

        [Header("Task")]
        [SerializeField] private List<StepDefinition> steps = new List<StepDefinition>
        {
            new StepDefinition
            {
                redWire = WireId.A, blackWire = WireId.B, ohms = 300f,
                instruction = "Place the RED probe on Wire A and the BLACK probe on Wire B.",
            },
            new StepDefinition
            {
                redWire = WireId.A, blackWire = WireId.C, ohms = 400f,
                instruction = "Keep the RED probe on Wire A. Move the BLACK probe from Wire B to Wire C.",
            },
        };

        [Tooltip("If off, swapped probes count as wrong.")]
        [SerializeField] private bool allowReversedProbes;

        [Tooltip("What the meter reads with both probes on the same wire.")]
        [SerializeField, Min(0f)] private float contactOhms = 0.2f;

        [SerializeField] private AssessmentVerdict expectedVerdict = AssessmentVerdict.Pass;

        [Header("Messages")]
        [TextArea(2, 4)]
        [SerializeField] private string dialInstruction = "Switch the meter on: tap the dial to turn it to Ω (resistance).";
        [SerializeField] private string meterOffMessage = "The meter is off. Tap the dial to set it to Ω first.";
        [TextArea(2, 4)]
        [SerializeField] private string completedInstruction = "Both readings recorded. Does the motor winding PASS or FAIL?";
        [SerializeField] private string wrongCombinationMessage = "Wrong wires for this step. Check which wires the probes are on.";
        [SerializeField] private string reversedProbesMessage = "The probes are swapped. Put RED and BLACK the other way round.";
        [SerializeField] private string outOfOrderMessage = "Do the steps in order. Finish the current step first.";
        [SerializeField] private string correctFeedback = "Good Job!";
        [SerializeField] private string incorrectFeedback = "Not Correct!";
        [SerializeField] private string submittedInstruction = "Assessment submitted. Tap RESTART to practise again.";

        [Header("Scene")]
        [SerializeField] private ProbeDragController probeController;
        [SerializeField] private MultimeterDisplayView meterDisplay;
        [SerializeField] private HudView hud;

        [Header("Guidance")]
        [SerializeField] private HintRing[] hints = new HintRing[0];
        [SerializeField] private Color redProbeHint = new Color(0.86f, 0.2f, 0.22f);
        [SerializeField] private Color blackProbeHint = new Color(0.1f, 0.11f, 0.13f);
        [SerializeField] private Color dialHint = new Color(0.31f, 0.62f, 1f);

        [Header("Sounds")]
        [SerializeField] private AudioSource audioSource;
        [SerializeField] private AudioClip beep;
        [SerializeField, Range(0f, 1f)] private float volume = 0.9f;
        [SerializeField] private AudioClip errorBuzz;
        [SerializeField, Range(0f, 1f)] private float errorVolume = 0.8f;
        [Tooltip("Also vibrate the phone on a wrong placement.")]
        [SerializeField] private bool vibrateOnError = true;

        private MeasurementSession session;
        private AssessmentSession assessment;
        private MeasurementStep[] nominal;
        private Camera viewCamera;
        private bool meterOn;
        private float attemptStart;
        private int wrongPlacements;
        private bool subscribed;

        private void Awake()
        {
            // phones default to 30 fps, which makes dragging feel laggy
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 60;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            Time.fixedDeltaTime = 1f / 30f; // physics only answers the probes' ray checks

            if (probeController == null || hud == null || steps.Count == 0)
            {
                Debug.LogError("[SimulationBootstrap] Steps, probe controller and HUD must be set up.", this);
                enabled = false;
                return;
            }

            nominal = new MeasurementStep[steps.Count];
            for (int i = 0; i < steps.Count; i++) nominal[i] = new MeasurementStep(steps[i].redWire, steps[i].blackWire, steps[i].ohms);
            session = new MeasurementSession(nominal, allowReversedProbes, contactOhms);
            assessment = new AssessmentSession(expectedVerdict);
            viewCamera = Camera.main;

            if (audioSource != null)
            {
                audioSource.playOnAwake = false;
                audioSource.spatialBlend = 0f;
            }
            CloseAssessment();
        }

        private void OnEnable()
        {
            if (session == null || subscribed) return;

            probeController.Connections.ConnectionChanged += HandleConnectionChanged;
            probeController.SceneTapped += HandleSceneTapped;
            probeController.TapPriority = IsDialTapWhileOff;
            session.ReadingChanged += HandleReadingChanged;
            session.StepRecorded += HandleStepRecorded;
            session.CurrentStepChanged += HandleCurrentStepChanged;
            session.PlacementRejected += HandlePlacementRejected;
            session.Completed += HandleCompleted;
            assessment.SelectionChanged += hud.ShowSelection;
            assessment.Submitted += HandleSubmitted;
            hud.VerdictClicked += HandleVerdictClicked;
            hud.SubmitClicked += HandleSubmitClicked;
            hud.ResetProbesClicked += probeController.ResetProbes;
            hud.RestartClicked += RestartProcedure;
            subscribed = true;
        }

        private void Start()
        {
            if (session == null) return;
            BeginAttempt(animateDial: false);
        }

        private void OnDisable()
        {
            if (!subscribed) return;

            probeController.Connections.ConnectionChanged -= HandleConnectionChanged;
            probeController.SceneTapped -= HandleSceneTapped;
            probeController.TapPriority = null;
            session.ReadingChanged -= HandleReadingChanged;
            session.StepRecorded -= HandleStepRecorded;
            session.CurrentStepChanged -= HandleCurrentStepChanged;
            session.PlacementRejected -= HandlePlacementRejected;
            session.Completed -= HandleCompleted;
            assessment.SelectionChanged -= hud.ShowSelection;
            assessment.Submitted -= HandleSubmitted;
            hud.VerdictClicked -= HandleVerdictClicked;
            hud.SubmitClicked -= HandleSubmitClicked;
            hud.ResetProbesClicked -= probeController.ResetProbes;
            hud.RestartClicked -= RestartProcedure;
            subscribed = false;
        }

        public void RestartProcedure()
        {
            if (session == null) return;
            probeController.ResetProbes();
            hud.ClearNotes();
            hud.ClearFeedback();
            assessment.Reset();
            CloseAssessment();
            session.Reset();
            BeginAttempt(animateDial: true);
        }

        // Meter back to OFF, stats cleared, first instruction and guidance shown.
        private void BeginAttempt(bool animateDial)
        {
            meterOn = false;
            if (meterDisplay != null) meterDisplay.SetPower(false, animateDial);
            attemptStart = Time.unscaledTime;
            wrongPlacements = 0;
            ShowCurrentStep();
            UpdateHints();
        }

        private bool IsDialTapWhileOff(Vector2 screenPosition) =>
            !meterOn && meterDisplay != null && meterDisplay.IsDialTap(viewCamera, screenPosition);

        private void HandleSceneTapped(Vector2 screenPosition)
        {
            if (meterOn || meterDisplay == null || assessment.IsSubmitted) return;
            if (!meterDisplay.IsDialTap(viewCamera, screenPosition)) return;

            meterOn = true;
            meterDisplay.SetPower(true, animate: true);
            Play(beep, volume * 0.4f);
            hud.ShowFeedback("Meter set to Ω (resistance).", FeedbackTone.Info);
            ProbeConnections c = probeController.Connections;
            session.UpdateProbes(c.Red, c.Black);   // probes already on wires read straight away
            ShowCurrentStep();
            UpdateHints();
        }

        private void HandleConnectionChanged(ProbePolarity polarity, WireId wire)
        {
            if (!meterOn)
            {
                if (wire != WireId.None) hud.ShowFeedback(meterOffMessage, FeedbackTone.Info);
                UpdateHints();
                return;
            }
            ProbeConnections connections = probeController.Connections;
            session.UpdateProbes(connections.Red, connections.Black);
            UpdateHints();
        }

        private void HandleReadingChanged(MeterReading reading)
        {
            if (meterDisplay != null) meterDisplay.Show(reading);
        }

        private void HandleStepRecorded(int index, MeasurementStep step)
        {
            Play(beep, volume);
            string line = WireName(step.RedWire) + " + " + WireName(step.BlackWire) + " - " + FormatValue(step.Ohms);
            hud.AddNote(line);
            hud.ShowFeedback("Reading recorded: " + line, FeedbackTone.Success);
        }

        private void HandleCurrentStepChanged(int index)
        {
            ShowCurrentStep();
            UpdateHints();
        }

        // Wrong placement: error buzz, a short vibration on phones, and a line saying what was measured.
        private void HandlePlacementRejected(PlacementIssue issue)
        {
            wrongPlacements++;
            Play(errorBuzz, errorVolume);
            if (vibrateOnError) Vibrate();
            string problem = issue == PlacementIssue.OutOfOrder ? outOfOrderMessage
                : issue == PlacementIssue.ReversedProbes ? reversedProbesMessage
                : wrongCombinationMessage;
            ProbeConnections c = probeController.Connections;
            MeterReading reading = session.Reading;
            string value = reading.HasValue ? FormatValue(reading.Ohms) : "OL";
            hud.ShowFeedback(WireName(c.Red) + " + " + WireName(c.Black) + " reads " + value + ". " + problem, FeedbackTone.Warning);
        }

        private void HandleCompleted()
        {
            hud.ShowStatus("READINGS DONE", completedInstruction);
            assessment.Open();
            hud.ShowSelection(assessment.Selected);
            hud.SetAssessmentVisible(true);
            UpdateHints();
        }

        private void HandleVerdictClicked(AssessmentVerdict verdict) => assessment.Select(verdict);

        private void HandleSubmitClicked() => assessment.Submit();

        // The readings are put away after SUBMIT and the probes go back to the table. The result
        // card explains what the readings meant and how the attempt went.
        private void HandleSubmitted(AssessmentResult result)
        {
            int seconds = Mathf.RoundToInt(Time.unscaledTime - attemptStart);
            string report = "Your answer: " + result.Selected.ToString().ToUpperInvariant() + "\n"
                + Explanation() + "\n"
                + "Time " + (seconds / 60) + ":" + (seconds % 60).ToString("00", CultureInfo.InvariantCulture)
                + "  ·  " + wrongPlacements + (wrongPlacements == 1 ? " wrong placement" : " wrong placements");
            hud.SetAssessmentVisible(false);
            hud.ShowResult(result.IsCorrect, result.IsCorrect ? correctFeedback : incorrectFeedback, report);
            hud.ClearNotes();
            probeController.ResetProbes();
            hud.ClearFeedback();
            hud.ShowStatus("SUBMITTED", submittedInstruction);
            UpdateHints();
        }

        private string Explanation()
        {
            string readings = "";
            for (int i = 0; i < nominal.Length; i++)
            {
                if (i > 0) readings += ", ";
                readings += WireName(nominal[i].RedWire) + " + " + WireName(nominal[i].BlackWire) + " = " + FormatValue(nominal[i].Ohms);
            }
            return expectedVerdict == AssessmentVerdict.Pass
                ? readings + ": both windings are within spec, so the motor passes."
                : readings + ": the windings are out of spec, so the motor fails.";
        }

        private void CloseAssessment()
        {
            hud.ShowSelection(AssessmentVerdict.None);
            hud.SetAssessmentVisible(false);
            hud.HideResult();
        }

        private void ShowCurrentStep()
        {
            if (assessment.IsSubmitted)
            {
                hud.ShowStatus("SUBMITTED", submittedInstruction);
                return;
            }
            if (session.IsComplete)
            {
                hud.ShowStatus("READINGS DONE", completedInstruction);
                return;
            }

            int total = session.StepCount + 1;   // step 1 is switching the meter on
            if (!meterOn)
            {
                hud.ShowStep(0, total, dialInstruction);
                return;
            }
            int index = session.CurrentStepIndex;
            hud.ShowStep(index + 1, total, steps[index].instruction);
        }

        // Rings show where to act next: the dial while the meter is off, then the terminal each
        // probe still has to reach (red ring for the red probe, dark ring for the black one).
        private void UpdateHints()
        {
            for (int i = 0; i < hints.Length; i++) if (hints[i] != null) hints[i].Hide();
            if (assessment.IsSubmitted || session.IsComplete) return;

            if (!meterOn)
            {
                ShowHint(WireId.None, dialHint);
                return;
            }
            MeasurementStep step = nominal[session.CurrentStepIndex];
            ProbeConnections c = probeController.Connections;
            if (c.Red != step.RedWire) ShowHint(step.RedWire, redProbeHint);
            if (c.Black != step.BlackWire) ShowHint(step.BlackWire, blackProbeHint);
        }

        private void ShowHint(WireId wire, Color tint)
        {
            for (int i = 0; i < hints.Length; i++)
                if (hints[i] != null && hints[i].Wire == wire) hints[i].Show(tint);
        }

        private static void Vibrate()
        {
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
            Handheld.Vibrate();
#endif
        }

        private void Play(AudioClip clip, float clipVolume)
        {
            if (audioSource != null && clip != null) audioSource.PlayOneShot(clip, clipVolume);
        }

        private static string WireName(WireId wire) => wire == WireId.None ? "-" : "Wire " + wire;

        private static string FormatValue(float ohms) => float.IsInfinity(ohms) ? "OL" : FormatOhms(ohms) + " Ω";

        private static string FormatOhms(float ohms)
        {
            return Mathf.Approximately(ohms, Mathf.Round(ohms))
                ? Mathf.RoundToInt(ohms).ToString(CultureInfo.InvariantCulture)
                : ohms.ToString("0.0", CultureInfo.InvariantCulture);
        }
    }
}
