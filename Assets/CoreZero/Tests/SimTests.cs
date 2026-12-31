using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace CoreZero.Tests
{
    public partial class SimTests
    {
        const float Dt = 1f / 45f;
        static readonly Vector3 FarAway = new Vector3(0f, 0f, -5f);

        static Sim NewSim(int seed = 1) => new Sim(seed);

        static void Run(Sim sim, float seconds)
        {
            for (float t = 0f; t < seconds; t += Dt)
            {
                sim.Step(Dt, FarAway);
                sim.Events.Clear();
            }
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var go in Object.FindObjectsByType<GameObject>(FindObjectsSortMode.None)) Object.DestroyImmediate(go);
        }

        static readonly TurretKind[] Mixed =
            { TurretKind.Repeater, TurretKind.Mortar, TurretKind.Arc, TurretKind.Rail, TurretKind.Siphon, TurretKind.Aegis,
              TurretKind.Laser, TurretKind.Missile, TurretKind.Flak, TurretKind.Mine, TurretKind.Pulse, TurretKind.Drone };

        /// <summary>A free weapon on the lane-side face of an obstacle.</summary>
        static Turret Mount(Sim sim, TurretKind kind, int obstacle, Core core = Core.Kinetic)
        {
            var box = Layout.Obstacles[obstacle];
            var up = new Vector3(-Mathf.Sign(box.Center.x), 0f, 0f);
            var turret = sim.PlaceTurret(kind, box.Center + up * box.Half.x, up, core, 0);
            Assert.IsNotNull(turret, "mount " + obstacle);
            return turret;
        }

        static void Fit(Sim sim, Turret t, int upgrade, int tier = 1)
        {
            t.Parts[(int)Sim.SlotOf(Content.Upgrades[upgrade].Boost)] = new Part { Upgrade = upgrade, Tier = tier, Wired = true };
            t.Health = sim.MaxHealth(t);
        }

        static Sim Play(int seed, bool build, bool fight, int untilWave = 99)
        {
            var sim = NewSim(seed);
            for (int tick = 0; tick < 45 * 60 * 40 && sim.Phase != Phase.Won && sim.Phase != Phase.Lost && sim.Wave < untilWave; tick++)
            {
                if (fight && tick % 45 == 0) Bot.Arm(sim);
                if (build && tick % 45 == 0) Bot.Act(sim, Mixed);
                if (!build) sim.StartRound();
                if (fight && tick % 45 == 0 && sim.Phase == Phase.Combat) Bot.Fight(sim);
                sim.Step(Dt, FarAway);
                foreach (var p in sim.Pickups.ToArray()) if (build && tick % 45 == 0) sim.CollectFlux(p);
                sim.Events.Clear();
            }
            return sim;
        }

        // ---------------------------------------------------------------- balance

        [Test]
        public void WeaponsAloneClearTheEarlyRounds()
        {
            var sim = Play(3, build: true, fight: false, untilWave: 8);
            Assert.AreEqual((8, Phase.Build), (sim.Wave, sim.Phase), $"reactor {sim.Reactor}, weapons {sim.Turrets.Count}");
        }

        [Test]
        public void BuildingAndFightingWins()
        {
            var sim = Play(3, build: true, fight: true);
            Assert.AreEqual(Phase.Won, sim.Phase, $"wave {sim.Wave}, reactor {sim.Reactor}, weapons {sim.Turrets.Count}");
        }

        [Test]
        public void WeaponsAloneDoNotHoldTheLastRounds() => Assert.AreEqual(Phase.Lost, Play(3, build: true, fight: false).Phase);

        [Test]
        public void IdlePlayerLoses() => Assert.AreEqual(Phase.Lost, Play(3, build: false, fight: false).Phase);

        [Test]
        public void SameSeedSameRun()
        {
            var a = Play(7, build: true, fight: true, untilWave: 6);
            TearDown();
            var b = Play(7, build: true, fight: true, untilWave: 6);
            Assert.AreEqual((a.Wave, a.Reactor, a.Flux, a.Turrets.Count), (b.Wave, b.Reactor, b.Flux, b.Turrets.Count));
        }

        // ---------------------------------------------------------------- arena, paths, rounds

        [Test]
        public void EveryOpeningHasADrawnPathToTheReactor()
        {
            var sim = NewSim();
            foreach (var (mouth, _) in Layout.Openings)
            {
                var path = new System.Collections.Generic.List<Vector3>();
                sim.Flow.Trace(mouth, path);
                Assert.Less(path[path.Count - 1].magnitude, Balance.CoreRadius + 1.5f, mouth.ToString());
            }
            Assert.AreEqual(sim.Breaches.Count, sim.Paths.Count);
        }

        [Test]
        public void NothingComesUntilTheRoundIsStarted()
        {
            var sim = NewSim();
            Run(sim, 120f);
            Assert.AreEqual((Phase.Build, 0), (sim.Phase, sim.Enemies.Count));
            sim.StartRound();
            Run(sim, 1f);
            Assert.Greater(sim.Enemies.Count, 0);
        }

        [Test]
        public void ShieldsBendPathsButNeverSealThem()
        {
            var sim = NewSim();
            float before = sim.Flow.Distance(Layout.Openings[0].at);
            int placed = 0, refused = 0;
            foreach (float y in new[] { -6.7f, -2.5f, 1.7f, 6.2f })
                foreach (float x in new[] { -9.9f, -5.8f, -1.7f, 2.4f, 6.5f, 10.6f })
                    if (sim.PlaceShield(new Vector3(x, y, 12.5f), Vector3.forward, 0) != null) placed++; else refused++;
            Assert.Greater(placed, 15);
            Assert.Greater(refused, 0, "a full wall across the arena must be refused");
            foreach (var (mouth, _) in Layout.Openings) Assert.IsTrue(sim.Flow.Reaches(mouth));
            Assert.Greater(sim.Flow.Distance(Layout.Openings[0].at), before);
        }

        [Test]
        public void WeaponsMountOnlyOnObstacles()
        {
            var sim = NewSim();
            Assert.IsFalse(sim.CanPlace(new Vector3(0f, -9f, 20f), Vector3.up), "floor");
            Assert.IsFalse(sim.CanPlace(new Vector3(0f, 0f, 20f), Vector3.up), "mid-air");
            Assert.IsNotNull(Mount(sim, TurretKind.Repeater, 0));
            var box = Layout.Obstacles[0];
            Assert.IsFalse(sim.CanPlace(box.Center - Vector3.right * box.Half.x, Vector3.left), "taken");
            Assert.IsTrue(sim.CanPlace(box.Center + Vector3.up * box.Half.y, Vector3.up), "another face");
            Assert.IsTrue(Bot.Mounts.Count(m => sim.CanPlace(m.at, m.up)) > 30, "room to build");
        }

        [Test]
        public void EveryObstacleStaysInsideAndOffTheReactor()
        {
            foreach (var box in Layout.Obstacles)
            {
                Assert.IsTrue(Layout.Inside(box.Center + box.Half) && Layout.Inside(box.Center - box.Half), box.Center.ToString());
                Assert.Greater(box.Distance(Vector3.zero, out _), 5f);
            }
        }

        /// <summary>From where the player starts, a fully armed arena still shows every opening and most of each path.</summary>
        [Test]
        public void ArmedObstaclesLeaveOpeningsAndPathsInSight()
        {
            var sim = NewSim();
            foreach (var m in Bot.Mounts) sim.PlaceTurret(TurretKind.Repeater, m.at, m.up, Core.Kinetic, 0);
            bool Seen(Vector3 eye, Vector3 to)
            {
                if (Layout.Obstacles.Any(b => b.Crosses(eye, to))) return false;
                Vector3 line = to - eye;
                return sim.Turrets.All(t => Vector3.Distance(eye + line * Mathf.Clamp01(Vector3.Dot(t.Position - eye, line) / line.sqrMagnitude), t.Position) > 0.7f);
            }
            foreach (var eye in new[] { new Vector3(0f, 0.3f, 4.6f), new Vector3(0f, 3f, 24f) })
                foreach (var (mouth, _) in Layout.Openings) Assert.IsTrue(Seen(eye, mouth), $"{mouth} is hidden from {eye}");
            foreach (var (mouth, _) in Layout.Openings)
            {
                var path = new System.Collections.Generic.List<Vector3>();
                sim.Flow.Trace(mouth, path);
                var points = Enumerable.Range(1, path.Count - 1)
                    .SelectMany(i => Enumerable.Range(0, 8).Select(k => Vector3.Lerp(path[i - 1], path[i], k / 8f))).ToArray();
                float share = points.Count(p => !Layout.Obstacles.Any(b => b.Crosses(new Vector3(0f, 3f, 4.6f), p))) / (float)points.Length;
                Assert.Greater(share, 0.6f, $"path from {mouth} mostly hidden");
            }
        }

        // ---------------------------------------------------------------- enemies

        [Test]
        public void RangedEnemiesShellOnlyTheReactorAndOnlyInRange()
        {
            var sim = NewSim();
            var turret = Mount(sim, TurretKind.Repeater, 0);
            turret.Silenced = 999f;
            var far = sim.Spawn(EnemyKind.Breacher, new Vector3(0f, 0f, 45f));
            far.Stun = 0f;
            Run(sim, 2f);
            Assert.AreEqual(0, sim.Projectiles.Count, "out of range");
            far.Position = new Vector3(3f, 0f, 10f);
            far.Velocity = Vector3.zero;
            float reactor = sim.Reactor, weapon = turret.Health;
            Run(sim, 6f);
            Assert.Less(sim.Reactor, reactor);
            Assert.AreEqual(weapon, turret.Health, "never the weapon beside it");
        }

        [Test]
        public void MeleeEnemiesBreakWeaponsAndShields()
        {
            var sim = NewSim();
            var turret = Mount(sim, TurretKind.Repeater, 0);
            turret.Silenced = 999f;
            sim.Spawn(EnemyKind.Swarmer, turret.Position + new Vector3(-1.5f, 0f, 0f));
            Run(sim, 4f);
            Assert.Less(turret.Health, sim.MaxHealth(turret));
            sim.Enemies.Clear();
            var wall = sim.PlaceShield(new Vector3(0f, 0f, 22f), Vector3.forward, 0);
            sim.Spawn(EnemyKind.Swarmer, new Vector3(0f, 0f, 23.5f));
            Run(sim, 4f);
            Assert.Less(wall.Health, Balance.ShieldHealth);
        }

        [Test]
        public void BreacherPlateSoaksFrontalShots()
        {
            var sim = NewSim();
            var e = sim.Spawn(EnemyKind.Breacher, new Vector3(0f, 0f, 30f));
            float full = e.Health;
            sim.DamageEnemy(e, 10f, new Vector3(0f, 0f, 20f));
            Assert.AreEqual(full - 10f * Balance.PlateLeak, e.Health, 0.001f);
            sim.DamageEnemy(e, 10f, new Vector3(0f, 0f, 40f));
            Assert.AreEqual(full - 10f * (1f + Balance.PlateLeak), e.Health, 0.001f);
        }

        [Test]
        public void TheSelectorChangesWhoIsShot()
        {
            var sim = NewSim();
            var near = sim.Spawn(EnemyKind.Swarmer, new Vector3(0f, 0f, 12f));
            var far = sim.Spawn(EnemyKind.Warden, new Vector3(0f, 0f, 24f));
            var from = new Vector3(0f, 0f, 28f);
            Assert.AreSame(near, sim.Target(from, 30f, priority: Priority.First));
            Assert.AreSame(far, sim.Target(from, 30f, priority: Priority.Last));
            Assert.AreSame(far, sim.Target(from, 30f, priority: Priority.Strongest));
            Assert.AreSame(far, sim.Target(from, 30f, priority: Priority.Closest));
        }

        [Test]
        public void LeechDisablesUntilRippedOff()
        {
            var sim = NewSim();
            var turret = Mount(sim, TurretKind.Repeater, 0);
            turret.Silenced = 5f; // keep it from shooting the leech on the way in
            var leech = sim.Spawn(EnemyKind.Leech, turret.Position + Vector3.up * 0.3f);
            Run(sim, 0.2f);
            Assert.AreSame(turret, leech.Clamped);
            Assert.IsTrue(turret.Disabled);
            sim.RipLeech(leech);
            Assert.AreEqual(0, turret.Leeches);
        }

        // ---------------------------------------------------------------- building

        [Test]
        public void AThrownWeaponBoltsToTheFaceAndAMissIsRefunded()
        {
            var sim = NewSim();
            var box = Layout.Obstacles[0];
            var pod = sim.Buy(PodKind.Weapon, box.Center + Vector3.left * 3f, TurretKind.Arc);
            sim.Release(pod, Vector3.right * 6f, Vector3.right);
            Run(sim, 2f);
            Assert.AreEqual(1, sim.Turrets.Count);
            Assert.AreEqual(Balance.StartingFlux - 60, sim.Flux);
            sim.Release(sim.Buy(PodKind.Weapon, new Vector3(0f, 0f, 20f), TurretKind.Repeater), Vector3.up * 10f, Vector3.up);
            Run(sim, 3f);
            Assert.AreEqual(Balance.StartingFlux - 60, sim.Flux);
        }

        [Test]
        public void AChargeRemovesAWeaponOnlyWhenTheDetonatorIsPressed()
        {
            var sim = NewSim();
            var turret = Mount(sim, TurretKind.Repeater, 0);
            var pod = sim.Buy(PodKind.Charge, turret.Position);
            sim.Release(pod, Vector3.zero, Vector3.forward);
            Run(sim, 1f);
            Assert.IsTrue(turret.Charged);
            Assert.AreEqual(1, sim.Turrets.Count);
            sim.DetonateAll();
            Assert.AreEqual(0, sim.Turrets.Count);
            Assert.AreEqual(Balance.StartingFlux - Balance.ChargeCost, sim.Flux, "no refund");
        }

        [Test]
        public void PartsAreWiredBeforeTheyWorkAndUnwiredBeforeTheyMove()
        {
            var sim = NewSim();
            var turret = Mount(sim, TurretKind.Repeater, 0);
            float power = sim.Power(turret);
            var part = sim.BuyPart(Content.Id(Boost.Damage, TurretKind.Repeater), 1);
            Assert.IsNull(sim.BuyPart(Content.Id(Boost.Damage, TurretKind.Repeater), 2), "tier 2 arrives later");
            Assert.IsTrue(sim.Fit(turret, part));
            Assert.AreEqual(power, sim.Power(turret), "fitted but not plugged in");
            Assert.IsTrue(sim.Plug(turret, Slot.Chamber));
            Assert.Greater(sim.Power(turret), power);
            Assert.IsNull(sim.Pull(turret, Slot.Chamber), "still wired");
            Assert.IsTrue(sim.Unplug(turret, Slot.Chamber));
            Assert.AreSame(part, sim.Pull(turret, Slot.Chamber));
            Assert.AreEqual((1, power), (sim.Inventory.Count, sim.Power(turret)));

            var barrel = sim.BuyPart(Content.Id(Boost.Range, TurretKind.Repeater), 1);
            float reach = sim.Reach(turret);
            sim.Fit(turret, barrel);
            Assert.Greater(sim.Reach(turret), reach, "a barrel has no wires");
            var wrong = new Part { Upgrade = Content.Id(Boost.Damage, TurretKind.Rail), Tier = 1 };
            sim.Inventory.Add(wrong);
            Assert.IsFalse(sim.Fit(turret, wrong));
        }

        [Test]
        public void TiersReachedBeforeStayOnSale()
        {
            Assert.AreEqual(1, NewSim().TierOnSale);
            Assert.AreEqual(2, new Sim(1, 6).TierOnSale);
            Assert.AreEqual(3, new Sim(1, 12).TierOnSale);
        }

        [Test]
        public void TheSaberRunsOutAndRecharges()
        {
            var sim = NewSim();
            sim.SetSaber(true);
            var e = sim.Spawn(EnemyKind.Warden, new Vector3(0f, 0f, 20f));
            float health = e.Health;
            sim.Slice(e.Position + Vector3.left, e.Position + Vector3.right, 0.2f);
            Assert.Less(e.Health, health);
            sim.Enemies.Clear();
            Run(sim, Balance.SaberSeconds + 0.5f);
            Assert.IsFalse(sim.SaberLit);
            sim.SetSaber(true);
            Assert.IsFalse(sim.SaberLit, "needs some charge to light");
            Run(sim, Balance.SaberRecharge);
            sim.SetSaber(true);
            Assert.IsTrue(sim.SaberLit);
        }

        [Test]
        public void GunsHurtAndAreBoughtOnce()
        {
            var sim = NewSim();
            var e = sim.Spawn(EnemyKind.Warden, new Vector3(0f, 0f, 20f));
            float health = e.Health;
            sim.Fire(Gun.Scattergun, new Vector3(0f, 0f, 18f), Vector3.forward);
            Assert.AreEqual(0, sim.Projectiles.Count, "not owned yet");
            sim.Fire(Gun.Sidearm, new Vector3(0f, 0f, 18f), Vector3.forward);
            Run(sim, 0.2f);
            Assert.Less(e.Health, health);
            Assert.IsFalse(sim.BuyGun(Gun.Scattergun), "too dear at the start");
        }

        [Test]
        public void ThrownCellOverdrivesAWeapon()
        {
            var sim = NewSim();
            var turret = Mount(sim, TurretKind.Repeater, 0);
            Assert.IsFalse(sim.CellImpact(turret.Position, Vector3.zero));
            Assert.IsTrue(sim.CellImpact(turret.Position, Vector3.forward * 5f));
            Assert.AreEqual(Balance.OverdriveSeconds, turret.Overdrive);
        }

        // ---------------------------------------------------------------- content

        [Test]
        public void EveryTowerHurtsWhatComesClose()
        {
            foreach (TurretKind frame in System.Enum.GetValues(typeof(TurretKind)))
                foreach (Core core in System.Enum.GetValues(typeof(Core)))
                {
                    var sim = NewSim();
                    sim.Take(Content.Id(Boost.CoreArmour));
                    var turret = Mount(sim, frame, 1, core);
                    var bait = Enumerable.Range(0, 3).Select(i => sim.Spawn(EnemyKind.Warden, turret.Position + turret.Up * (2.5f + i))).ToArray();
                    float before = bait.Sum(e => e.Health);
                    Run(sim, 6f);
                    Assert.Less(bait.Sum(e => Mathf.Max(0f, e.Health)), before, Content.Name(frame, core));
                    TearDown();
                }
        }

        [Test]
        public void StationUpgradesAreBoughtAndFollowed()
        {
            var sim = NewSim();
            var turret = Mount(sim, TurretKind.Repeater, 0);
            float power = sim.Power(turret), max = sim.ReactorMax;
            int cost = sim.Cost(TurretKind.Repeater), charge = sim.ChargeCost;
            foreach (var upgrade in Content.Upgrades.Skip(Content.FirstStationUpgrade)) sim.Take(upgrade.Id);
            Assert.Greater(sim.Power(turret), power);
            Assert.Greater(sim.ReactorMax, max);
            Assert.Less(sim.Cost(TurretKind.Repeater), cost);
            Assert.Less(sim.ChargeCost, charge);
            Assert.IsFalse(sim.BuyUpgrade(Content.Id(Boost.Resale)), "capped");
        }

        /// <summary>A short fixed fight round one weapon; the string is everything an upgrade could have changed.</summary>
        string Fight(TurretKind frame, Core core, int upgrade)
        {
            Turret Arm(Sim sim)
            {
                if (upgrade >= 0 && !Sim.IsPart(upgrade)) sim.Take(upgrade);
                var turret = Mount(sim, frame, 1, core);
                if (upgrade >= 0 && Sim.IsPart(upgrade)) Fit(sim, turret, upgrade, 2);
                return turret;
            }
            var sim = NewSim();
            var t = Arm(sim);
            sim.DamageReactor(400f); // room for mending to show
            Vector3 muzzle = t.Position, outward = (t.Up + Vector3.forward).normalized, side = Vector3.Cross(outward, Vector3.up).normalized;
            var foes = new System.Collections.Generic.List<Enemy>();
            foes.Add(sim.Spawn(EnemyKind.Swarmer, muzzle + outward * 1.6f)); // something to kill at once
            for (int i = 0; i < 24; i++)
            {
                var kind = i % 8 == 0 ? EnemyKind.Breacher : i % 2 == 0 ? EnemyKind.Swarmer : EnemyKind.Warden;
                var e = sim.Spawn(kind, muzzle + outward * (2f + i * 1.1f) + side * (frame == TurretKind.Rail ? 0 : i % 5 - 2) /* a file for the rail to pierce */, i % 3 == 0 ? Trait.Shielded : Trait.Standard);
                if (kind != EnemyKind.Swarmer) e.Health = e.MaxHealth = 100000f; // swarmers die, so salvage shows
                foes.Add(e);
            }
            var log = new System.Text.StringBuilder($"{sim.Cost(frame, core)} {sim.MaxHealth(t)} {sim.Reach(t)} ");
            for (int step = 0; step < 60; step++)
            {
                float health = 0f;
                for (int k = 0; k < 5; k++) // topped back up often enough that nothing finishes it
                {
                    t.Health = sim.MaxHealth(t) * 0.7f; // short of full, so repairs show
                    if (frame == TurretKind.Aegis) t.Overdrive = 1f; // only an overdriven dome reflects
                    Run(sim, 0.1f);
                    health += t.Health;
                }
                log.Append($"{foes.Sum(e => e.Dead ? 0f : e.Health):0} {foes.Sum(e => e.Barrier):0} {foes.Count(e => e.Dead)} {foes.Sum(e => e.Position.magnitude):0.0} {sim.Reactor:0.0} {sim.Flux} {health:0.0} " +
                    $"{sim.Mines.Count} {t.Drones.Count} {sim.Projectiles.Count} {foes.Count(e => e.Stun > 0f)} {foes.Sum(e => e.Burn):0} {foes.Sum(e => e.BurnTime):0.0} " +
                    $"{foes.Sum(e => e.Chill):0.0} {foes.Sum(e => e.Exposed):0.0} {foes.Sum(e => e.Revealed):0.0} {foes.Sum(e => e.SalvageBonus):0.0};");
            }
            TearDown();

            // Then a quiet room: a few helpless bodies to finish off, and time for a mine layer to reach its limit.
            sim = NewSim();
            t = Arm(sim);
            sim.DamageReactor(400f);
            for (int i = 0; i < 6; i++) sim.Spawn(EnemyKind.Swarmer, t.Position + outward * (2f + i * 0.4f)).Stun = 999f;
            t.Overdrive = 11f;
            Run(sim, 11f);
            log.Append($"quiet {sim.Reactor:0.0} {sim.Mines.Count} {sim.Pickups.Sum(p => p.Value)} {sim.Enemies.Count}");
            TearDown();
            return log.ToString();
        }

        [Test]
        public void EveryFrameAndCoreUpgradeChangesTheFight()
        {
            var dead = new System.Collections.Generic.List<string>();
            foreach (var upgrade in Content.Upgrades.Take(Content.FirstStationUpgrade))
            {
                var frame = upgrade.Frame >= 0 ? (TurretKind)upgrade.Frame : TurretKind.Repeater;
                var core = upgrade.Core >= 0 ? (Core)upgrade.Core : Core.Kinetic;
                string before = Fight(frame, core, -1);
                Assert.AreEqual(before, Fight(frame, core, -1), "the fight must be repeatable");
                if (before == Fight(frame, core, upgrade.Id)) dead.Add(upgrade.Name);
            }
            Assert.IsEmpty(dead, "upgrades that did nothing: " + string.Join(", ", dead));
        }

        [Test]
        public void TheExpansionHasAHundredOfEach()
        {
            var towers = new System.Collections.Generic.HashSet<string>();
            var enemies = new System.Collections.Generic.HashSet<string>();
            foreach (TurretKind frame in System.Enum.GetValues(typeof(TurretKind)))
                foreach (Core core in System.Enum.GetValues(typeof(Core))) towers.Add(Content.Name(frame, core));
            foreach (EnemyKind body in System.Enum.GetValues(typeof(EnemyKind)))
                foreach (Trait trait in System.Enum.GetValues(typeof(Trait))) enemies.Add(Content.Name(body, trait));
            Assert.AreEqual(108, towers.Count);
            Assert.AreEqual(108, enemies.Count);
            Assert.AreEqual(111, Content.Upgrades.Select(u => u.Name).Distinct().Count());
            for (int i = 0; i < Content.Upgrades.Length; i++) Assert.AreEqual(i, Content.Upgrades[i].Id);
            Assert.AreEqual(Content.Upgrades[Content.Id(Boost.Signature, TurretKind.Drone)].Frame, (int)TurretKind.Drone);
            Assert.AreEqual(Content.Upgrades[Content.Id(Boost.Duration, Core.Void)].Core, (int)Core.Void);
            Assert.AreEqual(Content.Upgrades[Content.Id(Boost.Resale)].Boost, Boost.Resale);
        }

        [Test]
        public void EveryEnemyComesAndCanBeKilled()
        {
            foreach (EnemyKind body in System.Enum.GetValues(typeof(EnemyKind)))
                foreach (Trait trait in System.Enum.GetValues(typeof(Trait)))
                {
                    var sim = NewSim();
                    var enemy = sim.Spawn(body, new Vector3(0f, 15f, 0f), trait);
                    Run(sim, 0.5f);
                    sim.DamageEnemy(enemy, 1e7f, Vector3.zero, piercing: true);
                    Assert.IsTrue(enemy.Dead, Content.Name(body, trait));
                    TearDown();
                }
        }

        [Test]
        public void AllHundredAndEightEnemiesTurnUpInWaves()
        {
            var seen = new System.Collections.Generic.HashSet<(EnemyKind, Trait)>();
            for (int seed = 0; seed < 300; seed++)
                for (int wave = 1; wave <= Balance.Waves; wave++)
                    foreach (var s in Content.Wave(seed, wave)) seen.Add((s.Kind, s.Trait));
            var missing = new System.Collections.Generic.List<string>();
            foreach (EnemyKind body in System.Enum.GetValues(typeof(EnemyKind)))
                foreach (Trait trait in System.Enum.GetValues(typeof(Trait)))
                    if (!seen.Contains((body, trait))) missing.Add(Content.Name(body, trait));
            Assert.IsEmpty(missing, "never spawned: " + string.Join(", ", missing));
        }

        [Test]
        public void ThePreviewIsWhatArrives()
        {
            for (int wave = 1; wave <= Balance.Waves; wave++)
            {
                var list = Content.Wave(7, wave);
                CollectionAssert.AreEqual(list, Content.Wave(7, wave));
                Assert.LessOrEqual(list.Select(s => s.Kind).Distinct().Count(), 5, "wave " + wave);
                foreach (var s in list) Assert.LessOrEqual(Content.BodyWave[(int)s.Kind], Mathf.Max(wave, s.Kind == EnemyKind.Hijacker ? 5 : 1));
            }
            var sim = NewSim(7);
            var expected = sim.Composition(1);
            var seen = new System.Collections.Generic.HashSet<Enemy>();
            sim.StartRound();
            for (int i = 0; i < 2000 && seen.Count < expected.Count; i++)
            {
                Run(sim, 0.1f);
                foreach (var e in sim.Enemies) seen.Add(e);
            }
            CollectionAssert.AreEquivalent(expected.Select(s => (s.Kind, s.Trait)), seen.Select(e => (e.Kind, e.Trait)));
        }

        // ---------------------------------------------------------------- hands, in the real scene

        static (Match match, Defense defense) Arena()
        {
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/CoreZero/Scenes/Arena.unity");
            var match = Object.FindFirstObjectByType<Match>();
            match.defense.seed = 5;
            var idle = Idle(-0.3f);
            match.Step(Dt, idle, Idle(0.3f));
            return (match, match.defense);
        }

        static HandInput Idle(float x) => new HandInput { rotation = Quaternion.identity, position = new Vector3(x, -0.3f, 0.3f) };

        /// <summary>The right hand at a world point, gripping or not, for one tick.</summary>
        static void Reach(Match match, Vector3 world, bool grip, float roll = 0f)
        {
            var hand = new HandInput { position = match.player.transform.InverseTransformPoint(world), rotation = Quaternion.Euler(0f, 0f, roll), grip = grip };
            match.Step(Dt, Idle(-0.3f), hand);
        }

        [Test]
        public void PressingTheButtonStartsTheRound()
        {
            var (match, defense) = Arena();
            for (int i = 0; i < 90; i++) match.Step(Dt, Idle(-0.3f), Idle(0.3f));
            Assert.AreEqual(Phase.Build, defense.Sim.Phase);
            Reach(match, defense.startButton.position + Vector3.up * 0.09f, false);
            Assert.AreEqual(Phase.Combat, defense.Sim.Phase);
        }

        [Test]
        public void HandsBuyMountWireAndDemolish()
        {
            var (match, defense) = Arena();
            var sim = defense.Sim;
            var bench = defense.shopBench.Find("Weapon");
            Reach(match, bench.position, false);
            Reach(match, bench.position, true);
            Assert.AreEqual(1, sim.Pods.Count, "grip on the shelf buys a repeater");
            Assert.IsNull(match.player.GrabbedSurface);
            var box = Layout.Obstacles[0];
            var face = box.Center + Vector3.left * (box.Half.x + 0.2f);
            match.player.transform.position = face + Vector3.back * 0.5f;
            Reach(match, face, true);
            Reach(match, face, false);
            for (int i = 0; i < 5; i++) Reach(match, face, false);
            var turret = sim.Turrets.Single();

            var part = sim.BuyPart(Content.Id(Boost.Damage, TurretKind.Repeater), 1);
            sim.Fit(turret, part);
            Vector3 plugAt = Mounting.Part(turret, Slot.Chamber) + turret.Up * 0.12f, socket = Mounting.Socket(turret, Slot.Chamber);
            match.player.transform.position = turret.Position + Vector3.back * 2f;
            Reach(match, plugAt, false);
            Reach(match, plugAt, true);
            Reach(match, socket, true);
            Reach(match, socket, false);
            Assert.IsTrue(part.Wired, "carried the plug to its socket");

            Reach(match, socket, true); // pull the plug out
            Reach(match, socket + Vector3.up, true);
            Reach(match, socket + Vector3.up, false);
            Assert.IsFalse(part.Wired);
            var at = Mounting.Part(turret, Slot.Chamber);
            Reach(match, at, true);
            Assert.IsNull(turret.Parts[(int)Slot.Chamber], "pulled the part");
            Reach(match, at + Vector3.up * 2f, false);
            Assert.AreSame(part, sim.Inventory.Single());

            Vector3 knob = Mounting.Knob(turret);
            Reach(match, knob, true);
            Reach(match, knob, true);
            Reach(match, knob, true, -40f);
            Assert.AreEqual(Priority.Last, turret.Priority);
            Reach(match, knob, false);

            var charge = sim.Buy(PodKind.Charge, turret.Position);
            sim.Release(charge, Vector3.zero, Vector3.forward);
            Reach(match, at, false);
            Assert.IsTrue(turret.Charged);
            match.player.transform.position = new Vector3(0f, 0f, 4.6f);
            Reach(match, defense.detonator.position + Vector3.up * 0.07f, false);
            Assert.AreEqual(0, sim.Turrets.Count);
        }

        [Test]
        public void HandsDrawTheGunAndTheSaber()
        {
            var (match, defense) = Arena();
            var sim = defense.Sim;
            void Right(Vector3 world, bool grip, bool trigger)
            {
                var hand = new HandInput { position = match.player.transform.InverseTransformPoint(world), rotation = Quaternion.identity, grip = grip, trigger = trigger };
                match.Step(Dt, Idle(-0.3f), hand);
            }
            Vector3 aim = defense.player.head.position + new Vector3(0.3f, 0f, 0.3f);
            Right(defense.Holster(Tool.Sidearm), false, false);
            Right(defense.Holster(Tool.Sidearm), true, false);
            Assert.AreEqual(Tool.Sidearm, defense.Hands[1].Tool);
            Right(aim, true, true);
            Assert.Greater(sim.Projectiles.Count, 0, "trigger fires");
            Right(aim, false, false);

            Right(defense.Holster(Tool.Saber), false, false);
            Right(defense.Holster(Tool.Saber), true, false);
            Assert.AreEqual(Tool.Saber, defense.Hands[1].Tool);
            var e = sim.Spawn(EnemyKind.Warden, aim + Vector3.forward * 0.6f);
            e.Stun = 99f;
            float health = e.Health;
            for (int i = 0; i < 20; i++) Right(aim, true, true);
            Assert.IsTrue(sim.SaberLit);
            Assert.Less(e.Health, health, "the blade cuts");
        }

        [Test]
        public void ArenaRunsAWholeRoundWithoutErrors()
        {
            var (match, defense) = Arena();
            var sim = defense.Sim;
            Mount(sim, TurretKind.Repeater, 0);
            var arc = Mount(sim, TurretKind.Arc, 1);
            Fit(sim, arc, Content.Id(Boost.Signature, TurretKind.Arc));
            Assert.IsNotNull(sim.PlaceShield(new Vector3(0f, 0f, 22f), Vector3.forward, 0));
            sim.StartRound();
            var hand = Idle(0.3f);
            hand.trigger = true;
            for (int i = 0; i < 45 * 90 && sim.Phase == Phase.Combat; i++) match.Step(Dt, hand, hand);
            Assert.AreNotEqual(Phase.Combat, sim.Phase);
            Assert.AreEqual(match.surfaces.Count(s => s.shape == Surface.Shape.Box), Layout.Obstacles.Length + sim.Shields.Count);
        }

        [Test]
        public void TurretBarrelsPointAtTheirTarget()
        {
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/CoreZero/Scenes/Arena.unity");
            var match = Object.FindFirstObjectByType<Match>();
            var view = match.defense.view;
            match.defense.seed = 5;
            var idle = new HandInput { rotation = Quaternion.identity, position = new Vector3(0.3f, -0.2f, 0.3f) };
            match.Step(Dt, idle, idle);
            var sim = match.defense.Sim;
            foreach (var kind in new[] { TurretKind.Repeater, TurretKind.Rail })
            {
                var turret = Mount(sim, kind, kind == TurretKind.Rail ? 2 : 0);
                Vector3 up = turret.Up;
                Vector3 side = Vector3.Cross(up, Vector3.forward).normalized;
                turret.Aim = (side + up * 0.35f).normalized;
                turret.Silenced = 0f;
                match.defense.Render(Dt);
                var model = view.ModelOf(turret).transform;
                var pitch = model.Find("Yaw/Pitch");
                Assert.IsNotNull(pitch, kind + " has no Yaw/Pitch");
                Assert.Less(Vector3.Angle(pitch.forward, turret.Aim), 6f, kind.ToString());
                // The muzzle must really be in front, not behind.
                var bounds = pitch.GetComponent<MeshFilter>().sharedMesh.bounds;
                Assert.Greater(bounds.center.z, 0f, kind + " barrel points backwards");
                Vector3 pivot = model.InverseTransformPoint(pitch.position) / 1f;
                Assert.Less(new Vector2(pivot.x, pivot.z).magnitude, 0.05f, kind + " barrel is off its mount");
                Assert.Greater(pivot.y, 0.5f, kind + " barrel hangs below its mount");
                sim.Enemies.Clear();
            }
        }

        [Test]
        public void MenuFreezesTheGameAndPointingClicksIt()
        {
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/CoreZero/Scenes/Arena.unity");
            var match = Object.FindFirstObjectByType<Match>();
            var defense = match.defense;
            defense.seed = 5;
            var idle = new HandInput { rotation = Quaternion.identity, position = new Vector3(0.3f, -0.2f, 0.3f) };
            match.Step(Dt, idle, idle);

            var menuButton = idle;
            menuButton.menu = true;
            match.Step(Dt, menuButton, idle);
            Assert.IsTrue(defense.Menu.Open);
            float time = match.MatchTime, simTime = defense.Sim.Time;
            for (int i = 0; i < 45; i++) match.Step(Dt, idle, idle);
            Assert.AreEqual((time, simTime), (match.MatchTime, defense.Sim.Time));

            HandInput AimAt(string id, bool trigger)
            {
                Vector3 from = idle.position;
                Vector3 to = match.player.transform.InverseTransformPoint(defense.Menu.ButtonPosition(id));
                return new HandInput { position = from, rotation = Quaternion.LookRotation(to - from), trigger = trigger };
            }
            void Click(string id)
            {
                match.Step(Dt, idle, AimAt(id, false));
                match.Step(Dt, idle, AimAt(id, true));
            }

            Click("Settings");
            Assert.AreEqual(Screen.Settings, defense.Menu.Current);
            for (int i = 0; i < 45; i++) match.Step(Dt, idle, idle);
            Click("Back");
            Assert.AreEqual(Screen.Pause, defense.Menu.Current);
            for (int i = 0; i < 45; i++) match.Step(Dt, idle, idle);

            Vector3 at = match.player.transform.position;
            Click("Resume");
            Assert.IsFalse(defense.Menu.Open);
            var held = idle;
            held.trigger = true;
            for (int i = 0; i < 10; i++) match.Step(Dt, idle, held);
            Assert.AreEqual(0, defense.Sim.Projectiles.Count, "the click that resumed must not fire");
            Assert.Less(Vector3.Distance(at, match.player.transform.position), 0.01f);
            Assert.Greater(match.MatchTime, time);
        }
    }
}
