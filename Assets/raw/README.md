# Dropping in better models

Drop downloads into the folders below as `.glb` or `.fbx`, textures included. Nothing in `Assets/raw/` ships or is committed;
it is the inbox. Each model is then cleaned in Blender and saved to `Assets/CoreZero/Art/Hero/` under the **slot name**,
and `CoreZero > Rebuild Defense Arena` puts it in the game. No code changes.

| File in `Art/Hero/` | What it is |
| --- | --- |
| `Name.fbx` (or `.prefab`) | The model. Unity does not read `.glb` by itself, so those are converted in Blender |
| `Name_BaseColor`, `Name_Normal` (OpenGL, +Y) | Colour and normal |
| `Name_ORM` | Red occlusion, green roughness, blue metallic, as glTF packs them |
| `Name_Emission` | Only the parts that glow. Recoloured by weapon core or enemy trait |

A model with several materials uses `Name_Material_BaseColor` and so on. Skinned meshes work but are shown in one fixed pose. Textures may be `.png` or `.jpg`.

Every slot is filled today (`Assets/external/CREDITS.md` says by whose model). A file with the same slot name replaces it.

## Slots

Every model: **+Z forward, +Y up** in Unity (-Y forward, +Z up in Blender), scale 1. Nothing is resized on the way in, so match
the sizes (width x height x length, metres).

| Slot name | Socket it fills | Size | Origin | Triangles |
| --- | --- | --- | --- | --- |
| `GloveLeft`, `GloveRight`, and the same with `Sidearm`, `Rifle`, `Rail`, `Scattergun` or `Saber` added for the hand closed round that tool | `HandMeshSocket` | 0.12 x 0.10 x 0.19 | The point that holds a tool, fingers forward | 5k |
| `Sidearm` | `WeaponMeshSocket` | 0.03 x 0.16 x 0.21 | Middle of the grip | 7k |
| `Rifle`, `RailCarbine`, `Scattergun` | `WeaponMeshSocket` | 0.06 to 0.12 x 0.18 to 0.29 x 0.55 to 0.75 | Middle of the grip; keep the back within 7 cm of it, or it meets the forearm | 12k |
| `Saber` (hilt only) | `WeaponMeshSocket` | 0.05 x 0.05 x 0.27 | Middle of the grip, blade end forward | 1.5k |
| `Repeater`, `RailLance`, `Laser`, `Mortar` | `TurretHeadSocket` | 1.2 to 2.0 long, under 0.38 wide between the yoke arms | The tilt axle | 9k |
| `Missile`, `Flak` | `TurretHeadSocket` | 1.0 x 0.5 x 0.6 | The tilt axle | 4k |
| `ArcPylon`, `Siphon`, `Aegis`, `MineLayer`, `Pulse`, `DroneBay`, `Stasis`, `NaniteBay` | `TurretHeadSocket` | About 1 across | Middle of the foot | 2k |
| `Generator` | Six power units on the walls of the reactor's niche | 1.5 x 0.72 x 0.75 | On the wall, under its middle; long side across | 6k |
| `TurretFoot` | Under every aimed gun | 0.96 x 0.15 x 0.92 | Middle of the foot | 2k |
| `Warden`, `Breacher`, `Carrier` | `DroneMeshSocket` | 1.35, 2.1 and 2.4 at their longest | Centre of mass | 5k to 7k |
| `Artillery`, `Bruiser` | `DroneMeshSocket` | 1.5 and 1.7 | Centre of mass | 3k to 5k |
| `BossHull`, `BossTank` | `DroneMeshSocket` | 3.3 x 3.5 x 5.2 and 3.0 x 2.6 x 5.0 | Middle; the pods sit 2.3 to 2.5 to each side | 2k to 12k |
| `BossPod` | `DroneMeshSocket` | 1 x 1 x 2, bell to the back | Middle | 3k |
| The other nine drones | `DroneMeshSocket` | 0.8 to 1.6 | Centre of mass | 1k to 4k |

A hand needs two empties as children, `WristAt` (middle of the cuff) and `WristFront` (10 cm further towards the fingers): the wrist
display hangs there. A `Scattergun` needs its pump as a separate child named `Pump`; the `Rifle`'s reticle hangs 0.198 above its grip. A `Breacher` needs its front plates as a separate child named `Shield`. `GripPivot` turns a gun in the hand.
`MuzzlePoint` is found by itself: the part that reaches furthest forward.

## Worth fetching by hand

These need a free account, so they could not be downloaded automatically. Save them here, then clean them up as above.

| Save as | Would replace | Page |
| --- | --- | --- |
| `Assets/raw/turrets/railgun_turret.glb` | `RailLance`, a hand-held gun on a yoke today | [Railgun Turret](https://sketchfab.com/3d-models/none-1b079166156d406d87ee710bbc6a0233), CC BY, 24k triangles |
| `Assets/raw/turrets/scifi_turret_3.glb` | `Repeater` | [Sci-fi Turret 3](https://sketchfab.com/3d-models/none-28fb90b851b5454589f5170b08c8c66d), CC BY |
| `Assets/raw/drones/camera_drone.glb` | `Swarmer` | [Sci-Fi Camera Drone](https://sketchfab.com/3d-models/none-3dbf07385d1b471a96dce6de6cba97d6), CC BY |
| `Assets/raw/environment/reactor_core.glb` | The reactor (wired in by hand) | [Sci-Fi Reactor Core](https://sketchfab.com/3d-models/none-a996292bc068406590b4ddd045f7bd19), CC BY, 31k triangles |
| `Assets/raw/turrets/ring_gimbal.glb` | The gimbal ring (`TurretMount`, built in code; wired in by hand) | No good free one found. Any ring or cradle mount under CC0 or CC BY, 0.52 m clear inside, axle 0.72 m above its base |
| `Assets/raw/drones/scifi_essentials.zip` | `Phantom`, `Mender`, `Splitter` | [Quaternius Sci-Fi Essentials Kit](https://quaternius.com/packs/scifiessentialskit.html), CC0 |

Check the licence on the page before downloading, and add a line to `Assets/external/CREDITS.md`.
