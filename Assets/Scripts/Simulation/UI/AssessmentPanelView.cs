using System;
using TechnicalAssessment.Core;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace TechnicalAssessment.Simulation.UI
{
    /// <summary>
    /// PASS / FAIL choice and the SUBMIT button. The chosen option is shown filled in its colour,
    /// the other as an outline; SUBMIT appears once something is chosen. Only reports clicks:
    /// the rules live in <see cref="AssessmentSession"/>.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AssessmentPanelView : MonoBehaviour
    {
        [Serializable]
        private sealed class ChoiceButton
        {
            public Button button;
            public Image fill;
            public Outline outline;
            public TMP_Text label;
            public Color color = Color.white;
        }

        [SerializeField] private GameObject root;
        [SerializeField] private ChoiceButton pass = new ChoiceButton();
        [SerializeField] private ChoiceButton fail = new ChoiceButton();
        [SerializeField] private Button submitButton;

        [Header("Look")]
        [SerializeField] private Color idleFill = new Color(0.07f, 0.09f, 0.11f, 0.88f);
        [SerializeField] private Color selectedLabel = Color.white;

        private UnityAction onPass;
        private UnityAction onFail;
        private UnityAction onSubmit;

        public event Action<AssessmentVerdict> VerdictClicked;

        public event Action SubmitClicked;

        private void Awake()
        {
            onPass = () => VerdictClicked?.Invoke(AssessmentVerdict.Pass);
            onFail = () => VerdictClicked?.Invoke(AssessmentVerdict.Fail);
            onSubmit = () => SubmitClicked?.Invoke();
            ShowSelection(AssessmentVerdict.None);
        }

        private void OnEnable()
        {
            if (pass.button != null) pass.button.onClick.AddListener(onPass);
            if (fail.button != null) fail.button.onClick.AddListener(onFail);
            if (submitButton != null) submitButton.onClick.AddListener(onSubmit);
        }

        private void OnDisable()
        {
            if (pass.button != null) pass.button.onClick.RemoveListener(onPass);
            if (fail.button != null) fail.button.onClick.RemoveListener(onFail);
            if (submitButton != null) submitButton.onClick.RemoveListener(onSubmit);
        }

        public void SetVisible(bool visible)
        {
            if (root != null) root.SetActive(visible);
        }

        /// <summary>Highlights the selected option; SUBMIT is shown only when one is selected.</summary>
        public void ShowSelection(AssessmentVerdict verdict)
        {
            Apply(pass, verdict == AssessmentVerdict.Pass);
            Apply(fail, verdict == AssessmentVerdict.Fail);
            if (submitButton != null) submitButton.gameObject.SetActive(verdict != AssessmentVerdict.None);
        }

        private void Apply(ChoiceButton choice, bool selected)
        {
            if (choice.fill != null) choice.fill.color = selected ? choice.color : idleFill;
            if (choice.outline != null) choice.outline.effectColor = selected ? Color.white : choice.color;
            if (choice.label != null) choice.label.color = selected ? selectedLabel : choice.color;
            if (choice.button != null) choice.button.transform.localScale = selected ? Vector3.one * 1.06f : Vector3.one;
        }
    }
}
