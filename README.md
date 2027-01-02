# CoreZero

VR zero-G tower defense for Meta Quest 3 and PCVR. Unity **6000.3.25f1**, URP, OpenXR.

## Status

The game builds for Quest and Windows and plays through in automated tests. **It has not been run on a headset**: comfort, controller feel, stereo rendering, frame rate and balance are untested.

- **Phases 0-1 (XR, zero-G movement):** in.
- **Tower defence:** a 120 x 90 x 240 m orbital hangar under glass, over a deep pit, with a ringed planet outside, paths drawn before every round, 126 weapons (14 frames by 9 cores), 126 enemies (14 bodies by 9 traits), 4 bosses, 123 upgrades, 14 augments, 20 rounds or endless. Design in `PIVOT.md`, full list in `CONTENT.md`.
- **Hands-on building:** weapons bolt to obstacle faces, parts are wired by colour, nanoshields bend the enemy route, C4 removes a weapon, a core from the shelf can be swapped into a weapon that stands.
- **Arsenal:** pulse pistol, kinetic rifle, arc rail-carbine, plasma scattergun, a blade that returns shots, a tether in the empty hand, EMP mines. All guns and weapon frames are rows in `Runtime/Game/Registry.cs`.
- **Combinations:** SHATTER (frozen, then a Repeater with the plain core, a Rail Lance, the rifle or the rail-carbine), OVERLOAD (electrified by shock, Tesla or EMP, then a hot Laser), CRUSH (held in a Stasis Well, then shrapnel, flak or scattergun).
- **Runs:** the launch screen sets mode, difficulty and reactor class; the best wave and score of each mode and difficulty are kept. Three augment cards after every third round, a boss every fifth, the power fails on some, and a deck key purges the lower bay.
- **Phase 4 (visuals, audio):** free downloaded models for hands, guns, turrets and drones, a station built to references, CC0 metal surfaces; HDR emissives with bloom; real lights from the reactor, blade and shelves; fog; recorded sounds by Kenney (CC0).
- **Interface:** flux and round on a display that turns about your left wrist to face you; title, pause, settings, controls and results menus; picture cards and terminal screens after Echo VR. Font: Rajdhani (SIL OFL, licence in `Assets/CoreZero/Resources/Fonts`).
- **Phase 5 (co-op):** not started.

## Controls

| Action | Input |
| --- | --- |
| Grab and push off walls, core, obstacles | Grip |
| Wrist thruster (empty hand) | X / A (hold) |
| Boost toward where you look (3 s recharge) | Y / B |
| Brake | Click both thumbsticks |
| Snap turn 30 degrees | Right thumbstick |
| Read about anything on a bench | Point or reach at it; the bench's screen describes it |
| Buy: weapon, part, nanoshield, C4, EMP mine, gun | Grip it, or point at the screen's button and pull the trigger (hold to carry) |
| Mount a weapon or lock a nanoshield | Let go at an obstacle face / where you want the wall |
| Swap a weapon's core | Grip a core on the shelf, carry it to the weapon, let go |
| Fit a part; plug or unplug its wire; pull it back out | Grip and carry the part or plug |
| Change who a weapon shoots (first, last, strongest, closest) | Grip its knob and twist your wrist |
| Draw the sidearm (right hip), saber (left hip) or your long gun (right shoulder; choose it at the bench) | Grip at the holster |
| Fire a gun, light the saber | Trigger |
| Pistol shield breaker; rail shot | Hold the trigger to charge, let go |
| Cool the rifle quickly | Point the muzzle up |
| Rack the scattergun | Grip the pump with the other hand, pull back and push home; or flick the gun |
| Send a shot back; throw a blade wave | Swing the lit saber through shots; once its amber gauge is full, swing hard |
| Catch and throw small drones and shots; pull in flux | Empty hand: hold the trigger, let go to throw |
| Shove what is close | Empty hand: tap the trigger |
| Overclock every weapon for 8 s (then 4 s slow) | The dial key on the deck, in a fight |
| Purge the lower bay with coolant (70 s to refill) | The steam key on the deck, in a fight |
| Choose an augment | Touch its card, or point and pull the trigger |
| Haul a shield-bearer's field aside (3 s) | Empty hand: pull or shove it |
| Shoot down, bat back or throw back an artillery bomb | Gun, lit saber, or empty hand |
| Start the round; set off C4 | Press the button / detonator by the benches |
| Overdrive a weapon, mend the core or crack armour | Throw an Energy Cell at it |
| Repair a weapon, rip a Leech off | Grip it |
| Pause menu | Left menu button (or hold the left stick down) |
| Use a menu | Point and pull the trigger |

## Run

Open `Assets/CoreZero/Scenes/Arena.unity` and press Play with a headset linked, or use **CoreZero > Build Quest APK** / **Build PCVR (Windows)**.
`ZeroGGym.unity` is the movement-only test scene.

Both scenes are generated (`ArenaBuilder.cs`, `GymBuilder.cs`; **CoreZero > Rebuild ...**), so put layout changes there.
Hands, guns, turrets and drones are other people's work: **credits and licences are in `Assets/external/CREDITS.md`**. To swap one, see `Assets/raw/README.md`.
`ArtSource/fetch_models.py`, `fetch_assets.py` and `fetch_surfaces.py` download them, `process_assets.py` (run in Blender) fits them to the game.
The station itself comes from `ArtSource/build_models.py`; `ArtSource/REFERENCES.md` records the reference behind each asset.

Tests: Window > General > Test Runner > EditMode.

## Where this differs from the design plan

- The simulation runs in one `Update` loop with analytic collision, not Rigidbodies, so a gripped surface cannot jitter against the camera.
- Input uses the Input System directly, not the XR Interaction Toolkit.
- The station and the simpler models carry their materials in vertex colours over shared tiling surfaces, to keep draw calls low; guns, gloves and the larger drones have full texture sets.
- Sounds are 30 recordings, some used for two effects at different pitches, with Unity's 3D panning and no HRTF. Nobody has checked them by ear yet.
- The Architect class gives flux and cheaper weapons, not extra slots: the game has no limit on weapons to extend.
- Vampiric Edge mends the reactor itself, as it has no separate shield. Text is TextMeshPro's SDF, not MSDF.
- Energy Cells restore the reactor directly; there are no separate shield pylons.
- Simplified: enemy and effect views are pooled, but the combat loop is not allocation-free, and enemy steering is not Burst-jobified.
- Not built: co-op, 6-DOF pitch/roll option, bulkhead shutters. Haptics are in, but nobody has felt them yet. Reactor, blade and shelf lights, shadows, SSAO and bloom are PCVR only; Quest uses baked occlusion and applies the filmic curve in the shader.
