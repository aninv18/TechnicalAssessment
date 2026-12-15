using System;
using System.Collections.Generic;

namespace TechnicalAssessment.Core
{
    /// <summary>Why a probe placement did not produce a reading.</summary>
    public enum PlacementIssue
    {
        /// <summary>The probes are on a pair of wires that is not part of the procedure.</summary>
        WrongCombination,

        /// <summary>A valid pair, but a later step attempted before the current one is done.</summary>
        OutOfOrder,

        /// <summary>The right two wires, but red and black are swapped.</summary>
        ReversedProbes,
    }

    /// <summary>
    /// The resistance-measurement procedure as a state machine. It is driven only by which wire
    /// each probe is touching (never by time), and decides:
    /// <list type="bullet">
    /// <item>what the meter shows: a step's value only for that step's pair (current or already
    /// done); any other pair its real resistance from the winding model (e.g. B-C = 700 Ω, same
    /// wire ~0.2 Ω); OL for one probe off, swapped probes, or a later step tried too early, so a
    /// wrong placement never shows a correct reading,</item>
    /// <item>when a step is completed (its pair is touched while it is the current step),</item>
    /// <item>when a placement is wrong (unknown pair, reversed probes, or a step out of order).
    /// A wrong placement is never recorded and never gets the success response.</item>
    /// </list>
    /// </summary>
    public sealed class MeasurementSession
    {
        private readonly MeasurementStep[] steps;
        private readonly bool[] recorded;
        private readonly bool allowReversedProbes;
        private readonly WindingResistanceModel windings;

        private WireId red = WireId.None;
        private WireId black = WireId.None;

        /// <param name="contactOhms">What the meter reads with both probes on the same wire.</param>
        public MeasurementSession(IReadOnlyList<MeasurementStep> steps, bool allowReversedProbes, float contactOhms = 0.2f)
        {
            if (steps == null || steps.Count == 0) throw new ArgumentException("At least one measurement step is required.", nameof(steps));

            this.steps = new MeasurementStep[steps.Count];
            for (int i = 0; i < steps.Count; i++) this.steps[i] = steps[i];
            recorded = new bool[steps.Count];
            this.allowReversedProbes = allowReversedProbes;
            windings = new WindingResistanceModel(this.steps, contactOhms);
        }

        /// <summary>The meter display changed.</summary>
        public event Action<MeterReading> ReadingChanged;

        /// <summary>A step was completed for the first time (index, step). This is the beep + notepad moment.</summary>
        public event Action<int, MeasurementStep> StepRecorded;

        /// <summary>The current step changed (index of the step now expected).</summary>
        public event Action<int> CurrentStepChanged;

        /// <summary>Both probes are placed but the placement does not give a reading.</summary>
        public event Action<PlacementIssue> PlacementRejected;

        /// <summary>Every step has been recorded.</summary>
        public event Action Completed;

        public int StepCount => steps.Length;

        /// <summary>Index of the step the learner should do next (== StepCount once complete).</summary>
        public int CurrentStepIndex { get; private set; }

        public bool IsComplete => CurrentStepIndex >= steps.Length;

        public MeterReading Reading { get; private set; } = MeterReading.Open;

        public MeasurementStep GetStep(int index) => steps[index];

        public bool IsRecorded(int index) => recorded[index];

        /// <summary>Feed the latest probe positions. Call whenever either probe's wire changes.</summary>
        public void UpdateProbes(WireId redWire, WireId blackWire)
        {
            red = redWire;
            black = blackWire;
            Evaluate();
        }

        /// <summary>Start the procedure again (readings cleared, back to the first step).</summary>
        public void Reset()
        {
            Array.Clear(recorded, 0, recorded.Length);
            SetCurrentStep(0);
            Evaluate();
        }

        private void Evaluate()
        {
            if (red == WireId.None || black == WireId.None)
            {
                SetReading(MeterReading.Open);
                return;
            }

            int match = FindStep(red, black);
            if (match < 0)
            {
                if (FindStep(black, red) >= 0)
                {
                    // Right wires, probes swapped: a real meter would read the step's value, but a
                    // wrong placement must never show a correct reading, so it reads OL.
                    SetReading(MeterReading.Open);
                    PlacementRejected?.Invoke(PlacementIssue.ReversedProbes);
                    return;
                }

                // Any other wrong pair reads what those wires really measure (e.g. B-C = 700 Ω).
                SetReading(windings.TryGetResistance(red, black, out float ohms)
                    ? MeterReading.Resistance(ohms)
                    : MeterReading.Open);
                PlacementRejected?.Invoke(PlacementIssue.WrongCombination);
                return;
            }

            if (match > CurrentStepIndex && !recorded[match])
            {
                // A later step's pair before the current one is done: its value is a correct
                // reading the learner hasn't earned yet, so it reads OL.
                SetReading(MeterReading.Open);
                PlacementRejected?.Invoke(PlacementIssue.OutOfOrder);
                return;
            }

            SetReading(MeterReading.Resistance(steps[match].Ohms));

            if (match == CurrentStepIndex && !recorded[match])
            {
                recorded[match] = true;
                StepRecorded?.Invoke(match, steps[match]);
                SetCurrentStep(NextUnrecorded(match));
                if (IsComplete) Completed?.Invoke();
            }
        }

        private int FindStep(WireId redWire, WireId blackWire)
        {
            for (int i = 0; i < steps.Length; i++)
            {
                if (steps[i].Matches(redWire, blackWire, allowReversedProbes)) return i;
            }
            return -1;
        }

        private int NextUnrecorded(int from)
        {
            for (int i = from + 1; i < steps.Length; i++)
            {
                if (!recorded[i]) return i;
            }
            return steps.Length;
        }

        private void SetReading(MeterReading reading)
        {
            if (reading == Reading) return;
            Reading = reading;
            ReadingChanged?.Invoke(reading);
        }

        private void SetCurrentStep(int index)
        {
            if (index == CurrentStepIndex) return;
            CurrentStepIndex = index;
            CurrentStepChanged?.Invoke(index);
        }
    }
}
