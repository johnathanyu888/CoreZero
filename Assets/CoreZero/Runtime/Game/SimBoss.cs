using System.Collections.Generic;
using UnityEngine;

namespace CoreZero
{
    /// <summary>Bosses, the bay's own events, and the augments drafted between rounds.</summary>
    public partial class Sim
    {
        // ---------------------------------------------------------------- bosses

        /// <summary>The boss in the arena, if any. Its pods are enemies of their own, bolted to it.</summary>
        public Enemy Boss { get; private set; }
        /// <summary>No push, pull or stun moves a boss or its pods.</summary>
        static bool Fixed(Enemy e) => e.Kind == EnemyKind.Boss || e.Parent != null;

        public int PodsLeft(Enemy boss)
        {
            int n = 0;
            foreach (var e in Enemies) if (e.Parent == boss && !e.Dead) n++;
            return n;
        }
        /// <summary>A core cannot be hurt while a pod still shields it.</summary>
        public bool Sealed(Enemy e) => e.Kind == EnemyKind.Boss && PodsLeft(e) > 0;

        public const float BeamWarning = 1.6f, BeamSweep = 3f, BeamRest = 7f;

        public Enemy SpawnBoss(BossDef def, Vector3 at)
        {
            var boss = Spawn(EnemyKind.Boss, at);
            boss.Boss = def;
            boss.Girth = def.Hull == 2 ? 2.4f : def.Size * 0.9f;
            boss.Health = boss.MaxHealth = def.Health * Balance.HealthScale(Wave) * Run.Toughness;
            boss.Timer = 4f;
            boss.Beam = -BeamRest;
            Boss = boss;
            BoltPods(boss);
            Events.Add(new Fx(FxKind.Siren, at));
            return boss;
        }

        void BoltPods(Enemy boss)
        {
            foreach (var place in boss.Boss.Pods)
            {
                Vector3 mount = place * boss.Boss.Size;
                var pod = Spawn(EnemyKind.Pod, boss.Position + Quaternion.LookRotation(boss.Facing) * mount);
                pod.Parent = boss;
                pod.Girth = boss.Boss.Hull == 2 ? 1.6f : 1.25f;
                pod.Mount = mount;
                pod.Health = pod.MaxHealth = boss.Boss.PodHealth * Balance.HealthScale(Wave) * Run.Toughness;
            }
        }

        /// <summary>It comes down the middle of the bay a station at a time, sweeps its beam, calls its swarm, and lobs bombs.</summary>
        void Command(Enemy b, float dt, Vector3 player)
        {
            float bow = b.Boss.Bow * b.Boss.Size;
            var station = new Vector3(Mathf.Sin(Time * 0.25f) * 2f, b.Boss.Lift + Mathf.Sin(Time * 0.31f) * 0.9f, Mathf.Max(20f + bow, 68f - 13f * b.Stage - 0.45f * b.Age)); // in the end every weapon can reach it
            b.Velocity = Vector3.ClampMagnitude(station - b.Position, b.Position.z > Layout.Engage ? 30f : 7f);
            b.Position += b.Velocity * dt;
            b.Facing = Vector3.back;
            b.Stun = 0f;
            bool arrived = Mathf.Abs(b.Position.z - station.z) < 3f;
            b.Timer -= dt;
            if (arrived && b.Timer <= 0f)
            {
                b.Timer = 11f;
                if (Enemies.Count < 24)
                    for (int i = 0; i < b.Boss.Brood; i++)
                        Spawn(b.Boss.Minion, b.Position + Quaternion.Euler(0f, 0f, i * 360f / b.Boss.Brood) * Vector3.up * (3.5f * b.Girth) + Vector3.back * (1.8f * b.Girth));
                if (b.Boss.Bombs) Lob(b, 45f);
            }

            b.Beam += dt;
            if (b.Beam < 0f) return;
            if (!arrived && b.Beam < dt * 1.5f) { b.Beam = -1f; return; } // not on the move
            if (b.Beam <= dt * 1.01f)
            {
                // Across the reactor, side to side or slantwise up from the pit, a different line each time; never so high that it crosses the board over the bay.
                float off = Range(-2f, 2f), way = random.Next(2) * 2 - 1;
                bool upright = b.Boss.Crosswise && random.Next(2) == 0;
                b.BeamFrom = upright ? new Vector3(off + 8f * way, -9f, 2f) : new Vector3(13f * way, off, 2f);
                b.BeamTo = upright ? new Vector3(off - 5f * way, 4f, 2f) : new Vector3(-13f * way, off, 2f);
                Events.Add(new Fx(FxKind.Alarm, b.Position));
            }
            float along = Mathf.Clamp01((b.Beam - BeamWarning) / BeamSweep);
            Vector3 nose = Nose(b), aim = Vector3.Lerp(b.BeamFrom, b.BeamTo, along) - nose;
            b.BeamAt = Trace(nose, aim.normalized, b.Beam >= BeamWarning ? dt : 0f, player);
            if (b.Beam > BeamWarning + BeamSweep) b.Beam = -BeamRest;
        }

