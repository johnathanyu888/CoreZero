using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;

namespace CoreZero
{
    /// <summary>Everything visible that follows the simulation. Holds no game state of its own.</summary>
    public partial class DefenseView : MonoBehaviour
    {
        [Header("Templates (inactive scene objects)")]
        public GameObject[] turretModels; // indexed by TurretKind
        public GameObject bandModel, droneModel, mineModel, relayModel, padModel;
        public GameObject[] enemyModels;  // indexed by EnemyKind
        public GameObject[] partModels;   // indexed by Slot
        public GameObject[] coreModels;   // in shelf order (Shop.CoreShelves)
        public GameObject[] coreMods;     // Potency, Duration, CoreDamage
        public GameObject fluxModel, shieldModel, chargeModel, plugModel, knobModel, cellModel;
        public GameObject bladeModel, empModel;
        public GameObject[] toolModels; // indexed by Tool; nothing for None
        public GameObject reactor;
        public Material glow, soft, beam;
        public Light coreLight, bladeLight;
        public Transform leftHand, head;

        static readonly int TintId = Shader.PropertyToID("_Tint"), DamageId = Shader.PropertyToID("_Damage"), HighlightId = Shader.PropertyToID("_Highlight"), RimId = Shader.PropertyToID("_Rim");
        MaterialPropertyBlock block;
        readonly Dictionary<GameObject, (Color, int, int)> looks = new Dictionary<GameObject, (Color, int, int)>();
        readonly object[] droneKeys = new object[256];
        readonly Core[] droneCores = new Core[256];

        static readonly Color Cyan = new Color(0.05f, 0.75f, 0.9f), Amber = new Color(1f, 0.4f, 0.03f),
            Crimson = new Color(1f, 0.04f, 0.04f), Gold = Amber, Violet = Amber,
            White = new Color(0.9f, 0.96f, 1f), Spark = new Color(1f, 0.62f, 0.2f);
        static readonly int CoreColour = Shader.PropertyToID("_CoreColor"), CorePulse = Shader.PropertyToID("_CorePulse");

        class Effect { public LineRenderer Line; public float Life, Max; public Color Colour; public float Tail; }

        /// <summary>The bits hung round one weapon: parts, wires, selector and any charge.</summary>
        class Fittings
        {
            public Transform Root;
            public readonly GameObject[] Parts = new GameObject[6];
            public readonly Part[] Shown = new Part[6];
            public readonly LineRenderer[] Sockets = new LineRenderer[6];
            public readonly MeshRenderer[] Wires = new MeshRenderer[6];
            public readonly GameObject[] Plugs = new GameObject[6];
            public readonly (Vector3, Vector3)[] Ends = new (Vector3, Vector3)[6];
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
        ParticleSystem nodes;
        GameAudio sound;
        readonly GameObject[] tools = new GameObject[6];
        readonly LineRenderer[] meters = new LineRenderer[6];
        Transform pump;
        Vector3 pumpHome;
        /// <summary>The middle of the scattergun's pump, from the hand that holds the gun.</summary>
        public Vector3 PumpPoint { get; private set; }
        GameObject blade;
        LineRenderer charge, ghost;
        Transform watch;
        int watchTurn;
        Transform[] rings;
        readonly List<GameObject> relays = new List<GameObject>();
        readonly float[] hover = new float[4];
        TextMeshPro watchFlux, watchRound;
        (int, int) shownWatch;
        readonly string[] poses = new string[2];
        float step; // of this frame
        int shownPaths = -1;
        bool menuOpen;
        float hurt, combatAge;
        bool quest; // no HDR, no post, no real lights

        public void Initialise(Defense owner)
        {
            defense = owner;
            sim = owner.Sim;

            quest = !(UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline is UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset { supportsHDR: true });
            Shader.SetGlobalFloat("_Quest", quest ? 1f : 0f);
            BuildSprites();
            BuildAtmosphere();
            sound = new GameAudio(transform);

            for (int i = 1; i < tools.Length; i++)
            {
                tools[i] = Spawn(toolModels[i]);
                meters[i] = Draw.Line(transform, glow, 0.006f);
            }
            pump = tools[(int)Tool.Scattergun].GetComponentsInChildren<Transform>(true).First(t => t.name.StartsWith("Pump"));
            pumpHome = pump.localPosition;
            PumpPoint = tools[(int)Tool.Scattergun].transform.InverseTransformPoint(pump.GetComponent<Renderer>().bounds.center);
            blade = Spawn(bladeModel);
            blade.SetActive(false);
            charge = Draw.Line(transform, glow, 0.003f);
            ghost = Draw.Circle(transform, glow, 0.6f, 0.04f, Cyan, Quaternion.identity, 32);
            ghost.useWorldSpace = false;
            charge.enabled = ghost.enabled = false;

            // A slim display bolted to the left forearm is the only thing worn: what you have to spend and which round is next.
            watch = Ui.Node("Wrist Display", transform);
            foreach (float side in new[] { -1f, 1f }) // two panes, bent round the wrist
            {
                var pane = Ui.Node("pane", watch, new Vector3(side * 0.0285f, 0f, 0f));
                pane.localRotation = Quaternion.Euler(0f, side * 14f, 0f);
                Ui.Glass(pane, new Vector2(0.056f, 0.046f), 0.005f, Ui.GlassBody, 4, "HoloButton");
                Ui.Label(pane, 0.0075f, 0f, 0.0105f, Ui.Note, TextAlignmentOptions.Center, 0.054f).text = side < 0f ? "FLUX" : "ROUND";
                var figure = Ui.Label(pane, 0.0175f, 0f, -0.0075f, side < 0f ? Ui.White : Ui.TealBright, TextAlignmentOptions.Center, 0.054f);
                if (side < 0f) watchFlux = figure; else watchRound = figure;
            }
            watch.localScale = Vector3.one * 0.88f; // no wider than the sleeve it is bolted to
            rings = new[] { "RingA", "RingB", "RingC" }.Select(ring => reactor.transform.Find(ring)).ToArray();
            foreach (var part in watch.GetComponentsInChildren<Renderer>()) part.sortingOrder += 10; // after the glove it is worn on

            defense.Shop.Build(this);
        }

