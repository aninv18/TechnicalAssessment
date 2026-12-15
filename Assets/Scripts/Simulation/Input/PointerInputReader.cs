using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.EnhancedTouch;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

namespace TechnicalAssessment.Simulation.Input
{
    public enum PointerEventKind
    {
        Down,
        Move,
        Up,
    }

    /// <summary>One pointer (finger or mouse) event for this frame.</summary>
    public struct PointerSample
    {
        public int Id;
        public Vector2 Position;
        public PointerEventKind Kind;

        public PointerSample(int id, Vector2 position, PointerEventKind kind)
        {
            Id = id;
            Position = position;
            Kind = kind;
        }
    }

    /// <summary>
    /// Converts Input System touches (and the mouse, for the editor) into a flat list of
    /// pointer samples each frame. Every finger keeps its own id for the whole gesture, which is
    /// what lets two probes be dragged independently. The sample buffer is reused every frame.
    /// </summary>
    public sealed class PointerInputReader
    {
        public const int MousePointerId = -1;

        private readonly PointerSample[] samples;
        private bool enabledTouchSupport;

        public PointerInputReader(int maxPointers = 10)
        {
            samples = new PointerSample[Mathf.Max(1, maxPointers)];
        }

        public void Enable()
        {
            if (EnhancedTouchSupport.enabled) return;
            EnhancedTouchSupport.Enable();
            enabledTouchSupport = true;
        }

        public void Disable()
        {
            if (!enabledTouchSupport) return;
            EnhancedTouchSupport.Disable();
            enabledTouchSupport = false;
        }

        /// <summary>Reads this frame's pointers. The returned array is only valid until the next call.</summary>
        public int Poll(out PointerSample[] buffer)
        {
            buffer = samples;
            int count = 0;

            var touches = Touch.activeTouches;
            for (int i = 0; i < touches.Count && count < samples.Length; i++)
            {
                Touch touch = touches[i];
                if (!TryMap(touch.phase, out PointerEventKind kind)) continue;
                samples[count++] = new PointerSample(touch.touchId, touch.screenPosition, kind);
            }

            // Mouse only when no finger is down, so a touchscreen never produces both.
            if (count == 0 && Mouse.current != null)
            {
                var mouse = Mouse.current;
                Vector2 pos = mouse.position.ReadValue();
                if (mouse.leftButton.wasPressedThisFrame) samples[count++] = new PointerSample(MousePointerId, pos, PointerEventKind.Down);
                else if (mouse.leftButton.wasReleasedThisFrame) samples[count++] = new PointerSample(MousePointerId, pos, PointerEventKind.Up);
                else if (mouse.leftButton.isPressed) samples[count++] = new PointerSample(MousePointerId, pos, PointerEventKind.Move);
            }

            return count;
        }

        private static bool TryMap(TouchPhase phase, out PointerEventKind kind)
        {
            switch (phase)
            {
                case TouchPhase.Began: kind = PointerEventKind.Down; return true;
                case TouchPhase.Moved:
                case TouchPhase.Stationary: kind = PointerEventKind.Move; return true;
                case TouchPhase.Ended:
                case TouchPhase.Canceled: kind = PointerEventKind.Up; return true;
                default: kind = PointerEventKind.Move; return false;
            }
        }
    }
}
