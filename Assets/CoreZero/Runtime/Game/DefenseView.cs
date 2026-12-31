using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace CoreZero
{
    /// <summary>Everything visible that follows the simulation. Holds no game state of its own.</summary>
    public class DefenseView : MonoBehaviour
    {
        [Header("Templates (inactive scene objects)")]
        public GameObject[] turretModels; // indexed by TurretKind
        public GameObject bandModel, droneModel, mineModel;
        public GameObject[] enemyModels;  // indexed by EnemyKind
        public GameObject[] partModels;   // indexed by Slot
        public GameObject fluxModel, shieldModel, chargeModel, plugModel, knobModel;
        public GameObject sidearmModel, scattergunModel, saberModel;
        public GameObject reactor;
        public Material glow, soft;
        public Transform leftHand, head;

        static readonly int TintId = Shader.PropertyToID("_Tint"), DamageId = Shader.PropertyToID("_Damage");
        MaterialPropertyBlock block;
        readonly Dictionary<GameObject, (Color, int)> looks = new Dictionary<GameObject, (Color, int)>();
        readonly object[] droneKeys = new object[256];
        readonly Core[] droneCores = new Core[256];

        static readonly Color Cyan = new Color(0.35f, 0.86f, 0.9f), Amber = new Color(1f, 0.55f, 0.05f),
            Crimson = new Color(1f, 0.1f, 0.2f), Gold = new Color(1f, 0.75f, 0.15f), Violet = new Color(0.55f, 0.4f, 1f),
            White = new Color(0.9f, 0.96f, 1f), Spark = new Color(1f, 0.62f, 0.2f);
        static readonly int CoreColour = Shader.PropertyToID("_CoreColor");

        class Effect { public LineRenderer Line; public float Life, Max; public Color Colour; public float Tail; }

        /// <summary>The bits hung round one weapon: parts, wires, selector and any charge.</summary>
        class Fittings
        {
            public Transform Root;
            public readonly GameObject[] Parts = new GameObject[6];
            public readonly Part[] Shown = new Part[6];
            public readonly LineRenderer[] Wires = new LineRenderer[6], Sockets = new LineRenderer[6];
            public readonly GameObject[] Plugs = new GameObject[6];
            public GameObject Knob, Charge;
            public TextMeshPro Aim;
        }

        Defense defense;
        Sim sim;
        readonly Dictionary<object, GameObject> live = new Dictionary<object, GameObject>();
        readonly Dictionary<GameObject, Stack<GameObject>> pool = new Dictionary<GameObject, Stack<GameObject>>();
        readonly Dictionary<GameObject, GameObject> templateOf = new Dictionary<GameObject, GameObject>();
        readonly HashSet<object> seen = new HashSet<object>();
        readonly List<object> stale = new List<object>();
        readonly Dictionary<Turret, Fittings> fittings = new Dictionary<Turret, Fittings>();
        readonly List<Turret> gone = new List<Turret>();
        readonly Dictionary<Shield, Surface> walls = new Dictionary<Shield, Surface>();
        readonly Dictionary<Part, GameObject> carried = new Dictionary<Part, GameObject>();
        readonly List<Effect> effects = new List<Effect>();
        readonly List<LineRenderer> shots = new List<LineRenderer>(), paths = new List<LineRenderer>(), pulses = new List<LineRenderer>();
        readonly Dictionary<object, float> born = new Dictionary<object, float>();
        static readonly int FxPositions = Shader.PropertyToID("_FxPos"), FxColours = Shader.PropertyToID("_FxColor"), Alarm = Shader.PropertyToID("_Alarm");
        const int LightCount = 8; // matches Hull.shader
        readonly Vector4[] lightAt = new Vector4[LightCount], lightColour = new Vector4[LightCount], lightShown = new Vector4[LightCount];
        readonly float[] lightLife = new float[LightCount];
        ParticleSystem halo;
        readonly ParticleSystem.Particle[] haloParticle = new ParticleSystem.Particle[1];
        ParticleSystem sparks;
        GameAudio sound;
        GameObject sidearm, scattergun, saber;
        LineRenderer blade, charge, ghost;
        Transform watch;
        TextMeshPro watchText;
        (int, int) shownWatch;
        int shownPaths = -1;
        float hurt, combatAge;

        public void Initialise(Defense owner)
        {
            defense = owner;
            sim = owner.Sim;

            sparks = BuildSparks();
            BuildAtmosphere();
            sound = new GameAudio(transform);

            sidearm = Spawn(sidearmModel);
            scattergun = Spawn(scattergunModel);
            saber = Spawn(saberModel);
            blade = Draw.Line(transform, glow, 0.035f);
            charge = Draw.Line(transform, glow, 0.008f);
            ghost = Draw.Circle(transform, glow, 0.6f, 0.04f, Cyan, Quaternion.identity, 32);
            ghost.useWorldSpace = false;
            blade.enabled = charge.enabled = ghost.enabled = false;

            // A wrist watch is the only thing worn: what you have to spend and which round is next.
            watch = Ui.Node("Watch", transform);
            Ui.Box(watch, 0f, 0f, 0.085f, 0.05f, 0.008f, Ui.Screen, 4);
            watchText = Ui.Text(watch, "", 0.0125f, 0f, 0f, Ui.TealBright, width: 0.1f);

            defense.Shop.Build(this);
        }

        GameObject Spawn(GameObject template)
        {
            var go = Instantiate(template, transform);
            go.SetActive(true);
            return go;
        }

        ParticleSystem BuildSparks()
        {
            var go = new GameObject("Sparks");
            go.transform.SetParent(transform, false);
            var system = go.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = system.main;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.7f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(3f, 11f);
            main.startSize = 0.05f;
            main.maxParticles = 1500;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = system.emission;
            emission.enabled = false;
            var shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.05f;
            var colour = system.colorOverLifetime;
            colour.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.97f, 0.85f), 0f), new GradientColorKey(Spark, 0.4f), new GradientColorKey(new Color(0.8f, 0.2f, 0f), 1f) },
                             new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            colour.color = gradient;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = soft;
            renderer.renderMode = ParticleSystemRenderMode.Stretch; // thin radial streaks
            renderer.velocityScale = 0.06f;
            renderer.lengthScale = 2f;
            system.Play();
            return system;
        }

        /// <summary>Drifting motes (depth and speed cues) and a soft haze round the reactor; no post effects needed.</summary>
        void BuildAtmosphere()
        {
            ParticleSystem Still(string name, int count)
            {
                var go = new GameObject(name);
                go.transform.SetParent(transform, false);
                var system = go.AddComponent<ParticleSystem>();
                system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = system.main;
                main.playOnAwake = false;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.maxParticles = count;
                main.startSpeed = 0f;
                var emission = system.emission;
                emission.enabled = false;
                var renderer = go.GetComponent<ParticleSystemRenderer>();
                renderer.sharedMaterial = soft;
                renderer.maxParticleSize = 3f; // the halo must not be clamped when close
                return system;
            }

            var motes = Still("Motes", 120);
            var random = new System.Random(11);
            var particles = new ParticleSystem.Particle[120];
            for (int i = 0; i < particles.Length; i++)
            {
                float Next() => (float)random.NextDouble() * 2f - 1f;
                particles[i].position = Layout.Center + Vector3.Scale(new Vector3(Next(), Next(), Next()), Layout.Half * 0.95f);
                particles[i].velocity = new Vector3(Next(), Next(), Next()) * 0.08f;
                particles[i].startSize = 0.025f + 0.04f * (float)random.NextDouble();
                particles[i].startColor = new Color(0.6f, 0.85f, 1f, 0.3f);
                particles[i].remainingLifetime = particles[i].startLifetime = 36000f;
            }
            motes.SetParticles(particles, particles.Length);
            motes.Play();
            halo = Still("Core Halo", 1);
            Halo(Cyan);
        }

        void Halo(Color colour)
        {
            haloParticle[0].startSize = 6.5f;
            haloParticle[0].startColor = new Color(colour.r, colour.g, colour.b, 0.14f);
            haloParticle[0].remainingLifetime = haloParticle[0].startLifetime = 100f;
            halo.SetParticles(haloParticle, 1);
        }

        void Flash(Vector3 at, Color colour, float reach, float seconds)
        {
            // A free slot, else the faintest light, and never to make room for a smaller one.
            int slot = 0;
            float weakest = float.MaxValue;
            for (int i = 0; i < LightCount; i++)
            {
                float weight = lightLife[i] <= 0f ? 0f : lightAt[i].w * lightLife[i];
                if (weight < weakest) { weakest = weight; slot = i; }
            }
            if (weakest > reach * seconds) return;
            lightAt[slot] = new Vector4(at.x, at.y, at.z, reach);
            lightColour[slot] = (Vector4)colour.linear;
            lightLife[slot] = seconds;
        }

        void Lights(float dt)
        {
            for (int i = 0; i < LightCount; i++)
            {
                lightLife[i] = Mathf.Max(0f, lightLife[i] - dt);
                lightShown[i] = lightColour[i] * (lightLife[i] * 12f > 3f ? 3f : lightLife[i] * 12f);
            }
            Shader.SetGlobalVectorArray(FxPositions, lightAt);
            Shader.SetGlobalVectorArray(FxColours, lightShown);
        }

        public GameObject ModelOf(object thing) => live.TryGetValue(thing, out var go) ? go : null;

        public void Render(float dt)
        {
            seen.Clear();
            Turrets(dt);
            Enemies(dt);
            Loose();
            foreach (var pair in live) if (!seen.Contains(pair.Key)) stale.Add(pair.Key);
            foreach (var key in stale) Release(key);
            stale.Clear();

            Shields();
            Tools();
            Events();
            Effects(dt);
            Lights(dt);
            Projectiles();
            Paths(dt);
            Ghost();
            CoreLight(dt);
            Watch();
            defense.Shop.Refresh(this);
        }

        GameObject Get(object key, GameObject template)
        {
            seen.Add(key);
            if (live.TryGetValue(key, out var existing)) return existing;
            if (!pool.TryGetValue(template, out var stack)) pool[template] = stack = new Stack<GameObject>();
            var go = stack.Count > 0 ? stack.Pop() : Instantiate(template, transform);
            templateOf[go] = template;
            go.SetActive(true);
            live[key] = go;
            return go;
        }

        void Release(object key)
        {
            var go = live[key];
            go.SetActive(false);
            pool[templateOf[go]].Push(go);
            born.Remove(key);
            live.Remove(key);
        }

        /// <summary>
        /// Recolour a model's lit parts and show how hurt it is: the surface scorches, cracks and loses glow.
        /// Written only when it changes.
        /// </summary>
        public void Tint(GameObject go, Color colour, float damage = 0f)
        {
            var look = (colour, Mathf.CeilToInt(Mathf.Clamp01(damage) * 16f));
            if (looks.TryGetValue(go, out var was) && was.Equals(look)) return;
            looks[go] = look;
            block ??= new MaterialPropertyBlock();
            Vector4 linear = colour.linear * 1.6f;
            linear.w = colour.a > 0f ? 1f : 0f; // clear = keep the model's own colours
            block.SetVector(TintId, linear);
            block.SetFloat(DamageId, look.Item2 / 16f);
            foreach (var renderer in go.GetComponentsInChildren<MeshRenderer>(true)) renderer.SetPropertyBlock(block);
        }

        public GameObject PartModel(Part part, Transform parent)
        {
            var upgrade = Content.Upgrades[part.Upgrade];
            var go = Instantiate(partModels[(int)Sim.SlotOf(upgrade.Boost)], parent);
            go.SetActive(true);
            go.transform.localPosition = Vector3.zero;
            if (upgrade.Core >= 0) Tint(go, Content.CoreColours[upgrade.Core]);
            return go;
        }

        void Turrets(float dt)
        {
            foreach (var t in sim.Turrets)
            {
                bool fresh = !live.ContainsKey(t);
                var go = Get(t, turretModels[(int)t.Kind]);
                if (fresh && go.transform.Find("band") == null)
                {
                    var band = Instantiate(bandModel, go.transform);
                    band.name = "band";
                    band.SetActive(true);
                    band.transform.localPosition = Vector3.zero;
                    // The Aegis has its own hoop at the usual radius, so its core ring goes outside it.
                    if (t.Kind == TurretKind.Aegis) band.transform.localScale = Vector3.one * 1.3f;
                }
                Tint(go, Content.CoreColours[(int)t.Core], 1f - t.Health / sim.MaxHealth(t));
                born.TryGetValue(t, out float age);
                born[t] = age += dt;
                go.transform.localScale = Vector3.one * (age < 0.5f ? Ui.Back(age * 2f) : 1f); // unfold on deploy
                go.transform.SetPositionAndRotation(t.At + t.Up * 0.08f, Mounting.Rotation(t));

                var yaw = go.transform.Find("Yaw");
                if (yaw != null && !t.Disabled)
                {
                    Vector3 local = go.transform.InverseTransformDirection(t.Aim);
                    yaw.localRotation = Quaternion.Euler(0f, Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg, 0f);
                    var pitch = yaw.Find("Pitch");
                    float elevation = -Mathf.Asin(Mathf.Clamp(local.y, -0.6f, 1f)) * Mathf.Rad2Deg;
                    if (pitch != null) pitch.localRotation = Quaternion.Euler(elevation, 0f, 0f);
                }
                Vector3 muzzle = t.Position;
                if (t.Silenced > 0f && Random.value < dt * 6f) Arc(muzzle, muzzle + Random.onUnitSphere * 0.7f, Violet, 0.015f);
                if (t.Leeches > 0 && Random.value < dt * 5f) Arc(muzzle, muzzle + Random.onUnitSphere * 0.5f, Crimson, 0.015f);
                if (t.Health < sim.MaxHealth(t) * 0.4f && Random.value < dt * 3f) Burst(muzzle, 4);
                if (t.Overdrive > 0f && Random.value < dt * 8f) Arc(muzzle + Vector3.down * 0.4f, muzzle + Random.onUnitSphere * 0.8f, Gold, 0.02f);
                if (t.Kind == TurretKind.Aegis && !t.Disabled && Random.value < dt * 5f)
                {
                    // Dome shimmer: short arcs of latitude on the shield sphere.
                    Vector3 a = Random.onUnitSphere * sim.Reach(t);
                    Segment(muzzle + a, muzzle + Quaternion.AngleAxis(14f, Vector3.up) * a, t.Overdrive > 0f ? Gold : Content.CoreColours[(int)t.Core], 0.05f, 0.5f, 1f);
                }
                if (t.Kind == TurretKind.Siphon && !t.Disabled && Random.value < dt * 10f)
                    foreach (var e in sim.Enemies)
                        if (Vector3.Distance(e.Position, muzzle) < sim.Reach(t)) Segment(muzzle, e.Position, Content.CoreColours[(int)t.Core], 0.012f, 0.1f, 0.2f);

                Fit(t);
            }
            foreach (var pair in fittings) if (!sim.Turrets.Contains(pair.Key)) gone.Add(pair.Key);
            foreach (var t in gone) { Ui.Discard(fittings[t].Root.gameObject); fittings.Remove(t); }
            gone.Clear();

            // Parts in the hand.
            var holding = (defense.Hands[0].Part, defense.Hands[1].Part);
            for (int i = 0; i < 2; i++)
            {
                var part = defense.Hands[i].Part;
                if (part == null) continue;
                if (!carried.TryGetValue(part, out var model)) carried[part] = model = PartModel(part, transform);
                model.transform.SetPositionAndRotation(defense.Hands[i].At, defense.Hands[i].Facing);
            }
            Part drop = null;
            foreach (var pair in carried) if (pair.Key != holding.Item1 && pair.Key != holding.Item2) drop = pair.Key;
            if (drop != null) { Ui.Discard(carried[drop]); carried.Remove(drop); }
        }

        void Fit(Turret t)
        {
            if (!fittings.TryGetValue(t, out var f))
            {
                fittings[t] = f = new Fittings { Root = Ui.Node("Fittings", transform) };
                f.Knob = Instantiate(knobModel, f.Root);
                f.Knob.SetActive(true);
                f.Aim = Draw.Label(f.Root, 0.035f, Ui.White, width: 0.4f);
            }
            var rotation = Mounting.Rotation(t);
            f.Knob.transform.SetPositionAndRotation(Mounting.Knob(t), rotation * Quaternion.Euler(0f, (int)t.Priority * 90f, 0f));
            f.Aim.text = t.Priority.ToString().ToUpperInvariant();
            f.Aim.transform.position = Mounting.Knob(t) + t.Up * 0.11f;
            f.Aim.transform.rotation = Quaternion.LookRotation(f.Aim.transform.position - head.position);

            for (int s = 0; s < 6; s++)
            {
                var slot = (Slot)s;
                var part = t.Parts[s];
                if (f.Shown[s] != part)
                {
                    if (f.Parts[s] != null) Ui.Discard(f.Parts[s]);
                    f.Parts[s] = part == null ? null : PartModel(part, f.Root);
                    f.Shown[s] = part;
                }
                Vector3 at = Mounting.Part(t, slot);
                if (part != null)
                {
                    f.Parts[s].transform.SetPositionAndRotation(at, rotation);
                    f.Parts[s].transform.localScale = Vector3.one * (1f + 0.15f * (part.Tier - 1));
                }
                if (!Sim.IsWired(slot)) continue;
                // A wired slot keeps its socket ring in its colour, so the matching plug is obvious.
                var colour = Mounting.WireColour(slot);
                Vector3 socket = Mounting.Socket(t, slot);
                if (f.Sockets[s] == null)
                {
                    f.Sockets[s] = Draw.Circle(f.Root, glow, 0.032f, 0.008f, colour, Quaternion.identity, 16);
                    f.Sockets[s].transform.SetPositionAndRotation(socket, rotation);
                    f.Wires[s] = Draw.Line(f.Root, glow, 0.012f, 4);
                    f.Wires[s].useWorldSpace = true;
                    Draw.Tint(f.Wires[s], colour);
                    f.Plugs[s] = Instantiate(plugModel, f.Root);
                    Tint(f.Plugs[s], colour);
                }
                f.Sockets[s].enabled = part != null;
                f.Wires[s].enabled = part != null;
                f.Plugs[s].SetActive(part != null);
                if (part == null) continue;
                Vector3 plug = part.Wired ? socket : at + t.Up * 0.12f;
                foreach (var hand in defense.Hands)
                    if (hand.Plug == t && hand.PlugSlot == slot) plug = hand.At;
                f.Plugs[s].transform.SetPositionAndRotation(plug, Quaternion.LookRotation(plug == at ? t.Up : (plug - at).normalized));
                // The cable leaves the part low, climbs over and comes down into the plug.
                Vector3 lift = t.Up * 0.14f;
                f.Wires[s].SetPosition(0, at);
                f.Wires[s].SetPosition(1, Vector3.Lerp(at, plug, 0.25f) + lift);
                f.Wires[s].SetPosition(2, Vector3.Lerp(at, plug, 0.75f) + lift);
                f.Wires[s].SetPosition(3, plug);
            }

            if (t.Charged && f.Charge == null)
            {
                f.Charge = Instantiate(chargeModel, f.Root);
                f.Charge.SetActive(true);
                f.Charge.transform.SetPositionAndRotation(t.Position + rotation * new Vector3(0f, 0.25f, 0f), rotation);
            }
            if (f.Charge != null && Random.value < 0.04f) Burst(f.Charge.transform.position, 2);
        }

        void Enemies(float dt)
        {
            foreach (var e in sim.Enemies)
            {
                var go = Get(e, enemyModels[(int)e.Kind]);
                Tint(go, Content.TraitColours[(int)e.Trait], 1f - e.Health / e.MaxHealth);
                go.transform.position = e.Position;
                go.transform.localScale = Vector3.one * (e.Cloaked ? 0.001f : e.Trait == Trait.Armoured ? 1.25f : 1f);
                float radius = Balance.Enemies[(int)e.Kind].Radius;
                // A cloaked body shows only as a shimmer; shields and wardens' cover show as arcs.
                if (e.Cloaked && Random.value < dt * 6f) Arc(e.Position + Random.insideUnitSphere * 0.4f, e.Position + Random.insideUnitSphere * 0.4f, new Color(0.6f, 0.8f, 1f, 0.4f), 0.008f);
                if (e.Barrier > 0f && Random.value < dt * 9f)
                {
                    Vector3 rim = Random.onUnitSphere * (radius + 0.25f);
                    Segment(e.Position + rim, e.Position + Quaternion.AngleAxis(50f, Vector3.up) * rim, Content.TraitColours[(int)Trait.Shielded], 0.03f, 0.25f, 1f);
                }
                if (e.Guarded && Random.value < dt * 3f) Arc(e.Position, e.Position + Random.onUnitSphere * (radius + 0.3f), Gold, 0.01f);
                if (e.BurnTime > 0f && Random.value < dt * 8f) Burst(e.Position, 2);
                if (e.Clamped != null)
                    go.transform.rotation = Mounting.Rotation(e.Clamped);
                else if (e.Facing.sqrMagnitude > 0.05f)
                    go.transform.rotation = Quaternion.Slerp(go.transform.rotation, Quaternion.LookRotation(e.Facing), 1f - Mathf.Exp(-6f * dt));
                if (e.Kind == EnemyKind.Breacher)
                {
                    var shield = go.transform.Find("Shield");
                    if (shield != null) shield.gameObject.SetActive(e.Shield);
                }
                if (e.Kind == EnemyKind.Disruptor && Random.value < dt * 4f) Arc(e.Position, e.Position + Random.onUnitSphere * 1.6f, Violet, 0.02f);
                if (e.Stun > 0f && Random.value < dt * 8f) Arc(e.Position, e.Position + Random.onUnitSphere, White, 0.012f);
            }
        }

        void Loose()
        {
            foreach (var m in sim.Mines)
            {
                var go = Get(m, mineModel);
                Tint(go, Content.CoreColours[(int)m.Owner.Core]);
                go.transform.SetPositionAndRotation(m.Position, Quaternion.Euler(0f, sim.Time * 40f, 0f));
            }
            int drones = 0;
            foreach (var t in sim.Turrets)
                for (int i = 0; i < t.Drones.Count && drones < droneKeys.Length; i++, drones++)
                {
                    var key = droneKeys[drones] ??= new object();
                    bool fresh = !live.ContainsKey(key);
                    var go = Get(key, droneModel);
                    if (fresh || droneCores[drones] != t.Core) Tint(go, Content.CoreColours[(int)(droneCores[drones] = t.Core)]);
                    go.transform.SetPositionAndRotation(t.Drones[i], Quaternion.Euler(0f, sim.Time * 90f + i * 90f, 0f));
                }
            foreach (var p in sim.Pickups)
            {
                var go = Get(p, fluxModel);
                go.transform.SetPositionAndRotation(p.Position, Quaternion.Euler(sim.Time * 90f, sim.Time * 130f, 0f));
            }
            foreach (var pod in sim.Pods)
            {
                bool held = pod.Life < 0f;
                if (pod.Kind == PodKind.Weapon)
                {
                    var go = Get(pod, turretModels[(int)pod.Frame]);
                    Tint(go, Content.CoreColours[(int)pod.Core]);
                    go.transform.localScale = Vector3.one * (held ? 0.25f : 0.5f);
                    go.transform.SetPositionAndRotation(pod.Position, held ? Quaternion.identity : Quaternion.Euler(sim.Time * 200f, sim.Time * 140f, 0f));
                }
                else if (pod.Kind == PodKind.Charge)
                    Get(pod, chargeModel).transform.SetPositionAndRotation(pod.Position, Quaternion.Euler(0f, held ? 0f : sim.Time * 300f, 0f));
                else
                {
                    // The wall you are about to lock in place, full size.
                    Vector3 facing = Vector3.forward;
                    foreach (var hand in defense.Hands) if (hand.Pod == pod) facing = hand.Facing * Vector3.forward;
                    var go = Get(pod, shieldModel);
                    go.transform.SetPositionAndRotation(pod.Position, ShieldTurn(Sim.ShieldBox(pod.Position, facing)));
                }
            }
        }

        static Quaternion ShieldTurn(Box box) => box.Half.x < box.Half.z && box.Half.x < box.Half.y ? Quaternion.Euler(0f, 90f, 0f) :
            box.Half.y < box.Half.z ? Quaternion.Euler(90f, 0f, 0f) : Quaternion.identity;

        /// <summary>Keep one solid, visible object per nanoshield and hand their surfaces to the player's body.</summary>
        public IEnumerable<Surface> Shields()
        {
            List<Shield> broken = null;
            foreach (var pair in walls) if (!sim.Shields.Contains(pair.Key)) (broken ??= new List<Shield>()).Add(pair.Key);
            if (broken != null)
                foreach (var shield in broken)
                {
                    looks.Remove(walls[shield].transform.GetChild(0).gameObject);
                    Ui.Discard(walls[shield].gameObject);
                    walls.Remove(shield);
                }
            foreach (var shield in sim.Shields)
            {
                if (!walls.TryGetValue(shield, out var surface))
                {
                    var node = Ui.Node("Nanoshield", transform);
                    node.position = shield.Box.Center;
                    surface = node.gameObject.AddComponent<Surface>();
                    surface.shape = Surface.Shape.Box;
                    surface.half = shield.Box.Half;
                    var model = Instantiate(shieldModel, node);
                    model.SetActive(true);
                    model.transform.SetLocalPositionAndRotation(Vector3.zero, ShieldTurn(shield.Box));
                    walls[shield] = surface;
                }
                Tint(surface.transform.GetChild(0).gameObject, shield.Charged ? Crimson : Color.clear, 1f - shield.Health / Balance.ShieldHealth);
            }
            return walls.Values;
        }

        /// <summary>Guns and saber hang on the body until a hand draws one.</summary>
        void Tools()
        {
            blade.enabled = charge.enabled = false;
            foreach (var (tool, model) in new[] { (Tool.Sidearm, sidearm), (Tool.Scattergun, scattergun), (Tool.Saber, saber) })
            {
                Defense.Grip held = null;
                foreach (var hand in defense.Hands) if (hand.Tool == tool) held = hand;
                model.SetActive(held != null || defense.Stowed(tool));
                if (held != null) model.transform.SetPositionAndRotation(held.At, held.Facing);
                else model.transform.SetPositionAndRotation(defense.Holster(tool), Quaternion.LookRotation(tool == Tool.Scattergun ? Vector3.up : Vector3.down, head.forward));
                if (tool != Tool.Saber || held == null) continue;
                Vector3 forward = held.Facing * Vector3.forward, up = held.Facing * Vector3.up;
                // The charge left, as a strip along the hilt.
                charge.enabled = true;
                charge.SetPosition(0, held.At - forward * 0.08f + up * 0.03f);
                charge.SetPosition(1, held.At + forward * (-0.08f + 0.16f * sim.Saber) + up * 0.03f);
                Draw.Tint(charge, sim.Saber < 0.3f ? Crimson : Cyan);
                if (!sim.SaberLit) continue;
                blade.enabled = true;
                blade.SetPosition(0, held.At + forward * 0.12f);
                blade.SetPosition(1, held.At + forward * 1.1f);
                Draw.Tint(blade, Cyan);
                Flash(held.At + forward * 0.6f, Cyan, 3f, 0.05f);
            }
        }

        /// <summary>Where a weapon in the hand would bolt on: a ring on the face, red if it cannot.</summary>
        void Ghost()
        {
            ghost.enabled = false;
            foreach (var hand in defense.Hands)
            {
                if (hand.Pod == null || hand.Pod.Kind != PodKind.Weapon || !Layout.NearestFace(hand.At, 1.5f, out var at, out var up)) continue;
                ghost.enabled = true;
                ghost.transform.SetPositionAndRotation(at + up * 0.03f, Quaternion.FromToRotation(Vector3.up, up));
                Draw.Tint(ghost, sim.CanPlace(at, up) ? Cyan : Crimson);
            }
        }

        static Color Of(Fx fx, Color usual) => fx.Core >= 0 ? Content.CoreColours[fx.Core] : usual;

        void Events()
        {
            foreach (var fx in sim.Events)
            {
                sound.Play(fx);
                switch (fx.Kind)
                {
                    case FxKind.Tracer: Segment(fx.From, fx.To, Of(fx, Spark), 0.035f, 0.07f, 0.05f); Burst(fx.To, 2); Flash(fx.From, Of(fx, Spark), 3f, 0.08f); break;
                    case FxKind.Bolt: Flash(fx.From, Of(fx, Cyan), 3f, 0.1f); break;
                    case FxKind.Arc: Arc(fx.From, fx.To, Of(fx, Violet), 0.05f); Flash(fx.To, Of(fx, Violet), 6f, 0.12f); break;
                    case FxKind.Beam: Segment(fx.From, fx.To, Of(fx, Cyan), 0.14f, 0.18f, 0.6f); Flash(fx.From, Of(fx, Cyan), 9f, 0.25f); break;
                    case FxKind.Burst: Burst(fx.From, 40); Flash(fx.From, Of(fx, Spark), 9f, 0.4f); break;
                    case FxKind.Deploy: Burst(fx.From, 24); Flash(fx.From, Cyan, 6f, 0.5f); break;
                    case FxKind.Pickup: Burst(fx.From, 6); break;
                    case FxKind.Hurt: hurt = 0.4f; break;
                }
            }
            sim.Events.Clear();
        }

        // ---------------------------------------------------------------- effects

        Effect Free()
        {
            foreach (var e in effects) if (e.Life <= 0f) return e;
            if (effects.Count >= 160) return effects[0];
            var made = new Effect { Line = Draw.Line(transform, glow, 0.03f) };
            effects.Add(made);
            return made;
        }

        void Segment(Vector3 from, Vector3 to, Color colour, float width, float life, float tail)
        {
            var e = Free();
            e.Line.positionCount = 2;
            e.Line.SetPosition(0, from);
            e.Line.SetPosition(1, to);
            e.Line.widthMultiplier = width;
            e.Colour = colour; e.Tail = tail; e.Life = e.Max = life;
            e.Line.enabled = true;
        }

        /// <summary>Jagged branching discharge, as in the tesla coil reference.</summary>
        void Arc(Vector3 from, Vector3 to, Color colour, float width)
        {
            var e = Free();
            const int points = 8;
            e.Line.positionCount = points;
            float jitter = Vector3.Distance(from, to) * 0.08f;
            for (int i = 0; i < points; i++)
            {
                float t = i / (points - 1f);
                e.Line.SetPosition(i, Vector3.Lerp(from, to, t) + (i == 0 || i == points - 1 ? Vector3.zero : Random.insideUnitSphere * jitter));
            }
            e.Line.widthMultiplier = width;
            e.Colour = colour; e.Tail = 1f; e.Life = e.Max = 0.09f;
            e.Line.enabled = true;
        }

        void Burst(Vector3 at, int count)
        {
            var emit = new ParticleSystem.EmitParams { position = at, applyShapeToPosition = true };
            sparks.Emit(emit, count);
        }

        void Effects(float dt)
        {
            foreach (var e in effects)
            {
                if (e.Life <= 0f) continue;
                e.Life -= dt;
                if (e.Life <= 0f) { e.Line.enabled = false; continue; }
                var c = e.Colour;
                c.a *= e.Life / e.Max;
                Draw.Tint(e.Line, c, e.Tail);
            }
        }

        void Projectiles()
        {
            while (shots.Count < sim.Projectiles.Count) shots.Add(Draw.Line(transform, glow, 0.07f));
            for (int i = 0; i < shots.Count; i++)
            {
                bool on = i < sim.Projectiles.Count;
                shots[i].enabled = on;
                if (!on) continue;
                var p = sim.Projectiles[i];
                shots[i].SetPosition(0, p.Position - p.Velocity.normalized * 0.9f);
                shots[i].SetPosition(1, p.Position);
                shots[i].widthMultiplier = p.Blast > 0f ? 0.3f : 0.07f;
                Draw.Tint(shots[i], p.Hostile ? Crimson : p.Source != null ? Content.CoreColours[(int)p.Source.Core] : Cyan, 0f);
            }
        }

        /// <summary>The routes the next enemies will take, drawn before every round with pulses running along them.</summary>
        void Paths(float dt)
        {
            combatAge = sim.Phase == Phase.Combat ? combatAge + dt : 0f;
            float strength = sim.Phase == Phase.Build ? 1f : Mathf.Clamp01(1f - (combatAge - 3f) / 2f);
            if (shownPaths != sim.PathVersion)
            {
                shownPaths = sim.PathVersion;
                while (paths.Count < sim.Paths.Count)
                {
                    paths.Add(Draw.Line(transform, glow, 0.09f));
                    for (int k = 0; k < 4; k++) pulses.Add(Draw.Line(transform, glow, 0.2f));
                }
                for (int i = 0; i < paths.Count; i++)
                {
                    int count = i < sim.Paths.Count ? sim.Paths[i].Count : 0;
                    paths[i].positionCount = count;
                    for (int p = 0; p < count; p++) paths[i].SetPosition(p, sim.Paths[i][p]);
                }
            }
            for (int i = 0; i < paths.Count; i++)
            {
                bool on = strength > 0f && i < sim.Paths.Count;
                paths[i].enabled = on;
                if (on) Draw.Tint(paths[i], new Color(1f, 0.1f, 0.2f, 0.35f * strength));
                float length = 0f;
                if (on) for (int p = 1; p < sim.Paths[i].Count; p++) length += Vector3.Distance(sim.Paths[i][p - 1], sim.Paths[i][p]);
                for (int k = 0; k < 4; k++)
                {
                    var pulse = pulses[i * 4 + k];
                    pulse.enabled = on;
                    if (!on) continue;
                    float along = (Time.time * 9f + k * length / 4f) % Mathf.Max(1f, length);
                    pulse.SetPosition(0, Along(sim.Paths[i], along - 1.2f));
                    pulse.SetPosition(1, Along(sim.Paths[i], along));
                    Draw.Tint(pulse, new Color(1f, 0.25f, 0.3f, strength), 0f);
                }
            }
        }

        static Vector3 Along(List<Vector3> path, float distance)
        {
            for (int i = 1; i < path.Count; i++)
            {
                float step = Vector3.Distance(path[i - 1], path[i]);
                if (distance <= step) return Vector3.Lerp(path[i - 1], path[i], Mathf.Max(0f, distance) / Mathf.Max(0.001f, step));
                distance -= step;
            }
            return path[path.Count - 1];
        }

        void CoreLight(float dt)
        {
            hurt = Mathf.Max(0f, hurt - dt);
            float health = sim.Reactor / sim.ReactorMax;
            Color colour = health > 0.6f ? Cyan : health > 0.3f ? Amber : Crimson;
            if (health <= 0.3f) colour *= 0.7f + 0.5f * Mathf.Abs(Mathf.Sin(sim.Time * 4f));
            if (hurt > 0f) colour = Color.Lerp(colour, Crimson, hurt * 2f);
            Shader.SetGlobalColor(CoreColour, colour * 0.9f);
            Shader.SetGlobalFloat(Alarm, Mathf.Max(health <= 0.3f ? 1f : 0f, hurt > 0f ? 0.7f : 0f));
            Halo(colour);
            Tint(reactor, Color.clear, 1f - health); // the reactor wears its damage too
        }

        void Watch()
        {
            watch.position = leftHand.position + leftHand.rotation * new Vector3(0f, 0.045f, -0.07f);
            watch.rotation = Quaternion.LookRotation(watch.position - head.position);
            var now = (sim.Flux, sim.Wave);
            if (now.Equals(shownWatch)) return;
            shownWatch = now;
            watchText.text = $"FLUX {sim.Flux}\nROUND {sim.Wave}/{Balance.Waves}";
        }

        /// <summary>The wrist watch gives way to the menus.</summary>
        public void SetHud(bool on) => watch.gameObject.SetActive(on);
    }
}
