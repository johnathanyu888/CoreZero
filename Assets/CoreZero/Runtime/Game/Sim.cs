using System.Collections.Generic;
using UnityEngine;

namespace CoreZero
{
    /// <summary>
    /// The whole tower-defense game. Every change goes through a public command here, so a network
    /// authority can own it later. Deterministic for a given seed and input sequence.
    /// </summary>
    public partial class Sim
    {
        public readonly Surface[] Rings;
        public readonly Socket[] Sockets;
        public readonly List<Turret> Turrets = new List<Turret>();
        public readonly List<Enemy> Enemies = new List<Enemy>();
        public readonly List<Projectile> Projectiles = new List<Projectile>();
        public readonly List<Pickup> Pickups = new List<Pickup>();
        public readonly List<Pod> Pods = new List<Pod>();
        public readonly List<Fx> Events = new List<Fx>();
        public readonly List<Mine> Mines = new List<Mine>();
        public readonly List<int> Mods = new List<int>(); // upgrade ids taken
        public readonly int[] Offer = new int[3];
        readonly int[] taken = new int[Content.Upgrades.Length];
        public readonly List<Vector3> Breaches = new List<Vector3>();

        public Phase Phase { get; private set; } = Phase.Briefing;
        public int Wave { get; private set; } = 1;
        public float PhaseTime { get; private set; } = 12f;
        public float Reactor { get; private set; } = Balance.ReactorHealth;
        public float ReactorMax { get; private set; } = Balance.ReactorHealth;
        public int Flux { get; private set; } = Balance.StartingFlux;
        public float ShiftWarning { get; private set; } // seconds until the rings move
        public float Time { get; private set; }

        readonly System.Random random;
        readonly int seed;
        readonly Queue<Spawnling> spawnQueue = new Queue<Spawnling>();
        readonly float[] ringSpeed;
        readonly Vector3[] ringAxis;
        readonly float[] ringBrake, leverCooldown;
        readonly Vector3[] shiftAxis;
        float spawnTimer, shiftTimer, shiftRemaining;
        int nextId = 1;

        public Sim(Surface[] rings, int seed, int socketsPerRing = 6)
        {
            Rings = rings;
            random = new System.Random(seed);
            this.seed = seed;
            ringSpeed = new float[rings.Length];
            ringAxis = new Vector3[rings.Length];
            ringBrake = new float[rings.Length];
            leverCooldown = new float[rings.Length];
            shiftAxis = new Vector3[rings.Length];
            Sockets = new Socket[rings.Length * socketsPerRing];
            for (int r = 0; r < rings.Length; r++)
            {
                ringSpeed[r] = rings[r].spinSpeed;
                ringAxis[r] = rings[r].spinAxis;
                for (int i = 0; i < socketsPerRing; i++)
                {
                    float a = (i + r * 0.33f) * Mathf.PI * 2f / socketsPerRing;
                    var outward = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    // Alternate above and below the band so both hemispheres get firing arcs.
                    var up = i % 2 == 0 ? Vector3.up : Vector3.down;
                    Sockets[r * socketsPerRing + i] = new Socket
                    { Ring = r, LocalUp = up, Local = outward * rings[r].radius + up * rings[r].tubeRadius };
                }
            }
            PlanBreaches();
        }

