# Motor & Multimeter Simulation

An interactive Android simulation of a winding-resistance check on a three-wire motor. You switch a digital multimeter to Ω, drag the red and black probes onto the motor terminals by touch, record two readings in a notepad, and decide whether the motor passes or fails.

| | |
|---|---|
| Engine | Unity 6000.7.0f1, Universal Render Pipeline 17.7 |
| Platform | Android (IL2CPP, ARM64, Android 8.0 / API 26 and up) |
| Input | Touch (Input System, EnhancedTouch); mouse in the editor |
| Network | None: runs fully offline |
| Scene | `Assets/Scenes/MotorTest.unity` |

---

## The task

1. **Switch the meter on.** Tap the dial. The knob turns to the Ω range and the display shows `OL` (open circuit).
2. **Wire A + Wire B.** Put the red probe on Wire A and the black probe on Wire B. The meter settles on **300 Ω**, beeps, and the notepad records `Wire A + Wire B - 300 Ω`.
3. **Wire A + Wire C.** Keep red on A and move black to Wire C. The meter shows **400 Ω**, beeps, and a second line is added under the first.
4. **Decide.** PASS and FAIL appear. Select one (it is highlighted) and press SUBMIT.
5. **Result.** The card shows **Good Job!** or **Not Correct!**, the answer given, why the readings mean what they mean, the time taken and the number of wrong placements. The notepad and buttons stay on screen until SUBMIT.

RESTART runs the same procedure again, with the same readings and the same correct answer every time. RESET PROBES puts both probes back on the table. Probes can be picked up and repositioned at any point.

### Wrong placements

A wrong combination never shows a correct step reading. Each one plays an error tone, vibrates the phone and explains what the meter is reading:

| Placement | Meter | Why |
|---|---|---|
| Red B + black C | 700 Ω | Both windings in series (B → A → C). A real value, just not the pair asked for |
| Red B + black A | OL | Probes swapped |
| Red A + black C before step 2 is done | OL | Steps must be done in order |
| Both probes on one wire | 0.2 Ω | Contact resistance |
| A probe off the terminals | OL | No circuit |

---

## Opening and building

1. Clone the repository and open the folder with **Unity 6000.7.0f1**, with the Android Build Support module (OpenJDK, Android SDK & NDK) installed.
2. Open `Assets/Scenes/MotorTest.unity` and press Play. In the editor, the mouse drags the probes.
3. To build: **File → Build Profiles → Android → Build**. The output goes to `Builds/Android/`, which is ignored by git.

The lighting is already baked and committed (`Assets/Scenes/MotorTest/`), so there's no need to rebake before building.

---

## Project structure

```
Assets/
  Scenes/MotorTest.unity          the simulation scene (+ baked lighting data)
  Scripts/
    Core/                         plain C# rules, no UnityEngine reference
      MeasurementTypes.cs         wires, probes, meter readings, steps
      MeasurementSession.cs       measurement state machine and winding model
      AssessmentSession.cs        PASS / FAIL selection and submit
    Simulation/                   Unity views and input
      SimulationBootstrap.cs      composition root: task data, wiring, sounds, result report
      ProbeDragController.cs      touch picking, dragging, snapping, contact sensing
      ProbeView.cs                one probe's pose, lift and rest position
      WireContactPoint.cs         a motor terminal and its snap point
      MultimeterDisplayView.cs    LCD, settle animation, dial / power state
      HudView.cs                  instructions, notepad, PASS / FAIL / SUBMIT, result card
      HintRing.cs                 pulsing guidance ring
      CableMeshRenderer.cs        coiled test lead (rope simulation + tube mesh)
  Art/                            models, materials, textures, prefabs, room environment
  Audio/                          meter beep and error tone
  Settings/                       URP assets, lighting settings, post-processing profile
```

---

## How it works

