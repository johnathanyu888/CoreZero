# CoreZero

VR zero-G tower defense for Meta Quest 3 and PCVR. Unity **6000.3.25f1**, URP, OpenXR.

## Status

The game builds for Quest and Windows and plays through in automated tests. **It has not been run on a headset**: comfort, controller feel, stereo rendering, frame rate and balance are untested.

- **Phases 0-1 (XR, zero-G movement):** in.
- **Phases 2-3 (tower defense):** reactor, three shifting rings, five turrets, five enemy types, Energy Cells, Flux, override levers, 12 waves and upgrade cards are in.
- **Phase 4 (visuals, audio):** reference-based models, baked occlusion, two-tone station lighting with shot and explosion lights, synthesised sound.
- **Interface:** title, pause, settings, controls and results menus; picture cards and terminal screens after Echo VR. Font: Share Tech Mono (SIL OFL, licences in `Assets/CoreZero/Resources/Fonts`).
- **Phase 5 (co-op):** not started.

## Controls

| Action | Input |
| --- | --- |
| Grab and push off walls, core, rings | Grip |
| Wrist thruster (empty hand) | X / A (hold) |
| Boost toward where you look (3 s recharge) | Y / B |
| Brake | Click both thumbsticks |
| Snap turn 30 degrees | Right thumbstick |
| Palm blaster; point at a damaged turret to repair it | Trigger |
| Build: open the palette, grab a pod with the right hand, throw it at a ring socket | Left stick up, then Grip |
| Overdrive a turret, mend the core or crack armour | Throw an Energy Cell at it |
| Pull a Leech off a turret; pull a lever to brake a ring or start the next wave; take an upgrade card | Grip |
| Pause menu | Left menu button (or hold the left stick down) |
| Use a menu | Point and pull the trigger |

## Run

Open `Assets/CoreZero/Scenes/Arena.unity` and press Play with a headset linked, or use **CoreZero > Build Quest APK** / **Build PCVR (Windows)**.
`ZeroGGym.unity` is the movement-only test scene.

Both scenes are generated (`ArenaBuilder.cs`, `GymBuilder.cs`; **CoreZero > Rebuild ...**), so put layout changes there.
Models come from `ArtSource/build_models.py`; `ArtSource/REFERENCES.md` records the reference behind each asset.

Tests: Window > General > Test Runner > EditMode.

## Where this differs from the design plan

- The simulation runs in one `Update` loop with analytic collision, not Rigidbodies, so a gripped ring cannot jitter against the camera.
- Input uses the Input System directly, not the XR Interaction Toolkit.
- Materials are baked into vertex colours instead of ORM texture maps, to keep draw calls low (about 120 in the editor, mono).
- Sound is synthesised and uses Unity's 3D panning, without HRTF. It has not been checked by ear.
- Energy Cells restore the reactor directly; there are no separate shield pylons.
- Simplified: enemy and effect views are pooled, but the combat loop is not allocation-free, and enemy steering is not Burst-jobified.
- Not built: co-op, 6-DOF pitch/roll option, bulkhead shutters, haptics, turret low-health alarm, reflection probes (reflections are computed in the shader), trim-sheet/ORM and detail-normal textures.