        GameObject Spawn(GameObject template)
        {
            var go = Instantiate(template, transform);
            go.SetActive(true);
            return go;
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

            var dust = Still("Motes", 220);
            var random = new System.Random(11);
            var particles = new ParticleSystem.Particle[220];
            for (int i = 0; i < particles.Length; i++)
            {
                float Next() => (float)random.NextDouble() * 2f - 1f;
                var spot = new Vector3(Next(), Next(), Next()); // many about the deck, the rest through the bay
                particles[i].position = i < 90 ? new Vector3(0f, 0f, 9f) + spot * 9f : Layout.Center + Vector3.Scale(spot, Layout.Half * 0.9f);
                particles[i].velocity = new Vector3(Next(), Next(), Next()) * 0.08f;
                particles[i].startSize = 0.025f + 0.04f * (float)random.NextDouble();
                particles[i].startColor = new Color(0.6f, 0.85f, 1f, 0.3f);
                particles[i].remainingLifetime = particles[i].startLifetime = 36000f;
            }
            dust.SetParticles(particles, particles.Length);
            dust.Play();
            halo = Still("Core Halo", 1);
            nodes = Still("Path Nodes", 128);
            BuildEvents(Still);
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
            Effects(dt); // first: what was drawn for one frame goes, and what follows is seen at full strength
            Turrets(dt);
            Enemies(dt);
            step = dt;
            Loose();
            Shells(dt);
            Chips(dt);
            Hold(dt);
            foreach (var pair in live) if (!seen.Contains(pair.Key)) stale.Add(pair.Key);
            foreach (var key in stale) Release(key);
            stale.Clear();

            Shields();
            Tools();
            Events();
            Late(dt);
            Bolts(dt);
            Rounds(dt);
            Waves(dt);
            Blackout(dt);
            Lights(dt);
            Projectiles();
            Paths(dt);
            Hazards(dt);
            Motes(dt);
            Callouts(dt);
            Board(dt);
            Hum(dt);
            Ghost();
            CoreLight(dt);
            Watch();
            Key(0, defense.startButton, defense.StartDown, dt);
            Key(1, defense.detonator, defense.DetonateDown, dt);
            Key(2, defense.overclock, defense.OverclockDown, dt, sim.Surge > 0f ? 0.7f + 0.3f * Mathf.Sin(Time.time * 18f) : sim.SurgeWait > 0f || sim.Phase != Phase.Combat ? 0f : 0.5f);
            Key(3, defense.purge, defense.PurgeDown, dt, sim.PurgeFront >= 0f ? 1f : sim.PurgeWait > 0f || sim.Phase != Phase.Combat ? 0f : 0.5f);
            defense.Shop.Refresh(this, dt);
            Draft.Refresh(dt);
        }

