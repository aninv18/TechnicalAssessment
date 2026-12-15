using TechnicalAssessment.Core;
using TechnicalAssessment.Simulation.Assessment;
using TechnicalAssessment.Simulation.Audio;
using TechnicalAssessment.Simulation.Measurement;
using TechnicalAssessment.Simulation.Probes;
using TechnicalAssessment.Simulation.UI;
using UnityEngine;

namespace TechnicalAssessment.Simulation
{
    /// <summary>
    /// Composition root for the motor test. Creates the measurement and assessment sessions from
    /// the procedure asset and connects them: probe connections → measurement session → meter,
    /// beep, notepad, instructions; completed readings → PASS / FAIL / SUBMIT → result card.
    /// Holds no rules of its own; those live in <see cref="MeasurementSession"/> and
    /// <see cref="AssessmentSession"/>.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-50)] // set up before views run their first Update
    public sealed class SimulationBootstrap : MonoBehaviour
    {
        [Header("Rules")]
        [SerializeField] private MeasurementProcedure procedure;

        [Header("Interaction")]
        [SerializeField] private ProbeDragController probeController;

        [Header("Views")]
        [SerializeField] private MultimeterDisplayView meterDisplay;
        [SerializeField] private BeepPlayer beepPlayer;
        [SerializeField] private NotepadView notepad;
        [SerializeField] private InstructionPanelView instructions;
        [SerializeField] private AssessmentPanelView assessmentPanel;
        [SerializeField] private ResultPanelView resultPanel;
        [SerializeField] private ToolbarView toolbar;

        private MeasurementSession session;
        private AssessmentSession assessment;
        private AssessmentPresenter assessmentPresenter;
        private bool subscribed;

        /// <summary>The running procedure (read-only use by other systems, e.g. assessment).</summary>
        public MeasurementSession Session => session;

        public MeasurementProcedure Procedure => procedure;

        public AssessmentSession Assessment => assessment;

        private void Awake()
        {
            if (procedure == null || probeController == null)
            {
                Debug.LogError("[SimulationBootstrap] Procedure and probe controller must be assigned.", this);
                enabled = false;
                return;
            }

            session = new MeasurementSession(procedure.BuildSteps(), procedure.AllowReversedProbes, procedure.ContactOhms);
            assessment = new AssessmentSession(procedure.ExpectedVerdict);
            assessmentPresenter = new AssessmentPresenter(assessment, assessmentPanel, resultPanel,
                procedure.CorrectFeedback, procedure.IncorrectFeedback);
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
            assessmentPresenter.AnswerSubmitted += HandleAnswerSubmitted;
            assessmentPresenter.RestartRequested += RestartProcedure;
            if (toolbar != null)
            {
                toolbar.ResetProbesClicked += HandleResetProbes;
                toolbar.RestartClicked += RestartProcedure;
            }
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
            assessmentPresenter.AnswerSubmitted -= HandleAnswerSubmitted;
            assessmentPresenter.RestartRequested -= RestartProcedure;
            if (toolbar != null)
            {
                toolbar.ResetProbesClicked -= HandleResetProbes;
                toolbar.RestartClicked -= RestartProcedure;
            }
            subscribed = false;
        }

        private void OnDestroy()
        {
            assessmentPresenter?.Dispose();
        }

        /// <summary>Clears readings, notes and the answer, returns both probes to the table and restarts at step 1.</summary>
        public void RestartProcedure()
        {
            if (session == null) return;
            probeController.ResetProbes();
            if (notepad != null) notepad.Clear();
            if (instructions != null) instructions.ClearFeedback();
            assessmentPresenter.Reset();
            session.Reset();
            ShowCurrentStep();
        }

        // ---------------------------------------------------------------- handlers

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
            if (beepPlayer != null) beepPlayer.Play();

            string line = ReadingText.NotepadLine(step);
            if (notepad != null) notepad.AddEntry(line);
            if (instructions != null) instructions.ShowFeedback("Reading recorded: " + line, FeedbackTone.Success);
        }

        private void HandleCurrentStepChanged(int index) => ShowCurrentStep();

        /// <summary>
        /// Wrong placement: the meter already shows what these wires really read (never the value
        /// the step asks for); nothing is recorded. The learner gets an error buzz, a short
        /// vibration on phones, and a warning line saying what was measured and what is wrong.
        /// </summary>
        private void HandlePlacementRejected(PlacementIssue issue)
        {
            if (beepPlayer != null) beepPlayer.PlayError();

            if (instructions == null) return;
            string problem = issue == PlacementIssue.OutOfOrder ? procedure.OutOfOrderMessage
                : issue == PlacementIssue.ReversedProbes ? procedure.ReversedProbesMessage
                : procedure.WrongCombinationMessage;
            // Built only on this event (a probe was placed), not per frame.
            ProbeConnections c = probeController.Connections;
            string measured = ReadingText.WireName(c.Red) + " + " + ReadingText.WireName(c.Black) + " reads "
                + ReadingText.FormatReading(session.Reading) + ". ";
            instructions.ShowFeedback(measured + problem, FeedbackTone.Warning);
        }

        private void HandleCompleted()
        {
            if (instructions != null) instructions.ShowCompleted(procedure.CompletedInstruction);
            assessmentPresenter.Open();
        }

        /// <summary>After SUBMIT the readings are put away (as in the reference) and the probes go back to the table.</summary>
        private void HandleAnswerSubmitted(AssessmentResult result)
        {
            if (notepad != null) notepad.Clear();
            probeController.ResetProbes();
            if (instructions != null)
            {
                instructions.ClearFeedback();
                instructions.ShowStatus("SUBMITTED", procedure.SubmittedInstruction);
            }
        }

        private void HandleResetProbes() => probeController.ResetProbes();

        private void ShowCurrentStep()
        {
            if (instructions == null) return;
            if (assessment != null && assessment.IsSubmitted)
            {
                instructions.ShowStatus("SUBMITTED", procedure.SubmittedInstruction);
                return;
            }
            if (session.IsComplete)
            {
                instructions.ShowCompleted(procedure.CompletedInstruction);
                return;
            }

            int index = session.CurrentStepIndex;
            instructions.ShowStep(index, session.StepCount, procedure.GetStep(index).instruction);
        }
    }
}
