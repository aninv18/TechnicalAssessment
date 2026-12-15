using System;
using System.Collections.Generic;
using TechnicalAssessment.Core;
using UnityEngine;

namespace TechnicalAssessment.Simulation.Measurement
{
    /// <summary>
    /// Designer-editable description of the measurement task: which wire pairs to measure, in
    /// what order, the resistance each should read, and the instruction text for each step.
    /// </summary>
    [CreateAssetMenu(menuName = "Motor Sim/Measurement Procedure", fileName = "MeasurementProcedure")]
    public sealed class MeasurementProcedure : ScriptableObject
    {
        [Serializable]
        public sealed class StepDefinition
        {
            [Tooltip("Wire the RED probe must touch.")]
            public WireId redWire = WireId.A;

            [Tooltip("Wire the BLACK probe must touch.")]
            public WireId blackWire = WireId.B;

            [Tooltip("Resistance the meter reads for this pair (ohms).")]
            [Min(0f)] public float ohms = 300f;

            [Tooltip("Instruction shown to the learner while this step is current.")]
            [TextArea(2, 4)] public string instruction = "Place the RED probe on Wire A and the BLACK probe on Wire B.";
        }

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

        [Tooltip("If off, the red probe must be on the listed red wire (swapped probes count as wrong).")]
        [SerializeField] private bool allowReversedProbes;

        [Tooltip("What the meter reads with both probes on the same wire (probe and contact resistance).")]
        [SerializeField, Min(0f)] private float contactOhms = 0.2f;

        [Tooltip("Shown once every step has been recorded.")]
        [TextArea(2, 4)]
        [SerializeField] private string completedInstruction = "Both readings recorded. Does the motor winding PASS or FAIL?";

        [Tooltip("Shown (after what the meter reads) when the probes are on a pair of wires the step doesn't ask for.")]
        [SerializeField] private string wrongCombinationMessage = "Wrong wires for this step. Check which wires the probes are on.";

        [Tooltip("Shown when the right two wires are touched with red and black swapped.")]
        [SerializeField] private string reversedProbesMessage = "The probes are swapped. Put RED and BLACK the other way round.";

        [Tooltip("Shown when a later pair is tried before the current step is done.")]
        [SerializeField] private string outOfOrderMessage = "Do the steps in order. Finish the current step first.";

        [Header("Assessment")]
        [Tooltip("The correct answer for these readings.")]
        [SerializeField] private AssessmentVerdict expectedVerdict = AssessmentVerdict.Pass;

        [Tooltip("Shown after submitting the correct answer.")]
        [SerializeField] private string correctFeedback = "Good Job!";

        [Tooltip("Shown after submitting the wrong answer.")]
        [SerializeField] private string incorrectFeedback = "Not Correct!";

        [Tooltip("Instruction shown once the answer has been submitted.")]
        [SerializeField] private string submittedInstruction = "Assessment submitted. Tap RESTART to practise again.";

        public int StepCount => steps.Count;

        public bool AllowReversedProbes => allowReversedProbes;

        public float ContactOhms => contactOhms;

        public string ReversedProbesMessage => reversedProbesMessage;

        public string CompletedInstruction => completedInstruction;

        public string WrongCombinationMessage => wrongCombinationMessage;

        public string OutOfOrderMessage => outOfOrderMessage;

        public AssessmentVerdict ExpectedVerdict => expectedVerdict;

        public string CorrectFeedback => correctFeedback;

        public string IncorrectFeedback => incorrectFeedback;

        public string SubmittedInstruction => submittedInstruction;

        public StepDefinition GetStep(int index) => steps[index];

        /// <summary>Plain step data for the engine-independent session.</summary>
        public MeasurementStep[] BuildSteps()
        {
            var result = new MeasurementStep[steps.Count];
            for (int i = 0; i < steps.Count; i++)
            {
                result[i] = new MeasurementStep(steps[i].redWire, steps[i].blackWire, steps[i].ohms);
            }
            return result;
        }
    }
}