### Logic separated from presentation
The rules live in `TechnicalAssessment.Core`, an assembly with no engine references. `MeasurementSession` takes the wire each probe is touching and raises events (`ReadingChanged`, `StepRecorded`, `PlacementRejected`, `Completed`). `AssessmentSession` handles the verdict. The Unity side (`TechnicalAssessment.Simulation`) only feeds probe contacts in and displays what the events say. `SimulationBootstrap` is the one place that connects them.

### Readings come from connections, never time
A reading is evaluated only when a probe's contact changes. A step is recorded the first time the correct pair is touched. No timers or scripted animations decide a value. The meter's short settle sweep and small noise are purely cosmetic, applied by the view to a value that has already been decided.

### Winding model
The two measurement steps double as the motor's windings: A–B = 300 Ω and A–C = 400 Ω. Any probe pair resolves against them:
- a winding pair reads its resistance;
- two windings joined by a shared wire read in series (B–C = 700 Ω);
- the same wire reads the contact resistance;
- no path reads `OL`.

### Touch interaction
- **Fingers:** each probe follows its own finger ID, so both can be dragged at once.
- **Picking:** screen-space picking uses a DPI-aware tolerance. While dragging, the probe is held slightly above the finger so the tip stays visible.
- **Snapping:** near a terminal the tip snaps onto it. A small sensor sphere at the tip confirms which terminal is actually touched.
- **Dial tap:** a tap on the dial takes priority over grabbing a probe.
- **Obstacles:** probes ride over the meter and the motor's upper parts instead of passing through them.

### Guidance
Pulsing rings show what to do next:
- the dial while the meter is off;
- then a red ring on the red probe's terminal and a dark ring on the black probe's terminal, each hidden once that probe is in place.

### Test leads
Each lead is a fixed-length rope (Verlet integration) drawn as a coiled cord:
- gravity pulls it onto the table, and friction holds the slack in place;
- it drapes over the motor housing and stays out of the meter body and the probes;
- it has a rigid plug boot at the jack and a strain relief at the probe;
- the coil's turns spread out as the lead is stretched.

It simulates only while an end is moving.

### Code conventions
- Private `[SerializeField]` fields only.
- Every event subscription is made in `OnEnable` and removed in `OnDisable`.
- No per-frame garbage allocations: cached buffers, non-allocating physics queries, `MaterialPropertyBlock`s, and text rebuilt only when the value changes.

---

## Mobile optimisation

| Area | Approach |
|---|---|
| Frame rate | 60 fps target, vSync off, screen kept awake. Physics step 1/30 s (only the probe queries use it) |
| Lighting | Baked GI from a subtractive mixed key light plus a bake-only fill. Baked ambient occlusion, light probes for moving objects, a baked reflection probe. The only realtime work is one soft shadow map (2048 px, 1.2 m, one cascade) |
| Shaders | Room on URP Baked Lit / Simple Lit. Lit only on the motor, meter and probes |
| Geometry | Room decimated to about 139k triangles, static batching |
| Textures | Base colour only, ASTC 8×8, capped at 1024 / 512 / 256 px |
| Post | One volume with a light colour grade and vignette in URP's single post pass. No bloom or SSAO |
| Audio | Mono ADPCM clips |
| Build | IL2CPP, ARM64 only, high managed code stripping |

---

## Testing

- Unity 6000.7.0f1 Play Mode. A play-mode harness drove the real touch-input path through:
  - the dial tap;
  - every wrong-placement case (wrong pair, swapped probes, out of order, probe lifted off);
  - both correct steps, which give 300 Ω and 400 Ω and add the notepad lines;
  - re-touching after completion.
- The verdict flow was checked: PASS → SUBMIT gives "Good Job!", FAIL → SUBMIT gives "Not Correct!", and RESTART returns to step 1 with the meter off.
- Android release build (IL2CPP, ARM64) produced from the Android build profile.

---

## Packages and assets

- Unity packages: Universal RP, Input System, uGUI, TextMeshPro. No third-party code packages.
- Room environment adapted from the exercise files of the course *Realtime Architecture with Blender* (Udemy).
