using System;

namespace TechnicalAssessment.Core
{
    public enum AssessmentVerdict
    {
        None = 0,
        Pass = 1,
        Fail = 2,
    }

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

    public sealed class AssessmentSession
    {
        public AssessmentSession(AssessmentVerdict expected)
        {
            if (expected == AssessmentVerdict.None) throw new ArgumentException("An expected verdict is required.", nameof(expected));
            Expected = expected;
        }

        public event Action<AssessmentVerdict> SelectionChanged;

        public event Action<AssessmentResult> Submitted;

        public AssessmentVerdict Expected { get; }

        public AssessmentVerdict Selected { get; private set; }

        public bool IsOpen { get; private set; }

        public bool IsSubmitted { get; private set; }

        public bool CanSubmit => IsOpen && Selected != AssessmentVerdict.None;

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