        public static Vector3 Nose(Enemy b) => b.Position + b.Facing * (b.Boss.Bow * b.Boss.Size);

        /// <summary>
        /// Where the beam ends: an obstacle, a nanoshield or the reactor stops it. Burning (seconds above 0), it hurts all it crosses,
        /// and locks the guns of a player it touches.
        /// </summary>
        Vector3 Trace(Vector3 from, Vector3 way, float seconds, Vector3 player)
        {
            float length = 0f;
            Shield stopped = null;
            bool core = false;
            for (; length < 120f; length += 0.4f)
            {
                Vector3 p = from + way * length;
                if (p.magnitude < Balance.CoreRadius) { core = true; break; }
                bool wall = !Layout.Inside(p);
                foreach (var box in Layout.Obstacles) wall |= box.Contains(p);
                foreach (var s in Shields) if (s.Box.Contains(p)) stopped = s;
                if (wall || stopped != null) break;
            }
            Vector3 end = from + way * length;
            if (seconds <= 0f) return end;
            if (core) DamageReactor(45f * seconds);
            if (stopped != null) DamageShield(stopped, 70f * seconds);
            float Off(Vector3 p) => Vector3.Distance(from + way * Mathf.Clamp(Vector3.Dot(p - from, way), 0f, length), p);
            for (int i = Turrets.Count - 1; i >= 0; i--) if (Off(Turrets[i].Position) < 1f) DamageTurret(Turrets[i], 60f * seconds);
            if (Off(player) < 0.55f)
            {
                if (Jammed <= 0f) Events.Add(new Fx(FxKind.Jam, player));
                Jam();
            }
            return end;
        }

        /// <summary>A beam crossed you: guns and blade are dead for this long.</summary>
        public float Jammed { get; private set; }

        public void Jam()
        {
            Jammed = 1.5f;
        }

        /// <summary>Its health has come down to the next mark: shield up, new pods, a fresh brood, and closer.</summary>
        void NextStage(Enemy b)
        {
            b.Stage++;
            b.Barrier = b.MaxHealth * 0.08f;
            b.Timer = 1.5f;
            b.Beam = -BeamRest;
            BoltPods(b);
            Events.Add(new Fx(FxKind.Siren, b.Position));
        }

        static float Mark(Enemy b) => b.MaxHealth * (1f - (b.Stage + 1f) / b.Boss.Stages);

        // ---------------------------------------------------------------- bombs, fields and blasts

        /// <summary>A slow glowing bomb in a high arc to the reactor. It can be shot down, caught or batted back.</summary>
        void Lob(Enemy e, float damage)
        {
            const float rise = 5f;
            Vector3 from = e.Position + e.Facing * (e.Radius + 0.4f), way = -from;
            float time = way.magnitude / 11f;
            Projectiles.Add(new Projectile
            {
                Position = from, Velocity = way / time + Vector3.up * (4f * rise / time), Lob = Vector3.down * (8f * rise / (time * time)),
                Damage = damage, Life = time + 2f, Hostile = true, Bomb = true, Health = 6f * Balance.PlayerScale(Wave),
            });
            Events.Add(new Fx(FxKind.Lob, from));
        }

        /// <summary>Shot at on its way: true when the shot met a bomb.</summary>
        bool Intercept(Vector3 from, Vector3 to, float damage, bool yours = true)
        {
            Vector3 d = to - from;
            foreach (var p in Projectiles)
            {
                if (!p.Bomb || !p.Hostile || p.Life <= 0f) continue;
                float t = Mathf.Clamp01(Vector3.Dot(p.Position - from, d) / Mathf.Max(0.0001f, d.sqrMagnitude));
                if (Vector3.Distance(from + d * t, p.Position) > 0.9f) continue;
                p.Health -= damage;
                if (p.Health <= 0f) { p.Life = 0f; Events.Add(new Fx(FxKind.Burst, p.Position)); }
                else if (yours) Events.Add(new Fx(FxKind.Hit, p.Position));
                return true;
            }
            return false;
        }

        public const float FieldRadius = 2.3f, FieldAhead = 2f;

        /// <summary>The shield-bearer whose field stands between this point and that one, or null. Cold, a stun or a shove opens it.</summary>
        public Enemy Screen(Vector3 from, Vector3 to, Enemy except = null)
        {
            foreach (var b in Enemies)
            {
                if (b.Dead || b == except || !FieldUp(b)) continue;
                Vector3 middle = b.Position + b.Facing * FieldAhead;
                float a = Vector3.Dot(from - middle, b.Facing), z = Vector3.Dot(to - middle, b.Facing);
                if (a > 0f && z < 0f && Vector3.Distance(Vector3.Lerp(from, to, a / (a - z)), middle) < FieldRadius) return b;
            }
            return null;
        }

        public static bool FieldUp(Enemy b) => b.Shield && b.Chill <= 0f && b.Stun <= 0f && b.Turned <= 0f;

