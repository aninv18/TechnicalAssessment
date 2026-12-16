using System;
using TechnicalAssessment.Core;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace TechnicalAssessment.Simulation
{
    public enum FeedbackTone
    {
        Info,
        Success,
        Warning,
    }

    // All screen UI: instruction banner, notepad, PASS / FAIL / SUBMIT, result card and toolbar.
    // Sits on the safe-area rect and keeps it inside the phone's safe area (notches, rounded corners).
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RectTransform))]
    public sealed class HudView : MonoBehaviour
    {
        [Serializable]
        private sealed class ChoiceButton
        {
            public Button button;
            public Image fill;
            public Outline outline;
            public TMP_Text label;
        }

        [Header("Instructions")]
        [SerializeField] private TMP_Text stepLabel;
        [SerializeField] private TMP_Text instructionText;
        [SerializeField] private TMP_Text feedbackText;
        [SerializeField, Min(0.5f)] private float feedbackSeconds = 3.5f;
        [SerializeField] private Color infoColor = new Color(0.85f, 0.88f, 0.92f);
        [SerializeField] private Color successColor = new Color(0.42f, 0.86f, 0.56f);
        [SerializeField] private Color warningColor = new Color(1f, 0.72f, 0.32f);

        [Header("Notepad")]
        [SerializeField] private RectTransform notepadPanel;
        [SerializeField] private CanvasGroup notepadGroup;
        [SerializeField] private TMP_Text[] noteRows = new TMP_Text[0];
        [SerializeField] private Vector2 notepadHiddenOffset = new Vector2(-640f, 0f);
        [SerializeField, Min(0.01f)] private float notepadSlideDuration = 0.35f;

        [Header("Assessment")]
        [SerializeField] private GameObject assessmentRoot;
        [SerializeField] private ChoiceButton pass = new ChoiceButton();
        [SerializeField] private ChoiceButton fail = new ChoiceButton();
        [SerializeField] private Button submitButton;
        [Tooltip("The one accent colour: primary actions and the selected answer.")]
        [SerializeField] private Color accent = new Color(0.31f, 0.62f, 1f);
        [SerializeField] private Color idleFill = new Color(0.07f, 0.09f, 0.11f, 0.88f);
        [SerializeField] private Color idleLabel = new Color(0.93f, 0.94f, 0.95f);
        [SerializeField] private Color idleOutline = new Color(1f, 1f, 1f, 0.22f);
        [SerializeField] private Color selectedLabel = new Color(0.07f, 0.08f, 0.09f);

        [Header("Result card")]
        [SerializeField] private GameObject resultRoot;
        [SerializeField] private TMP_Text resultTitle;
        [SerializeField] private TMP_Text resultDetail;
        [SerializeField] private Image resultAccent;
        [SerializeField] private Button resultRestartButton;
        [SerializeField] private Color correctColor = new Color(0.30f, 0.78f, 0.45f);
        [SerializeField] private Color incorrectColor = new Color(0.93f, 0.33f, 0.27f);

        [Header("Toolbar")]
        [SerializeField] private Button resetProbesButton;
        [SerializeField] private Button restartButton;

        private RectTransform safeArea;
        private Rect lastSafeArea;
        private Vector2Int lastScreen;

        private float feedbackTimer;
        private Vector2 notepadShown;
        private int notesUsed;
        private float notepadSlide = -1f;

        private UnityAction onPass, onFail, onSubmit, onResetProbes, onRestart;

        public event Action<AssessmentVerdict> VerdictClicked;
        public event Action SubmitClicked;
        public event Action ResetProbesClicked;
        public event Action RestartClicked;

        private void Awake()
        {
            safeArea = (RectTransform)transform;
            ApplySafeArea();

            onPass = () => VerdictClicked?.Invoke(AssessmentVerdict.Pass);
            onFail = () => VerdictClicked?.Invoke(AssessmentVerdict.Fail);
            onSubmit = () => SubmitClicked?.Invoke();
            onResetProbes = () => ResetProbesClicked?.Invoke();
            onRestart = () => RestartClicked?.Invoke();

            if (notepadPanel != null) notepadShown = notepadPanel.anchoredPosition;
            ClearFeedback();
            ClearNotes();
            ShowSelection(AssessmentVerdict.None);
            HideResult();
        }

        private void OnEnable()
        {
            AddListener(pass.button, onPass);
            AddListener(fail.button, onFail);
            AddListener(submitButton, onSubmit);
            AddListener(resetProbesButton, onResetProbes);
            AddListener(restartButton, onRestart);
            AddListener(resultRestartButton, onRestart);
        }

        private void OnDisable()
        {
            RemoveListener(pass.button, onPass);
            RemoveListener(fail.button, onFail);
            RemoveListener(submitButton, onSubmit);
            RemoveListener(resetProbesButton, onResetProbes);
            RemoveListener(restartButton, onRestart);
            RemoveListener(resultRestartButton, onRestart);

            // finish any slide so the notepad is never left half-way
            if (notepadSlide >= 0f) ApplyNotepadSlide(1f);
            notepadSlide = -1f;
        }

        private void Update()
        {
            if (Screen.safeArea != lastSafeArea || Screen.width != lastScreen.x || Screen.height != lastScreen.y) ApplySafeArea();

            if (feedbackTimer > 0f)
            {
                feedbackTimer -= Time.unscaledDeltaTime;
                if (feedbackTimer <= 0f) ClearFeedback();
                else if (feedbackTimer < 0.4f && feedbackText != null) feedbackText.alpha = feedbackTimer / 0.4f;
            }

            if (notepadSlide >= 0f)
            {
                notepadSlide += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(notepadSlide / notepadSlideDuration);
                ApplyNotepadSlide(t);
                if (t >= 1f) notepadSlide = -1f;
            }
        }

        // ---- instructions

        public void ShowStep(int index, int total, string instruction)
        {
            if (stepLabel != null) stepLabel.text = "STEP " + (index + 1) + " OF " + total;
            if (instructionText != null) instructionText.text = instruction;
        }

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

        // ---- notepad

        public bool AddNote(string line)
        {
            if (notesUsed >= noteRows.Length) return false;

            TMP_Text row = noteRows[notesUsed++];
            row.text = line;
            row.gameObject.SetActive(true);

            if (notesUsed == 1)
            {
                notepadSlide = 0f;
                SetNotepadVisible(true);
                ApplyNotepadSlide(0f);
            }
            return true;
        }

        public void ClearNotes()
        {
            for (int i = 0; i < noteRows.Length; i++)
            {
                if (noteRows[i] != null) noteRows[i].gameObject.SetActive(false);
            }
            notesUsed = 0;
            notepadSlide = -1f;
            SetNotepadVisible(false);
        }

        private void ApplyNotepadSlide(float t)
        {
            if (notepadPanel == null) return;
            float eased = 1f - (1f - t) * (1f - t) * (1f - t);
            notepadPanel.anchoredPosition = Vector2.LerpUnclamped(notepadShown + notepadHiddenOffset, notepadShown, eased);
            if (notepadGroup != null) notepadGroup.alpha = Mathf.Clamp01(eased * 1.4f);
        }

        private void SetNotepadVisible(bool visible)
        {
            if (notepadGroup != null)
            {
                notepadGroup.alpha = visible ? 1f : 0f;
                notepadGroup.blocksRaycasts = false; // never steal touches from the probes
            }
            if (notepadPanel == null) return;
            notepadPanel.gameObject.SetActive(visible);
            if (visible) notepadPanel.anchoredPosition = notepadShown;
        }

        // ---- assessment

        public void SetAssessmentVisible(bool visible)
        {
            if (assessmentRoot != null) assessmentRoot.SetActive(visible);
        }

        public void ShowSelection(AssessmentVerdict verdict)
        {
            ApplyChoice(pass, verdict == AssessmentVerdict.Pass);
            ApplyChoice(fail, verdict == AssessmentVerdict.Fail);
            if (submitButton != null) submitButton.gameObject.SetActive(verdict != AssessmentVerdict.None);
        }

        private void ApplyChoice(ChoiceButton choice, bool selected)
        {
            if (choice.fill != null) choice.fill.color = selected ? accent : idleFill;
            if (choice.outline != null) choice.outline.effectColor = selected ? accent : idleOutline;
            if (choice.label != null) choice.label.color = selected ? selectedLabel : idleLabel;
            if (choice.button != null) choice.button.transform.localScale = selected ? Vector3.one * 1.06f : Vector3.one;
        }

        // ---- result card

        public void ShowResult(bool correct, string heading, string message)
        {
            Color color = correct ? correctColor : incorrectColor;
            if (resultTitle != null)
            {
                resultTitle.text = heading;
                resultTitle.color = color;
            }
            if (resultDetail != null) resultDetail.text = message;
            if (resultAccent != null) resultAccent.color = color;
            if (resultRoot != null) resultRoot.SetActive(true);
        }

        public void HideResult()
        {
            if (resultRoot != null) resultRoot.SetActive(false);
        }

        // ---- helpers

        private void ApplySafeArea()
        {
            Rect safe = Screen.safeArea;
            lastSafeArea = safe;
            lastScreen = new Vector2Int(Screen.width, Screen.height);
            if (Screen.width <= 0 || Screen.height <= 0) return;

            safeArea.anchorMin = new Vector2(safe.xMin / Screen.width, safe.yMin / Screen.height);
            safeArea.anchorMax = new Vector2(safe.xMax / Screen.width, safe.yMax / Screen.height);
            safeArea.offsetMin = Vector2.zero;
            safeArea.offsetMax = Vector2.zero;
        }

        private static void AddListener(Button button, UnityAction action)
        {
            if (button != null) button.onClick.AddListener(action);
        }

        private static void RemoveListener(Button button, UnityAction action)
        {
            if (button != null) button.onClick.RemoveListener(action);
        }
    }
}
