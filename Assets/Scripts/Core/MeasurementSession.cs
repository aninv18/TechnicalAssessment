using System;
using System.Collections.Generic;

namespace TechnicalAssessment.Core
{
    public enum PlacementIssue
    {
        WrongCombination, // pair not asked for in this step
        OutOfOrder,       // a later step's pair before the current one is done
        ReversedProbes,   // right wires, red and black swapped
    }

    // Measurement state machine, driven only by which wire each probe is touching (never by time).
    public sealed class MeasurementSession
    {
        private readonly MeasurementStep[] steps;
        private readonly bool[] recorded;
        private readonly bool allowReversedProbes;
        private readonly float contactOhms;

        private WireId red = WireId.None;
        private WireId black = WireId.None;

        public MeasurementSession(IReadOnlyList<MeasurementStep> steps, bool allowReversedProbes, float contactOhms = 0.2f)
        {
            if (steps == null || steps.Count == 0) throw new ArgumentException("At least one measurement step is required.", nameof(steps));

            this.steps = new MeasurementStep[steps.Count];
            for (int i = 0; i < steps.Count; i++) this.steps[i] = steps[i];
            recorded = new bool[steps.Count];
            this.allowReversedProbes = allowReversedProbes;
            this.contactOhms = contactOhms;
        }

        public event Action<MeterReading> ReadingChanged;
        public event Action<int, MeasurementStep> StepRecorded; // first time a step is done: beep + notepad
        public event Action<int> CurrentStepChanged;
        public event Action<PlacementIssue> PlacementRejected;
        public event Action Completed;

        public int StepCount => steps.Length;
        public int CurrentStepIndex { get; private set; } // == StepCount once complete
        public bool IsComplete => CurrentStepIndex >= steps.Length;
        public MeterReading Reading { get; private set; } = MeterReading.Open;

        public MeasurementStep GetStep(int index) => steps[index];
        public bool IsRecorded(int index) => recorded[index];

        public void UpdateProbes(WireId redWire, WireId blackWire)
        {
            red = redWire;
            black = blackWire;
            Evaluate();
        }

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
                    SetReading(MeterReading.Open);
                    PlacementRejected?.Invoke(PlacementIssue.ReversedProbes);
                    return;
                }

                SetReading(TryGetResistance(red, black, out float ohms) ? MeterReading.Resistance(ohms) : MeterReading.Open);
                PlacementRejected?.Invoke(PlacementIssue.WrongCombination);
                return;
            }

            if (match > CurrentStepIndex && !recorded[match])
            {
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

        // treat the steps as the motor windings
        private bool TryGetResistance(WireId a, WireId b, out float ohms)
        {
            if (a == b)
            {
                ohms = contactOhms;
                return true;
            }
            if (TryWinding(a, b, out ohms)) return true;

            // through a shared wire = two windings in series
            foreach (MeasurementStep w in steps)
            {
                WireId shared = w.RedWire == a ? w.BlackWire : w.BlackWire == a ? w.RedWire : WireId.None;
                if (shared == WireId.None || shared == b) continue;
                if (TryWinding(shared, b, out float rest))
                {
                    ohms = w.Ohms + rest;
                    return true;
                }
            }

            ohms = 0f;
            return false;
        }

        private bool TryWinding(WireId a, WireId b, out float ohms)
        {
            foreach (MeasurementStep w in steps)
            {
                if ((w.RedWire == a && w.BlackWire == b) || (w.RedWire == b && w.BlackWire == a))
                {
                    ohms = w.Ohms;
                    return true;
                }
            }
            ohms = 0f;
            return false;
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
