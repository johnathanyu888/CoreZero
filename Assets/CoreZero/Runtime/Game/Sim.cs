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
        public readonly List<Turret> Turrets = new List<Turret>();
        public readonly List<Shield> Shields = new List<Shield>();
        public readonly List<Enemy> Enemies = new List<Enemy>();
        public readonly List<Projectile> Projectiles = new List<Projectile>();
        public readonly List<Pickup> Pickups = new List<Pickup>();
        public readonly List<Pod> Pods = new List<Pod>();
        public readonly List<Part> Inventory = new List<Part>();
        public readonly List<Fx> Events = new List<Fx>();
        public readonly List<Mine> Mines = new List<Mine>();
        readonly int[] taken = new int[Content.Upgrades.Length]; // station and blueprint upgrades
        /// <summary>Openings in use for the coming or current round, and the route from each.</summary>
        public readonly List<int> Breaches = new List<int>();
        public readonly List<List<Vector3>> Paths = new List<List<Vector3>>();
        public readonly FlowField Flow = new FlowField();

        public Phase Phase { get; private set; } = Phase.Build;
        public int Wave { get; private set; } = 1;
        public float Reactor { get; private set; } = Balance.ReactorHealth;
        public float ReactorMax { get; private set; } = Balance.ReactorHealth;
        public int Flux { get; private set; } = Balance.StartingFlux;
        public float Time { get; private set; }
        public int PathVersion { get; private set; } // bumps whenever the drawn paths change
        public int Purchases { get; private set; } // station upgrades bought, so the shop knows to reprint

        readonly System.Random random;
        readonly int seed;
        readonly Queue<Spawnling> spawnQueue = new Queue<Spawnling>();
        float spawnTimer;
        int nextId = 1;

        /// <summary>The furthest round any run has reached: its part tiers stay on sale from the start.</summary>
        readonly int best;

        public Sim(int seed, int best = 1)
        {
            this.best = best;
            random = new System.Random(seed);
            this.seed = seed;
            Rebuild();
            PlanBreaches();
        }

        public int Count(int upgrade) => taken[upgrade];
        public int Count(Boost boost) => taken[Content.Id(boost)];
        public bool Has(Boost boost) => Count(boost) > 0;
        public int Count(Boost boost, TurretKind frame) => taken[Content.Id(boost, frame)];
        /// <summary>The tier of the wired part giving this boost on this weapon.</summary>
        public int Count(Boost boost, Turret t)
        {
            var part = t.Parts[(int)SlotOf(boost)];
            if (part == null || !part.Wired) return 0;
            var def = Content.Upgrades[part.Upgrade];
            return def.Boost == boost && (def.Core < 0 || def.Core == (int)t.Core) ? part.Tier : 0;
        }
        public float Range(float a, float b) => a + (float)random.NextDouble() * (b - a);
        public Vector3 Position(Turret t) => t.Position;
        public List<Spawnling> Composition(int wave) => Content.Wave(seed, wave);

        public int Cost(TurretKind kind, Core core = Core.Kinetic) => Mathf.RoundToInt(
            (Balance.Turrets[(int)kind].Cost + Content.CoreCost[(int)core]) *
            Mathf.Pow(0.85f, Count(Boost.Salvage) + Count(Boost.Economy, kind)));
        public float MaxHealth(Turret t) => Balance.Turrets[(int)t.Kind].Health * (1f + 0.3f * Count(Boost.Armour, t));
        public float Reach(Turret t) => Balance.Turrets[(int)t.Kind].Range * (1f + 0.15f * Count(Boost.Range, t));
        /// <summary>Multiplier on the frame's base damage from its core and fitted parts.</summary>
        public float Power(Turret t) =>
            (1f + 0.12f * Count(Boost.Calibration)) * (1f + 0.35f * Count(Boost.Damage, t)) *
            (1f + 0.25f * Count(Boost.CoreDamage, t)) *
            (t.Core == Core.Kinetic ? 1.25f + 0.125f * Count(Boost.Potency, t) : 1f);

        // ---------------------------------------------------------------- building

        /// <summary>A weapon sits on an obstacle face, clear of other weapons.</summary>
        public bool CanPlace(Vector3 at, Vector3 up)
        {
            bool onObstacle = false;
            foreach (var box in Layout.Obstacles) onObstacle |= Mathf.Abs(box.Distance(at, out var normal)) < 0.02f && Vector3.Dot(normal, up) > 0.9f;
            if (!onObstacle) return false;
            Vector3 body = at + up * 0.8f;
            if (!Layout.Inside(body, 0.3f)) return false;
            foreach (var t in Turrets) if (Vector3.Distance(t.Position, body) < 1.4f) return false;
            return true;
        }

        public Turret PlaceTurret(TurretKind kind, Vector3 at, Vector3 up, Core core = Core.Kinetic, int paid = -1)
        {
            if (!CanPlace(at, up)) return null;
            int cost = paid < 0 ? Cost(kind, core) : 0;
            if (cost > Flux) return null;
            Flux -= cost;
            var turret = new Turret { Kind = kind, Core = core, At = at, Up = up, Id = nextId++, Aim = Vector3.ProjectOnPlane(Vector3.forward, up).normalized };
            if (turret.Aim == Vector3.zero) turret.Aim = up;
            turret.Health = MaxHealth(turret);
            Turrets.Add(turret);
            Events.Add(new Fx(FxKind.Deploy, at));
            return turret;
        }

        /// <summary>Pay for something that now exists in the player's hand.</summary>
        public Pod Buy(PodKind kind, Vector3 position, TurretKind frame = TurretKind.Repeater, Core core = Core.Kinetic)
        {
            int cost = kind == PodKind.Weapon ? Cost(frame, core) : kind == PodKind.Shield ? Balance.ShieldCost : ChargeCost;
            if (cost > Flux) return null;
            Flux -= cost;
            var pod = new Pod { Kind = kind, Frame = frame, Core = core, Position = position, Paid = cost };
            Pods.Add(pod);
            return pod;
        }

        public int ChargeCost => Has(Boost.Resale) ? Balance.ChargeCost / 2 : Balance.ChargeCost;

        /// <summary>
        /// Let go of a pod. A shield locks where it is, turned to face along the hand; weapons and charges
        /// fly until they touch their place.
        /// </summary>
        public void Release(Pod pod, Vector3 velocity, Vector3 facing)
        {
            if (pod.Kind == PodKind.Shield)
            {
                if (PlaceShield(pod.Position, facing, paid: pod.Paid) == null) Refund(pod);
                Pods.Remove(pod);
                return;
            }
            pod.Velocity = velocity;
            pod.Life = 4f;
        }

        public void Scrap(Pod pod)
        {
            if (!Pods.Remove(pod)) return;
            Refund(pod);
        }

        void Refund(Pod pod)
        {
            Flux += pod.Paid;
            Events.Add(new Fx(FxKind.Pickup, pod.Position));
        }

        /// <summary>A shield's shape when facing this way: thin along the nearest axis.</summary>
        public static Box ShieldBox(Vector3 at, Vector3 facing)
        {
            Vector3 h = Balance.ShieldHalf, f = new Vector3(Mathf.Abs(facing.x), Mathf.Abs(facing.y), Mathf.Abs(facing.z));
            if (f.x > f.y && f.x > f.z) return new Box(at, new Vector3(h.z, h.y, h.x));
            if (f.y > f.z) return new Box(at, new Vector3(h.x, h.z, h.y));
            return new Box(at, h);
        }

        /// <summary>Refused if it would touch something, or cut any opening or enemy off from the reactor.</summary>
        public Shield PlaceShield(Vector3 at, Vector3 facing, int paid = -1)
        {
            int cost = paid < 0 ? Balance.ShieldCost : 0;
            var box = ShieldBox(at, facing);
            if (cost > Flux || !Layout.Inside(at, 0.3f) || box.Distance(Vector3.zero, out _) < Balance.CoreRadius + 1.5f) return null;
            foreach (var other in Layout.Obstacles) if (box.Overlaps(other)) return null;
            foreach (var other in Shields) if (box.Overlaps(other.Box)) return null;
            foreach (var t in Turrets) if (box.Contains(t.Position, 0.5f)) return null;
            foreach (var e in Enemies) if (box.Contains(e.Position, 1f)) return null;
            foreach (var (mouth, _) in Layout.Openings) if (box.Contains(mouth, 2f)) return null;

            var shield = new Shield { Id = nextId++, Box = box, Health = Balance.ShieldHealth };
            Shields.Add(shield);
            Rebuild();
            bool sealedOff = false;
            foreach (var (mouth, _) in Layout.Openings) sealedOff |= !Flow.Reaches(mouth);
            foreach (var e in Enemies) sealedOff |= !Flow.Reaches(e.Position);
            if (sealedOff)
            {
                Shields.Remove(shield);
                Rebuild();
                return null;
            }
            Flux -= cost;
            Events.Add(new Fx(FxKind.Deploy, at));
            return shield;
        }

        public void DamageShield(Shield shield, float amount)
        {
            shield.Health -= amount;
            if (shield.Health > 0f || !Shields.Remove(shield)) return;
            Events.Add(new Fx(FxKind.Burst, shield.Box.Center));
            Rebuild();
        }

        void Rebuild()
        {
            var blocks = new List<Box>(Layout.Obstacles);
            foreach (var shield in Shields) blocks.Add(shield.Box);
            Flow.Build(blocks);
            DrawPaths();
        }

        void DrawPaths()
        {
            Paths.Clear();
            foreach (int opening in Breaches)
            {
                var path = new List<Vector3>();
                Flow.Trace(Layout.Openings[opening].at, path);
                Paths.Add(path);
            }
            PathVersion++;
        }

        // ---------------------------------------------------------------- demolition and parts

        /// <summary>Stick a bought charge on a weapon. It goes off only when triggered.</summary>
        public bool Attach(Pod pod, Turret turret)
        {
            if (pod.Kind != PodKind.Charge || turret.Charged || !Pods.Remove(pod)) return false;
            turret.Charged = true;
            return true;
        }

        public bool Detonate(Turret turret)
        {
            if (!turret.Charged || !Turrets.Contains(turret)) return false;
            Remove(turret);
            return true;
        }

        /// <summary>The detonator fires every charge at once, on weapons and nanoshields alike.</summary>
        public void DetonateAll()
        {
            for (int i = Turrets.Count - 1; i >= 0; i--) Detonate(Turrets[i]);
            for (int i = Shields.Count - 1; i >= 0; i--)
                if (Shields[i].Charged) DamageShield(Shields[i], float.MaxValue);
        }

        public static Slot SlotOf(Boost boost) =>
            boost == Boost.Damage ? Slot.Chamber : boost == Boost.Range ? Slot.Barrel : boost == Boost.Rate ? Slot.Feed :
            boost == Boost.Armour ? Slot.Plating : boost == Boost.Signature ? Slot.Module : Slot.CoreMod;
        public static bool IsWired(Slot slot) => slot != Slot.Barrel && slot != Slot.Plating;
        /// <summary>Weapon parts are physical; cheaper blueprints and station upgrades are bought outright.</summary>
        public static bool IsPart(int upgrade)
        {
            var def = Content.Upgrades[upgrade];
            return (def.Frame >= 0 && def.Boost != Boost.Economy) || def.Core >= 0;
        }

        /// <summary>Better tiers reach the shop as the rounds go by.</summary>
        public int TierOnSale => Mathf.Max(Wave, best) >= 10 ? 3 : Mathf.Max(Wave, best) >= 5 ? 2 : 1;

        public int Price(int upgrade, int tier = 1)
        {
            if (IsPart(upgrade)) return 35 * tier * tier;
            return 90 + 60 * taken[upgrade];
        }

        public Part BuyPart(int upgrade, int tier)
        {
            if (Phase != Phase.Build || !IsPart(upgrade) || tier < 1 || tier > TierOnSale || Price(upgrade, tier) > Flux) return null;
            Flux -= Price(upgrade, tier);
            var part = new Part { Upgrade = upgrade, Tier = tier };
            Inventory.Add(part);
            return part;
        }

        public bool BuyUpgrade(int upgrade)
        {
            var def = Content.Upgrades[upgrade];
            if (Phase != Phase.Build || IsPart(upgrade) || taken[upgrade] >= def.Cap || Price(upgrade) > Flux) return false;
            Flux -= Price(upgrade);
            Take(upgrade);
            return true;
        }

        /// <summary>Apply a station or blueprint upgrade.</summary>
        public void Take(int upgrade)
        {
            taken[upgrade]++;
            Purchases++;
            if (Content.Upgrades[upgrade].Boost == Boost.CoreArmour) { ReactorMax += 150f; RestoreReactor(250f); }
        }

        /// <summary>Would this part go into this weapon?</summary>
        public static bool Fits(Turret t, Part part)
        {
            var def = Content.Upgrades[part.Upgrade];
            return def.Core >= 0 ? def.Core == (int)t.Core : def.Frame == (int)t.Kind;
        }

        /// <summary>Seat a part from the inventory in its empty slot. Wired parts do nothing until plugged in.</summary>
        public bool Fit(Turret t, Part part)
        {
            var slot = SlotOf(Content.Upgrades[part.Upgrade].Boost);
            if (Phase != Phase.Build || !Fits(t, part) || t.Parts[(int)slot] != null || !Inventory.Remove(part)) return false;
            Change(t, () => { t.Parts[(int)slot] = part; part.Wired = !IsWired(slot); });
            return true;
        }

        public bool Plug(Turret t, Slot slot) => SetWire(t, slot, true);
        public bool Unplug(Turret t, Slot slot) => SetWire(t, slot, false);

        bool SetWire(Turret t, Slot slot, bool wired)
        {
            var part = t.Parts[(int)slot];
            if (Phase != Phase.Build || part == null || !IsWired(slot) || part.Wired == wired) return false;
            Change(t, () => part.Wired = wired);
            return true;
        }

        /// <summary>Take a part out into the inventory. Its wires must be off first.</summary>
        public Part Pull(Turret t, Slot slot)
        {
            var part = t.Parts[(int)slot];
            if (Phase != Phase.Build || part == null || (IsWired(slot) && part.Wired)) return null;
            Change(t, () => { t.Parts[(int)slot] = null; part.Wired = false; });
            Inventory.Add(part);
            return part;
        }

        /// <summary>Changing parts keeps a weapon's share of damage as its maximum health moves.</summary>
        void Change(Turret t, System.Action change)
        {
            float share = t.Health / MaxHealth(t);
            change();
            t.Health = share * MaxHealth(t);
        }

        // ---------------------------------------------------------------- reactor and weapons

        public void OverchargeTurret(Turret turret)
        {
            float seconds = Balance.OverdriveSeconds + 10f * Count(Boost.LongOverdrive);
            turret.Overdrive = seconds;
            turret.Silenced = 0f;
            Events.Add(new Fx(FxKind.Deploy, turret.Position));
            if (!Has(Boost.ChainCell)) return;
            Turret second = null;
            float best = float.MaxValue;
            foreach (var t in Turrets)
            {
                if (t == turret || t.Overdrive > 0f) continue;
                float d = (t.Position - turret.Position).sqrMagnitude;
                if (d < best) { best = d; second = t; }
            }
            if (second == null) return;
            second.Overdrive = seconds;
            Events.Add(new Fx(FxKind.Arc, turret.Position, second.Position));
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

        /// <summary>Nothing comes until this is pressed.</summary>
        public void StartRound()
        {
            if (Phase != Phase.Build) return;
            Phase = Phase.Combat;
            spawnTimer = 0f;
            spawnQueue.Clear();
            foreach (var next in Composition(Wave)) spawnQueue.Enqueue(next);
            foreach (int opening in Breaches) Events.Add(new Fx(FxKind.Breach, Layout.Openings[opening].at));
        }

        // ---------------------------------------------------------------- enemies

        /// <summary>
        /// Damage from a direction. A breacher's plate stops the front unless the shot pierces; armour,
        /// wardens and shields soak it, acid gets through both. The weapon, if any, carries its parts.
        /// </summary>
        public void DamageEnemy(Enemy enemy, float amount, Vector3 from, bool piercing = false, Core? core = null, Turret tower = null)
        {
            if (enemy.Dead) return;
            if (enemy.Shield && !piercing && core != Core.Photon && Vector3.Dot((from - enemy.Position).normalized, enemy.Facing) > 0.35f)
                amount *= Balance.PlateLeak;
            bool acid = core == Core.Corrosive;
            int potency = tower != null ? Count(Boost.Potency, tower) : 0;
            if (enemy.Trait == Trait.Armoured && !acid) amount *= 0.6f;
            if (enemy.Guarded) amount *= 0.5f;
            if (enemy.Exposed > 0f) amount *= 1.15f + (acid ? 0.1f * potency : 0f);
            if (core == Core.Photon && (enemy.Shield || enemy.Barrier > 0f)) amount *= 1.2f + 0.2f * potency;
            if (enemy.Barrier > 0f && !acid)
            {
                float soaked = Mathf.Min(enemy.Barrier, amount);
                enemy.Barrier -= soaked;
                enemy.BarrierDelay = 3f;
                amount -= soaked;
            }
            enemy.Health -= amount;
            if (enemy.Health <= 0f) Kill(enemy, true);
        }

        void Kill(Enemy enemy, bool reward)
        {
            if (enemy.Dead) return;
            enemy.Dead = true;
            Unclamp(enemy);
            Events.Add(new Fx(FxKind.Burst, enemy.Position));
            if (enemy.Trait == Trait.Volatile)
                for (int i = Turrets.Count - 1; i >= 0; i--)
                    if (Vector3.Distance(Turrets[i].Position, enemy.Position) < 5f) DamageTurret(Turrets[i], 30f);
            if (!reward) return;
            if (enemy.Kind == EnemyKind.Splitter)
                for (int i = 0; i < 3; i++)
                    Spawn(EnemyKind.Swarmer, enemy.Position + Quaternion.Euler(0f, i * 120f, 0f) * Vector3.forward * 0.8f);
            float flux = Balance.Enemies[(int)enemy.Kind].Flux * (enemy.Trait == Trait.Standard ? 1f : 1.3f);
            if (enemy.SalvageBonus > 0f)
            {
                flux *= 1f + enemy.SalvageBonus;
                RestoreReactor(enemy.Mend);
            }
            Pickups.Add(new Pickup { Position = enemy.Position, Value = Mathf.RoundToInt(flux) });
        }

        void Unclamp(Enemy enemy)
        {
            if (enemy.Clamped == null) return;
            enemy.Clamped.Leeches--;
            enemy.Clamped = null;
        }

        /// <summary>Hand grabbed a leech: it comes off the weapon and is dead once thrown.</summary>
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
                Shield = kind == EnemyKind.Breacher, Timer = 1f, Remaining = Flow.Distance(position)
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
            StepPhase(dt);
            StepPods(dt);
            StepEnemies(dt);
            StepTurrets(dt);
            StepProjectiles(dt);
            StepMines(dt);
            StepPickups(dt, player);
            StepSaber(dt);
            Enemies.RemoveAll(e => e.Dead);
        }

        void StepPhase(float dt)
        {
            if (Phase != Phase.Combat) return;
            spawnTimer -= dt;
            if (spawnQueue.Count > 0 && spawnTimer <= 0f)
            {
                var next = spawnQueue.Dequeue();
                var (mouth, inward) = Layout.Openings[Breaches[random.Next(Breaches.Count)]];
                Vector3 across = Vector3.Cross(inward, Vector3.up).normalized;
                Spawn(next.Kind, mouth + across * Range(-1f, 1f) + Vector3.up * Range(-1f, 1f), next.Trait);
                spawnTimer = next.Kind == EnemyKind.Swarmer || next.Kind == EnemyKind.Dart ? Balance.SwarmGap : Balance.HeavyGap;
            }
            if (spawnQueue.Count > 0 || Enemies.Count > 0) return;
            if (Wave >= Balance.Waves) { Phase = Phase.Won; return; }
            Phase = Phase.Build;
            Wave++;
            Projectiles.Clear();
            PlanBreaches();
        }

        /// <summary>Two openings at first, one more every fifth round.</summary>
        void PlanBreaches()
        {
            Breaches.Clear();
            int open = Mathf.Min(2 + Wave / 5, Layout.Openings.Length);
            for (int i = 0; i < open; i++) Breaches.Add(i);
            DrawPaths();
        }

        void StepPods(float dt)
        {
            for (int i = Pods.Count - 1; i >= 0; i--)
            {
                var pod = Pods[i];
                if (pod.Life < 0f) continue; // still in the hand
                pod.Life -= dt;
                pod.Position += pod.Velocity * dt;
                if (pod.Kind == PodKind.Charge)
                {
                    foreach (var t in Turrets)
                        if (Vector3.Distance(t.Position, pod.Position) < 1f && Attach(pod, t)) break;
                    foreach (var s in Shields)
                        if (s.Box.Distance(pod.Position, out _) < 0.4f && !s.Charged && Pods.Remove(pod)) { s.Charged = true; break; }
                    if (i >= Pods.Count || Pods[i] != pod) continue;
                }
                else if (Layout.NearestFace(pod.Position, 1f, out var at, out var up) && CanPlace(at, up))
                {
                    PlaceTurret(pod.Frame, at, up, pod.Core, pod.Paid);
                    Pods.RemoveAt(i);
                    continue;
                }
                if (pod.Life <= 0f || !Layout.Inside(pod.Position))
                {
                    Refund(pod); // a missed throw costs nothing
                    Pods.RemoveAt(i);
                }
            }
        }

        void StepPickups(float dt, Vector3 player)
        {
            float reach = 6f + 6f * Count(Boost.Magnet);
            for (int i = Pickups.Count - 1; i >= 0; i--)
            {
                var p = Pickups[i];
                Vector3 to = player - p.Position;
                // Out of the hand's reach it drifts to the reactor, which banks it.
                Vector3 pull = to.magnitude < reach ? to.normalized * 9f : -p.Position.normalized * 2f;
                foreach (var t in Turrets)
                    if (t.Kind == TurretKind.Siphon && !t.Disabled && Vector3.Distance(t.Position, p.Position) < Reach(t))
                        pull = to.normalized * 8f;
                p.Velocity = Vector3.Lerp(p.Velocity, pull, 1f - Mathf.Exp(-3f * dt));
                p.Position += p.Velocity * dt;
                if (to.magnitude < 0.8f) CollectFlux(p);
                else if (p.Position.magnitude < Balance.CoreRadius + 0.3f)
                {
                    Flux += p.Value;
                    Pickups.RemoveAt(i);
                }
            }
        }
    }
}