        /// <summary>A key of the control deck: brightens as a hand comes near, sinks when pressed.</summary>
        void Key(int i, Transform key, bool down, float dt, float ready = 0f)
        {
            float near = 1f;
            foreach (var hand in defense.Hands) near = Mathf.Min(near, Vector3.Distance(hand.At, key.position));
            hover[i] = Mathf.MoveTowards(hover[i], down ? 1f : Mathf.Max(ready, 0.6f * Mathf.InverseLerp(0.3f, 0.14f, near)), dt * 6f);
            Tint(key.gameObject, Color.clear, 0f, hover[i]);
            var cap = key.Find("Pad");
            cap.localPosition = Vector3.MoveTowards(cap.localPosition, Quaternion.Euler(-24f, 0f, 0f) * Vector3.down * (down ? 0.009f : 0f), dt * 0.12f);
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
        public void Tint(GameObject go, Color colour, float damage = 0f, float highlight = 0f, Color rim = default)
        {
            var look = (colour, Mathf.CeilToInt(Mathf.Clamp01(damage) * 16f), Mathf.CeilToInt(highlight * 8f));
            if (looks.TryGetValue(go, out var was) && was.Equals(look)) return;
            looks[go] = look;
            block ??= new MaterialPropertyBlock();
            Vector4 linear = colour.linear * 1.6f;
            linear.w = colour.a > 0f ? 1f : 0f; // clear = keep the model's own colours
            block.SetVector(TintId, linear);
            block.SetFloat(DamageId, look.Item2 / 16f);
            block.SetFloat(HighlightId, look.Item3 / 8f);
            block.SetVector(RimId, (Vector4)(rim.linear * rim.a));
            foreach (var renderer in go.GetComponentsInChildren<Renderer>(true)) renderer.SetPropertyBlock(block);
        }

        public GameObject PartModel(Part part, Transform parent)
        {
            var upgrade = Content.Upgrades[part.Upgrade];
            var go = Instantiate(upgrade.Boost >= Boost.Potency ? coreMods[upgrade.Boost - Boost.Potency] : partModels[(int)Sim.SlotOf(upgrade.Boost)], parent);
            go.SetActive(true);
            go.transform.localPosition = Vector3.zero;
            if (upgrade.Core >= 0) Tint(go, Content.CoreColours[upgrade.Core]);
            return go;
        }

        void Turrets(float dt)
        {
            // While you read a bench, the lit rings of the weapons behind it go dark: one beside the cabinet looks like part of it.
            bool browsing = false;
            foreach (var bench in new[] { defense.shopBench, defense.inventoryBench })
            {
                Vector3 to = bench.position + Vector3.up * 0.4f - head.position;
                browsing |= to.magnitude < 2.5f && Vector3.Angle(head.forward, to) < 30f;
            }
            foreach (var t in sim.Turrets)
            {
                bool fresh = !live.ContainsKey(t);
                var go = Get(t, turretModels[(int)t.Kind]);
                go.SetActive(true); // the menu hides them (SetHud)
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
                go.transform.Find("band").gameObject.SetActive(!browsing);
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
                if (t.Leeches > 0 && Random.value < dt * 9f) { Arc(muzzle, muzzle + Random.onUnitSphere * 0.6f, Amber, 0.02f); Glare(t.At + t.Up * 0.3f, Amber, 0.4f); } // hacked
                if (t.Health < sim.MaxHealth(t) * 0.4f && Random.value < dt * 3f) Burst(muzzle, 4);
                if ((t.Overdrive > 0f || sim.Surge > 0f) && Random.value < dt * 8f) Arc(muzzle + Vector3.down * 0.4f, muzzle + Random.onUnitSphere * 0.8f, Gold, 0.02f);
                if (t.Kind == TurretKind.Aegis && !t.Disabled && Random.value < dt * 5f)
                {
                    // Dome shimmer: short arcs of latitude on the shield sphere.
                    Vector3 a = Random.onUnitSphere * sim.Reach(t);
                    Segment(muzzle + a, muzzle + Quaternion.AngleAxis(14f, Vector3.up) * a, t.Overdrive > 0f ? Gold : Content.CoreColours[(int)t.Core], 0.1f, 0.5f, 1f);
                }
                if (t.Kind == TurretKind.Stasis && !t.Disabled) WellFx(t.Parts, Sim.WellEye(t), t.Up, Content.CoreColours[(int)t.Core], dt);
                if (t.Kind == TurretKind.Repair && !t.Disabled)
                    foreach (var drone in t.Drones)
                        foreach (var other in sim.Turrets)
                        {
                            if (other.Health >= sim.MaxHealth(other) || Vector3.Distance(drone, other.Position) > 1.6f) continue;
                            Weld(drone + Vector3.down * 0.08f, other.At + other.Up * 0.3f, dt);
                            break;
                        }
                if (t.Kind == TurretKind.Siphon && !t.Disabled)
                {
                    // Three streams at most, to the nearest: it holds all in reach, but a fan of lines says nothing.
                    held.Clear();
                    foreach (var e in sim.Enemies) if (Vector3.Distance(e.Position, muzzle) < sim.Reach(t)) held.Add(e);
                    held.Sort((a, b) => (a.Position - muzzle).sqrMagnitude.CompareTo((b.Position - muzzle).sqrMagnitude));
                    for (int k = 0; k < held.Count && k < 3; k++) Siphon(Barrel(muzzle), held[k].Position, Content.CoreColours[(int)t.Core], dt);
                }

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

        readonly List<Enemy> held = new List<Enemy>();
        public Material hull;

        /// <summary>A braided, armoured cable as thick as a finger, with a steel clamp at each end and a thread of its colour woven in. Rebuilt
        /// only when an end moves. The vertex data is Hull.shader's.</summary>
        static void Cable(Mesh mesh, Turret t, Vector3 part, Vector3 plug, Color colour)
        {
            const int rings = 44, sides = 10;
            var at = new Vector3[rings * sides];
            var normals = new Vector3[at.Length];
            var colours = new Color[at.Length];
            var surfaces = new List<Vector4>(at.Length);
            var glows = new List<Vector4>(at.Length);
            var faces = new int[(rings - 1) * sides * 6];
            Vector4 thread = colour.linear * 1.4f;
            thread.w = 0f;
            for (int i = 0, f = 0; i < rings; i++)
            {
                float u = i / (rings - 1f);
                Vector3 here = Mounting.Run(t, part, plug, u), way = (Mounting.Run(t, part, plug, Mathf.Min(1f, u + 0.02f)) - Mounting.Run(t, part, plug, Mathf.Max(0f, u - 0.02f))).normalized;
                Vector3 a = Vector3.Cross(way, Mathf.Abs(Vector3.Dot(way, t.Up)) > 0.95f ? t.At - part : t.Up).normalized, b = Vector3.Cross(a, way);
                bool clamp = i < 5 || i >= rings - 5 || i == rings / 2 || i == rings / 2 + 1;
                float radius = clamp ? 0.0155f : 0.0105f;
                for (int k = 0; k < sides; k++)
                {
                    float angle = (k + (i % 2) * 0.5f) * Mathf.PI * 2f / sides;
                    Vector3 out_ = a * Mathf.Cos(angle) + b * Mathf.Sin(angle);
                    int q = i * sides + k;
                    bool raised = (i / 2 + k) % 2 == 0;
                    at[q] = here + out_ * (radius + (clamp || !raised ? 0f : 0.0012f));
                    normals[q] = out_;
                    float shade = clamp ? 0.16f : raised ? 0.075f : 0.012f;
                    colours[q] = new Color(shade, shade * 1.03f, shade * 1.08f, 1f);
                    surfaces.Add(new Vector4(clamp ? 0.9f : 0.35f, clamp ? 0.38f : 0.55f, 0.5f, 0f));
                    glows.Add(!clamp && (k == (i / 3) % sides) ? thread : Vector4.zero);
                    if (i == rings - 1) continue;
                    int n = i * sides + (k + 1) % sides;
                    foreach (int v in new[] { q, n, q + sides, n, n + sides, q + sides }) faces[f++] = v;
                }
            }
            mesh.Clear();
            mesh.vertices = at;
            mesh.normals = normals;
            mesh.colors = colours;
            mesh.SetUVs(0, surfaces);
            mesh.SetUVs(1, glows);
            mesh.triangles = faces;
            mesh.RecalculateBounds();
        }

        void Fit(Turret t)
        {
            if (!fittings.TryGetValue(t, out var f))
            {
                fittings[t] = f = new Fittings { Root = Ui.Node("Fittings", transform) };
                f.Knob = Instantiate(knobModel, f.Root);
                f.Knob.SetActive(true);
                f.Aim = Draw.Label(f.Root, 0.05f, Ui.White, width: 0.6f);
                Ui.Glass(f.Aim.transform, new Vector2(0.46f, 0.15f), 0.03f, new Color(0f, 0.002f, 0.004f, 0.88f), 5, "HoloButton");
            }
            f.Root.gameObject.SetActive(true);
            var rotation = Mounting.Rotation(t);
            f.Knob.transform.SetPositionAndRotation(Mounting.Knob(t), rotation * Quaternion.Euler(0f, (int)t.Priority * 90f, 0f));
            // The tag floats clear of the weapon and its ring, and only for weapons near enough to work on.
            bool close = Vector3.Distance(head.position, t.Position) < 5f;
            f.Aim.gameObject.SetActive(close);
            if (close)
            {
                f.Aim.text = $"{Content.CoreNames[(int)t.Core]}\n<size=70%>TARGETS {t.Priority.ToString().ToUpperInvariant()}</size>";
                f.Aim.transform.position = t.Position + (Mathf.Abs(t.Up.y) > 0.5f ? t.Up * 1.25f : Vector3.up * 1.05f);
                f.Aim.transform.rotation = Quaternion.LookRotation(f.Aim.transform.position - head.position);
            }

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
                    var cable = new GameObject("Cable");
                    cable.transform.SetParent(f.Root, false);
                    cable.AddComponent<MeshFilter>().sharedMesh = new Mesh { name = "Cable" };
                    f.Wires[s] = cable.AddComponent<MeshRenderer>();
                    f.Wires[s].sharedMaterial = hull;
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
                if (f.Ends[s] == (at, plug)) continue;
                f.Ends[s] = (at, plug);
                Cable(f.Wires[s].GetComponent<MeshFilter>().sharedMesh, t, at, plug, colour);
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
                var go = Get(e, e.Boss != null ? bossModels[e.Boss.Hull] : enemyModels[(int)e.Kind]);
                var trait = Content.TraitColours[(int)e.Trait];
                Tint(go, trait, 1f - e.Health / e.MaxHealth, 0f, new Color(trait.r, trait.g, trait.b, 0.45f));
                // Alive even when it holds still: each bobs to its own beat and leans into its turns.
                float beat = sim.Time * 1.7f + e.GetHashCode() % 628 * 0.01f;
                go.transform.position = e.Position + (e.Clamped != null ? Vector3.zero : new Vector3(Mathf.Sin(beat * 0.7f) * 0.05f, Mathf.Sin(beat) * 0.07f, 0f));
                go.transform.localScale = Vector3.one * (e.Cloaked ? 0.001f : e.Trait == Trait.Armoured ? 1.25f : 1f) * (e.Boss != null && e.Boss.Hull == 2 ? 1.8f : EnemyRegistry.Scale * (e.Boss != null ? e.Boss.Size : e.Girth));
                float radius = e.Radius;
                // A cloaked body shows only as a shimmer; shields and wardens' cover show as arcs.
                if (e.Cloaked && Random.value < dt * 6f) Arc(e.Position + Random.insideUnitSphere * 0.4f, e.Position + Random.insideUnitSphere * 0.4f, new Color(0.6f, 0.8f, 1f, 0.4f), 0.008f);
                if (e.Barrier > 0f && Random.value < dt * 9f)
                {
                    Vector3 rim = Random.onUnitSphere * (radius + 0.25f);
                    Segment(e.Position + rim, e.Position + Quaternion.AngleAxis(50f, Vector3.up) * rim, Content.TraitColours[(int)Trait.Shielded], 0.03f, 0.25f, 1f);
                }
                if (e.Guarded && Random.value < dt * 3f) Arc(e.Position, e.Position + Random.onUnitSphere * (radius + 0.3f), Gold, 0.01f);
                if (e.BurnTime > 0f && Random.value < dt * 14f) // flames lick off it
                    Emit(new Mote { Shape = Shape.Fire, At = e.Position + Random.insideUnitSphere * radius * 0.6f, Way = Vector3.up * 1.2f, From = Strong(Hot, 1.6f), To = Strong(new Color(0.8f, 0.12f, 0.02f), 0.6f), Size = radius * 1.1f, Life = 0.35f, Turn = Random.value * 6f });
                if (e.Clamped != null)
                    go.transform.rotation = Mounting.Rotation(e.Clamped);
                else if (e.Facing.sqrMagnitude > 0.05f)
                {
                    float bank = Mathf.Clamp(Vector3.SignedAngle(Vector3.ProjectOnPlane(go.transform.forward, Vector3.up), Vector3.ProjectOnPlane(e.Facing, Vector3.up), Vector3.up) * -1.2f, -32f, 32f);
                    var turn = Quaternion.LookRotation(e.Facing) * Quaternion.Euler(Mathf.Sin(beat * 0.9f) * 3f, 0f, bank + Mathf.Sin(beat * 0.6f) * 4f);
                    go.transform.rotation = Quaternion.Slerp(go.transform.rotation, turn, 1f - Mathf.Exp(-6f * dt));
                }
                if (e.Kind == EnemyKind.Breacher)
                {
                    var shield = go.transform.Find("DroneMeshSocket/Mesh/Shield");
                    if (shield != null) shield.gameObject.SetActive(e.Shield);
                    if (Sim.FieldUp(e))
                    {
                        var pane = Get(e.Shown, fieldModel); // the field it throws ahead of it, over whoever follows
                        pane.transform.SetPositionAndRotation(e.Position, Quaternion.LookRotation(e.Facing)); // a cap of a sphere round the drone
                        pane.transform.localScale = Vector3.one * (Sim.FieldRadius / 0.87f);
                        Glare(e.Position + e.Facing * (radius * 0.9f), new Color(1f, 0.35f, 0.1f), 0.7f); // from the emitter on its nose
                        Tint(pane, new Color(0.62f, 0.2f, 0.06f), 1f - e.Field / (e.MaxHealth * 0.8f));
                    }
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
            foreach (var trap in sim.Traps)
            {
                var go = Get(trap, empModel);
                go.transform.SetPositionAndRotation(trap.Position, Quaternion.Euler(trap.Age * 20f, trap.Age * 55f, 0f));
                if (trap.Age > 0.6f && Random.value < 0.05f) Arc(trap.Position, trap.Position + Random.onUnitSphere * 0.4f, Cyan, 0.01f);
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
                    if (Random.value < step * 30f) // the glow of its lift fans
                        Emit(new Mote { Shape = Shape.Flare, At = t.Drones[i] + Vector3.down * 0.06f, Way = Vector3.down * 0.9f, From = Strong(Content.CoreColours[(int)t.Core], 1.6f), To = Strong(Cyan, 0.3f), Size = 0.5f, Grow = -0.3f, Life = 0.16f });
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
                else if (pod.Kind == PodKind.Core)
                {
                    var go = Get(pod, coreModels[System.Array.IndexOf(Shop.CoreShelves, pod.Core)]);
                    Tint(go, Content.CoreColours[(int)pod.Core]);
                    go.transform.SetPositionAndRotation(pod.Position, held ? Quaternion.identity : Quaternion.Euler(sim.Time * 200f, 0f, 0f));
                }
                else if (pod.Kind == PodKind.Emp)
                    Get(pod, empModel).transform.SetPositionAndRotation(pod.Position, Quaternion.identity);
                else if (pod.Kind == PodKind.Charge)
                    Get(pod, chargeModel).transform.SetPositionAndRotation(pod.Position, Quaternion.Euler(0f, held ? 0f : sim.Time * 300f, 0f));
                else
                {
                    // The wall you are about to lock in place, full size.
                    Vector3 facing = Vector3.forward;
                    foreach (var hand in defense.Hands) if (hand.Pod == pod) facing = hand.Facing * Vector3.forward;
                    var go = Get(pod, shieldModel);
                    go.transform.SetPositionAndRotation(pod.Position, ShieldTurn(Sim.ShieldBox(pod.Position, facing)));
                    go.transform.localScale = Vector3.one * ShieldScale;
                }
            }
        }

        static float ShieldScale => Balance.ShieldHalf.x / 2f; // modelled 4 m across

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
                    model.transform.localScale = Vector3.one * ShieldScale;
                    walls[shield] = surface;
                }
                Tint(surface.transform.GetChild(0).gameObject, shield.Charged ? Crimson : Color.clear, 1f - shield.Health / Balance.ShieldHealth);
            }
            return walls.Values;
        }

        /// <summary>Where a gun's shots leave it, in the hand's own space.</summary>
        public Vector3 Muzzle(Tool tool) => tools[(int)tool].transform.Find("MuzzlePoint").localPosition;

        /// <summary>A weapon's shot is logged from its middle; draw it from the barrel.</summary>
        Vector3 Barrel(Vector3 from)
        {
            foreach (var t in sim.Turrets)
            {
                if ((t.Position - from).sqrMagnitude > 0.01f || !live.TryGetValue(t, out var go)) continue;
                var point = go.transform.Find("Yaw/Pitch/MuzzlePoint");
                if (point == null) point = go.transform.Find("MuzzlePoint");
                return point.position;
            }
            return from;
        }

        /// <summary>Each hand closes round what it holds; the readout rides on the left forearm, tipped back towards the eye.</summary>
        void Grips()
        {
            for (int i = 0; i < 2; i++)
            {
                string pose = defense.Hands[i].Tool == Tool.None ? "Open" : defense.Hands[i].Tool.ToString();
                if (pose == poses[i]) continue;
                poses[i] = pose;
                foreach (Transform model in defense.player.handVisuals[i].Find("GripPivot/HandMeshSocket")) model.gameObject.SetActive(model.name == pose);
                if (i != 0) continue;
                watch.SetParent(defense.player.handVisuals[0].Find($"GripPivot/HandMeshSocket/{pose}/Forearm"), false);
            }
            watch.localPosition = new Vector3(0f, 0.071f, -0.042f);
            // Bolted to the sleeve, but its picture turns by quarters to stay upright, as a phone's does.
            var seat = watch.parent.rotation * Quaternion.Euler(52f, 0f, 0f);
            float Upright(int quarter) => Vector3.Dot(seat * Quaternion.Euler(0f, 0f, quarter * 90f) * Vector3.up, head.up);
            for (int k = 0; k < 4; k++) if (Upright(k) > Upright(watchTurn) + 0.25f) watchTurn = k;
            watch.rotation = seat * Quaternion.Euler(0f, 0f, watchTurn * 90f);
            // With the arm held wide it slides in over the hand, so neither figure is ever cut by the edge of your sight.
            Vector3 seen = head.InverseTransformPoint(watch.position);
            if (seen.z < 0.05f) return;
            float most = Mathf.Max(0f, seen.z * 0.78f - 0.062f);
            watch.position += head.right * (Mathf.Clamp(seen.x, -most, most) - seen.x);
        }

        /// <summary>Guns and saber hang on the body until a hand draws one.</summary>
        void Tools()
        {
            Grips();
            charge.enabled = bladeLight.enabled = false;
            blade.SetActive(false);
            pump.localPosition = pumpHome + pump.parent.InverseTransformVector(tools[(int)Tool.Scattergun].transform.TransformVector(Vector3.back * defense.Slide));
            for (int k = 1; k < tools.Length; k++)
            {
                var tool = (Tool)k;
                var model = tools[k];
                meters[k].enabled = false;
                Defense.Grip held = null;
                foreach (var hand in defense.Hands) if (hand.Tool == tool) held = hand;
                model.SetActive(held != null || defense.Stowed(tool));
                if (held != null) model.transform.SetPositionAndRotation(held.At, held.Facing);
                else model.transform.SetPositionAndRotation(defense.Holster(tool), Quaternion.LookRotation(tool == Tool.Sidearm || tool == Tool.Saber ? Vector3.down : Vector3.up, head.forward));
                if (held == null) continue;
                if (tool != Tool.Saber)
                {
                    // A gauge along the top of the receiver: heat, charge, or a lamp that says the pump wants working.
                    var state = defense.Guns[k - 1];
                    Vector3 gauge = model.transform.Find("Gauge").position;
                    var action = WeaponRegistry.All[k - 1].Action;
                    float level = action == Trigger.Auto ? state.Heat : action == Trigger.Pump ? state.Spent ? 1f : 0f : state.Charge;
                    bool warn = state.Overheated || state.Spent;
                    meters[k].enabled = level > 0.01f;
                    meters[k].SetPosition(0, gauge);
                    meters[k].SetPosition(1, gauge + held.Facing * Vector3.forward * (0.07f * level));
                    Draw.Tint(meters[k], warn ? Crimson * (0.6f + 0.4f * Mathf.Sin(Time.time * 14f)) : action == Trigger.Auto ? Color.Lerp(Cyan, Amber, level) : level >= 1f ? White : Cyan);
                    if (state.Heat > 0.05f && held.Facing * Vector3.forward is var up_ && up_.y > 0.72f && Random.value < 0.4f) Glare(gauge + Random.insideUnitSphere * 0.03f + Vector3.up * 0.05f, Amber * 0.5f, 0.06f);
                    continue;
                }
                Vector3 forward = held.Facing * Vector3.forward, up = held.Facing * Vector3.up;
                // The charge left, as a fine strip on the shroud ahead of the fist.
                charge.enabled = true;
                charge.SetPosition(0, held.At + forward * 0.05f + up * 0.0205f);
                charge.SetPosition(1, held.At + forward * (0.05f + 0.06f * sim.Saber) + up * 0.0205f);
                Draw.Tint(charge, sim.Saber < 0.3f ? Crimson : Cyan);
                // And beside it what the blade has soaked up: full, it is ready to throw.
                meters[k].enabled = sim.SlashCharge > 0.01f;
                Vector3 beside = held.Facing * Vector3.right * 0.008f;
                meters[k].SetPosition(0, charge.GetPosition(0) + beside);
                meters[k].SetPosition(1, charge.GetPosition(0) + beside + forward * (0.06f * sim.SlashCharge));
                Draw.Tint(meters[k], sim.SlashCharge >= 1f ? White * (0.75f + 0.25f * Mathf.Sin(Time.time * 20f)) : Amber);
                if (sim.SlashCharge >= 1f && sim.SaberLit && Random.value < 0.25f) Arc(held.At + forward * Random.Range(0.3f, 0.7f), held.At + forward * Random.Range(0.7f, 1.1f), White, 0.008f);
                if (!sim.SaberLit) continue;
                blade.SetActive(true);
                blade.transform.SetPositionAndRotation(held.At, held.Facing);
                // Near the hilt, so it lights the hand that holds it as well as what it swings past.
                bladeLight.enabled = true;
                bladeLight.transform.position = held.At + forward * 0.30f + up * 0.05f;
                bladeLight.intensity = 1.9f + 0.15f * Mathf.Sin(Time.time * 47f);
                if (quest) Flash(bladeLight.transform.position, Cyan, 3f, 0.05f);
            }
        }

        /// <summary>Where a weapon in the hand would bolt on: a ring on the face, red if it cannot.</summary>
        void Ghost()
        {
            ghost.enabled = false;
            foreach (var hand in defense.Hands)
            {
                if (hand.Pod == null || hand.Pod.Kind != PodKind.Weapon && hand.Pod.Kind != PodKind.Core || !Layout.NearestFace(hand.At, 1.5f, out var at, out var up)) continue;
                ghost.enabled = true;
                ghost.transform.SetPositionAndRotation(at + up * 0.03f, Quaternion.FromToRotation(Vector3.up, up));
                if (hand.Pod.Kind == PodKind.Core) // a core goes into a weapon that stands
                {
                    var near = sim.Turrets.FirstOrDefault(t => Vector3.Distance(t.Position, hand.At) < 1f);
                    ghost.enabled = near != null;
                    if (near == null) continue;
                    ghost.transform.SetPositionAndRotation(near.At + near.Up * 0.1f, Quaternion.FromToRotation(Vector3.up, near.Up));
                    Draw.Tint(ghost, near.Core != hand.Pod.Core ? Cyan : Crimson);
                    continue;
                }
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
                    case FxKind.Tracer: Tracer(Barrel(fx.From), fx.To, Of(fx, Spark), 0.11f); Flash(fx.From, Of(fx, Spark), 4f, 0.08f); break;
                    case FxKind.Bolt: case FxKind.Rifle: case FxKind.Scatter: Fire(fx.From, fx.To - fx.From, Of(fx, Cyan), fx.Kind == FxKind.Scatter ? 0.8f : 0.45f); Flash(fx.From, Of(fx, Cyan), 4f, 0.1f); break;
                    case FxKind.Arc: Lightning(Barrel(fx.From), fx.To, Of(fx, Violet), 0.09f, 0.12f, 2); Pop(Shape.Crackle, fx.To, Strong(Of(fx, Violet), 1.8f), 1.6f, 0.16f); Flash(fx.To, Of(fx, Violet), 9f, 0.12f); break;
                    case FxKind.Beam: BeamFx(Barrel(fx.From), fx.To, Of(fx, Cyan)); break;
                    case FxKind.Burst: Blast(fx.From, Of(fx, Spark), 1.3f); break;
                    case FxKind.Deploy: Pop(Shape.Ring, fx.From, Strong(Cyan, 1.5f), 0.4f, 0.4f, 2.4f); Embers(fx.From, Cyan, 14, 5f, 0.04f, 0.5f); Flash(fx.From, Cyan, 6f, 0.5f); break;
                    case FxKind.Pickup: Pop(Shape.Star, fx.From, Strong(Cyan, 1.5f), 0.5f, 0.15f); Embers(fx.From, Cyan, 5, 2.5f, 0.025f, 0.35f); break;
                    case FxKind.Hurt: hurt = 0.4f; break;
                    case FxKind.Rail: RailFx(fx.From, fx.To); break;
                    case FxKind.Shatter: Say("SHATTER!", fx.From, new Color(0.55f, 0.88f, 1f)); ShatterFx(fx.From); break;
                    case FxKind.Overload: Say("OVERLOAD!", fx.From, new Color(1f, 0.62f, 0.12f)); OverloadFx(fx.From); break;
                    case FxKind.Crush: Say("CRUSH!", fx.From, new Color(0.68f, 0.5f, 1f)); CrushFx(fx.From); break;
                    case FxKind.Emp: EmpFx(fx.From, sim.EmpReach); break;
                    case FxKind.Deflect: Pop(Shape.Spikes, fx.From, Strong(White, 2.2f), 0.7f, 0.12f, 0.5f); Embers(fx.From, Ice, 9, 6f, 0.03f, 0.35f); Flash(fx.From, White, 6f, 0.15f); break;
                    case FxKind.Slash: Pop(Shape.Star, fx.From, Strong(Ice, 2f), 1.2f, 0.12f); Flash(fx.From, Cyan, 12f, 0.35f); break;
                    case FxKind.Repulse: shells.Add(new Shell { At = fx.From + (fx.To - fx.From).normalized * 0.5f, Life = 0.35f, Reach = 0.9f, Colour = Cyan, Bend = 0.03f }); Flash(fx.From, Cyan, 3f, 0.12f); break;
                    case FxKind.Hit: HitMark(fx.From); break;
                    case FxKind.Lob: Fire(fx.From, Vector3.up, Amber, 2f); Smoke(fx.From, new Color(0.1f, 0.09f, 0.09f), 3, 0.9f, 1.5f, 0.9f); Flash(fx.From, Amber, 7f, 0.25f); break;
                    case FxKind.Nova: Blast(fx.From, Amber, 3.4f); shells.Add(new Shell { At = fx.From, Life = 0.5f, Reach = 8f, Colour = Amber, Bend = 0.05f }); Flash(fx.From, Amber, 26f, 0.5f); break;
                    case FxKind.Siren: hurt = 0.5f; break;
                    case FxKind.Shatterfield: Say("SHIELD DOWN", fx.From, new Color(1f, 0.62f, 0.12f)); shells.Add(new Shell { At = fx.From, Life = 0.4f, Reach = 3.6f, Colour = Amber, Web = 7f }); Embers(fx.From, Amber, 16, 9f, 0.05f, 0.5f); break;
                    case FxKind.Pick: Flash(defense.startButton.position + Vector3.up, Amber, 7f, 0.5f); break;
                    case FxKind.Fall:
                        Blast(fx.From, Amber, 6f);
                        for (int k = 0; k < 5; k++) { Vector3 near = fx.From + Random.insideUnitSphere * 4f; late.Add((0.15f + 0.16f * k, () => Blast(near, Amber, 2.6f))); }
                        shells.Add(new Shell { At = fx.From, Life = 0.9f, Reach = 18f, Colour = Amber, Bend = 0.06f });
                        Flash(fx.From, Amber, 30f, 1.2f); Say("CORE BROKEN", fx.From, White); break;
                    case FxKind.Surge: foreach (var t in sim.Turrets) { Pop(Shape.Star, t.Position, Strong(Amber, 1.8f), 2f, 0.25f); Lightning(t.At, t.Position + t.Up * 0.5f, Amber, 0.04f, 0.3f); } Flash(defense.overclock.position, Amber, 6f, 0.5f); break;
                }
            }
            sim.Events.Clear();
        }

