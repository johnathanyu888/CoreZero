# Expansion plan

Built and committed in stages; each stage passes the tests before the next starts.

## 1. Look (one shader, `Hull.shader`)

- **PBR:** GGX specular, Smith visibility, Schlick Fresnel.
- **Depth:** a generated tiling texture set (normal, height, roughness, cavity) for painted plate,
  brushed steel, tread plate and rubber, applied triplanar (the meshes have no texture UVs).
  Close-range parallax from the height map.
- **Procedural noise:** the textures are generated from periodic noise (no downloads); live noise
  drives lamp flicker and the reactor's surface.
- **Emissive reflections:** a cubemap of the arena, lamps included, baked at build time and sampled
  by roughness. The live reactor and shot lights stay analytic so they follow alarm colours.
- **Dynamic light:** 8 prioritised short-lived lights (was 4), reactor pulse, alarm beacons.
- Not doing: real-time shadow maps (Quest cost).

## 2. Content (data-driven; combinations, not 300 hand-made units)

| What | How many | Made of |
|---|---|---|
| Towers | 108 | 12 frames (behaviour + silhouette) x 9 cores (on-hit effect + colour) |
| Enemies | 108 | 12 bodies (behaviour + silhouette) x 9 traits (rule + colour/plating) |
| Upgrades | 111 | draft cards: 12 frames x 6, 9 cores x 3, 12 general |

MK II / MK III levels stay and are not counted.

**Frames:** Repeater, Arc, Rail, Aegis, Siphon (existing), Mortar (lobbed blast), Laser (ramping
beam), Missile (homing salvo), Flak (close cone), Mine Layer, Pulse (nova around itself),
Drone Bay.

**Cores:** Kinetic (+damage), Incendiary (burn), Cryo (slow), Shock (stun), Corrosive (strips
armour and shields), Void (drags back), Plasma (splash), Photon (sees cloaked, ignores front
plates), Salvage (more flux).

**Bodies:** Swarmer, Leech, Breacher, Disruptor, Hijacker (existing), Dart (dodges), Splitter,
Carrier (launches swarmers), Mender (heals), Bomber (rams turrets), Warden (shields others),
Phantom (cloaks).

**Traits:** Standard, Armoured, Shielded, Swift, Regenerating, Volatile, Fireproof, Coldproof,
Grounded (immune to stun and drag).

**Waves:** 20 (was 12), generated from the seed with a threat budget, at most five kinds each,
new bodies and traits gated by wave. The wrist preview reads the same list that spawns.

## 3. VR interface

Left-stick palette: 12 frames on two arcs, 9 core orbs above. Touch an orb to choose the core,
then grab a frame and throw. Drafts keep three cards and only offer upgrades for towers you own.

## 4. References

Turret silhouettes: CGTrader "Tower Defence Sci-Fi Turrets Collection" preview sheet (dishes,
squat mortars, twin guns, missile boxes, rails, coil spires). Enemy silhouettes: CGTrader
"Sci-Fi Combat Drones Pack" preview (rotor discs, spiked star, eye sphere, gunship). Shapes
only; every model is our own. Materials and palette: the Lone Echo interiors already logged in
`ArtSource/REFERENCES.md`.

## 5. Checks

At least 100 of each with unique names; every tower affects something; every enemy can spawn
and be killed; every upgrade changes a number; preview matches spawns; same seed, same run;
bot matches across seeds; captures; both builds. Headset feel and Quest frame rate stay untested.
