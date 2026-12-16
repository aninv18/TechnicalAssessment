using TechnicalAssessment.Core;
using UnityEngine;

namespace TechnicalAssessment.Simulation
{
    // A soft pulsing ring that marks where to act next: a terminal (tinted like the probe that
    // belongs there) or the meter dial. A white rim behind the coloured band keeps it readable.
    [DisallowMultipleComponent]
    public sealed class HintRing : MonoBehaviour
    {
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        [Tooltip("Terminal this ring marks (None for the meter dial).")]
        [SerializeField] private WireId wire = WireId.None;

        [SerializeField] private Renderer band;
        [SerializeField] private Renderer rim;

        [SerializeField, Min(0.1f)] private float pulsesPerSecond = 1.2f;
        [SerializeField, Range(0f, 0.5f)] private float pulseScale = 0.15f;

        private MaterialPropertyBlock block;
        private Color color = Color.white;
        private Vector3 baseScale;
        private bool shown;

        public WireId Wire => wire;

        private void Awake()
        {
            block = new MaterialPropertyBlock();
            baseScale = transform.localScale;
            Hide();
        }

        public void Show(Color tint)
        {
            color = tint;
            if (shown) return;
            shown = true;
            SetVisible(true);
            Pulse();
        }

        public void Hide()
        {
            shown = false;
            SetVisible(false);
        }

        private void Update()
        {
            if (shown) Pulse();
        }

        private void Pulse()
        {
            float wave = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * pulsesPerSecond * Mathf.PI * 2f);
            transform.localScale = baseScale * (1f + pulseScale * wave);
            Tint(band, new Color(color.r, color.g, color.b, Mathf.Lerp(0.55f, 1f, wave)));
            Tint(rim, new Color(1f, 1f, 1f, Mathf.Lerp(0.2f, 0.5f, wave)));
        }

        private void SetVisible(bool visible)
        {
            if (band != null) band.enabled = visible;
            if (rim != null) rim.enabled = visible;
            if (!visible) transform.localScale = baseScale;
        }

        private void Tint(Renderer r, Color c)
        {
            if (r == null) return;
            block.SetColor(BaseColor, c);
            r.SetPropertyBlock(block);
        }
    }
}
