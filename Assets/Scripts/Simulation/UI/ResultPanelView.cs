using System;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace TechnicalAssessment.Simulation.UI
{
    /// <summary>The feedback card shown after SUBMIT ("Good Job!" / "Not Correct!") with a restart button.</summary>
    [DisallowMultipleComponent]
    public sealed class ResultPanelView : MonoBehaviour
    {
        [SerializeField] private GameObject root;
        [SerializeField] private TMP_Text title;
        [SerializeField] private TMP_Text detail;
        [SerializeField] private Image accentBar;
        [SerializeField] private Button restartButton;

        [SerializeField] private Color correctColor = new Color(0.30f, 0.78f, 0.45f);
        [SerializeField] private Color incorrectColor = new Color(0.93f, 0.33f, 0.27f);

        private UnityAction onRestart;

        public event Action RestartClicked;

        private void Awake()
        {
            onRestart = () => RestartClicked?.Invoke();
            Hide();
        }

        private void OnEnable()
        {
            if (restartButton != null) restartButton.onClick.AddListener(onRestart);
        }

        private void OnDisable()
        {
            if (restartButton != null) restartButton.onClick.RemoveListener(onRestart);
        }

        public void Show(bool correct, string heading, string message)
        {
            Color color = correct ? correctColor : incorrectColor;
            if (title != null)
            {
                title.text = heading;
                title.color = color;
            }
            if (detail != null) detail.text = message;
            if (accentBar != null) accentBar.color = color;
            if (root != null) root.SetActive(true);
        }

        public void Hide()
        {
            if (root != null) root.SetActive(false);
        }
    }
}
