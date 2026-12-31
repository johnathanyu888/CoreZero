# CoreZero

VR zero-G tower defense for Meta Quest 3 and PCVR. Unity **6000.3.25f1**, URP, OpenXR.

## Status

The game builds for Quest and Windows and plays through in automated tests. **It has not been run on a headset**: comfort, controller feel, stereo rendering, frame rate and balance are untested.

- **Phases 0-1 (XR, zero-G movement):** in.
- **Tower defence:** a 24 x 18 x 60 m arena with obstacles, paths drawn before every round, 108 weapons, 108 enemies, 111 upgrades, 20 rounds. Design in `PIVOT.md`, full list in `CONTENT.md`.
- **Hands-on building:** weapons bolt to obstacle faces, parts are wired by colour, nanoshields bend the enemy route, C4 removes a weapon, player guns and a lightsaber.
- **Phase 4 (visuals, audio):** reference-based models, baked occlusion, two-tone station lighting with shot and explosion lights, synthesised sound.
- **Interface:** title, pause, settings, controls and results menus; picture cards and terminal screens after Echo VR. Font: Share Tech Mono (SIL OFL, licences in `Assets/CoreZero/Resources/Fonts`).
- **Phase 5 (co-op):** not started.

## Controls

| Action | Input |
| --- | --- |
| Grab and push off walls, core, obstacles | Grip |
| Wrist thruster (empty hand) | X / A (hold) |
| Boost toward where you look (3 s recharge) | Y / B |
| Brake | Click both thumbsticks |
| Snap turn 30 degrees | Right thumbstick |
| Buy from the shop bench: weapon, core, part, nanoshield, C4, gun | Grip on it, carry or throw it |
| Mount a weapon or lock a nanoshield | Let go at an obstacle face / where you want the wall |
| Fit a part; plug or unplug its wire; pull it back out | Grip and carry the part or plug |
| Change who a weapon shoots (first, last, strongest, closest) | Grip its knob and twist your wrist |
| Draw the sidearm (right hip), saber (left hip) or scattergun (right shoulder) | Grip at the holster |
| Fire a gun, light the saber | Trigger |
| Start the round; set off C4 | Press the button / detonator by the benches |
| Overdrive a weapon, mend the core or crack armour | Throw an Energy Cell at it |
| Repair a weapon, rip a Leech off | Grip it |
| Pause menu | Left menu button (or hold the left stick down) |
| Use a menu | Point and pull the trigger |

## Run

Open `Assets/CoreZero/Scenes/Arena.unity` and press Play with a headset linked, or use **CoreZero > Build Quest APK** / **Build PCVR (Windows)**.
`ZeroGGym.unity` is the movement-only test scene.

Both scenes are generated (`ArenaBuilder.cs`, `GymBuilder.cs`; **CoreZero > Rebuild ...**), so put layout changes there.
Models come from `ArtSource/build_models.py`; `ArtSource/REFERENCES.md` records the reference behind each asset.

Tests: Window > General > Test Runner > EditMode.

## Where this differs from the design plan

- The simulation runs in one `Update` loop with analytic collision, not Rigidbodies, so a gripped surface cannot jitter against the camera.
- Input uses the Input System directly, not the XR Interaction Toolkit.
- Materials are baked into vertex colours instead of ORM texture maps, to keep draw calls low (about 44 in the editor, mono).
- Sound is synthesised and uses Unity's 3D panning, without HRTF. It has not been checked by ear.
- Energy Cells restore the reactor directly; there are no separate shield pylons.
- Simplified: enemy and effect views are pooled, but the combat loop is not allocation-free, and enemy steering is not Burst-jobified.
- Not built: co-op, 6-DOF pitch/roll option, bulkhead shutters, haptics, reflection probes (reflections are computed in the shader), trim-sheet/ORM and detail-normal textures.