        public int Count(int upgrade) => taken[upgrade];
        public int Count(Boost boost) => taken[Content.Id(boost)];
        public bool Has(Boost boost) => Count(boost) > 0;
        public int Count(Boost boost, TurretKind frame) => taken[Content.Id(boost, frame)];
        public int Count(Boost boost, Core core) => taken[Content.Id(boost, core)];
        public float Range(float a, float b) => a + (float)random.NextDouble() * (b - a);
        public Vector3 SocketPosition(int i) => Rings[Sockets[i].Ring].transform.TransformPoint(Sockets[i].Local);
        public Vector3 SocketUp(int i) => Rings[Sockets[i].Ring].transform.TransformDirection(Sockets[i].LocalUp);
        public Vector3 Position(Turret t) => SocketPosition(t.Socket) + SocketUp(t.Socket) * 0.8f;
        public float RingBrakeLeft(int ring) => ringBrake[ring];
        public float LeverReadyIn(int ring) => leverCooldown[ring];
        public int Cost(TurretKind kind, Core core = Core.Kinetic) => Mathf.RoundToInt(
            (Balance.Turrets[(int)kind].Cost + Content.CoreCost[(int)core]) *
            Mathf.Pow(0.85f, Count(Boost.Salvage) + Count(Boost.Economy, kind)));
        public float MaxHealth(TurretKind kind, int level) =>
            Balance.Turrets[(int)kind].Health * (1f + 0.35f * (level - 1)) * (1f + 0.3f * Count(Boost.Armour, kind));
        public float MaxHealth(Turret t) => MaxHealth(t.Kind, t.Level);
        public float Reach(Turret t) => Balance.Turrets[(int)t.Kind].Range *
            (1f + (t.Kind == TurretKind.Aegis || t.Kind == TurretKind.Siphon ? 0.3f : 0.08f) * (t.Level - 1)) *
            (1f + 0.15f * Count(Boost.Range, t.Kind));
        /// <summary>Multiplier on the frame's base damage from level, core and upgrades.</summary>
        public float Power(Turret t) => Balance.Damage(t.Level) *
            (1f + 0.12f * Count(Boost.Calibration)) * (1f + 0.2f * Count(Boost.Damage, t.Kind)) *
            (1f + 0.15f * Count(Boost.CoreDamage, t.Core)) *
            (t.Core == Core.Kinetic ? 1.25f + 0.125f * Count(Boost.Potency, t.Core) : 1f);
        public List<Spawnling> Composition(int wave) => Content.Wave(seed, wave);

        /// <summary>Where a ring will face once the telegraphed shift finishes, for the ghost preview.</summary>
        public Quaternion ShiftPreview(int ring) =>
            Quaternion.AngleAxis(45f, shiftAxis[ring]) *
            Quaternion.AngleAxis(ringSpeed[ring] * Mathf.Max(0f, ShiftWarning), ringAxis[ring].normalized) *
            Rings[ring].transform.rotation;

        // ---------------------------------------------------------------- commands

        public Turret PlaceTurret(TurretKind kind, int socket, int paid = -1, Core core = Core.Kinetic)
        {
            if (socket < 0 || socket >= Sockets.Length || Sockets[socket].Turret != null) return null;
            int cost = paid < 0 ? Cost(kind, core) : 0;
            if (cost > Flux) return null;
            Flux -= cost;
            var turret = new Turret
            {
                Kind = kind, Core = core, Socket = socket, Ring = Sockets[socket].Ring, Id = nextId++,
                Health = MaxHealth(kind, 1), Invested = paid < 0 ? cost : paid
            };
            Sockets[socket].Turret = turret;
            Turrets.Add(turret);
            Events.Add(new Fx(FxKind.Deploy, SocketPosition(socket)));
            return turret;
        }

        /// <summary>Pay for a seed pod that now exists in the world.</summary>
        public Pod TakePod(TurretKind kind, Vector3 position, Core core = Core.Kinetic)
        {
            int cost = Cost(kind, core);
            if (cost > Flux) return null;
            Flux -= cost;
            var pod = new Pod { Kind = kind, Core = core, Position = position, Paid = cost, Invested = cost, Life = -1f };
            Pods.Add(pod);
            return pod;
        }

        public void ThrowPod(Pod pod, Vector3 velocity) { pod.Velocity = velocity; pod.Life = 6f; }

        public bool CanUpgrade(TurretKind kind, Core core, Turret turret) =>
            turret != null && turret.Kind == kind && turret.Core == core && turret.Level < Balance.MaxLevel;

        public bool Upgrade(Turret turret)
        {
            int cost = Cost(turret.Kind, turret.Core);
            if (turret.Level >= Balance.MaxLevel || cost > Flux) return false;
            Flux -= cost;
            Raise(turret, cost);
            return true;
        }

        void Raise(Turret turret, int invested)
        {
            turret.Level++;
            turret.Invested += invested;
            turret.Health = MaxHealth(turret);
            Events.Add(new Fx(FxKind.Deploy, Position(turret)));
        }

