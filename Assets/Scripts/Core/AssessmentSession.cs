using System;

namespace TechnicalAssessment.Core
{
    /// <summary>The learner's judgement of the motor.</summary>
    public enum AssessmentVerdict
    {
        None = 0,
        Pass = 1,
        Fail = 2,
    }

    /// <summary>Outcome of a submitted answer.</summary>
    public readonly struct AssessmentResult
    {
        public AssessmentResult(AssessmentVerdict selected, AssessmentVerdict expected)
        {
            Selected = selected;
            Expected = expected;
        }

        public AssessmentVerdict Selected { get; }

        public AssessmentVerdict Expected { get; }

        public bool IsCorrect => Selected == Expected;
    }

    /// <summary>
    /// PASS / FAIL / SUBMIT as a small state machine: closed until the readings are done, then the
    /// learner may change their selection freely until they submit, after which it is locked and
    /// validated against the expected verdict.
    /// </summary>
    public sealed class AssessmentSession
    {
        public AssessmentSession(AssessmentVerdict expected)
        {
            if (expected == AssessmentVerdict.None) throw new ArgumentException("An expected verdict is required.", nameof(expected));
            Expected = expected;
        }

        /// <summary>Selection changed (None when cleared).</summary>
        public event Action<AssessmentVerdict> SelectionChanged;

        /// <summary>The answer was submitted and validated.</summary>
        public event Action<AssessmentResult> Submitted;

        public AssessmentVerdict Expected { get; }

        public AssessmentVerdict Selected { get; private set; }

        /// <summary>True while the learner can choose and submit.</summary>
        public bool IsOpen { get; private set; }

        public bool IsSubmitted { get; private set; }

        public bool CanSubmit => IsOpen && Selected != AssessmentVerdict.None;

        /// <summary>Allow answering (called once all readings are recorded).</summary>
        public void Open()
        {
            if (IsSubmitted) return;
            IsOpen = true;
        }

        public bool Select(AssessmentVerdict verdict)
        {
            if (!IsOpen || verdict == AssessmentVerdict.None || verdict == Selected) return false;
            Selected = verdict;
            SelectionChanged?.Invoke(verdict);
            return true;
        }

        public bool Submit()
        {
            if (!CanSubmit) return false;
            IsOpen = false;
            IsSubmitted = true;
            Submitted?.Invoke(new AssessmentResult(Selected, Expected));
            return true;
        }

        /// <summary>Back to closed with no selection (for a restart).</summary>
        public void Reset()
        {
            IsOpen = false;
            IsSubmitted = false;
            if (Selected == AssessmentVerdict.None) return;
            Selected = AssessmentVerdict.None;
            SelectionChanged?.Invoke(AssessmentVerdict.None);
        }
    }
}