        // ---------------------------------------------------------------- effects

        int stolen;
        static readonly AnimationCurve Flat = AnimationCurve.Constant(0f, 1f, 1f), Taper = AnimationCurve.Linear(0f, 1f, 1f, 0.1f), Spool = new AnimationCurve(new Keyframe(0f, 0.12f), new Keyframe(0.6f, 1f), new Keyframe(1f, 0.7f));

        Effect Free()
        {
            foreach (var e in effects) if (e.Life <= 0f) { e.Line.widthCurve = Flat; return e; }
            if (effects.Count >= 160) { var old = effects[stolen++ % effects.Count]; old.Line.widthCurve = Flat; return old; }
            var made = new Effect { Line = Draw.Line(transform, beam, 0.03f) };
            effects.Add(made);
            return made;
        }

        Effect Segment(Vector3 from, Vector3 to, Color colour, float width, float life, float tail)
        {
            var e = Free();
            e.Line.positionCount = 2;
            e.Line.SetPosition(0, from);
            e.Line.SetPosition(1, to);
            Finish(e, (from + to) / 2f, colour, width, tail, life);
            return e;
        }

        /// <summary>No beam is ever thinner than the eye can hold: far ones are drawn wider, so none is a bare line.</summary>
        void Finish(Effect e, Vector3 middle, Color colour, float width, float tail, float life)
        {
            e.Line.widthMultiplier = Mathf.Max(width, Vector3.Distance(middle, head.position) * 0.0032f) * HaloWidth;
            e.Colour = colour; e.Tail = tail; e.Life = e.Max = life;
            Draw.Tint(e.Line, colour, tail);
            e.Line.enabled = true;
        }