        /// <summary>Between waves a turret can be pulled off its socket, to move or (at 70%) to sell.</summary>
        public Pod Recall(Turret turret, Vector3 position)
        {
            if (Phase != Phase.Briefing && Phase != Phase.Intermission) return null;
            var pod = new Pod
            {
                Kind = turret.Kind, Core = turret.Core, Position = position, Life = -1f, Level = turret.Level, Invested = turret.Invested,
                Paid = Mathf.RoundToInt(turret.Invested * (Has(Boost.Resale) ? 0.9f : 0.7f)), Condition = turret.Health / MaxHealth(turret)
            };
            Sockets[turret.Socket].Turret = null;
            Turrets.Remove(turret);
            Pods.Add(pod);
            return pod;
        }

        public void Scrap(Pod pod)
        {
            if (!Pods.Remove(pod)) return;
            Flux += pod.Paid;
            Events.Add(new Fx(FxKind.Pickup, pod.Position));
        }

        public void OverchargeTurret(Turret turret)
        {
            float seconds = Balance.OverdriveSeconds + 10f * Count(Boost.LongOverdrive);
            turret.Overdrive = seconds;
            turret.Silenced = 0f;
            Events.Add(new Fx(FxKind.Deploy, Position(turret)));
            if (!Has(Boost.ChainCell)) return;
            Turret second = null;
            float best = float.MaxValue;
            foreach (var t in Turrets)
            {
                if (t == turret || t.Overdrive > 0f) continue;
                float d = (Position(t) - Position(turret)).sqrMagnitude;
                if (d < best) { best = d; second = t; }
            }
            if (second == null) return;
            second.Overdrive = seconds;
            Events.Add(new Fx(FxKind.Arc, Position(turret), Position(second)));
        }

        public void RepairTurret(Turret turret, float amount) =>
            turret.Health = Mathf.Min(MaxHealth(turret), turret.Health + amount);

        public void RestoreReactor(float amount) => Reactor = Mathf.Min(ReactorMax, Reactor + amount);

        public void DamageReactor(float amount)
        {
            if (Phase == Phase.Won || Phase == Phase.Lost) return;
            Reactor = Mathf.Max(0f, Reactor - amount);
            if (amount >= 1f) Events.Add(new Fx(FxKind.Hurt, Vector3.zero)); // not for per-tick drain
            if (Reactor <= 0f) Phase = Phase.Lost;
        }

        /// <summary>Override lever: brake a ring for 8 seconds.</summary>
        public bool PullLever(int ring)
        {
            if (leverCooldown[ring] > 0f) return false;
            leverCooldown[ring] = 30f;
            ringBrake[ring] = 8f;
            Events.Add(new Fx(FxKind.Shift, Rings[ring].transform.position));
            return true;
        }

        public void ReadyUp() { if (Phase == Phase.Intermission || Phase == Phase.Briefing) PhaseTime = 0f; }

        public void ChooseMod(int index)
        {
            if (Phase != Phase.Draft) return;
            Take(Offer[Mathf.Clamp(index, 0, 2)]);
            Phase = Phase.Briefing;
            PhaseTime = 12f;
            PlanBreaches();
        }

        /// <summary>Apply a drafted upgrade.</summary>
        public void Take(int upgrade)
        {
            float[] health = null;
            var def = Content.Upgrades[upgrade];
            if (def.Boost == Boost.Armour) // keep each turret's damage share as its maximum grows
            {
                health = new float[Turrets.Count];
                for (int i = 0; i < health.Length; i++) health[i] = Turrets[i].Health / MaxHealth(Turrets[i]);
            }
            Mods.Add(upgrade);
            taken[upgrade]++;
            if (health != null) for (int i = 0; i < health.Length; i++) Turrets[i].Health = health[i] * MaxHealth(Turrets[i]);
            if (def.Boost == Boost.CoreArmour) { ReactorMax += 150f; RestoreReactor(250f); }
        }

