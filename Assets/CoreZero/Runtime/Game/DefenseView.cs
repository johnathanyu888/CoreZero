using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace CoreZero
{
    /// <summary>Everything visible that follows the simulation. Holds no game state of its own.</summary>
    public class DefenseView : MonoBehaviour
    {
        [Header("Templates (inactive scene objects)")]
        public GameObject[] turretModels; // indexed by TurretKind
        public GameObject[] enemyModels;  // indexed by EnemyKind
        public GameObject fluxModel, podModel;
        public Transform[] levers;
        public Material glow;
        public Transform leftHand, head;

        public Transform[] PaletteSlots { get; private set; }

        static readonly Color Cyan = new Color(0f, 0.9f, 1f), Amber = new Color(1f, 0.55f, 0.05f),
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
        readonly Text[] cardText = new Text[3];
        readonly float[] leverAngle = new float[3];
        ParticleSystem sparks;
        Transform radar, palette;
        Text status, banner;
        Phase lastPhase;
        GameAudio sound;
        Vector3 cardAnchor;
        readonly Text[] slotTags = new Text[5];
        (Phase, int, int, int, int) shownStatus;
        (int, int) shownPalette = (-1, -1);
        float hurt;

        public GameObject ModelOf(object key) => live.TryGetValue(key, out var go) ? go : null;

        public void Initialise(Defense owner)
        {
            defense = owner;
            sim = owner.Sim;

            sparks = BuildSparks();
            sound = new GameAudio(transform);

            radar = new GameObject("Wrist Holo-Sphere").transform;
            radar.SetParent(transform, false);
            Draw.Globe(radar, glow, 0.09f, 0.0008f, new Color(0f, 0.9f, 1f, 0.35f));
            for (int i = 0; i < 3; i++)
                radarRings[i] = Draw.Circle(radar, glow, 0.09f * sim.Rings[i].radius / Balance.ShellRadius, 0.0012f, new Color(0.6f, 0.9f, 1f, 0.7f), Quaternion.identity);
            dots = BuildDots();
            status = Draw.Label(radar, new Vector2(520f, 220f), 34, White);
            status.transform.parent.localPosition = new Vector3(0f, 0.135f, 0f);
            status.transform.parent.localScale = Vector3.one * 0.0005f;

            palette = new GameObject("Build Palette").transform;
            palette.SetParent(transform, false);
            PaletteSlots = new Transform[turretModels.Length];
            for (int k = 0; k < turretModels.Length; k++)
            {
                var slot = new GameObject(Balance.Turrets[k].Name).transform;
                slot.SetParent(palette, false);
                float a = Mathf.Lerp(-70f, 70f, k / 4f) * Mathf.Deg2Rad;
                slot.localPosition = new Vector3(Mathf.Sin(a) * 0.24f, 0.08f + Mathf.Cos(a) * 0.08f, 0f);
                var mini = Instantiate(turretModels[k], slot);
                mini.SetActive(true);
                mini.transform.localPosition = Vector3.down * 0.04f;
                mini.transform.localScale = Vector3.one * 0.06f;
                var tag = Draw.Label(slot, new Vector2(240f, 80f), 26, White);
                tag.transform.parent.localPosition = Vector3.down * 0.075f;
                tag.transform.parent.localScale = Vector3.one * 0.0004f;
                slotTags[k] = tag;
                PaletteSlots[k] = slot;
            }
            palette.gameObject.SetActive(false);

            for (int i = 0; i < 3; i++)
            {
                // Holo cards: thin framed translucent panels.
                var card = new GameObject("Holo Card").transform;
                card.SetParent(transform, false);
                var frame = Draw.Line(card, glow, 0.006f, 4, true);
                frame.SetPositions(new[] { new Vector3(-0.16f, -0.2f), new Vector3(0.16f, -0.2f), new Vector3(0.16f, 0.2f), new Vector3(-0.16f, 0.2f) });
                Draw.Tint(frame, Cyan);
                var fill = Draw.Line(card, glow, 0.4f);
                fill.SetPositions(new[] { new Vector3(-0.16f, 0f, 0.005f), new Vector3(0.16f, 0f, 0.005f) });
                Draw.Tint(fill, new Color(0f, 0.6f, 0.8f, 0.12f));
                cardText[i] = Draw.Label(card, new Vector2(290f, 380f), 34, White);
                cardText[i].transform.parent.localPosition = new Vector3(0f, 0f, -0.006f);
                card.gameObject.SetActive(false);
                cards[i] = card;
            }

            banner = Draw.Label(transform, new Vector2(1400f, 300f), 90, White);
            for (int i = 0; i < sim.Rings.Length; i++) ghosts.Add(Draw.Circle(transform, glow, sim.Rings[i].radius, 0.12f, new Color(1f, 0.55f, 0.05f, 0.5f), Quaternion.identity, 96));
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
            renderer.sharedMaterial = glow;
            renderer.renderMode = ParticleSystemRenderMode.Stretch; // thin radial streaks
            renderer.velocityScale = 0.06f;
            renderer.lengthScale = 2f;
            system.Play();
            return system;
        }

        public void Render(float dt)
        {
            seen.Clear();
            Turrets(dt);
            Enemies(dt);
            Loose();
            foreach (var pair in live) if (!seen.Contains(pair.Key)) stale.Add(pair.Key);
            foreach (var key in stale) Release(key);
            stale.Clear();

            Events();
            Effects(dt);
            Projectiles();
            Telegraphs(dt);
            CoreLight(dt);
            Radar();
            Palette();
            Cards();
            Banner();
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

        void Turrets(float dt)
        {
            foreach (var t in sim.Turrets)
            {
                var go = Get(t, turretModels[(int)t.Kind]);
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
                if (t.Health < Balance.Turrets[(int)t.Kind].Health * 0.5f && Random.value < dt * 3f) Burst(muzzle, 4);
                if (t.Overdrive > 0f && Random.value < dt * 8f) Arc(muzzle + Vector3.down * 0.4f, muzzle + Random.onUnitSphere * 0.8f, Gold, 0.02f);
                if (t.Kind == TurretKind.Aegis && !t.Disabled && Random.value < dt * 5f)
                {
                    // Dome shimmer: short arcs of latitude on the shield sphere.
                    Vector3 a = Random.onUnitSphere * Balance.Turrets[3].Range;
                    Segment(muzzle + a, muzzle + Quaternion.AngleAxis(14f, Vector3.up) * a, t.Overdrive > 0f ? Gold : Cyan, 0.05f, 0.5f, 1f);
                }
                if (t.Kind == TurretKind.Siphon && !t.Disabled && Random.value < dt * 10f)
                    foreach (var e in sim.Enemies)
                        if (Vector3.Distance(e.Position, muzzle) < Balance.Turrets[4].Range) Segment(muzzle, e.Position, Cyan, 0.012f, 0.1f, 0.2f);
            }
        }

        void Enemies(float dt)
        {
            foreach (var e in sim.Enemies)
            {
                var go = Get(e, enemyModels[(int)e.Kind]);
                go.transform.position = e.Position;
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

        void Events()
        {
            foreach (var fx in sim.Events)
            {
                sound.Play(fx);
                switch (fx.Kind)
                {
                    case FxKind.Tracer: Segment(fx.From, fx.To, Spark, 0.035f, 0.07f, 0.05f); Burst(fx.To, 2); break;
                    case FxKind.Arc: Arc(fx.From, fx.To, Violet, 0.05f); break;
                    case FxKind.Beam: Segment(fx.From, fx.To, Cyan, 0.14f, 0.18f, 0.6f); break;
                    case FxKind.Burst: Burst(fx.From, 40); break;
                    case FxKind.Deploy: Burst(fx.From, 24); break;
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
                Draw.Tint(shots[i], p.Hostile ? Crimson : Cyan, 0f);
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
            go.GetComponent<ParticleSystemRenderer>().sharedMaterial = glow;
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
            foreach (var e in sim.Enemies) Dot(n++, e.Position, Crimson, e.Kind == EnemyKind.Hijacker ? 0.012f : 0.005f);
            foreach (var t in sim.Turrets) Dot(n++, sim.Position(t), t.Disabled || t.Health < 50f ? new Color(1f, 1f, 0.1f) : Cyan, 0.005f);
            foreach (var cell in defense.cells) if (cell.gameObject.activeSelf) Dot(n++, cell.transform.position, Gold, 0.005f);
            foreach (var b in sim.Breaches) Dot(n++, b * Balance.ShellRadius, new Color(1f, 0.1f, 0.2f, 0.6f), 0.01f);
            dots.SetParticles(blips, Mathf.Min(n, blips.Length));
            status.transform.parent.rotation = Quaternion.LookRotation(status.transform.position - head.position);

            var now = (sim.Phase, sim.Wave, Mathf.CeilToInt(sim.Phase == Phase.Combat ? sim.ShiftWarning : sim.PhaseTime),
                       sim.Flux, Mathf.RoundToInt(100f * sim.Reactor / sim.ReactorMax));
            if (now.Equals(shownStatus)) return; // rebuild the text only when it changes
            shownStatus = now;
            string line = sim.Phase switch
            {
                Phase.Briefing => $"WAVE {sim.Wave} IN {now.Item3}s",
                Phase.Combat => sim.ShiftWarning > 0f ? $"RING SHIFT {now.Item3}s" : $"WAVE {sim.Wave}/{Balance.Waves}",
                Phase.Intermission => $"CLEAR  next {now.Item3}s",
                Phase.Draft => "CHOOSE A MOD",
                Phase.Won => "CORE SECURED",
                _ => "CORE LOST",
            };
            status.text = $"{line}\nFLUX {sim.Flux}   CORE {now.Item5}%";
        }

        void Palette()
        {
            palette.gameObject.SetActive(defense.PaletteOpen);
            radar.gameObject.SetActive(!defense.PaletteOpen); // they share the space over the wrist
            if (!defense.PaletteOpen) return;
            Vector3 flat = Vector3.ProjectOnPlane(leftHand.position - head.position, Vector3.up);
            palette.SetPositionAndRotation(leftHand.position, Quaternion.LookRotation(flat.sqrMagnitude > 0.001f ? flat : Vector3.forward));
            var now = (sim.Flux, sim.Mods.Count);
            if (now.Equals(shownPalette)) return;
            shownPalette = now;
            for (int k = 0; k < slotTags.Length; k++)
            {
                slotTags[k].text = $"{Balance.Turrets[k].Name}\n{sim.Cost((TurretKind)k)}";
                slotTags[k].color = sim.Flux >= sim.Cost((TurretKind)k) ? White : new Color(1f, 0.3f, 0.35f);
            }
        }

        void Cards()
        {
            bool on = sim.Phase == Phase.Draft;
            if (on && lastPhase != Phase.Draft)
            {
                // Placed once, in front of wherever the player is looking.
                Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
                if (forward == Vector3.zero) forward = Vector3.forward;
                var facing = Quaternion.LookRotation(forward);
                cardAnchor = defense.player.transform.position;
                for (int i = 0; i < 3; i++)
                {
                    cards[i].SetPositionAndRotation(head.position + facing * new Vector3((i - 1) * 0.36f, -0.12f, 0.55f), facing * Quaternion.Euler(0f, (i - 1) * 22f, 0f));
                    cardText[i].text = Balance.ModText[(int)sim.Offer[i]];
                }
            }
            Vector3 drift = defense.player.transform.position - cardAnchor;
            cardAnchor += drift;
            foreach (var card in cards)
            {
                card.position += drift;
                card.gameObject.SetActive(on);
            }
        }

        public int CardAt(Vector3 hand)
        {
            for (int i = 0; i < 3; i++)
                if (cards[i].gameObject.activeSelf && Vector3.Distance(hand, cards[i].position) < 0.18f) return i;
            return -1;
        }

        void Banner()
        {
            bool end = sim.Phase == Phase.Won || sim.Phase == Phase.Lost;
            banner.text = end ? (sim.Phase == Phase.Won ? "CORE SECURED" : "CORE LOST") + "\npull both triggers to restart" : "";
            if (!end) return;
            banner.color = sim.Phase == Phase.Won ? Cyan : White; // red on a red-lit arena is unreadable
            var t = banner.transform.parent;
            t.position = head.position + head.forward * 2f;
            t.rotation = Quaternion.LookRotation(head.forward);
        }
    }
}
