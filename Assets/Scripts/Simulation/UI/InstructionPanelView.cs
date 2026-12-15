using TMPro;
using UnityEngine;

namespace TechnicalAssessment.Simulation.UI
{
    public enum FeedbackTone
    {
        Info,
        Success,
        Warning,
    }

    /// <summary>
    /// The instruction banner: step counter, what to do now, and a short feedback line
    /// (e.g. "wrong combination") that fades after a few seconds.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class InstructionPanelView : MonoBehaviour
    {
        [SerializeField] private TMP_Text stepLabel;
        [SerializeField] private TMP_Text instructionText;
        [SerializeField] private TMP_Text feedbackText;

        [Header("Feedback")]
        [SerializeField, Min(0.5f)] private float feedbackSeconds = 3.5f;
        [SerializeField] private Color infoColor = new Color(0.85f, 0.88f, 0.92f);
        [SerializeField] private Color successColor = new Color(0.42f, 0.86f, 0.56f);
        [SerializeField] private Color warningColor = new Color(1f, 0.72f, 0.32f);

        private float feedbackTimer;

        private void Awake()
        {
            ClearFeedback();
        }

        public void ShowStep(int index, int total, string instruction)
        {
            if (stepLabel != null) stepLabel.text = "STEP " + (index + 1) + " OF " + total;
            if (instructionText != null) instructionText.text = instruction;
        }

        public void ShowCompleted(string message) => ShowStatus("READINGS DONE", message);

        /// <summary>Any heading + message (e.g. after the answer is submitted).</summary>
        public void ShowStatus(string heading, string message)
        {
            if (stepLabel != null) stepLabel.text = heading;
            if (instructionText != null) instructionText.text = message;
        }

        public void ShowFeedback(string message, FeedbackTone tone)
        {
            if (feedbackText == null) return;
            feedbackText.text = message;
            feedbackText.color = tone == FeedbackTone.Success ? successColor
                : tone == FeedbackTone.Warning ? warningColor
                : infoColor;
            feedbackText.alpha = 1f;
            feedbackText.gameObject.SetActive(true);
            feedbackTimer = feedbackSeconds;
        }

        public void ClearFeedback()
        {
            feedbackTimer = 0f;
            if (feedbackText != null) feedbackText.gameObject.SetActive(false);
        }

        private void Update()
        {
            if (feedbackTimer <= 0f) return;

            feedbackTimer -= Time.unscaledDeltaTime;
            if (feedbackTimer <= 0f)
            {
                ClearFeedback();
            }
            else if (feedbackTimer < 0.4f && feedbackText != null)
            {
                feedbackText.alpha = feedbackTimer / 0.4f; // short fade at the end
            }
        }
    }
}
