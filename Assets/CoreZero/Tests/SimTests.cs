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

        /// <summary>A free weapon in the middle of a hardpoint.</summary>
        static Turret Mount(Sim sim, TurretKind kind, int point, Core core = Core.Kinetic)
        {
            var plate = Layout.Hardpoints[point];
            var turret = sim.PlaceTurret(kind, plate.At, plate.Up, core, 0);
            Assert.IsNotNull(turret, "mount " + point);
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
            Assert.IsNotNull(sim.PlaceShield(sim.Paths[0][sim.Paths[0].Count / 2], Vector3.forward, 0), "across the route");
            Assert.IsNull(sim.PlaceShield(Layout.Obstacles[0].Center, Vector3.forward, 0), "not through a pylon");
            Assert.IsNull(sim.PlaceShield(new Vector3(0f, 0f, 2f), Vector3.forward, 0), "nor over the reactor's niche");
            foreach (var (mouth, _) in Layout.Openings) Assert.IsTrue(sim.Flow.Reaches(mouth));
            Assert.GreaterOrEqual(sim.Flow.Distance(Layout.Openings[0].at), before);
        }

        [Test]
        public void WeaponsMountOnlyOnHardpoints()
        {
            var sim = NewSim();
            Assert.IsFalse(sim.CanPlace(new Vector3(0f, Layout.Min.y, 20f), Vector3.up), "floor");
            Assert.IsFalse(sim.CanPlace(new Vector3(0f, 0f, 20f), Vector3.up), "mid-air");
            Assert.IsNotNull(Mount(sim, TurretKind.Repeater, 0));
            Assert.IsFalse(sim.CanPlace(Layout.Hardpoints[0].At, Layout.Hardpoints[0].Up), "taken");
            Assert.IsFalse(sim.CanPlace(Layout.Hardpoints[1].At, Vector3.up), "not square to the plate");
            Assert.IsTrue(sim.CanPlace(Layout.Hardpoints[1].At, Layout.Hardpoints[1].Up), "the next one");
            Assert.IsTrue(Bot.Mounts.Count(m => sim.CanPlace(m.at, m.up)) > 30, "room to build");
        }

        [Test]
        public void EveryObstacleStaysInsideAndOffTheReactor()
        {
            foreach (var box in Layout.Obstacles)
            {
                Assert.IsTrue(Layout.Inside(box.Center, 0f), box.Center.ToString());
                Assert.Greater(box.Distance(Vector3.zero, out _), 5f);
            }
        }

        /// <summary>The hall is an octagon: the cut corners are wall to the player, to bodies and to paths alike.</summary>
        [Test]
        public void ReactorSitsInAnOpenNicheInASolidWall()
        {
            Assert.IsTrue(Layout.Inside(new Vector3(0f, 2.8f, 0f), 0.2f), "the niche is open");
            Assert.IsFalse(Layout.Inside(new Vector3(2.9f, 2.9f, 0f), 0.1f), "its corners are cut");
            Assert.IsFalse(Layout.Inside(new Vector3(6f, 0f, 0f), 0.2f), "the bulkhead beside it is solid");
            Assert.IsTrue(Layout.Inside(new Vector3(6f, 0f, Layout.AlcoveFront + 0.3f), 0.2f), "the hall begins at its face");
            foreach (var knocked in new[] { new Vector3(7f, 3f, 0.9f), new Vector3(3.4f, 1f, -2f), new Vector3(2.6f, -2.6f, -1f), new Vector3(-29.9f, 21.9f, -5f) })
                Assert.IsTrue(Layout.Inside(Layout.Clamp(knocked, 0.5f), 0.49f), $"{knocked} is put back in the room");
            for (int i = 0; i < 4; i++)
            {
                Vector3 cell = Layout.CellDock(i);
                Assert.IsTrue(Layout.Inside(cell, 0.15f), $"cell {i} can be reached");
                Assert.Greater(cell.magnitude, Balance.CoreRadius, $"cell {i} is clear of the reactor");
                for (int j = 0; j < i; j++) Assert.Greater(Vector3.Distance(cell, Layout.CellDock(j)), 0.3f);
            }
        }

        [Test]
        public void CutCornersAreSolid()
        {
            var corner = Layout.Center + new Vector3(50f, 40f, 0f);
            Assert.IsFalse(Layout.Inside(corner));
            var back = Layout.Clamp(corner, 0.5f);
            Assert.IsTrue(Layout.Inside(back, 0.49f), back.ToString());
            var shell = new GameObject("shell").AddComponent<Surface>();
            shell.shape = Surface.Shape.InsideBox;
            shell.transform.position = Layout.Center;
            shell.half = Layout.Half;
            shell.chamfer = Layout.Chamfer;
            Assert.Less(shell.Distance(corner, out var way), 0f);
            Assert.Less(way.x * way.y, 0.51f);
            Assert.AreEqual(0.5f, shell.Distance(back, out _), 0.01f);
            Object.DestroyImmediate(shell.gameObject);
            var sim = NewSim();
            foreach (var (mouth, _) in Layout.Openings)
            {
                Assert.IsTrue(Layout.Inside(mouth, 0.5f), mouth.ToString());
                var path = new System.Collections.Generic.List<Vector3>();
                sim.Flow.Trace(mouth, path);
                Assert.IsTrue(path.All(p => Layout.Inside(p)), $"path from {mouth} stays in the hall");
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
            foreach (var eye in new[] { new Vector3(0f, 0.3f, 4.6f), new Vector3(0f, 3f, 30f) })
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
            var plate = Layout.Hardpoints[0];
            var pod = sim.Buy(PodKind.Weapon, plate.At + plate.Up * 4f, TurretKind.Arc);
            sim.Release(pod, -plate.Up * 6f, -plate.Up);
            Run(sim, 2f);
            Assert.AreEqual(1, sim.Turrets.Count);
            Assert.AreEqual(Balance.StartingFlux - 60, sim.Flux);
            sim.Release(sim.Buy(PodKind.Weapon, new Vector3(0f, 0f, 20f), TurretKind.Repeater), Vector3.up * 10f, Vector3.up);
            Run(sim, 7f);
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
                    if (frame == TurretKind.Repair) continue; // it mends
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
        string Fight(TurretKind frame, Core core, int upgrade, int seed = 1)
        {
            Turret Arm(Sim sim)
            {
                if (upgrade >= 0 && !Sim.IsPart(upgrade)) sim.Take(upgrade);
                var turret = Mount(sim, frame, 1, core);
                if (upgrade >= 0 && Sim.IsPart(upgrade)) Fit(sim, turret, upgrade, 2);
                return turret;
            }
            var sim = NewSim(seed);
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
                if (before != Fight(frame, core, upgrade.Id)) continue;
                // One fight can go by without a better chance ever mattering; several cannot.
                if (Enumerable.Range(2, 5).All(seed => Fight(frame, core, -1, seed) == Fight(frame, core, upgrade.Id, seed))) dead.Add(upgrade.Name);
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
                if (!EnemyRegistry.Of(body).Special) foreach (Trait trait in System.Enum.GetValues(typeof(Trait))) enemies.Add(Content.Name(body, trait));
            Assert.AreEqual(126, towers.Count);
            Assert.AreEqual(126, enemies.Count);
            Assert.AreEqual(123, Content.Upgrades.Select(u => u.Name).Distinct().Count());
            for (int i = 0; i < Content.Upgrades.Length; i++) Assert.AreEqual(i, Content.Upgrades[i].Id);
            Assert.AreEqual(Content.Upgrades[Content.Id(Boost.Signature, TurretKind.Drone)].Frame, (int)TurretKind.Drone);
            Assert.AreEqual(Content.Upgrades[Content.Id(Boost.Duration, Core.Void)].Core, (int)Core.Void);
            Assert.AreEqual(Content.Upgrades[Content.Id(Boost.Resale)].Boost, Boost.Resale);
        }

        [Test]
        public void EveryEnemyComesAndCanBeKilled()
        {
            foreach (var body in System.Enum.GetValues(typeof(EnemyKind)).Cast<EnemyKind>().Where(k => !EnemyRegistry.Of(k).Special))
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
        public void EveryEnemyTurnsUpInWaves()
        {
            var seen = new System.Collections.Generic.HashSet<(EnemyKind, Trait)>();
            for (int seed = 0; seed < 300; seed++)
                for (int wave = 1; wave <= Balance.Waves; wave++)
                    foreach (var s in Content.Wave(seed, wave)) seen.Add((s.Kind, s.Trait));
            var missing = new System.Collections.Generic.List<string>();
            foreach (var body in System.Enum.GetValues(typeof(EnemyKind)).Cast<EnemyKind>().Where(k => !EnemyRegistry.Of(k).Special))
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
                foreach (var s in list) Assert.LessOrEqual(EnemyRegistry.Of(s.Kind).Wave, wave);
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
            Reach(match, defense.startButton.position, false);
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
            var plate = Layout.Hardpoints[0];
            var face = plate.At + plate.Up * 0.2f;
            match.player.transform.position = face + plate.Up * 0.5f;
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
            Reach(match, defense.detonator.position, false);
            Assert.AreEqual(0, sim.Turrets.Count);
        }

        [Test]
        public void PointingDescribesAnItemAndTheScreenButtonBuysIt()
        {
            var (match, defense) = Arena();
            var sim = defense.Sim;
            var from = new Vector3(0f, 0f, 4.6f);
            void Aim(Vector3 at, bool trigger) => match.Step(Dt, Idle(-0.3f), new HandInput
            {
                position = match.player.transform.InverseTransformPoint(from), rotation = Quaternion.LookRotation(at - from), trigger = trigger
            });
            var second = defense.shopBench.Cast<Transform>().Where(t => t.name == "Weapon").ElementAt(1);
            Aim(second.position + Vector3.up * 0.03f, false);
            Assert.AreEqual("TESLA ARC COIL", defense.Shop.Armoury.Shown.Name);
            Assert.AreEqual(3, defense.Shop.Armoury.Shown.Stats.Length);
            Assert.AreEqual(0, sim.Pods.Count, "looking is free");
            Aim(defense.Shop.Armoury.ButtonPosition, false);
            Assert.AreEqual("TESLA ARC COIL", defense.Shop.Armoury.Shown.Name, "the choice stays while you reach for the button");
            Aim(defense.Shop.Armoury.ButtonPosition, true);
            Aim(defense.Shop.Armoury.ButtonPosition, true);
            Assert.AreEqual(TurretKind.Arc, sim.Pods.Single().Frame);
            Assert.AreEqual(Balance.StartingFlux - 60, sim.Flux, "bought once");
            Aim(from + Vector3.forward, false);
            Assert.IsNull(defense.Hands[1].Pod, "letting the trigger go lets the weapon go");
        }

        [Test]
        public void NothingHangsInMidAir()
        {
            foreach (var plate in Layout.Hardpoints)
            {
                Assert.IsTrue(Layout.Obstacles.Any(b => b.Contains(plate.At - plate.Up * 1.4f)), $"something carries the plate at {plate.At}");
                Assert.IsFalse(Layout.Obstacles.Any(b => b.Contains(plate.At + plate.Up * 0.3f)), $"and nothing covers it at {plate.At}");
            }
            foreach (float z in Layout.Portals.Concat(Layout.Pylons)) // and it all stands on the floor
                foreach (float s in new[] { -1f, 1f })
                    Assert.IsTrue(Layout.Obstacles.Any(b => b.Center.z == z && b.Center.x * s > 0f && b.Center.y - b.Half.y <= Layout.Min.y + 0.01f), $"{z} {s}");
            foreach (var (at, up) in Bot.Mounts) Assert.IsTrue(new Sim(1).CanPlace(at, up), "every mount is free");
        }

        [Test]
        public void ModelsSitInTheirSockets()
        {
            var (_, defense) = Arena();
            var view = defense.view;
            foreach (var gun in view.toolModels.Skip(1))
            {
                Assert.IsNotNull(gun.transform.Find("GripPivot/WeaponMeshSocket/Mesh"));
                Assert.Greater(gun.transform.Find("MuzzlePoint").localPosition.z, 0.1f, "shots leave from the front");
            }
            foreach (var turret in view.turretModels)
            {
                var head = turret.transform.Find("Yaw/Pitch");
                if (head == null) head = turret.transform;
                Assert.IsNotNull(head.Find("TurretHeadSocket/Mesh"), turret.name);
                Assert.IsNotNull(head.Find("MuzzlePoint"), turret.name);
            }
            foreach (var drone in view.enemyModels) Assert.IsNotNull(drone.transform.Find("DroneMeshSocket/Mesh"), drone.name);
            Assert.IsNotNull(view.enemyModels[(int)EnemyKind.Breacher].transform.Find("DroneMeshSocket/Mesh/Shield"), "its shield still comes off");
            foreach (var hand in defense.player.handVisuals) Assert.AreEqual(6, hand.Find("GripPivot/HandMeshSocket").childCount, "one pose for each tool, and the open hand");
        }

        [Test]
        public void EveryItemHasSomethingToSayOnItsScreen()
        {
            var (match, defense) = Arena();
            defense.Sim.Inventory.Add(new Part { Upgrade = 0, Tier = 1 });
            match.Step(Dt, Idle(-0.3f), Idle(0.3f));
            foreach (var bench in new[] { defense.shopBench, defense.inventoryBench })
                foreach (var node in bench.Cast<Transform>().Where(t => System.Enum.IsDefined(typeof(ItemKind), t.name)).ToArray())
                {
                    if (node.name == "Stored" && node.childCount == 0) continue;
                    Reach(match, node.position, false);
                    var screen = bench == defense.shopBench ? defense.Shop.Armoury : defense.Shop.Store;
                    Assert.IsNotEmpty(screen.Shown.Name, node.name);
                    Assert.IsNotEmpty(screen.Shown.Text, node.name);
                }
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
            Assert.AreEqual(match.surfaces.Count(s => s.shape == Surface.Shape.Box), Layout.Obstacles.Length + Layout.Supports.Length + sim.Shields.Count);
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
                var bounds = pitch.GetComponentInChildren<MeshFilter>().sharedMesh.bounds;
                Assert.Greater(bounds.center.z, 0f, kind + " barrel points backwards");
                Vector3 pivot = model.InverseTransformPoint(pitch.position) / 1f;
                Assert.Less(new Vector2(pivot.x, pivot.z).magnitude, 0.05f, kind + " barrel is off its mount");
                Assert.Greater(pivot.y, 0.5f, kind + " barrel hangs below its mount");
                sim.Enemies.Clear();
            }
        }

        [Test]
        public void WeaponsComeBackWhenTheMenuCloses()
        {
            var (_, defense) = Arena();
            var turret = Mount(defense.Sim, TurretKind.Repeater, 0);
            defense.Render(Dt);
            var gun = defense.view.ModelOf(turret);
            int shown = defense.view.transform.GetComponentsInChildren<MeshRenderer>().Length;
            defense.view.SetHud(false);
            Assert.IsFalse(gun.activeSelf, "no barrel pokes into the menu");
            defense.view.SetHud(true);
            defense.Render(Dt);
            Assert.IsTrue(gun.activeInHierarchy);
            Assert.AreEqual(shown, defense.view.transform.GetComponentsInChildren<MeshRenderer>().Length, "selector and sockets too");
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
