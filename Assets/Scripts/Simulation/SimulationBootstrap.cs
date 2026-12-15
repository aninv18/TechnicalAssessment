using System;
using System.Collections.Generic;
using System.Globalization;
using TechnicalAssessment.Core;
using UnityEngine;

namespace TechnicalAssessment.Simulation
{
    // Owns the task data and connects everything: probe connections -> measurement session ->
    // meter, sounds, notepad and instructions; finished readings -> PASS / FAIL / SUBMIT -> result.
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
        private bool subscribed;

        public MeasurementSession Session => session;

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

            var built = new MeasurementStep[steps.Count];
            for (int i = 0; i < steps.Count; i++) built[i] = new MeasurementStep(steps[i].redWire, steps[i].blackWire, steps[i].ohms);
            session = new MeasurementSession(built, allowReversedProbes, contactOhms);
            assessment = new AssessmentSession(expectedVerdict);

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
            ShowCurrentStep();
            if (meterDisplay != null) meterDisplay.Show(session.Reading);
        }

        private void OnDisable()
        {
            if (!subscribed) return;

            probeController.Connections.ConnectionChanged -= HandleConnectionChanged;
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
            ShowCurrentStep();
        }

        private void HandleConnectionChanged(ProbePolarity polarity, WireId wire)
        {
            ProbeConnections connections = probeController.Connections;
            session.UpdateProbes(connections.Red, connections.Black);
        }

        private void HandleReadingChanged(MeterReading reading)
        {
            if (meterDisplay != null) meterDisplay.Show(reading);
        }

        private void HandleStepRecorded(int index, MeasurementStep step)
        {
            Play(beep, volume);
            string line = WireName(step.RedWire) + " + " + WireName(step.BlackWire) + " - " + FormatOhms(step.Ohms) + " Ω";
            hud.AddNote(line);
            hud.ShowFeedback("Reading recorded: " + line, FeedbackTone.Success);
        }

        private void HandleCurrentStepChanged(int index) => ShowCurrentStep();

        // Wrong placement: error buzz, a short vibration on phones, and a line saying what was measured.
        private void HandlePlacementRejected(PlacementIssue issue)
        {
            Play(errorBuzz, errorVolume);
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
            if (vibrateOnError) Handheld.Vibrate();
#endif
            string problem = issue == PlacementIssue.OutOfOrder ? outOfOrderMessage
                : issue == PlacementIssue.ReversedProbes ? reversedProbesMessage
                : wrongCombinationMessage;
            ProbeConnections c = probeController.Connections;
            MeterReading reading = session.Reading;
            string value = reading.HasValue ? FormatOhms(reading.Ohms) + " Ω" : "OL";
            hud.ShowFeedback(WireName(c.Red) + " + " + WireName(c.Black) + " reads " + value + ". " + problem, FeedbackTone.Warning);
        }

        private void HandleCompleted()
        {
            hud.ShowStatus("READINGS DONE", completedInstruction);
            assessment.Open();
            hud.ShowSelection(assessment.Selected);
            hud.SetAssessmentVisible(true);
        }

        private void HandleVerdictClicked(AssessmentVerdict verdict) => assessment.Select(verdict);

        private void HandleSubmitClicked() => assessment.Submit();

        // The readings are put away after SUBMIT and the probes go back to the table.
        private void HandleSubmitted(AssessmentResult result)
        {
            hud.SetAssessmentVisible(false);
            hud.ShowResult(result.IsCorrect, result.IsCorrect ? correctFeedback : incorrectFeedback,
                "Your answer: " + result.Selected.ToString().ToUpperInvariant());
            hud.ClearNotes();
            probeController.ResetProbes();
            hud.ClearFeedback();
            hud.ShowStatus("SUBMITTED", submittedInstruction);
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

            int index = session.CurrentStepIndex;
            hud.ShowStep(index, session.StepCount, steps[index].instruction);
        }

        private void Play(AudioClip clip, float clipVolume)
        {
            if (audioSource != null && clip != null) audioSource.PlayOneShot(clip, clipVolume);
        }

        private static string WireName(WireId wire) => wire == WireId.None ? "-" : "Wire " + wire;

        private static string FormatOhms(float ohms)
        {
            return Mathf.Approximately(ohms, Mathf.Round(ohms))
                ? Mathf.RoundToInt(ohms).ToString(CultureInfo.InvariantCulture)
                : ohms.ToString("0.0", CultureInfo.InvariantCulture);
        }
    }
}