        /// <summary>A small discharge, there and gone.</summary>
        void Arc(Vector3 from, Vector3 to, Color colour, float width) => Jagged(from, to, colour, width, width > 0.015f ? 1 : 0);

        const float HaloWidth = 4f; // beams are drawn this much wider than their bright part, for the falloff

        /// <summary>A hot point with a soft coloured bloom round it.</summary>
        public void Glare(Vector3 at, Color colour, float size)
        {
            Pop(Shape.Soft, at, Strong(colour, 1.2f), size, 0.25f);
            Pop(Shape.Star, at, Strong(Color.Lerp(colour, White, 0.5f), 1.4f), size * 0.7f, 0.1f);
        }

        void Burst(Vector3 at, int count)
        {
            if (Vector3.Distance(at, head.position) < 2f) return; // further than they fly: never across your face
            Embers(at, Spark, count, 5f, 0.035f, 0.4f);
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
            while (shots.Count < sim.Projectiles.Count) shots.Add(Draw.Line(transform, beam, 0.07f));
            for (int i = 0; i < shots.Count; i++)
            {
                bool on = i < sim.Projectiles.Count;
                shots[i].enabled = on;
                if (!on) continue;
                var p = sim.Projectiles[i];
                if (p.Bomb) { shots[i].enabled = false; continue; } // Hazards draws it
                if (p.Cut != null) { shots[i].enabled = false; continue; } // Waves draws it
                shots[i].SetPosition(0, p.Position - p.Velocity.normalized * Mathf.Clamp(p.Velocity.magnitude * 0.03f, 0.8f, 2.6f));
                shots[i].SetPosition(1, p.Position);
                shots[i].widthMultiplier = Mathf.Max(p.Blast > 0f ? 0.22f : 0.085f, Vector3.Distance(p.Position, head.position) * 0.0035f) * HaloWidth;
                if (p.Homing != null && Random.value < step * 40f) // a missile leaves smoke
                    Emit(new Mote { Shape = Shape.Puff, At = p.Position, Way = Random.insideUnitSphere * 0.3f, From = new Color(0.06f, 0.06f, 0.06f), To = new Color(0.03f, 0.03f, 0.035f), Size = 0.2f, Grow = 0.5f, Life = 0.7f, Turn = Random.value * 6f, Cover = 0.35f });
                Draw.Tint(shots[i], p.Hostile ? Crimson : p.Source != null ? Content.CoreColours[(int)p.Source.Core] : Cyan, 0f);
            }
        }

