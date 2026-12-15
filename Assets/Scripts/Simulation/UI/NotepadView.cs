using TMPro;
using UnityEngine;

namespace TechnicalAssessment.Simulation.UI
{
    /// <summary>
    /// The on-screen notepad that lists recorded readings, newest at the bottom. Rows are
    /// pre-built and reused (no instantiation at runtime). It slides in with the first entry.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NotepadView : MonoBehaviour
    {
        [SerializeField] private RectTransform panel;
        [SerializeField] private CanvasGroup canvasGroup;

        [Tooltip("Pre-built row labels, used in order.")]
        [SerializeField] private TMP_Text[] rows = new TMP_Text[0];

        [Header("Slide-in")]
        [SerializeField] private Vector2 hiddenOffset = new Vector2(-640f, 0f);
        [SerializeField, Min(0.01f)] private float slideDuration = 0.35f;

        private Vector2 shownPosition;
        private int used;
        private float slideTime = -1f;

        public int EntryCount => used;

        private void Awake()
        {
            if (panel == null) panel = (RectTransform)transform;
            shownPosition = panel.anchoredPosition;
            Clear();
        }

        private void OnDisable()
        {
            // Finish any slide so the panel is never left half-way.
            if (slideTime >= 0f) ApplySlide(1f);
            slideTime = -1f;
        }

        /// <summary>Adds a line. Returns false if all rows are used.</summary>
        public bool AddEntry(string line)
        {
            if (used >= rows.Length) return false;

            TMP_Text row = rows[used++];
            row.text = line;
            row.gameObject.SetActive(true);

            if (used == 1)
            {
                slideTime = 0f;
                SetVisible(true);
                ApplySlide(0f);
            }
            return true;
        }

        public void Clear()
        {
            for (int i = 0; i < rows.Length; i++)
            {
                if (rows[i] != null) rows[i].gameObject.SetActive(false);
            }
            used = 0;
            slideTime = -1f;
            SetVisible(false);
        }

        private void Update()
        {
            if (slideTime < 0f) return;

            slideTime += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(slideTime / slideDuration);
            ApplySlide(t);
            if (t >= 1f) slideTime = -1f;
        }

        private void ApplySlide(float t)
        {
            float eased = 1f - (1f - t) * (1f - t) * (1f - t); // ease-out cubic
            panel.anchoredPosition = Vector2.LerpUnclamped(shownPosition + hiddenOffset, shownPosition, eased);
            if (canvasGroup != null) canvasGroup.alpha = Mathf.Clamp01(eased * 1.4f);
        }

        private void SetVisible(bool visible)
        {
            if (canvasGroup != null)
            {
                canvasGroup.alpha = visible ? 1f : 0f;
                canvasGroup.blocksRaycasts = false; // the notepad never steals touches from the probes
            }
            panel.gameObject.SetActive(visible);
            if (visible) panel.anchoredPosition = shownPosition;
        }
    }
}