        /// <summary>What a field stops wears it down, until the plate goes.</summary>
        void WearField(Enemy b, float amount)
        {
            b.Field -= amount;
            if (b.Field > 0f || !b.Shield) return;
            b.Shield = false;
            Events.Add(new Fx(FxKind.Shatterfield, b.Position));
        }

        /// <summary>A bruiser going up takes its neighbours with it, and your weapons if it had armed.</summary>
        void ChainBlast(Enemy e)
        {
            Events.Add(new Fx(FxKind.Nova, e.Position));
            foreach (var other in Enemies.ToArray())
                if (!other.Dead && Vector3.Distance(other.Position, e.Position) < 8f) DamageEnemy(other, e.MaxHealth * 0.3f, e.Position, piercing: true);
            if (e.Fuse <= 0f) return;
            for (int i = Turrets.Count - 1; i >= 0; i--)
                if (Vector3.Distance(Turrets[i].Position, e.Position) < 10f) DamageTurret(Turrets[i], 45f);
        }

        // ---------------------------------------------------------------- blackout and purge

        /// <summary>The grid fails on these rounds: lamps out, and weapons see less far.</summary>
        public static bool DarkRound(int wave) => wave > 6 && wave % 6 == 1 && wave % 5 != 0;
        public bool Blackout => Phase == Phase.Combat && DarkRound(Wave);

        public const float PurgeRest = 70f, PurgeSpeed = 34f, PurgeTop = -0.2f;
        public float PurgeWait { get; private set; }
        /// <summary>How far down the bay the sweep has come, or below zero when there is none.</summary>
        public float PurgeFront { get; private set; } = -1f;
        readonly HashSet<Enemy> purged = new HashSet<Enemy>();

        /// <summary>Vent coolant up through the trench: it sweeps the lower bay from the reactor outward, burning and chilling.</summary>
        public bool Purge()
        {
            if (Phase != Phase.Combat || PurgeWait > 0f) return false;
            PurgeWait = PurgeRest * (Has(Augment.DeepVent) ? 0.5f : 1f);
            PurgeFront = 3f;
            purged.Clear();
            Events.Add(new Fx(FxKind.Purge, new Vector3(0f, -10f, 10f)));
            return true;
        }

        void StepBay(float dt)
        {
            Jammed = Mathf.Max(0f, Jammed - dt);
            PurgeWait = Mathf.Max(0f, PurgeWait - dt);
            if (PurgeFront < 0f) return;
            PurgeFront += PurgeSpeed * dt;
            foreach (var e in Enemies.ToArray())
            {
                float radius = e.Radius;
                if (e.Dead || e.Position.z > PurgeFront || e.Position.y - radius > PurgeTop || !purged.Add(e)) continue;
                if (e.Trait != Trait.Coldproof) { e.Chill = 4f; e.ChillStrength = 0.5f; }
                if (!Fixed(e) && e.Clamped == null) e.Position = Layout.Clamp(e.Position + Vector3.forward * 5f, 0.3f);
                DamageEnemy(e, 60f * Balance.PlayerScale(Wave), e.Position + Vector3.down, piercing: true);
            }
            if (PurgeFront > Layout.Engage + 20f) PurgeFront = -1f;
        }

        // ---------------------------------------------------------------- augments

        readonly HashSet<Augment> augments = new HashSet<Augment>();
        public bool Has(Augment a) => augments.Contains(a);
        public int Augmented => augments.Count;
        /// <summary>The cards on the table. The next round waits for a choice.</summary>
        public readonly List<Augment> Draft = new List<Augment>();

        void Deal(int cleared)
        {
            if (cleared % 3 != 0) return;
            var dice = new System.Random(seed * 31 + cleared); // its own, so a draft does not shift the round
            var left = new List<Augment>();
            foreach (Augment a in System.Enum.GetValues(typeof(Augment))) if (!Has(a)) left.Add(a);
            while (Draft.Count < 3 && left.Count > 0)
            {
                int i = dice.Next(left.Count);
                Draft.Add(left[i]);
                left.RemoveAt(i);
            }
        }

        public bool Pick(int card)
        {
            if (card < 0 || card >= Draft.Count) return false;
            Grant(Draft[card]);
            Draft.Clear();
            Events.Add(new Fx(FxKind.Pick, Vector3.zero));
            return true;
        }

        public void Grant(Augment a)
        {
            if (!augments.Add(a)) return;
            if (a == Augment.HardMounts) foreach (var t in Turrets) t.Health *= MountBonus;
            if (a == Augment.Weave) { ReactorMax += 200f; RestoreReactor(200f); }
        }

        const float MountBonus = 1.4f;
        bool risen; // Second Wind works once
        /// <summary>How fast guns charge, cool and cycle.</summary>
        public float GunPace => Has(Augment.HairTrigger) ? 1.4f : 1f;
        public float EmpReach => EmpRadius * (Has(Augment.WideField) ? 1.5f : 1f);

        // ---------------------------------------------------------------- score

        public int Score { get; private set; }
    }
}