        /// <summary>
        /// Damage from a direction. A breacher's plate stops the front unless the shot pierces; armour,
        /// wardens and shields soak it, acid gets through both.
        /// </summary>
        public void DamageEnemy(Enemy enemy, float amount, Vector3 from, bool piercing = false, Core? core = null)
        {
            if (enemy.Dead) return;
            if (enemy.Shield && !piercing && core != Core.Photon)
            {
                Vector3 facing = -enemy.Position.normalized; // breachers face the reactor
                if (Vector3.Dot((from - enemy.Position).normalized, facing) > 0.35f) amount *= Balance.PlateLeak;
            }
            bool acid = core == Core.Corrosive;
            if (enemy.Trait == Trait.Armoured && !acid) amount *= 0.6f;
            if (enemy.Guarded) amount *= 0.5f;
            if (enemy.Exposed > 0f) amount *= 1.15f + 0.1f * Count(Boost.Potency, Core.Corrosive);
            if (core == Core.Photon && (enemy.Shield || enemy.Barrier > 0f)) amount *= 1.2f + 0.2f * Count(Boost.Potency, Core.Photon);
            if (enemy.Barrier > 0f && !acid)
            {
                float soaked = Mathf.Min(enemy.Barrier, amount);
                enemy.Barrier -= soaked;
                enemy.BarrierDelay = 3f;
                amount -= soaked;
            }
            enemy.Health -= amount;
            if (enemy.Health > 0f) return;
            Kill(enemy, true);
        }

        void Kill(Enemy enemy, bool reward)
        {
            if (enemy.Dead) return;
            enemy.Dead = true;
            Unclamp(enemy);
            if (enemy.Ring >= 0) Rings[enemy.Ring].SetSpin(ringSpeed[enemy.Ring], ringAxis[enemy.Ring]);
            enemy.Ring = -1;
            Events.Add(new Fx(FxKind.Burst, enemy.Position));
            if (enemy.Trait == Trait.Volatile)
                for (int i = Turrets.Count - 1; i >= 0; i--)
                    if (Vector3.Distance(Position(Turrets[i]), enemy.Position) < 5f) DamageTurret(Turrets[i], 30f);
            if (!reward) return;
            if (enemy.Kind == EnemyKind.Splitter)
                for (int i = 0; i < 3; i++)
                    Spawn(EnemyKind.Swarmer, enemy.Position + Quaternion.Euler(0f, i * 120f, 0f) * Vector3.forward * 0.8f);
            float flux = Balance.Enemies[(int)enemy.Kind].Flux * (enemy.Trait == Trait.Standard ? 1f : 1.3f);
            if (enemy.SalvageBonus > 0f)
            {
                flux *= 1f + enemy.SalvageBonus;
                RestoreReactor(2f * Count(Boost.Duration, Core.Salvage));
            }
            Pickups.Add(new Pickup { Position = enemy.Position, Value = Mathf.RoundToInt(flux) });
        }

        void Unclamp(Enemy enemy)
        {
            if (enemy.Clamped == null) return;
            enemy.Clamped.Leeches--;
            enemy.Clamped = null;
        }

        /// <summary>Hand grabbed a leech: it comes off the turret and is dead once thrown.</summary>
        public void RipLeech(Enemy enemy)
        {
            Unclamp(enemy);
            Kill(enemy, true);
        }

        public Enemy Spawn(EnemyKind kind, Vector3 position, Trait trait = Trait.Standard)
        {
            var stats = Balance.Enemies[(int)kind];
            float health = stats.Health * Balance.HealthScale(Wave) * (trait == Trait.Swift ? 0.8f : 1f);
            var enemy = new Enemy
            {
                Kind = kind, Trait = trait, Id = nextId++, Position = position, Health = health, MaxHealth = health,
                Barrier = trait == Trait.Shielded ? health * 0.6f : 0f,
                Shield = kind == EnemyKind.Breacher, Timer = 2f
            };
            Enemies.Add(enemy);
            return enemy;
        }

        public void CollectFlux(Pickup pickup)
        {
            Flux += pickup.Value;
            Pickups.Remove(pickup);
            Events.Add(new Fx(FxKind.Pickup, pickup.Position));
        }

        // ---------------------------------------------------------------- tick

