using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace CoreZero
{
    /// <summary>What bosses, blackouts, the purge and the combos look like.</summary>
    public partial class DefenseView
    {
        [Header("Bosses and the bay's events")]
        public GameObject[] bossModels; // by BossDef.Hull
        public GameObject fieldModel;   // a shield-bearer's
        public Transform bossDisplay;   // hangs from the first truss

        public DraftBoard Draft { get; private set; }
        ParticleSystem steam, orbs;
        Transform bossBar, shieldBar, bossBack;
        readonly Transform[] marks = new Transform[2];
        TextMeshPro bossName, bossNote;
        string shownNote = "";
        Light[] house;
        float[] houseFull;
        Color ambientFull, fogFull;
        bool torchLit;
        float dark, lastDark = -1f, critical, steamDue;
        static readonly int Dark = Shader.PropertyToID("_Dark");
        readonly List<ParticleSystem.Particle> glowing = new List<ParticleSystem.Particle>();
        ParticleSystem.Particle[] glowingNow = new ParticleSystem.Particle[64];

        class Callout { public TextMeshPro Text; public Vector3 At; public float Age = 9f; }
        readonly Callout[] callouts = new Callout[6];
        const float BarWide = 5.2f;

        void BuildEvents(System.Func<string, int, ParticleSystem> still)
        {
            steam = still("Steam", 400);
            orbs = still("Orbs", 64);
            Draft = new DraftBoard(defense, glow);

            for (int i = 0; i < callouts.Length; i++)
            {
                callouts[i] = new Callout { Text = CoreZero.Draw.Label(transform, 0.5f, White, width: 8f) };
                callouts[i].Text.gameObject.SetActive(false);
            }

            // Wide red bar with a tick at every stage and the name under it, as in Deep Rock Galactic: Survivor.
            var face = Ui.Node("Display", bossDisplay, new Vector3(0f, 0f, -0.15f));
            Ui.Glass(face, new Vector2(5.66f, 0.86f), 0.02f, new Color(0.002f, 0.004f, 0.006f, 0.96f), 0, "HoloBar", new Vector3(0f, 0f, 0.01f)); // a dark screen behind the lettering
            bossBack = Ui.Node("back", face);
            Ui.Glass(bossBack, new Vector2(BarWide, 0.22f), 0f, new Color(0.05f, 0.01f, 0.01f, 0.95f), 1, "HoloBar", new Vector3(0f, 0.13f, 0f));
            Transform Gauge(Color colour, float height, float y, int order)
            {
                var node = Ui.Node("bar", face, new Vector3(-BarWide / 2f, y, -0.01f * order));
                Ui.Glass(node, new Vector2(BarWide, height), 0f, colour, order, "HoloBar", new Vector3(BarWide / 2f, 0f, 0f));
                return node;
            }
            bossBar = Gauge(new Color(1.3f, 0.03f, 0.02f, 1f), 0.19f, 0.13f, 2);
            shieldBar = Gauge(new Color(1.5f, 0.5f, 0.05f, 1f), 0.05f, 0.27f, 3);
            for (int i = 0; i < 2; i++)
            {
                marks[i] = Ui.Node("mark", face);
                Ui.Glass(marks[i], new Vector2(0.05f, 0.3f), 0f, new Color(1.5f, 0.6f, 0.1f, 1f), 4, "HoloBar", new Vector3(0f, 0.13f, -0.05f));
            }
            bossName = Ui.Label(face, 0.28f, 0f, -0.19f, White, TextAlignmentOptions.Center, BarWide);
            bossNote = Ui.Label(face, 0.38f, 0f, 0.02f, White, TextAlignmentOptions.Center, BarWide);

            house = System.Array.FindAll(FindObjectsByType<Light>(FindObjectsSortMode.None), l => l != coreLight && l != bladeLight);
            houseFull = System.Array.ConvertAll(house, l => l.intensity);
            (ambientFull, fogFull) = (RenderSettings.ambientLight, RenderSettings.fogColor);
            Shader.SetGlobalFloat(Dark, 0f); // globals outlive the scene
        }

        /// <summary>The grid failing: a slow stutter of the lamps (under three a second), then only the red beacons.</summary>
        void Blackout(float dt)
        {
            dark = Mathf.MoveTowards(dark, sim.Blackout ? 1f : 0f, dt * 0.6f);
            float now = dark <= 0f || dark >= 1f ? dark : (int)(Time.time * 5f) % 2 == 0 ? dark : dark * 0.35f;
            // In the dark the last light slot belongs to what is in the hand: a lamp thrown ahead of a gun, or the blade's own glow.
            const int own = LightCount - 1;
            bool torch = false;
            if (dark > 0.3f)
                foreach (var hand in defense.Hands)
                {
                    bool lit = hand.Tool == Tool.Saber && sim.SaberLit;
                    if (hand.Tool == Tool.None || hand.Tool == Tool.Saber && !lit) continue;
                    Vector3 at = hand.At + (lit ? hand.Facing * Vector3.forward * 0.6f + head.forward * 1.5f : hand.Facing * Vector3.forward * 4f);
                    lightAt[own] = new Vector4(at.x, at.y, at.z, lit ? 12f : 11f);
                    lightColour[own] = (Vector4)((lit ? Cyan : new Color(0.8f, 0.92f, 1f)).linear * (quest ? 1.2f : 2.2f));
                    lightLife[own] = 1f;
                    torch = true;
                }
            if (!torch && torchLit) lightLife[own] = 0f;
            torchLit = torch;
            if (now == lastDark) return;
            lastDark = now;
            Shader.SetGlobalFloat(Dark, now);
            for (int i = 0; i < house.Length; i++) house[i].intensity = houseFull[i] * (1f - 0.93f * now);
            RenderSettings.ambientLight = ambientFull * (1f - 0.8f * now);
            RenderSettings.fogColor = Color.Lerp(fogFull, new Color(0.02f, 0.008f, 0.01f), now);
        }

        /// <summary>The big board: the boss's bar, or what the whole bay needs to know.</summary>
        void Board(float dt)
        {
            var boss = sim.Boss;
            bool on = boss != null && !boss.Dead;
            foreach (var part in new[] { bossBar, shieldBar, bossBack, bossName.transform }) part.gameObject.SetActive(on);
            for (int i = 0; i < marks.Length; i++)
            {
                marks[i].gameObject.SetActive(on && i < boss.Boss.Stages - 1);
                if (on) marks[i].localPosition = new Vector3(BarWide * ((i + 1f) / boss.Boss.Stages - 0.5f), 0f, 0f);
            }
            string note = "";
            float health = sim.Reactor / sim.ReactorMax;
            if (on)
            {
                int pods = sim.PodsLeft(boss);
                string name = boss.Boss.Name + (pods > 0 ? $"   <color=#FF9A30>BREAK {pods} POD{(pods == 1 ? "" : "S")}</color>" : boss.Barrier > 0f ? "   <color=#FF9A30>SHIELD UP</color>" : "   <color=#FF5040>CORE EXPOSED</color>");
                if (bossName.text != name) bossName.text = name;
                bossBar.localScale = new Vector3(Mathf.Max(0.001f, boss.Health / boss.MaxHealth), 1f, 1f);
                shieldBar.localScale = new Vector3(Mathf.Clamp(boss.Barrier / (boss.MaxHealth * 0.08f), 0.001f, 1f), 1f, 1f);
            }
            else if (health <= 0.3f) note = $"<color=#FF4030>REACTOR CRITICAL  {Mathf.CeilToInt(health * 100f)}%</color>";
            else if (sim.Blackout) note = "<color=#FF4030>POWER GRID FAILURE</color>";
            else if (sim.Phase == Phase.Build && sim.Draft.Count > 0) note = "AUGMENT READY";
            else if (sim.Phase == Phase.Build && sim.Wave % 5 == 0) note = $"NEXT: <color=#FF9A30>{BossRegistry.For(sim.Wave).Name}</color>";
            else if (sim.Phase == Phase.Build && Sim.DarkRound(sim.Wave)) note = "NEXT: <color=#FF9A30>GRID FAILURE EXPECTED</color>";
            else note = $"ROUND {sim.Wave}   <color=#8FA4B8>{sim.Score}</color>";
            if (note != shownNote) bossNote.text = shownNote = note;

            // Below 30% the siren comes round again every few seconds.
            critical = health <= 0.3f && sim.Phase == Phase.Combat ? critical + dt : 0f;
            if (critical < 7f) return;
            critical = 0f;
            sound.Play(new Fx(FxKind.Critical, Vector3.zero));
        }

        void Say(string word, Vector3 at, Color colour)
        {
            Callout free = callouts[0];
            foreach (var c in callouts) if (c.Age > free.Age) free = c;
            if (free.Age < 0.35f) return; // enough words in the air
            free.Age = 0f;
            free.At = at + Vector3.up * 0.8f;
            free.Text.text = word;
            free.Text.color = colour;
        }

        void Callouts(float dt)
        {
            foreach (var c in callouts)
            {
                c.Age += dt;
                bool on = c.Age < 0.9f;
                c.Text.gameObject.SetActive(on);
                if (!on) continue;
                // Pops up, hangs, drifts off: the same size to the eye wherever it happens.
                Vector3 at = c.At + Vector3.up * (c.Age * 0.9f);
                float far = Vector3.Distance(at, head.position);
                c.Text.transform.SetPositionAndRotation(at, Quaternion.LookRotation(at - head.position));
                c.Text.transform.localScale = Vector3.one * (Mathf.Clamp(far, 2f, 30f) * 0.07f * Ui.Back(c.Age * 7f));
                c.Text.alpha = Mathf.Clamp01((0.9f - c.Age) * 4f);
            }
        }

        /// <summary>Four small ticks round where your shot went in.</summary>
        void HitMark(Vector3 at)
        {
            float size = Vector3.Distance(at, head.position) * 0.016f;
            foreach (var (x, y) in new[] { (1f, 1f), (-1f, 1f), (1f, -1f), (-1f, -1f) })
            {
                Vector3 way = (head.right * x + head.up * y) * size;
                Segment(at + way * 0.45f, at + way, White, size * 0.16f, 0.12f, 1f);
            }
        }

        void Orb(Vector3 at, Color hue, float size)
        {
            if (glowing.Count > 60) return;
            for (int layer = 0; layer < 3; layer++)
                glowing.Add(new ParticleSystem.Particle
                {
                    position = at, startSize = size * (layer == 0 ? 0.55f : layer == 1 ? 1.5f + 0.15f * Mathf.Sin(Time.time * 15f) : 3.2f), remainingLifetime = 100f, startLifetime = 100f,
                    startColor = layer == 0 ? Color.Lerp(hue, Color.white, 0.75f) : new Color(hue.r, hue.g, hue.b, layer == 1 ? 0.7f : 0.16f)
                });
        }

        /// <summary>Everything drawn afresh each frame: bombs and where they will go, fuses, the boss's beam, the purge front.</summary>
        void Hazards(float dt)
        {
            float frame = Once(dt);
            glowing.Clear();
            foreach (var p in sim.Projectiles)
            {
                if (!p.Bomb) continue;
                Color hue = p.Hostile ? Amber : Cyan;
                Orb(p.Position, hue, 0.55f);
                Flash(p.Position, hue, 6f, 0.05f);
                if (!p.Hostile || p.Held) continue;
                var line = Free(); // its path to come
                line.Line.positionCount = 14;
                Vector3 at = p.Position, way = p.Velocity;
                for (int k = 0; k < 14; k++) { line.Line.SetPosition(k, at); for (int s = 0; s < 2; s++) { way += p.Lob * 0.13f; at += way * 0.13f; } }
                Finish(line, p.Position, new Color(Amber.r, Amber.g, Amber.b, 0.3f), 0.03f, 1f, frame);
            }
            foreach (var e in sim.Enemies)
            {
                if (e.Kind == EnemyKind.Bruiser && e.Fuse > 0f) Orb(e.Position, Crimson, 0.5f + 0.35f * Mathf.Abs(Mathf.Sin(e.Fuse * (3f + e.Fuse))));
                if (e.Kind == EnemyKind.Artillery && e.Timer < 1.4f && e.Launched < 8 && e.Stun <= 0f && e.Position.magnitude < EnemyRegistry.Of(e.Kind).Range)
                    Orb(e.Position + e.Facing * 0.9f + Vector3.up * 0.4f, Amber, 0.5f * (1f - Mathf.Max(0f, e.Timer) / 1.4f));
                if (e.Parent != null) // its exhaust, and the line that keeps the core shut
                {
                    Vector3 back = e.Position - e.Facing * 1.35f;
                    Segment(back, back - e.Facing * Random.Range(1.2f, 2f), Amber, 0.22f, frame, 0f);
                    Segment(e.Position, e.Parent.Position, new Color(Amber.r, Amber.g, Amber.b, 0.35f + 0.25f * Mathf.Sin(Time.time * 9f)), 0.06f, frame, 1f);
                }
                if (e.Kind == EnemyKind.Boss && e.Beam >= 0f) Sweep(e, frame);
            }
            while (glowingNow.Length < glowing.Count) glowingNow = new ParticleSystem.Particle[glowingNow.Length * 2];
            glowing.CopyTo(glowingNow);
            orbs.SetParticles(glowingNow, glowing.Count);

            if (sim.Jammed > 0f)
                foreach (var hand in defense.Hands)
                    if (hand.Tool != Tool.None && Random.value < dt * 20f) Arc(hand.At, hand.At + Random.onUnitSphere * 0.25f, Amber, 0.006f);

            if (sim.PurgeFront < 0f) return;
            // The sweep: a wall of white steam with plasma in it, out of the trench and down the bay.
            steamDue += Mathf.Min(dt, 0.05f) * 170f;
            for (; steamDue >= 1f; steamDue--)
                steam.Emit(new ParticleSystem.EmitParams
                {
                    position = new Vector3(Random.Range(-26f, 26f), Random.Range(-16f, -7f), sim.PurgeFront + Random.Range(-2.5f, 0.8f)), startSize = Random.Range(2.4f, 5.5f), startLifetime = Random.Range(0.3f, 0.6f),
                    velocity = new Vector3(0f, Random.Range(6f, 14f), 20f), startColor = Random.value < 0.4f ? new Color(0.1f, 0.6f, 1f, 0.24f) : new Color(0.6f, 0.85f, 1f, 0.06f)
                }, 1);
            if (Random.value < dt * 30f) // plasma jumps along the front
            {
                float x = Random.Range(-24f, 18f);
                Arc(new Vector3(x, Random.Range(-13f, -5f), sim.PurgeFront), new Vector3(x + Random.Range(3f, 7f), Random.Range(-11f, -1.5f), sim.PurgeFront), new Color(0.25f, 0.75f, 1f), 0.07f);
            }
            Segment(new Vector3(-27f, -15f, sim.PurgeFront), new Vector3(27f, -15f, sim.PurgeFront), new Color(0.2f, 0.7f, 1f, 0.7f), 0.5f, frame, 1f); // where it comes up through the grating
            Flash(new Vector3(0f, -8f, sim.PurgeFront), new Color(0.35f, 0.8f, 1f) * 1.5f, 26f, 0.12f);
        }

        /// <summary>The warning is a hair of red light that shows where the sweep begins and ends; then the beam itself.</summary>
        void Sweep(Enemy boss, float frame)
        {
            Vector3 nose = Sim.Nose(boss);
            if (boss.Beam < Sim.BeamWarning)
            {
                float beat = 0.35f + 0.35f * Mathf.Sin(boss.Beam * 14f);
                Segment(nose, boss.BeamAt, new Color(1f, 0.05f, 0.03f, 0.9f), 0.06f, frame, 1f);
                Segment(boss.BeamFrom, boss.BeamTo, new Color(1f, 0.05f, 0.03f, beat), 0.1f, frame, 1f); // the line it will draw
                Orb(nose, Crimson, 0.3f + 0.6f * boss.Beam / Sim.BeamWarning);
                return;
            }
            Segment(nose, boss.BeamAt, Crimson, 0.75f, frame, 1f);
            Segment(nose, boss.BeamAt, White, 0.22f, frame, 1f);
            Orb(nose, Crimson, 1f);
            if (Random.value < 0.6f) Splash(boss.BeamAt, (nose - boss.BeamAt).normalized, Crimson, 2.6f);
            Flash(boss.BeamAt, Crimson, 9f, 0.1f);
        }
    }
}
