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
        public GameObject fluxModel, podModel;
        public Transform[] levers;
        public Material glow, soft;
        public Transform leftHand, head;

        public Transform[] PaletteSlots { get; private set; }
        public Transform[] PaletteOrbs { get; private set; }
        TextMeshPro coreLabel;
        Transform nextPanel;
        static readonly int TintId = Shader.PropertyToID("_Tint");
        MaterialPropertyBlock tint;
        readonly object[] droneKeys = new object[256];
        readonly Core[] droneCores = new Core[256];

        static readonly Color Cyan = new Color(0.35f, 0.86f, 0.9f), Amber = new Color(1f, 0.55f, 0.05f),
            Crimson = new Color(1f, 0.1f, 0.2f), Gold = new Color(1f, 0.75f, 0.15f), Violet = new Color(0.55f, 0.4f, 1f),
            White = new Color(0.9f, 0.96f, 1f), Spark = new Color(1f, 0.62f, 0.2f);
        static readonly int CoreColour = Shader.PropertyToID("_CoreColor");

        class Effect { public LineRenderer Line; public float Life, Max; public Color Colour; public float Tail; }

        Defense defense;
        Sim sim;
        readonly Dictionary<object, GameObject> live = new Dictionary<object, GameObject>();
        readonly Dictionary<GameObject, Stack<GameObject>> pool = new Dictionary<GameObject, Stack<GameObject>>();
        readonly Dictionary<GameObject, GameObject> templateOf = new Dictionary<GameObject, GameObject>();
        readonly HashSet<object> seen = new HashSet<object>();
        readonly List<object> stale = new List<object>();
        readonly List<Effect> effects = new List<Effect>();
        readonly List<LineRenderer> shots = new List<LineRenderer>(), ghosts = new List<LineRenderer>(), breaches = new List<LineRenderer>();
        readonly ParticleSystem.Particle[] blips = new ParticleSystem.Particle[128];
        ParticleSystem dots;
        readonly LineRenderer[] radarRings = new LineRenderer[3];
        readonly Transform[] cards = new Transform[3];
        readonly TextMeshPro[] cardName = new TextMeshPro[3], cardText = new TextMeshPro[3];
        readonly MeshRenderer[] cardArt = new MeshRenderer[3];
        Transform draft, wrist;
        readonly Dictionary<object, float> born = new Dictionary<object, float>();
        Transform wave, waveContent, coreBar;
        TextMeshPro waveText;
        float waveAge = 99f, cardAge, cardExit, paletteAge;
        int pickedCard;
        bool warned;
        static readonly int FxPositions = Shader.PropertyToID("_FxPos"), FxColours = Shader.PropertyToID("_FxColor"), Alarm = Shader.PropertyToID("_Alarm");
        const int LightCount = 8; // matches Hull.shader
        readonly Vector4[] lightAt = new Vector4[LightCount], lightColour = new Vector4[LightCount], lightShown = new Vector4[LightCount];
        readonly float[] lightLife = new float[LightCount];
        ParticleSystem halo;
        readonly ParticleSystem.Particle[] haloParticle = new ParticleSystem.Particle[1];
        readonly float[] leverAngle = new float[3];
        ParticleSystem sparks;
        Transform radar, palette;
        TextMeshPro status, fluxText, coreText, incoming;
        readonly List<TextMeshPro> marks = new List<TextMeshPro>();
        readonly List<LineRenderer> offers = new List<LineRenderer>(); // where a held pod can go
        Phase lastPhase;
        GameAudio sound;
        Vector3 cardAnchor;
        readonly TextMeshPro[] slotCosts = new TextMeshPro[Content.Frames];
        readonly Mesh[] slotCards = new Mesh[Content.Frames];
        static readonly string[] TurretArt = { "repeater", "arcpylon", "raillance", "aegis", "siphon", "mortar", "laser", "missile", "flak", "minelayer", "pulse", "dronebay" };
        // Picture for each station upgrade, from ChainCell on.
        static readonly string[] StationArt = { "mod0", "mod1", "mod2", "mod3", "mod4", "mod5", "mod6", "mod7", "mod2", "mod7", "mod3", "mod5" };
        (Phase, int, int, int, int) shownStatus;
        (int, int, Core) shownPalette = (-1, -1, Core.Kinetic);
        float hurt;

        public GameObject ModelOf(object key) => live.TryGetValue(key, out var go) ? go : null;

        public void Initialise(Defense owner)
        {
            defense = owner;
            sim = owner.Sim;

            sparks = BuildSparks();
            BuildAtmosphere();
            sound = new GameAudio(transform);

            radar = new GameObject("Wrist Holo-Sphere").transform;
            radar.SetParent(transform, false);
            Draw.Globe(radar, glow, 0.09f, 0.0008f, new Color(0f, 0.9f, 1f, 0.35f));
            for (int i = 0; i < 3; i++)
                radarRings[i] = Draw.Circle(radar, glow, 0.09f * sim.Rings[i].radius / Balance.ShellRadius, 0.0012f, new Color(0.6f, 0.9f, 1f, 0.7f), Quaternion.identity);
            dots = BuildDots();
            // Wrist screen: the Echo lobby terminal, teal title over two underlined numbers.
            wrist = Ui.Node("Wrist Panel", radar, new Vector3(0f, 0.16f, 0f));
            Ui.Terminal(wrist, 0.23f, 0.145f, Ui.Screen);
            status = Ui.Text(wrist, "", 0.017f, 0f, 0.031f, Ui.TealBright);
            Ui.Text(wrist, "FLUX", 0.011f, -0.052f, 0.006f, Ui.Note);
            Ui.Text(wrist, "CORE", 0.011f, 0.052f, 0.006f, Ui.Note);
            fluxText = Ui.Text(wrist, "", 0.028f, -0.052f, -0.018f, Ui.Amber);
            coreText = Ui.Text(wrist, "", 0.028f, 0.052f, -0.018f, Ui.Blue);
            nextPanel = Ui.Node("Next Wave", wrist, new Vector3(0f, -0.115f, 0f));
            Ui.Terminal(nextPanel, 0.23f, 0.07f, Ui.Screen);
            incoming = Ui.Text(nextPanel, "", 0.0092f, 0f, 0f, Color.white, width: 0.22f);
            Ui.Gauge(wrist, new Vector2(0.082f, 0.004f), Ui.Amber, new Vector3(-0.093f, -0.04f, -0.001f), 5);
            coreBar = Ui.Gauge(wrist, new Vector2(0.082f, 0.004f), Color.white, new Vector3(0.011f, -0.04f, -0.001f), 5);

            palette = new GameObject("Build Palette").transform;
            palette.SetParent(transform, false);
            // Two rows of frame cards, a row of core rings above: touch a ring, then take a card.
            PaletteSlots = new Transform[Content.Frames];
            for (int k = 0; k < Content.Frames; k++)
            {
                var slot = new GameObject(Content.FrameNames[k]).transform;
                slot.SetParent(palette, false);
                int column = k % 6;
                float x = (column - 2.5f) * 0.096f;
                slot.localPosition = new Vector3(x, k < 6 ? 0.2f : 0.075f, x * x * 0.9f);
                var mini = Instantiate(turretModels[k], slot);
                mini.SetActive(true);
                mini.transform.localPosition = new Vector3(0f, 0.002f, -0.02f);
                mini.transform.localScale = Vector3.one * 0.034f;
                var tag = Ui.Node("tag", slot, Vector3.zero);
                slotCards[k] = Ui.Card(tag, new Vector2(0.088f, 0.116f), TurretArt[k], Color.white, 0.008f).GetComponent<MeshFilter>().sharedMesh;
                mini.SetActive(false); // the card art already shows the frame
                Ui.Text(tag, Content.FrameNames[k], 0.0115f, 0f, -0.028f, Color.white);
                slotCosts[k] = Ui.Text(tag, "", 0.011f, 0f, -0.044f, Ui.Note);
                PaletteSlots[k] = slot;
            }
            PaletteOrbs = new Transform[Content.Cores];
            for (int i = 0; i < Content.Cores; i++)
            {
                var orb = new GameObject(Content.CoreNames[i]).transform;
                orb.SetParent(palette, false);
                orb.localPosition = new Vector3((i - 4) * 0.062f, 0.3f, 0f);
                var ring = Instantiate(bandModel, orb);
                ring.SetActive(true);
                ring.transform.localScale = Vector3.one * 0.044f;
                ring.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
                Tint(ring, Content.CoreColours[i]);
                PaletteOrbs[i] = orb;
            }
            coreLabel = Ui.Text(palette, "", 0.018f, 0f, 0.345f, Color.white, width: 0.7f);
            palette.gameObject.SetActive(false);

            // Upgrades: the Echo "select game mode" screen, three picture cards on one terminal.
            draft = Ui.Node("Draft", transform);
            Ui.Terminal(draft, 1.08f, 0.73f, Ui.Backdrop);
            Ui.Header(draft, "SELECT MOD", "PICK ONE", -0.42f, 0.45f, 0.232f);
            Ui.Box(draft, 0f, -0.247f, 0.9f, 0.005f, 0f, Ui.Ink, 5);
            for (int i = 0; i < 3; i++)
            {
                var card = Ui.Node("Card", draft, new Vector3((i - 1) * 0.31f, -0.025f, -0.006f));
                cardArt[i] = Ui.Card(card, new Vector2(0.282f, 0.398f), "mod0", Color.white, 0.026f);
                cardName[i] = Ui.Text(card, "", 0.028f, 0f, -0.092f, Color.white);
                cardText[i] = Ui.Text(card, "", 0.022f, 0f, -0.148f, Ui.Note, width: 0.25f);
                cards[i] = card;
            }
            draft.gameObject.SetActive(false);

            // Wave banner: the floating title strip over the Echo terminal.
            wave = Ui.Node("Wave Banner", transform);
            waveContent = Ui.Node("content", wave);
            var strip = Ui.Node("strip", waveContent);
            strip.localRotation = Quaternion.Euler(0f, 0f, -3f);
            Ui.Box(strip, 0f, 0f, 0.48f, 0.082f, 0f, Ui.Screen, 4);
            Ui.Box(strip, 0f, -0.05f, 0.5f, 0.004f, 0f, Color.white, 5);
            waveText = Ui.Text(strip, "", 0.056f, 0f, 0f, Color.white);
            wave.gameObject.SetActive(false);

            for (int i = 0; i < sim.Rings.Length; i++) ghosts.Add(Draw.Circle(transform, glow, sim.Rings[i].radius, 0.12f, new Color(1f, 0.55f, 0.05f, 0.5f), Quaternion.identity, 96));
            foreach (var ghost in ghosts) ghost.enabled = false; // the view does not render while the title menu is up
            lastPhase = sim.Phase;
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
                var direction = new Vector3(Next(), Next(), Next()).normalized;
                particles[i].position = direction * Mathf.Lerp(5f, Balance.ShellRadius - 1f, (float)random.NextDouble());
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
            haloParticle[0].startSize = 10f;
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

        public void Render(float dt)
        {
            seen.Clear();
            Turrets(dt);
            Build();
            Enemies(dt);
            Loose();
            foreach (var pair in live) if (!seen.Contains(pair.Key)) stale.Add(pair.Key);
            foreach (var key in stale) Release(key);
            stale.Clear();

            Events();
            Effects(dt);
            Lights(dt);
            Projectiles();
            Telegraphs(dt);
            CoreLight(dt);
            Radar();
            Palette(dt);
            Cards(dt);
            WaveBanner(dt);
            lastPhase = sim.Phase;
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
            live.Remove(key);
        }

        void Tint(GameObject go, Color colour)
        {
            tint ??= new MaterialPropertyBlock();
            Vector4 linear = colour.linear * 1.6f;
            linear.w = 1f;
            tint.SetVector(TintId, linear);
            foreach (var renderer in go.GetComponentsInChildren<MeshRenderer>(true)) renderer.SetPropertyBlock(tint);
        }

        void Turrets(float dt)
        {
            foreach (var t in sim.Turrets)
            {
                bool fresh = !live.ContainsKey(t);
                var go = Get(t, turretModels[(int)t.Kind]);
                if (fresh)
                {
                    if (go.transform.Find("band") == null)
                    {
                        var band = Instantiate(bandModel, go.transform);
                        band.name = "band";
                        band.SetActive(true);
                        band.transform.localPosition = Vector3.zero;
                        // The Aegis has its own hoop at the usual radius, so its core ring goes outside it.
                        if (t.Kind == TurretKind.Aegis) band.transform.localScale = Vector3.one * 1.3f;
                    }
                    Tint(go, Content.CoreColours[(int)t.Core]);
                }
                born.TryGetValue(t, out float age);
                born[t] = age += dt;
                go.transform.localScale = Vector3.one * (1f + 0.15f * (t.Level - 1)) * (age < 0.5f ? Ui.Back(age * 2f) : 1f); // unfold on deploy
                Vector3 up = sim.SocketUp(t.Socket);
                Vector3 tangent = Vector3.Cross(up, sim.SocketPosition(t.Socket) - sim.Rings[t.Ring].transform.position).normalized;
                go.transform.SetPositionAndRotation(sim.SocketPosition(t.Socket) + up * 0.12f, Quaternion.LookRotation(tangent, up));

                var yaw = go.transform.Find("Yaw");
                if (yaw != null && !t.Disabled)
                {
                    Vector3 local = go.transform.InverseTransformDirection(t.Aim);
                    yaw.localRotation = Quaternion.Euler(0f, Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg, 0f);
                    var pitch = yaw.Find("Pitch");
                    float elevation = -Mathf.Asin(Mathf.Clamp(local.y, -0.6f, 1f)) * Mathf.Rad2Deg;
                    if (pitch != null) pitch.localRotation = Quaternion.Euler(elevation, 0f, 0f);
                }
                Vector3 muzzle = sim.Position(t);
                if (t.Silenced > 0f && Random.value < dt * 6f) Arc(muzzle, muzzle + Random.onUnitSphere * 0.7f, Violet, 0.015f);
                if (t.Leeches > 0 && Random.value < dt * 5f) Arc(muzzle, muzzle + Random.onUnitSphere * 0.5f, Crimson, 0.015f);
                if (t.Health < sim.MaxHealth(t) * 0.5f && Random.value < dt * 3f) Burst(muzzle, 4);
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
            }
        }

        /// <summary>Level tags over upgraded turrets, and rings showing where a held pod can go.</summary>
        void Build()
        {
            int n = 0;
            foreach (var t in sim.Turrets)
            {
                if (t.Level < 2) continue;
                if (n == marks.Count) marks.Add(Draw.Label(transform, 0.45f, Gold));
                var mark = marks[n++];
                mark.gameObject.SetActive(true);
                mark.text = t.Level == 2 ? "MK II" : "MK III";
                Vector3 over = sim.Position(t) + Vector3.up * 0.9f; // above and in front, even for turrets hanging under a ring
                mark.transform.position = over + (head.position - over).normalized * 0.6f;
                mark.transform.rotation = Quaternion.LookRotation(mark.transform.position - head.position);
            }
            for (int i = n; i < marks.Count; i++) marks[i].gameObject.SetActive(false);

            Pod held = null;
            foreach (var pod in sim.Pods) if (pod.Life < 0f) held = pod;
            while (offers.Count < sim.Sockets.Length) offers.Add(Draw.Circle(transform, glow, 0.9f, 0.06f, Cyan, Quaternion.identity, 32));
            for (int i = 0; i < offers.Count; i++)
            {
                var there = sim.Sockets[i].Turret;
                bool upgrade = held != null && held.Fresh && sim.CanUpgrade(held.Kind, held.Core, there);
                offers[i].enabled = held != null && (there == null || upgrade);
                if (!offers[i].enabled) continue;
                Draw.Tint(offers[i], upgrade ? Gold : Cyan);
                offers[i].transform.SetPositionAndRotation(sim.SocketPosition(i) + sim.SocketUp(i) * 0.2f,
                    Quaternion.LookRotation(sim.SocketUp(i)));
            }
        }

        void Enemies(float dt)
        {
            foreach (var e in sim.Enemies)
            {
                bool fresh = !live.ContainsKey(e);
                var go = Get(e, enemyModels[(int)e.Kind]);
                if (fresh) Tint(go, Content.TraitColours[(int)e.Trait]);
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
                Vector3 face = e.Kind == EnemyKind.Breacher ? -e.Position : e.Velocity;
                if (e.Clamped != null)
                {
                    Vector3 up = sim.SocketUp(e.Clamped.Socket);
                    go.transform.rotation = Quaternion.LookRotation(Vector3.Cross(up, Vector3.right).sqrMagnitude > 0.01f ? Vector3.Cross(up, Vector3.right) : Vector3.forward, up);
                }
                else if (e.Ring >= 0) go.transform.rotation = sim.Rings[e.Ring].transform.rotation;
                else if (face.sqrMagnitude > 0.05f)
                    go.transform.rotation = Quaternion.Slerp(go.transform.rotation, Quaternion.LookRotation(face), 1f - Mathf.Exp(-6f * dt));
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
                bool fresh = !live.ContainsKey(m);
                var go = Get(m, mineModel);
                if (fresh) Tint(go, Content.CoreColours[(int)m.Owner.Core]);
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
                var go = Get(pod, podModel);
                go.transform.SetPositionAndRotation(pod.Position, pod.Life < 0f ? Quaternion.identity : Quaternion.Euler(sim.Time * 200f, sim.Time * 140f, 0f));
            }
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

        void Telegraphs(float dt)
        {
            for (int i = 0; i < ghosts.Count; i++)
            {
                bool on = sim.ShiftWarning > 0f;
                ghosts[i].enabled = on;
                if (on) ghosts[i].transform.rotation = sim.ShiftPreview(i);
            }

            bool show = sim.Phase == Phase.Briefing || (sim.Phase == Phase.Combat && sim.Enemies.Count == 0);
            while (breaches.Count < sim.Breaches.Count) breaches.Add(Draw.Line(transform, glow, 0.5f));
            for (int i = 0; i < breaches.Count; i++)
            {
                bool on = show && i < sim.Breaches.Count;
                breaches[i].enabled = on;
                if (!on) continue;
                breaches[i].SetPosition(0, sim.Breaches[i] * (Balance.ShellRadius - 0.6f));
                breaches[i].SetPosition(1, sim.Breaches[i] * (Balance.CoreRadius + 1f));
                Draw.Tint(breaches[i], new Color(1f, 0.1f, 0.2f, 0.12f + 0.06f * Mathf.Sin(sim.Time * 5f)), 1f);
            }

            for (int r = 0; r < levers.Length; r++)
            {
                leverAngle[r] = Mathf.MoveTowards(leverAngle[r], sim.LeverReadyIn(r) > 22f ? 30f : -30f, dt * 180f);
                var handle = levers[r].Find("Handle");
                if (handle != null) handle.localRotation = Quaternion.Euler(leverAngle[r], 0f, 0f);
            }
        }

        public void PullLever(int ring) => Burst(levers[ring].position, 10);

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
        }

        // ---------------------------------------------------------------- wrist, palette, cards

        /// <summary>All radar blips are particles in one system: a single draw call.</summary>
        void Dot(int index, Vector3 world, Color colour, float size)
        {
            if (index >= blips.Length) return;
            blips[index].position = world * (0.09f / Balance.ShellRadius);
            blips[index].startColor = colour;
            blips[index].startSize = size;
            blips[index].remainingLifetime = blips[index].startLifetime = 100f;
        }

        ParticleSystem BuildDots()
        {
            var go = new GameObject("Blips");
            go.transform.SetParent(radar, false);
            var system = go.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = system.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.maxParticles = blips.Length;
            main.startSpeed = 0f;
            var emission = system.emission;
            emission.enabled = false;
            go.GetComponent<ParticleSystemRenderer>().sharedMaterial = soft;
            return system;
        }

        void Radar()
        {
            // Floats above the left wrist but stays world-aligned, so directions match the room.
            radar.position = leftHand.position + Vector3.up * 0.16f;
            radar.rotation = Quaternion.identity;
            for (int i = 0; i < 3; i++) radarRings[i].transform.localRotation = sim.Rings[i].transform.rotation;
            int n = 0;
            Dot(n++, Vector3.zero, Cyan, 0.014f);
            Dot(n++, head.position, White, 0.007f);
            foreach (var e in sim.Enemies) if (!e.Cloaked && n < blips.Length - 40) Dot(n++, e.Position, Crimson, e.Kind == EnemyKind.Hijacker ? 0.012f : 0.005f);
            foreach (var t in sim.Turrets) Dot(n++, sim.Position(t), t.Disabled || t.Health < sim.MaxHealth(t) * 0.5f ? new Color(1f, 1f, 0.1f) : Cyan, 0.005f);
            foreach (var cell in defense.cells) if (cell.gameObject.activeSelf) Dot(n++, cell.transform.position, Gold, 0.005f);
            foreach (var b in sim.Breaches) Dot(n++, b * Balance.ShellRadius, new Color(1f, 0.1f, 0.2f, 0.6f), 0.01f);
            dots.SetParticles(blips, Mathf.Min(n, blips.Length));
            wrist.rotation = Quaternion.LookRotation(wrist.position - head.position);
            wrist.gameObject.SetActive(!defense.PaletteOpen); // the palette takes its place, flux and all

            float health = sim.Reactor / sim.ReactorMax;
            coreBar.localScale = new Vector3(Mathf.Max(0.001f, health), 1f, 1f);
            var now = (sim.Phase, sim.Wave, Mathf.CeilToInt(sim.Phase == Phase.Combat ? sim.ShiftWarning : sim.PhaseTime),
                       sim.Flux, Mathf.RoundToInt(100f * health));
            if (now.Equals(shownStatus)) return; // rebuild the text only when it changes
            shownStatus = now;
            var coreColour = health > 0.6f ? Ui.Blue : health > 0.3f ? Ui.Amber : Ui.Red;
            Ui.Paint(coreBar.GetComponentInChildren<MeshFilter>().sharedMesh, coreColour.linear);
            coreText.color = coreColour;
            string line = sim.Phase switch
            {
                Phase.Briefing => $"WAVE {sim.Wave} IN {now.Item3}s",
                Phase.Combat => sim.ShiftWarning > 0f ? $"RING SHIFT {now.Item3}s" : $"WAVE {sim.Wave}/{Balance.Waves}",
                Phase.Intermission => $"CLEAR  next {now.Item3}s",
                Phase.Draft => "CHOOSE A MOD",
                Phase.Won => "CORE SECURED",
                _ => "CORE LOST",
            };
            status.text = line;
            nextPanel.gameObject.SetActive(sim.Phase == Phase.Briefing || sim.Phase == Phase.Draft || sim.Phase == Phase.Intermission);
            incoming.text = sim.Phase switch
            {
                Phase.Briefing or Phase.Draft => Incoming(sim.Wave),
                Phase.Intermission when sim.Wave < Balance.Waves => Incoming(sim.Wave + 1),
                _ => "",
            };
            fluxText.text = sim.Flux.ToString();
            coreText.text = now.Item5 + "%";
        }

        string Incoming(int wave)
        {
            var counts = new Dictionary<string, int>();
            foreach (var s in sim.Composition(wave))
            {
                string name = Content.Name(s.Kind, s.Trait);
                counts.TryGetValue(name, out int n);
                counts[name] = n + 1;
            }
            string text = $"WAVE {wave}";
            int shown = 0;
            foreach (var pair in counts) text += (shown++ % 2 == 0 ? "\n" : "   ") + $"{pair.Value} {pair.Key}";
            return text;
        }

        void Palette(float dt)
        {
            palette.gameObject.SetActive(defense.PaletteOpen);
            radar.gameObject.SetActive(!defense.PaletteOpen && sim.Phase != Phase.Draft); // neither may cover the other
            paletteAge = defense.PaletteOpen ? paletteAge + dt : 0f;
            if (!defense.PaletteOpen) return;
            Vector3 flat = Vector3.ProjectOnPlane(leftHand.position - head.position, Vector3.up);
            palette.SetPositionAndRotation(leftHand.position, Quaternion.LookRotation(flat.sqrMagnitude > 0.001f ? flat : Vector3.forward));
            for (int k = 0; k < PaletteSlots.Length; k++)
                PaletteSlots[k].localScale = Vector3.one * Ui.Back((paletteAge - k * 0.04f) * 5f); // fan out
            for (int i = 0; i < PaletteOrbs.Length; i++)
                PaletteOrbs[i].localScale = Vector3.one * (i == (int)defense.SelectedCore ? 1.35f : 0.85f);
            var now = (sim.Flux, sim.Mods.Count, defense.SelectedCore);
            if (now.Equals(shownPalette)) return;
            shownPalette = now;
            var core = defense.SelectedCore;
            coreLabel.text = $"FLUX {sim.Flux}   {Content.CoreNames[(int)core]} CORE: {Content.CoreText[(int)core]}";
            coreLabel.color = Content.CoreColours[(int)core];
            for (int k = 0; k < slotCosts.Length; k++)
            {
                int cost = sim.Cost((TurretKind)k, core);
                bool affordable = sim.Flux >= cost;
                slotCosts[k].text = "FLUX : " + cost;
                slotCosts[k].color = affordable ? Ui.Note : Ui.Red;
                Ui.Paint(slotCards[k], affordable ? Color.white : new Color(0.25f, 0.25f, 0.25f));
            }
        }

        public void CardPicked(int index) => pickedCard = index;

        void Cards(float dt)
        {
            bool on = sim.Phase == Phase.Draft;
            if (on && lastPhase != Phase.Draft)
            {
                // Placed once, within reach, in front of wherever the player is looking.
                Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
                if (forward == Vector3.zero) forward = Vector3.forward;
                var facing = Quaternion.LookRotation(forward);
                draft.SetPositionAndRotation(head.position + facing * new Vector3(0f, -0.1f, 0.6f), facing);
                cardAnchor = defense.player.transform.position;
                cardAge = 0f;
                for (int i = 0; i < 3; i++)
                {
                    var upgrade = Content.Upgrades[sim.Offer[i]];
                    string art = upgrade.Frame >= 0 ? TurretArt[upgrade.Frame]
                        : upgrade.Core >= 0 ? "mod0" : StationArt[upgrade.Boost - Boost.ChainCell];
                    cardArt[i].sharedMaterial = Ui.CardMaterial(art);
                    Ui.Paint(cardArt[i].GetComponent<MeshFilter>().sharedMesh, upgrade.Core >= 0 ? Content.CoreColours[upgrade.Core] : Color.white);
                    cardName[i].text = upgrade.Name.ToUpperInvariant();
                    cardText[i].text = upgrade.Text;
                }
            }
            cardAge += dt;
            cardExit = on ? 0.4f : cardExit - dt;
            Vector3 drift = defense.player.transform.position - cardAnchor;
            cardAnchor += drift;
            draft.position += drift;
            draft.gameObject.SetActive(on || cardExit > 0f);
            draft.localScale = Ui.Unfold(on ? cardAge * 3f : 1f) * (0.75f * (on ? 1f : Mathf.Clamp01(cardExit / 0.4f)));
            for (int i = 0; i < 3; i++)
                // Deal in one after another; on a pick the chosen card swells and the others shrink.
                cards[i].localScale = Vector3.one * (on ? Ui.Back((cardAge - 0.15f - i * 0.1f) * 4f) : i == pickedCard ? 1.2f : 0.7f);
        }

        void WaveBanner(float dt)
        {
            bool shift = sim.ShiftWarning > 0f;
            if ((sim.Phase == Phase.Combat && lastPhase != Phase.Combat) || (shift && !warned))
            {
                waveText.text = shift ? "RING SHIFT" : $"WAVE {sim.Wave}";
                waveAge = 0f;
            }
            warned = shift;
            waveAge += dt;
            wave.gameObject.SetActive(waveAge < 2.6f && sim.Phase != Phase.Draft);
            if (waveAge >= 2.6f) return;
            Vector3 forward = head.forward;
            wave.position = Vector3.Lerp(wave.position, head.position + forward * 1.4f + head.up * 0.3f, waveAge == dt ? 1f : 1f - Mathf.Exp(-5f * dt));
            wave.rotation = Quaternion.LookRotation(wave.position - head.position, head.up);
            waveContent.localScale = Ui.Unfold(Mathf.Min(waveAge * 3f, (2.6f - waveAge) * 3f));
        }

        /// <summary>Wrist and world UI give way to the menus.</summary>
        public void SetHud(bool on)
        {
            radar.gameObject.SetActive(on);
            if (!on)
            {
                palette.gameObject.SetActive(false);
                wave.gameObject.SetActive(false);
                draft.gameObject.SetActive(false);
            }
        }

        public int CardAt(Vector3 hand)
        {
            for (int i = 0; i < 3; i++)
                if (draft.gameObject.activeSelf && Vector3.Distance(hand, cards[i].position) < 0.12f) return i;
            return -1;
        }

    }
}