        public void Step(float dt, Vector3 player)
        {
            Time += dt;
            if (Phase == Phase.Won || Phase == Phase.Lost) return;
            StepRings(dt);
            StepPhase(dt);
            StepPods(dt);
            StepEnemies(dt);
            StepTurrets(dt);
            StepProjectiles(dt);
            StepMines(dt);
            StepPickups(dt, player);
            Enemies.RemoveAll(e => e.Dead);
        }

        void StepPhase(float dt)
        {
            if (Phase == Phase.Draft) return;
            PhaseTime -= dt;
            switch (Phase)
            {
                case Phase.Briefing:
                    if (PhaseTime <= 0f) StartWave();
                    break;
                case Phase.Intermission:
                    if (PhaseTime <= 0f) OpenDraft();
                    break;
                case Phase.Combat:
                    spawnTimer -= dt;
                    if (spawnQueue.Count > 0 && spawnTimer <= 0f)
                    {
                        var next = spawnQueue.Dequeue();
                        Vector3 port = Breaches[random.Next(Breaches.Count)];
                        Spawn(next.Kind, port * (Balance.ShellRadius - 1.5f) +
                                         new Vector3(Range(-1f, 1f), Range(-1f, 1f), Range(-1f, 1f)), next.Trait);
                        spawnTimer = next.Kind == EnemyKind.Swarmer || next.Kind == EnemyKind.Dart ? Balance.SwarmGap : Balance.HeavyGap;
                    }
                    if (spawnQueue.Count == 0 && Enemies.Count == 0)
                    {
                        if (Wave >= Balance.Waves) Phase = Phase.Won;
                        else { Phase = Phase.Intermission; PhaseTime = 20f; Projectiles.Clear(); }
                    }
                    break;
            }
        }

        void PlanBreaches()
        {
            Breaches.Clear();
            int ports = Mathf.Min(2 + Wave / 3, 5);
            for (int i = 0; i < ports; i++)
            {
                var d = new Vector3(Range(-1f, 1f), Range(-0.8f, 0.8f), Range(-1f, 1f));
                Breaches.Add(d.sqrMagnitude < 0.01f ? Vector3.forward : d.normalized);
            }
        }

        void StartWave()
        {
            Phase = Phase.Combat;
            spawnTimer = 0f;
            shiftTimer = Wave >= 2 ? 18f : float.MaxValue;
            spawnQueue.Clear();
            foreach (var next in Composition(Wave)) spawnQueue.Enqueue(next);
            foreach (var breach in Breaches) Events.Add(new Fx(FxKind.Breach, breach * Balance.ShellRadius, Vector3.zero));
        }

        void OpenDraft()
        {
            Wave++;
            // Only upgrades that do something: station ones, plus those for frames and cores you own.
            var pool = new List<int>();
            foreach (var upgrade in Content.Upgrades)
            {
                if (taken[upgrade.Id] >= upgrade.Cap) continue;
                bool useful = upgrade.Frame < 0 && upgrade.Core < 0;
                foreach (var t in Turrets)
                    useful |= (int)t.Kind == upgrade.Frame || (int)t.Core == upgrade.Core;
                if (useful) pool.Add(upgrade.Id);
            }
            for (int i = 0; i < 3; i++)
            {
                int pick = random.Next(pool.Count);
                Offer[i] = pool[pick];
                pool.RemoveAt(pick);
            }
            Phase = Phase.Draft;
        }

