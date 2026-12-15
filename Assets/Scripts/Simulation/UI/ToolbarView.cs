using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace TechnicalAssessment.Simulation.UI
{
    /// <summary>Always-available controls: put the probes back on the table, or restart the task.</summary>
    [DisallowMultipleComponent]
    public sealed class ToolbarView : MonoBehaviour
    {
        [SerializeField] private Button resetProbesButton;
        [SerializeField] private Button restartButton;

        private UnityAction onResetProbes;
        private UnityAction onRestart;

        public event Action ResetProbesClicked;

        public event Action RestartClicked;

        private void Awake()
        {
            onResetProbes = () => ResetProbesClicked?.Invoke();
            onRestart = () => RestartClicked?.Invoke();
        }

        private void OnEnable()
        {
            if (resetProbesButton != null) resetProbesButton.onClick.AddListener(onResetProbes);
            if (restartButton != null) restartButton.onClick.AddListener(onRestart);
        }

        private void OnDisable()
        {
            if (resetProbesButton != null) resetProbesButton.onClick.RemoveListener(onResetProbes);
            if (restartButton != null) restartButton.onClick.RemoveListener(onRestart);
        }
    }
}
