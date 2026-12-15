using System.Collections.Generic;
using TechnicalAssessment.Core;
using TechnicalAssessment.Simulation;
using TechnicalAssessment.Simulation.Input;
using TechnicalAssessment.Simulation.Measurement;
using TechnicalAssessment.Simulation.Probes;
using TechnicalAssessment.Simulation.UI;
using TechnicalAssessment.Simulation.Wiring;
using UnityEditor;
using UnityEngine;

namespace TechnicalAssessment.EditorTools
{
    /// <summary>
    /// Development check for the drag logic: in Play mode, plays a scripted sequence of finger
    /// drags through <see cref="ProbeDragController.HandlePointer"/> (the same path real touches
    /// take), logs the connection state after each one and saves a frame to Temp/.
    /// </summary>
    public static class ProbeDragSimulator
    {
        private const int DragFrames = 24;
        private const int MinSettleFrames = 5;
        private const int MaxSettleFrames = 600;

        private enum Target { Wire, Empty }

        private struct Step
        {
            public ProbePolarity Probe;
            public Target Target;
            public WireId Wire;
            public string Expect;
        }

        private static readonly Step[] Sequence =
        {
            new Step { Probe = ProbePolarity.Red, Target = Target.Wire, Wire = WireId.A, Expect = "Red=A Black=None | OL | notes 0 | step 1" },
            new Step { Probe = ProbePolarity.Black, Target = Target.Wire, Wire = WireId.C, Expect = "Red=A Black=C | OL (out of order) | notes 0 | step 1" },
            new Step { Probe = ProbePolarity.Red, Target = Target.Wire, Wire = WireId.B, Expect = "Red=B Black=C | 700 (wrong pair: series windings) | notes 0 | step 1" },
            new Step { Probe = ProbePolarity.Black, Target = Target.Wire, Wire = WireId.A, Expect = "Red=B Black=A | OL (probes swapped) | notes 0 | step 1" },
            new Step { Probe = ProbePolarity.Black, Target = Target.Wire, Wire = WireId.C, Expect = "Red=B Black=C | 700 | notes 0 | step 1" },
            new Step { Probe = ProbePolarity.Red, Target = Target.Wire, Wire = WireId.A, Expect = "Red=A Black=C | OL (still out of order) | notes 0 | step 1" },
            new Step { Probe = ProbePolarity.Black, Target = Target.Wire, Wire = WireId.B, Expect = "Red=A Black=B | 300 | notes 1 | step 2" },
            new Step { Probe = ProbePolarity.Black, Target = Target.Wire, Wire = WireId.C, Expect = "Red=A Black=C | 400 | notes 2 | complete" },
            new Step { Probe = ProbePolarity.Black, Target = Target.Wire, Wire = WireId.B, Expect = "Red=A Black=B | 300 | notes 2 | complete" },
            new Step { Probe = ProbePolarity.Black, Target = Target.Empty, Expect = "Red=A Black=None | OL | notes 2 | complete" },
        };

        private static ProbeDragController controller;
        private static SimulationBootstrap bootstrap;
        private static NotepadView notepad;
        private static MultimeterDisplayView display;
        private static Dictionary<ProbePolarity, ProbeView> probes;
        private static Dictionary<WireId, WireContactPoint> contacts;
        private static int stepIndex;
        private static int frame;
        private static int lastFrameCount;
        private static Vector2 from, to;
        private static Vector3 redBefore;