        void StepRings(float dt)
        {
            // Telegraphed shift: warn for 8 s, then every ring rolls to a new plane over 3 s.
            if (Phase == Phase.Combat)
            {
                shiftTimer -= dt;
                if (shiftTimer <= 0f && ShiftWarning <= 0f && shiftRemaining <= 0f)
                {
                    ShiftWarning = 8f;
                    for (int i = 0; i < Rings.Length; i++)
                        shiftAxis[i] = new Vector3(Range(-1f, 1f), Range(-0.3f, 0.3f), Range(-1f, 1f)).normalized;
                    Events.Add(new Fx(FxKind.Alarm, Vector3.zero));
                }
            }
            if (ShiftWarning > 0f)
            {
                ShiftWarning -= dt;
                if (ShiftWarning <= 0f)
                {
                    shiftRemaining = 3f;
                    Events.Add(new Fx(FxKind.Shift, Vector3.zero));
                }
            }
            else if (shiftRemaining > 0f)
            {
                shiftRemaining -= dt;
                if (shiftRemaining <= 0f) shiftTimer = 30f;
            }

            for (int i = 0; i < Rings.Length; i++)
            {
                ringBrake[i] = Mathf.Max(0f, ringBrake[i] - dt);
                leverCooldown[i] = Mathf.Max(0f, leverCooldown[i] - dt);
                float speed = ringSpeed[i];
                Vector3 axis = ringAxis[i];
                if (shiftRemaining > 0f) { speed = 15f; axis = shiftAxis[i]; }
                Enemy rider = null;
                foreach (var e in Enemies) if (!e.Dead && e.Ring == i) rider = e;
                if (rider != null)
                {
                    // A hijacked ring lurches and reverses.
                    speed = Mathf.Sin(Time * 1.7f) > 0f ? 22f : -22f;
                    axis = ringAxis[i];
                }
                if (ringBrake[i] > 0f) speed = 0f;
                if (!Mathf.Approximately(speed, Rings[i].spinSpeed) || axis != Rings[i].spinAxis)
                    Rings[i].SetSpin(speed, axis);
            }
        }

        void StepPods(float dt)
        {
            for (int i = Pods.Count - 1; i >= 0; i--)
            {
                var pod = Pods[i];
                if (pod.Life < 0f) continue; // still in the hand
                pod.Life -= dt;
                int target = -1;
                float best = 7f;
                for (int s = 0; s < Sockets.Length; s++)
                {
                    var there = Sockets[s].Turret;
                    if (there != null && !(pod.Fresh && CanUpgrade(pod.Kind, pod.Core, there))) continue;
                    float d = Vector3.Distance(pod.Position, SocketPosition(s));
                    if (d < best) { best = d; target = s; }
                }
                if (target >= 0)
                {
                    Vector3 to = SocketPosition(target) - pod.Position;
                    if (to.magnitude < 0.6f || to.magnitude <= pod.Velocity.magnitude * dt + 0.6f)
                    {
                        Seat(pod, target);
                        Pods.RemoveAt(i);
                        continue;
                    }
                    // Soft magnetic homing: steer toward the socket without snapping.
                    float speed = Mathf.Max(pod.Velocity.magnitude, 6f);
                    pod.Velocity = Vector3.Lerp(pod.Velocity, to.normalized * speed, 1f - Mathf.Exp(-4f * dt));
                }
                pod.Position += pod.Velocity * dt;
                if (pod.Life <= 0f || pod.Position.magnitude > Balance.ShellRadius)
                {
                    Flux += pod.Paid; // a missed throw is refunded
                    Pods.RemoveAt(i);
                }
            }
        }

        void Seat(Pod pod, int socket)
        {
            var there = Sockets[socket].Turret;
            if (there != null) { Raise(there, pod.Invested); return; }
            var turret = PlaceTurret(pod.Kind, socket, pod.Invested, pod.Core);
            turret.Level = pod.Level;
            turret.Health = MaxHealth(turret) * pod.Condition;
        }

        void StepPickups(float dt, Vector3 player)
        {
            float reach = 6f + 6f * Count(Boost.Magnet);
            for (int i = Pickups.Count - 1; i >= 0; i--)
            {
                var p = Pickups[i];
                Vector3 to = player - p.Position;
                Vector3 pull = to.magnitude < reach ? to.normalized * 9f : -p.Position.normalized * 0.6f;
                foreach (var t in Turrets)
                    if (t.Kind == TurretKind.Siphon && !t.Disabled &&
                        Vector3.Distance(Position(t), p.Position) < Reach(t))
                        pull = to.normalized * 6f;
                p.Velocity = Vector3.Lerp(p.Velocity, pull, 1f - Mathf.Exp(-3f * dt));
                p.Position += p.Velocity * dt;
                if (to.magnitude < 0.8f) CollectFlux(p);
                else if (p.Position.magnitude < Balance.CoreRadius + 0.3f)
                {
                    Flux += p.Value; // the reactor banks anything that drifts into it
                    Pickups.RemoveAt(i);
                }
            }
        }
    }
}