        /// <summary>The routes the next enemies will take, drawn before every round with pulses running along them.</summary>
        readonly Gradient route = new Gradient();
        readonly GradientColorKey[] routeColour = { new GradientColorKey(new Color(1f, 0.1f, 0.06f), 0f) };
        readonly GradientAlphaKey[] routeAlpha = new GradientAlphaKey[3];

        void Paths(float dt)
        {
            combatAge = sim.Phase == Phase.Combat ? combatAge + dt : 0f;
            float strength = menuOpen ? 0f : sim.Phase == Phase.Build ? 1f : Mathf.Clamp01(1f - (combatAge - 3f) / 2f);
            if (shownPaths != sim.PathVersion)
            {
                shownPaths = sim.PathVersion;
                while (paths.Count < sim.Paths.Count)
                {
                    var line = Draw.Line(transform, beam, 0.34f);
                    line.numCornerVertices = 4;
                    paths.Add(line);
                    for (int k = 0; k < 4; k++)
                    {
                        var pulse = Draw.Line(transform, beam, 0.3f, 3);
                        var fade = new Gradient(); // swells to its middle and dies again: no hard ends
                        fade.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.05f, 0.04f), 0f) },
                                     new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.6f), new GradientAlphaKey(0f, 1f) });
                        pulse.colorGradient = fade;
                        pulses.Add(pulse);
                    }
                }
                for (int i = 0; i < paths.Count; i++)
                {
                    int count = i < sim.Paths.Count ? sim.Paths[i].Count : 0;
                    paths[i].positionCount = count;
                    for (int p = 0; p < count; p++) paths[i].SetPosition(p, sim.Paths[i][p]);
                }
            }
            Nodes(strength, dt);
            for (int i = 0; i < paths.Count; i++)
            {
                bool on = strength > 0f && i < sim.Paths.Count;
                paths[i].enabled = on;
                float length = 0f;
                if (on) for (int p = 1; p < sim.Paths[i].Count; p++) length += Vector3.Distance(sim.Paths[i][p - 1], sim.Paths[i][p]);
                if (on)
                {
                    // A guide and not a laser: faint, and gone well before the routes draw together in front of you.
                    float gone = Mathf.Clamp01(1f - 34f / Mathf.Max(35f, length));
                    routeAlpha[0] = new GradientAlphaKey(0.13f * strength, 0f);
                    routeAlpha[1] = new GradientAlphaKey(0.13f * strength, Mathf.Max(0f, gone - 0.15f));
                    routeAlpha[2] = new GradientAlphaKey(0f, gone);
                    route.SetKeys(routeColour, routeAlpha);
                    paths[i].colorGradient = route;
                }
                for (int k = 0; k < 4; k++)
                {
                    var pulse = pulses[i * 4 + k];
                    float along = (Time.time * 14f + k * length / 4f) % Mathf.Max(1f, length);
                    pulse.enabled = on && strength > 0.5f && along < length - 13f;
                    if (!on) continue;
                    for (int p = 0; p < 3; p++) pulse.SetPosition(p, Along(sim.Paths[i], along - 1.3f * (2 - p)));
                }
            }
        }

        /// <summary>
        /// A prism hangs at every bend and split of a route, so the light never turns on nothing. Once the routes fade it goes dark,
        /// unless a Tesla coil can throw its arcs on through it: then it burns in your colour.
        /// </summary>
        void Nodes(float strength, float dt)
        {
            int count = Mathf.Min(sim.Relays.Count, 64);
            var glare = new ParticleSystem.Particle[menuOpen ? 0 : count * 3]; // a hot heart, its flare, and a wide haze
            while (relays.Count < count) relays.Add(Instantiate(relayModel, transform));
            for (int i = 0; i < relays.Count; i++)
            {
                // Only where a coil of yours can use them: out on a bare route they read as part of the gates.
                bool ours = false;
                Vector3 at = i < count ? sim.Relays[i] : default;
                if (i < count && !menuOpen) foreach (var t in sim.Turrets) ours |= t.Kind == TurretKind.Arc && !t.Disabled && Vector3.Distance(t.Position, at) < sim.Reach(t) + Sim.RelayReach;
                relays[i].SetActive(ours);
                if (!ours) continue;
                float lit = Mathf.Max(strength, 0.75f);
                relays[i].transform.localScale = Vector3.one * 1.3f;
                relays[i].transform.SetPositionAndRotation(at, Quaternion.Euler(0f, Time.time * 40f + i * 50f, 0f));
                var hue = new Color(0.03f, 0.6f, 1f);
                Tint(relays[i], hue);
                for (int layer = 0; layer < 3; layer++)
                {
                    float beat = Mathf.Sin(Time.time * (layer == 1 ? 9f : 3.1f) + i * 3 + layer);
                    var g = new ParticleSystem.Particle { position = at, startSize = layer == 0 ? 0.34f : layer == 1 ? 1.25f + 0.1f * beat : 2.9f + 0.25f * beat };
                    g.startColor = layer == 0 ? Color.Lerp(hue, Color.white, 0.8f) * new Color(1f, 1f, 1f, lit) : new Color(hue.r, hue.g, hue.b, (layer == 1 ? 0.5f : 0.13f) * lit);
                    g.remainingLifetime = g.startLifetime = 100f;
                    glare[i * 3 + layer] = g;
                }
            }
            nodes.SetParticles(glare, glare.Length);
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

        /// <summary>The blade, the nearest stasis well and the boss's beam sound for as long as they are on.</summary>
        void Hum(float dt)
        {
            Vector3? blade = null, well = null, ray = null;
            float swing = 0f;
            foreach (var hand in defense.Hands)
                if (hand.Tool == Tool.Saber && sim.SaberLit)
                {
                    blade = hand.At + hand.Facing * Vector3.forward * 0.6f;
                    swing = dt > 0f ? (blade.Value - bladeWas).magnitude / dt : 0f;
                    bladeWas = blade.Value;
                }
            foreach (var t in sim.Turrets)
                if (t.Kind == TurretKind.Stasis && !t.Disabled && (well == null || Vector3.Distance(Sim.WellEye(t), head.position) < Vector3.Distance(well.Value, head.position))) well = Sim.WellEye(t);
            if (sim.Boss != null && sim.Boss.Beam > Sim.BeamWarning) ray = Vector3.Lerp(sim.Boss.Position, sim.Boss.BeamAt, 0.6f);
            sound.Humming(dt, blade, swing, well, ray);
        }

        Vector3 bladeWas;

        void CoreLight(float dt)
        {
            hurt = Mathf.Max(0f, hurt - dt);
            float health = sim.Reactor / sim.ReactorMax;
            Color colour = health > 0.3f ? Color.Lerp(Crimson, Amber, health * 1.4f - 0.4f) : Crimson; // amber when well, red as it fails
            if (health <= 0.3f) colour *= 0.7f + 0.5f * Mathf.Abs(Mathf.Sin(sim.Time * 4f));
            if (hurt > 0f) colour = Color.Lerp(colour, Crimson, hurt * 2f);
            Shader.SetGlobalColor(CoreColour, colour * 0.9f);
            float pulse = 1f + (health <= 0.3f ? 0.35f : 0.22f) * Mathf.Sin(sim.Time * (health <= 0.3f ? 7f : 2.4f));
            Shader.SetGlobalFloat(CorePulse, pulse);
            coreLight.color = colour;
            coreLight.intensity = 15f * pulse; // its niche is close about it
            Shader.SetGlobalFloat(Alarm, Mathf.Max(health <= 0.3f ? 1f : 0f, hurt > 0f ? 0.7f : 0f));
            Halo(colour);
            Tint(reactor, Color.clear, 1f - health); // the reactor wears its damage too
            if (!menuOpen && Random.value < dt * 7f) // containment arcs leap between the manifolds
            {
                Vector3 round = Quaternion.Euler(0f, Random.value * 360f, 0f) * Vector3.forward * 0.72f;
                Arc(round + Vector3.up * 1.05f, Quaternion.Euler(0f, Random.Range(-50f, 50f), 0f) * round - Vector3.up * 1.05f, Color.Lerp(colour, White, 0.35f), 0.016f);
            }
            for (int i = 0; i < rings.Length; i++) rings[i].Rotate(0f, (i == 1 ? -16f : 11f) * (1.3f - health * 0.3f) * dt, 0f, Space.World);
        }

        void Watch()
        {
            var now = (sim.Flux, sim.Wave);
            if (now.Equals(shownWatch)) return;
            shownWatch = now;
            watchFlux.text = sim.Flux.ToString();
            watchRound.text = sim.RoundText;
        }

        /// <summary>The wrist display and every beam in the room give way to the menus.</summary>
        public void SetHud(bool on)
        {
            menuOpen = !on;
            watch.gameObject.SetActive(on);
            foreach (var c in callouts) c.Text.gameObject.SetActive(on && c.Age < 0.9f);
            bossDisplay.Find("Display").gameObject.SetActive(on);
            foreach (var e in effects) e.Line.enabled = on && e.Life > 0f;
            moteMesh.Clear();
            foreach (var w in waves.Values) w.SetActive(on);
            for (int i = 0; i < shots.Count; i++) shots[i].enabled = on && i < sim.Projectiles.Count;
            if (on) return;
            System.Array.Clear(lightLife, 0, lightLife.Length); // or a flash stays on the walls for as long as the game is paused
            Lights(0f);
            Paths(0f);
            Draft.Hide();
            orbs.Clear();
            steam.Clear();
            sound.Hush();
            // Nor may a gun on the wall poke into the panel: the next Render brings the weapons back.
            foreach (var t in sim.Turrets)
            {
                if (live.TryGetValue(t, out var gun)) gun.SetActive(false);
                if (live.TryGetValue(t.Parts, out var globe)) globe.SetActive(false);
                if (fittings.TryGetValue(t, out var bits)) bits.Root.gameObject.SetActive(false);
            }
            for (int k = 1; k < tools.Length; k++) // holstered things hang in front of it
            {
                meters[k].enabled = false;
                if (defense.Hands[0].Tool != (Tool)k && defense.Hands[1].Tool != (Tool)k) tools[k].SetActive(false);
            }
        }
    }
}
