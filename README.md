# Motor & Multimeter Simulation

Android simulation of a resistance check on a three-wire motor. Switch the multimeter to Ω, drag the red and black probes onto the motor wires, record the readings and decide PASS or FAIL.

- **Unity:** 6000.7.0f1 (URP)
- **Platform:** Android, works offline
- **Scene:** `Assets/Scenes/MotorTest.unity`

## How it works

1. Tap the meter dial to switch it to Ω.
2. Red probe on Wire A, black on Wire B: the meter reads **300 Ω**, beeps and logs it in the notepad.
3. Move black to Wire C: the meter reads **400 Ω** and logs a second line.
4. Choose PASS or FAIL, then SUBMIT. The result shows **Good Job!** or **Not Correct!**

Wrong combinations never show the correct reading. Probes can be repositioned at any time, and RESTART runs the same test again.

## Build

Open the project in Unity 6000.7.0f1 with Android Build Support, then **File → Build Profiles → Android → Build**.

## Code

- `Assets/Scripts/Core`: measurement and assessment rules (plain C#)
- `Assets/Scripts/Simulation`: touch input, probes, meter display and UI

## Packages

Universal RP, Input System, uGUI, TextMeshPro. The room environment is adapted from the *Realtime Architecture with Blender* course files.