        [MenuItem("Tools/Motor Sim/Debug/Simulate Probe Drags (Play Mode)")]
        public static void Run()
        {
            if (!EditorApplication.isPlaying)
            {
                Debug.LogError("[DragSim] Enter Play mode first.");
                return;
            }

            controller = Object.FindFirstObjectByType<ProbeDragController>();
            if (controller == null)
            {
                Debug.LogError("[DragSim] No ProbeDragController in the scene.");
                return;
            }

            bootstrap = Object.FindFirstObjectByType<SimulationBootstrap>();
            notepad = Object.FindFirstObjectByType<NotepadView>();
            display = Object.FindFirstObjectByType<MultimeterDisplayView>();

            probes = new Dictionary<ProbePolarity, ProbeView>();
            foreach (ProbeView p in Object.FindObjectsByType<ProbeView>()) probes[p.Polarity] = p;
            contacts = new Dictionary<WireId, WireContactPoint>();
            foreach (WireContactPoint c in Object.FindObjectsByType<WireContactPoint>()) contacts[c.WireId] = c;

            // Keep the game ticking while the editor window is in the background (this Play
            // session only; the project setting is untouched).
            Application.runInBackground = true;

            stepIndex = 0;
            frame = -1;
            lastFrameCount = Time.frameCount;
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
            Debug.Log("[DragSim] Started");
        }

        private static void Tick()
        {
            if (!EditorApplication.isPlaying || controller == null)
            {
                EditorApplication.update -= Tick;
                return;
            }
            if (Time.frameCount == lastFrameCount) return; // one action per game frame
            lastFrameCount = Time.frameCount;

            Step step = Sequence[stepIndex];
            const int pointerId = 500;

            if (frame < 0)
            {
                Camera cam = Camera.main;
                ProbeView probe = probes[step.Probe];
                Vector3 grip = Vector3.Lerp(probe.TipPoint.position, probe.LeadAnchor.position, 0.6f);
                from = cam.WorldToScreenPoint(grip);
                if (step.Target == Target.Wire)
                {
                    Vector2 tip = cam.WorldToScreenPoint(contacts[step.Wire].SnapPosition);
                    to = tip - Vector2.up * controller.FingerOffsetPixels;
                }
                else
                {
                    to = new Vector2(Screen.width * 0.30f, Screen.height * 0.25f);
                }
                redBefore = probes[ProbePolarity.Red].transform.position;
                controller.HandlePointer(new PointerSample(pointerId, from, PointerEventKind.Down));
                frame = 0;
                return;
            }

            if (frame < DragFrames)
            {
                float t = Mathf.SmoothStep(0f, 1f, (frame + 1f) / DragFrames);
                controller.HandlePointer(new PointerSample(pointerId, Vector2.Lerp(from, to, t), PointerEventKind.Move));
                if (stepIndex == 0 && frame == DragFrames / 2) ModelPreviewRenderer.CaptureMain("Temp/DragSim_carrying.png");
            }
            else if (frame == DragFrames)
            {
                controller.HandlePointer(new PointerSample(pointerId, to, PointerEventKind.Up));
            }
            else if (frame >= DragFrames + MinSettleFrames
                     && ((!controller.IsBusy && (display == null || !display.IsSettling)) || frame >= DragFrames + MaxSettleFrames))
            {
                ProbeConnections c = controller.Connections;
                float redMoved = (probes[ProbePolarity.Red].transform.position - redBefore).magnitude;
                string reading = "n/a", progress = "n/a";
                if (bootstrap != null && bootstrap.Session != null)
                {
                    MeasurementSession session = bootstrap.Session;
                    reading = session.Reading.HasValue ? session.Reading.Ohms.ToString("0") : "OL";
                    progress = session.IsComplete ? "complete" : "step " + (session.CurrentStepIndex + 1);
                }
                int notes = notepad != null ? notepad.EntryCount : -1;
                Debug.Log($"[DragSim] step {stepIndex + 1}: {step.Probe} -> {(step.Target == Target.Wire ? "Wire " + step.Wire : "empty table")} " +
                          $"| now Red={c.Red} Black={c.Black} | {reading} (LCD \"{(display != null ? display.ShownText : "?")}\") | notes {notes} | {progress} " +
                          $"|| expected {step.Expect} | red moved {redMoved * 1000f:0.0} mm");
                ModelPreviewRenderer.CaptureMain($"Temp/DragSim_step{stepIndex + 1}.png");

                stepIndex++;
                frame = -1;
                if (stepIndex >= Sequence.Length)
                {
                    EditorApplication.update -= Tick;
                    Debug.Log("[DragSim] Finished");
                }
                return;
            }

            frame++;
        }
    }
}
