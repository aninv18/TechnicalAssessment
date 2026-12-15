using System;
using TechnicalAssessment.Core;
using TechnicalAssessment.Simulation.UI;

namespace TechnicalAssessment.Simulation.Assessment
{
    /// <summary>
    /// Connects the PASS / FAIL / SUBMIT panel and the result card to an <see cref="AssessmentSession"/>.
    /// Raises <see cref="AnswerSubmitted"/> so the bootstrap can tidy the scene, and
    /// <see cref="RestartRequested"/> when the learner asks to go again. Call <see cref="Dispose"/> to unhook.
    /// </summary>
    public sealed class AssessmentPresenter : IDisposable
    {
        private readonly AssessmentSession session;
        private readonly AssessmentPanelView panel;
        private readonly ResultPanelView result;
        private readonly string correctFeedback;
        private readonly string incorrectFeedback;

        public AssessmentPresenter(AssessmentSession session, AssessmentPanelView panel, ResultPanelView result,
            string correctFeedback, string incorrectFeedback)
        {
            this.session = session ?? throw new ArgumentNullException(nameof(session));
            this.panel = panel;
            this.result = result;
            this.correctFeedback = correctFeedback;
            this.incorrectFeedback = incorrectFeedback;

            session.SelectionChanged += HandleSelectionChanged;
            session.Submitted += HandleSubmitted;
            if (panel != null)
            {
                panel.VerdictClicked += HandleVerdictClicked;
                panel.SubmitClicked += HandleSubmitClicked;
            }
            if (result != null) result.RestartClicked += HandleRestartClicked;

            ShowClosed();
        }

        /// <summary>The learner submitted; carries the validated result.</summary>
        public event Action<AssessmentResult> AnswerSubmitted;

        /// <summary>The learner asked to start again from the result card.</summary>
        public event Action RestartRequested;

        /// <summary>Readings are done: show PASS / FAIL.</summary>
        public void Open()
        {
            session.Open();
            if (panel != null)
            {
                panel.ShowSelection(session.Selected);
                panel.SetVisible(true);
            }
        }

        /// <summary>Back to the start: nothing selected, panel and result hidden.</summary>
        public void Reset()
        {
            session.Reset();
            ShowClosed();
        }

        public void Dispose()
        {
            session.SelectionChanged -= HandleSelectionChanged;
            session.Submitted -= HandleSubmitted;
            if (panel != null)
            {
                panel.VerdictClicked -= HandleVerdictClicked;
                panel.SubmitClicked -= HandleSubmitClicked;
            }
            if (result != null) result.RestartClicked -= HandleRestartClicked;
        }

        private void ShowClosed()
        {
            if (panel != null)
            {
                panel.ShowSelection(AssessmentVerdict.None);
                panel.SetVisible(false);
            }
            if (result != null) result.Hide();
        }

        private void HandleVerdictClicked(AssessmentVerdict verdict) => session.Select(verdict);

        private void HandleSubmitClicked() => session.Submit();

        private void HandleSelectionChanged(AssessmentVerdict verdict)
        {
            if (panel != null) panel.ShowSelection(verdict);
        }

        private void HandleSubmitted(AssessmentResult outcome)
        {
            if (panel != null) panel.SetVisible(false);
            if (result != null)
            {
                string heading = outcome.IsCorrect ? correctFeedback : incorrectFeedback;
                result.Show(outcome.IsCorrect, heading, "Your answer: " + outcome.Selected.ToString().ToUpperInvariant());
            }
            AnswerSubmitted?.Invoke(outcome);
        }

        private void HandleRestartClicked() => RestartRequested?.Invoke();
    }
}
