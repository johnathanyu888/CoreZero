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
        public readonly List<Trap> Traps = new List<Trap>();
        /// <summary>A prism hangs at every bend of the routes. A Tesla coil's arcs jump on through them.</summary>
        public readonly List<Vector3> Relays = new List<Vector3>();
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

        public readonly RunConfig Run;
        public bool LastRound => Run.Mode == Mode.Sector && Wave >= Balance.Waves;
        /// <summary>"7/20", or just "27" where there is no end.</summary>
        public string RoundText => Run.Mode == Mode.Sector ? $"{Wave}<size=60%>/{Balance.Waves}</size>" : Wave.ToString();

        public Sim(int seed, int best = 1, RunConfig run = null)
        {
            this.best = best;
            Run = run ?? new RunConfig();
            if (Run.Class == ReactorClass.Architect) Flux += 120;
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
            (TurretRegistry.Of(kind).Cost + Content.CoreCost[(int)core]) *
            Mathf.Pow(0.85f, Count(Boost.Salvage) + Count(Boost.Economy, kind)) * (Run.Class == ReactorClass.Architect ? 0.9f : 1f));
        public float MaxHealth(Turret t) => TurretRegistry.Of(t.Kind).Health * (1f + 0.3f * Count(Boost.Armour, t)) * (Has(Augment.HardMounts) ? MountBonus : 1f);
        public float Reach(Turret t) => TurretRegistry.Of(t.Kind).Range * (1f + 0.15f * Count(Boost.Range, t)) * (Blackout ? 0.85f : 1f);
        /// <summary>Multiplier on the frame's base damage from its core and fitted parts.</summary>
        public float Power(Turret t) =>
            (1f + 0.12f * Count(Boost.Calibration)) * (1f + 0.35f * Count(Boost.Damage, t)) *
            (1f + 0.25f * Count(Boost.CoreDamage, t)) *
            (t.Core == Core.Kinetic ? 1.25f + 0.125f * Count(Boost.Potency, t) : 1f);

        // ---------------------------------------------------------------- building

        /// <summary>A weapon sits on a hardpoint, clear of other weapons.</summary>
        public bool CanPlace(Vector3 at, Vector3 up)
        {
            if (!Layout.OnHardpoint(at, up)) return false;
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
            int cost = kind == PodKind.Weapon ? Cost(frame, core) : kind == PodKind.Shield ? Balance.ShieldCost : kind == PodKind.Core ? Content.CoreCost[(int)core] :
                kind == PodKind.Emp ? Balance.EmpCost : ChargeCost;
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
            if (pod.Kind == PodKind.Emp)
            {
                Traps.Add(new Trap { Position = Layout.Clamp(pod.Position, 0.3f), Velocity = velocity });
                Pods.Remove(pod);
                return;
            }
            pod.Velocity = velocity;
            pod.Life = 6f;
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
            foreach (var (mouth, _) in Layout.Openings) if (box.Contains(mouth, 4f)) return null;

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
            blocks.Add(Layout.Platform);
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
            // Prisms for the coils to arc through: where a route turns, and twice on its last straight.
            Relays.Clear();
            void Hang(Vector3 at)
            {
                if (at.z > 18f && at.z < 80f && Relays.TrueForAll(r => Vector3.Distance(r, at) > 5f)) Relays.Add(at);
            }
            foreach (var path in Paths)
                for (int p = 1; p < path.Count; p++)
                {
                    if (p < path.Count - 1 && Vector3.Angle(path[p] - path[p - 1], path[p + 1] - path[p]) > 3f) Hang(path[p]);
                    foreach (float z in new[] { 30f, 54f })
                        if (path[p - 1].z > z && path[p].z <= z) Hang(Vector3.Lerp(path[p - 1], path[p], (path[p - 1].z - z) / (path[p - 1].z - path[p].z)));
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

        /// <summary>Swap a weapon's core for the one in the hand, at any time. A part made for the old core comes out into the store.</summary>
        public bool SwapCore(Turret t, Core core)
        {
            if (t.Core == core) return false;
            t.Core = core;
            var mod = t.Parts[(int)Slot.CoreMod];
            if (mod != null && !Fits(t, mod))
            {
                t.Parts[(int)Slot.CoreMod] = null;
                mod.Wired = false;
                Inventory.Add(mod);
            }
            Events.Add(new Fx(FxKind.Deploy, t.Position));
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
            bool well = Reactor > ReactorMax * 0.3f;
            amount *= Run.Harm;
            Reactor = Mathf.Max(0f, Reactor - amount);
            sinceHurt = 0f;
            if (Reactor <= 0f && Has(Augment.SecondWind) && !risen)
            {
                risen = true;
                Reactor = ReactorMax * 0.3f;
                Events.Add(new Fx(FxKind.Surge, Vector3.zero));
            }
            if (well && Reactor <= ReactorMax * 0.3f) Events.Add(new Fx(FxKind.Critical, Vector3.zero));
            if (amount >= 1f) Events.Add(new Fx(FxKind.Hurt, Vector3.zero)); // not for per-tick drain
            if (Reactor <= 0f) Phase = Phase.Lost;
        }

        /// <summary>Nothing comes until this is pressed.</summary>
        public void StartRound()
        {
            if (Phase != Phase.Build || Draft.Count > 0) return;
            Phase = Phase.Combat;
            spawnTimer = 0f;
            spawnQueue.Clear();
            foreach (var next in Composition(Wave)) spawnQueue.Enqueue(next);
            foreach (int opening in Breaches) Events.Add(new Fx(FxKind.Breach, Layout.Openings[opening].at));
            if (Blackout) Events.Add(new Fx(FxKind.Alert, Vector3.zero));
        }

        // ---------------------------------------------------------------- enemies

        /// <summary>
        /// Damage from a direction. A breacher's plate stops the front unless the shot pierces; armour,
        /// wardens and shields soak it, acid and a rail shot (through) pass the shield. The weapon, if any, carries its parts.
        /// </summary>
        public void DamageEnemy(Enemy enemy, float amount, Vector3 from, bool piercing = false, Core? core = null, Turret tower = null,
            Strike strike = Strike.None, bool through = false)
        {
            if (enemy.Dead || Sealed(enemy)) return;
            bool clean = piercing || through || core == Core.Photon;
            if (!clean && Screen(from, enemy.Position, enemy) is { } bearer)
            {
                WearField(bearer, amount * (1f - Balance.PlateLeak));
                amount *= Balance.PlateLeak;
            }
            amount = Combine(enemy, strike, amount);
            if (enemy.Shield && !piercing && core != Core.Photon && Vector3.Dot((from - enemy.Position).normalized, enemy.Facing) > 0.35f)
            {
                WearField(enemy, amount * (1f - Balance.PlateLeak));
                amount *= Balance.PlateLeak;
            }
            bool acid = core == Core.Corrosive;
            int potency = tower != null ? Count(Boost.Potency, tower) : 0;
            if (enemy.Trait == Trait.Armoured && !acid) amount *= 0.6f;
            if (enemy.Kind == EnemyKind.Bruiser && enemy.Fuse <= 0f && !acid && !piercing) amount *= 0.6f; // its shutters open when it arms
            if (enemy.Guarded) amount *= 0.5f;
            if (enemy.Exposed > 0f) amount *= 1.15f + (acid ? 0.1f * potency : 0f);
            if (core == Core.Photon && (enemy.Shield || enemy.Barrier > 0f)) amount *= 1.2f + 0.2f * potency;
            if (enemy.Barrier > 0f && !acid && !through)
            {
                float soaked = Mathf.Min(enemy.Barrier, amount);
                enemy.Barrier -= soaked;
                enemy.BarrierDelay = 3f;
                amount -= soaked;
            }
            enemy.Health -= amount;
            if (enemy.Boss != null && enemy.Stage < enemy.Boss.Stages - 1 && enemy.Health <= Mark(enemy))
            {
                enemy.Health = Mark(enemy); // no blow skips a stage
                NextStage(enemy);
                return;
            }
            if (enemy.Health <= 0f) Kill(enemy, true);
        }

        bool bursting;

        void Kill(Enemy enemy, bool reward)
        {
            if (enemy.Dead) return;
            enemy.Dead = true;
            Unclamp(enemy);
            Events.Add(new Fx(FxKind.Burst, enemy.Position));
            if (enemy.Trait == Trait.Volatile)
                for (int i = Turrets.Count - 1; i >= 0; i--)
                    if (Vector3.Distance(Turrets[i].Position, enemy.Position) < 7f) DamageTurret(Turrets[i], 30f);
            if (enemy.Kind == EnemyKind.Boss)
            {
                Boss = null;
                foreach (var pod in Enemies.ToArray()) if (pod.Parent == enemy) Kill(pod, false);
                Events.Add(new Fx(FxKind.Fall, enemy.Position));
            }
            if (!reward) return;
            if (enemy.Kind == EnemyKind.Bruiser) ChainBlast(enemy);
            if (Has(Augment.VolatileFlux) && !bursting)
            {
                bursting = true; // one death does not set off the whole arena
                foreach (var other in Enemies.ToArray())
                    if (!other.Dead && Vector3.Distance(other.Position, enemy.Position) < 4f) DamageEnemy(other, enemy.MaxHealth * 0.12f, enemy.Position, piercing: true);
                bursting = false;
            }
            Score += Mathf.RoundToInt(EnemyRegistry.Of(enemy.Kind).Flux * 10 * Run.Worth);
            if (enemy.Kind == EnemyKind.Splitter)
                for (int i = 0; i < 3; i++)
                    Spawn(EnemyKind.Swarmer, enemy.Position + Quaternion.Euler(0f, i * 120f, 0f) * Vector3.forward * 1.2f);
            float flux = EnemyRegistry.Of(enemy.Kind).Flux * (enemy.Trait == Trait.Standard ? 1f : 1.3f) * (Has(Augment.VolatileFlux) ? 1.25f : 1f);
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
            var stats = EnemyRegistry.Of(kind);
            float health = stats.Health * Balance.HealthScale(Wave) * Run.Toughness * (trait == Trait.Swift ? 0.8f : 1f);
            var enemy = new Enemy
            {
                Kind = kind, Trait = trait, Id = nextId++, Position = position, Health = health, MaxHealth = health,
                Barrier = trait == Trait.Shielded ? health * 0.6f : 0f,
                Shield = kind == EnemyKind.Breacher, Field = health * 0.8f, Timer = 1f, Remaining = Flow.Distance(position)
            };
            enemy.Lane = enemy.Id % 2 == 0 ? 8f : -8f;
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
            StepSurge(dt);
            StepBay(dt);
            StepPods(dt);
            StepEnemies(dt, player);
            StepTurrets(dt);
            StepProjectiles(dt);
            StepMines(dt);
            StepTraps(dt);
            StepPickups(dt, player);
            StepSaber(dt);
            Enemies.RemoveAll(e => e.Dead);
        }

        void StepPhase(float dt)
        {
            if (Phase != Phase.Combat) return;
            spawnTimer -= dt;
            if (spawnQueue.Count > 0 && spawnTimer <= 0f) SpawnNext();
            if (spawnQueue.Count > 0 || Enemies.Count > 0) return;
            Score += Mathf.RoundToInt(100 * Wave * Run.Worth);
            if (LastRound) { Phase = Phase.Won; return; }
            Phase = Phase.Build;
            if (Has(Augment.Weave)) RestoreReactor(ReactorMax * 0.1f);
            Deal(Wave);
            Wave++;
            Projectiles.Clear();
            PlanBreaches();
        }

        /// <summary>For tests and captures: straight to a round, or to the end of the one in hand.</summary>
        public void SkipTo(int wave)
        {
            Wave = wave;
            PlanBreaches();
        }

        public void FinishRound()
        {
            spawnQueue.Clear();
            Enemies.Clear();
            Boss = null;
            StepPhase(0f);
        }

        void SpawnNext()
        {
            var next = spawnQueue.Dequeue();
            var (mouth, inward) = Layout.Openings[Breaches[random.Next(Breaches.Count)]];
            Vector3 across = Vector3.Cross(inward, Vector3.up).normalized;
            if (next.Kind == EnemyKind.Boss)
            {
                SpawnBoss(BossRegistry.For(Wave), Layout.Openings[random.Next(2)].at); // the two far ones: it would foul an obstacle from the sides
                spawnTimer = 6f;
                return;
            }
            Vector3 at = mouth + across * Range(-1.8f, 1.8f) + Vector3.up * Range(-1.8f, 1.8f);
            Spawn(next.Kind, at, next.Trait);
            spawnTimer = Balance.HeavyGap;
            if (next.Kind != EnemyKind.Swarmer && next.Kind != EnemyKind.Dart) return;
            // The light ones come as a staggered wedge of three: one ahead, one high, one low.
            spawnTimer = Balance.SwarmGap;
            for (int k = 1; k < 3 && spawnQueue.Count > 0 && spawnQueue.Peek().Kind == next.Kind; k++)
            {
                float side = k == 1 ? 1f : -1f;
                Spawn(next.Kind, at + (across + Vector3.up * 0.7f) * side * 1.7f - inward * 0.6f * k, spawnQueue.Dequeue().Trait);
                spawnTimer += Balance.SwarmGap;
            }
        }

        /// <summary>Two openings at first, one more every fifth round.</summary>
        void PlanBreaches()
        {
            Breaches.Clear();
            int open = Mathf.Min(2 + Wave / 5, Layout.Openings.Length);
            for (int i = 0; i < open; i++) Breaches.Add(i);
            DrawPaths();
        }

        /// <summary>A loose core goes into the weapon within reach of it.</summary>
        public bool Seat(Pod pod)
        {
            foreach (var t in Turrets)
                if (Vector3.Distance(t.Position, pod.Position) < 1f && SwapCore(t, pod.Core)) { Pods.Remove(pod); return true; }
            return false;
        }

        void StepPods(float dt)
        {
            for (int i = Pods.Count - 1; i >= 0; i--)
            {
                var pod = Pods[i];
                if (pod.Life < 0f) continue; // still in the hand
                pod.Life -= dt;
                pod.Position += pod.Velocity * dt;
                if (pod.Kind == PodKind.Core)
                {
                    if (Seat(pod)) continue;
                }
                else if (pod.Kind == PodKind.Charge)
                {
                    foreach (var t in Turrets)
                        if (Vector3.Distance(t.Position, pod.Position) < 1f && Attach(pod, t)) break;
                    foreach (var s in Shields)
                        if (s.Box.Distance(pod.Position, out _) < 0.4f && !s.Charged && Pods.Remove(pod)) { s.Charged = true; break; }
                    if (i >= Pods.Count || Pods[i] != pod) continue;
                }
                else if (Layout.NearestFace(pod.Position, 1.6f, out var at, out var up) && CanPlace(at, up))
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

        /// <summary>The front edge of the platform, well clear of the reactor.</summary>
        static readonly Vector3 Bank = new Vector3(0f, -1.2f, 10f);

        void StepPickups(float dt, Vector3 player)
        {
            float reach = 10f + 8f * Count(Boost.Magnet);
            for (int i = Pickups.Count - 1; i >= 0; i--)
            {
                var p = Pickups[i];
                Vector3 to = player - p.Position;
                // Out of the hand's reach it drifts to the command platform, which banks it at its edge: nothing floats before the reactor.
                Vector3 pull = to.magnitude < reach ? to.normalized * 14f : (Bank - p.Position).normalized * 5f;
                foreach (var t in Turrets)
                    if (t.Kind == TurretKind.Siphon && !t.Disabled && Vector3.Distance(t.Position, p.Position) < Reach(t))
                        pull = to.normalized * 14f;
                p.Velocity = Vector3.Lerp(p.Velocity, pull, 1f - Mathf.Exp(-3f * dt));
                p.Position += p.Velocity * dt;
                if (to.magnitude < 0.8f) CollectFlux(p);
                else if (to.magnitude >= reach && Vector3.Distance(p.Position, Bank) < 1f) CollectFlux(p);
            }
        }
    }
}
