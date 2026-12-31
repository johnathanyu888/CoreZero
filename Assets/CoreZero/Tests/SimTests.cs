using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace CoreZero.Tests
{
    public partial class SimTests
    {
        const float Dt = 1f / 45f;
        static readonly Vector3 FarAway = new Vector3(0f, 0f, -20f);

        static Surface[] Rings()
        {
            float[] radius = { 10f, 18f, 22f };
            var axes = new[] { new Vector3(0.2f, 1f, 0f), new Vector3(0f, 1f, 0.3f), new Vector3(1f, 0.4f, 0f) };
            return Enumerable.Range(0, 3).Select(i =>
            {
                var s = new GameObject("ring" + i).AddComponent<Surface>();
                s.shape = Surface.Shape.Ring;
                s.radius = radius[i];
                s.spinSpeed = 6f - i;
                s.spinAxis = axes[i];
                return s;
            }).ToArray();
        }

        static Sim NewSim(int seed = 1) => new Sim(Rings(), seed);

        static void Run(Sim sim, float seconds)
        {
            for (float t = 0f; t < seconds; t += Dt)
            {
                foreach (var ring in sim.Rings) ring.SetTime(sim.Time);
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

        static Sim Play(int seed, bool build, bool upgrade = true)
        {
            var sim = NewSim(seed);
            for (int tick = 0; tick < 45 * 60 * 30 && sim.Phase != Phase.Won && sim.Phase != Phase.Lost; tick++)
            {
                if (sim.Phase == Phase.Draft) sim.ChooseMod(0);
                if (build && tick % 90 == 0) Bot.Act(sim, Mixed, upgrade);
                foreach (var ring in sim.Rings) ring.SetTime(sim.Time);
                sim.Step(Dt, FarAway);
                sim.Events.Clear();
            }
            return sim;
        }

        [Test]
        public void BuildingPlayerCanWinARun()
        {
            var sim = Play(3, build: true);
            Assert.AreEqual(Phase.Won, sim.Phase, $"wave {sim.Wave}, reactor {sim.Reactor}, turrets {sim.Turrets.Count}");
        }

        [Test]
        public void IdlePlayerLoses() => Assert.AreEqual(Phase.Lost, Play(3, build: false).Phase);

        [Test]
        public void SameSeedSameRun()
        {
            var a = Play(7, build: true);
            TearDown();
            var b = Play(7, build: true);
            Assert.AreEqual((a.Wave, a.Reactor, a.Flux, a.Turrets.Count), (b.Wave, b.Reactor, b.Flux, b.Turrets.Count));
        }

        [Test]
        public void RingPoseStaysContinuousWhenSpinChanges()
        {
            var ring = Rings()[0];
            ring.SetTime(0f);
            ring.SetTime(5f);
            var before = ring.transform.rotation;
            ring.SetSpin(20f, Vector3.right);
            ring.SetTime(5f);
            Assert.Less(Quaternion.Angle(before, ring.transform.rotation), 0.01f);
            ring.SetTime(5.1f);
            Assert.That(Quaternion.Angle(before, ring.transform.rotation), Is.EqualTo(2f).Within(0.05f));
        }

        [Test]
        public void TurretsRideTheirRing()
        {
            var sim = NewSim();
            var turret = sim.PlaceTurret(TurretKind.Repeater, 0);
            var start = sim.Position(turret);
            Run(sim, 3f);
            Assert.Greater(Vector3.Distance(start, sim.Position(turret)), 0.5f);
            Assert.That(sim.Rings[0].Distance(sim.SocketPosition(0), out _), Is.EqualTo(0f).Within(0.01f));
        }

        [Test]
        public void ThrownPodSnapsIntoASocket()
        {
            var sim = NewSim();
            Vector3 socket = sim.SocketPosition(0);
            var pod = sim.TakePod(TurretKind.Arc, socket * 1.4f);
            sim.ThrowPod(pod, -socket.normalized * 6f);
            Run(sim, 2f);
            Assert.AreEqual(1, sim.Turrets.Count);
            Assert.AreEqual(Balance.StartingFlux - 60, sim.Flux);
        }

        [Test]
        public void MissedPodIsRefunded()
        {
            var sim = NewSim();
            var pod = sim.TakePod(TurretKind.Arc, new Vector3(0f, 26f, 0f));
            sim.ThrowPod(pod, Vector3.up * 10f);
            Run(sim, 1f);
            Assert.AreEqual(Balance.StartingFlux, sim.Flux);
        }

        [Test]
        public void LeechDisablesUntilRippedOff()
        {
            var sim = NewSim();
            var turret = sim.PlaceTurret(TurretKind.Repeater, 0);
            turret.Silenced = 5f; // keep it from shooting the leech on the way in
            var leech = sim.Spawn(EnemyKind.Leech, sim.Position(turret) + Vector3.up * 0.3f);
            Run(sim, 0.2f);
            Assert.AreSame(turret, leech.Clamped);
            Assert.IsTrue(turret.Disabled);
            sim.RipLeech(leech);
            Assert.AreEqual(0, turret.Leeches);
        }

        [Test]
        public void BreacherPlateSoaksFrontalShots()
        {
            var sim = NewSim();
            var e = sim.Spawn(EnemyKind.Breacher, new Vector3(0f, 0f, 20f));
            float full = e.Health;
            sim.DamageEnemy(e, 10f, new Vector3(0f, 0f, 10f));
            Assert.AreEqual(full - 10f * Balance.PlateLeak, e.Health);
            sim.DamageEnemy(e, 10f, new Vector3(0f, 0f, 27f));
            Assert.AreEqual(full - 10f * (1f + Balance.PlateLeak), e.Health);
        }

        [Test]
        public void GripAtThePaletteBuysAPodThenThrowingBuilds()
        {
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/CoreZero/Scenes/Arena.unity");
            var match = Object.FindFirstObjectByType<Match>();
            var defense = match.defense;
            defense.seed = 5;
            var idle = new HandInput { rotation = Quaternion.identity, position = new Vector3(-0.3f, -0.2f, 0.3f), stickY = 1f };
            var right = new HandInput { rotation = Quaternion.identity, position = new Vector3(0.3f, -0.2f, 0.3f) };
            match.Step(Dt, idle, right);
            // Touch the cryo ring first: the card taken after it must build a cryo tower.
            right.position = match.player.transform.InverseTransformPoint(defense.view.PaletteOrbs[(int)Core.Cryo].position);
            right.grip = true;
            match.Step(Dt, idle, right);
            Assert.AreEqual(Core.Cryo, defense.SelectedCore);
            Assert.AreEqual(0, defense.Sim.Pods.Count, "a ring is not a purchase");
            right.grip = false;
            match.Step(Dt, idle, right);
            right.position = match.player.transform.InverseTransformPoint(defense.PaletteSlots[0].position);
            match.Step(Dt, idle, right);
            right.grip = true;
            match.Step(Dt, idle, right);
            Assert.AreEqual(1, defense.Sim.Pods.Count, "grip on a palette pod takes it");
            Assert.AreEqual(Balance.StartingFlux - defense.Sim.Cost(TurretKind.Repeater, Core.Cryo), defense.Sim.Flux);
            Assert.AreEqual(Core.Cryo, defense.Sim.Pods[0].Core);
            Assert.IsNull(match.player.GrabbedSurface);
            right.grip = false;
            for (int i = 0; i < 400; i++) match.Step(Dt, idle, right);
            Assert.AreEqual(0, defense.Sim.Pods.Count, "pod either deploys or is refunded");
            foreach (var turret in defense.Sim.Turrets) Assert.AreEqual(Core.Cryo, turret.Core);
        }

        [Test]
        public void ArenaRunsAWholeWaveWithoutErrors()
        {
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/CoreZero/Scenes/Arena.unity");
            var match = Object.FindFirstObjectByType<Match>();
            match.defense.seed = 5;
            var hand = new HandInput { rotation = Quaternion.identity, position = new Vector3(0.3f, -0.2f, 0.3f), trigger = true };
            match.Step(Dt, hand, hand);
            match.defense.Sim.PlaceTurret(TurretKind.Repeater, 0);
            match.defense.Sim.PlaceTurret(TurretKind.Arc, 1);
            for (int i = 0; i < 45 * 90; i++) match.Step(Dt, hand, hand);
            Assert.AreNotEqual(Phase.Briefing, match.defense.Sim.Phase);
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
                var turret = sim.PlaceTurret(kind, (int)kind, 0);
                Vector3 up = sim.SocketUp(turret.Socket);
                Vector3 side = Vector3.Cross(up, sim.SocketPosition(turret.Socket)).normalized;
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
        public void GrippingTheVisibleLeverHandleWorks()
        {
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/CoreZero/Scenes/Arena.unity");
            var match = Object.FindFirstObjectByType<Match>();
            var defense = match.defense;
            defense.seed = 5;
            var idle = new HandInput { rotation = Quaternion.identity, position = new Vector3(-0.3f, -0.2f, 0.3f) };
            var right = idle;
            match.Step(Dt, idle, idle);
            var handle = defense.levers[1].Find("Handle");
            var top = handle.GetComponent<Renderer>().bounds.center;
            Assert.Less(Vector3.Distance(defense.LeverGrip(1), top), 0.8f);
            Assert.Greater(Vector3.Dot(defense.LeverGrip(1) - handle.position, defense.levers[1].up), 0.4f, "grip is up the handle");
            Assert.AreEqual(Phase.Briefing, defense.Sim.Phase);
            right.position = match.player.transform.InverseTransformPoint(defense.LeverGrip(1));
            right.grip = true;
            match.Step(Dt, idle, right);
            match.Step(Dt, idle, right);
            Assert.AreEqual(Phase.Combat, defense.Sim.Phase);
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
            float time = match.MatchTime, phaseTime = defense.Sim.PhaseTime;
            for (int i = 0; i < 45; i++) match.Step(Dt, idle, idle);
            Assert.AreEqual((time, phaseTime), (match.MatchTime, defense.Sim.PhaseTime));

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

        [Test]
        public void SkippingUpgradesLoses() => Assert.AreEqual(Phase.Lost, Play(3, build: true, upgrade: false).Phase);

        [Test]
        public void ThrowingATwinPodUpgradesUpToTheCap()
        {
            var sim = NewSim();
            var turret = sim.PlaceTurret(TurretKind.Repeater, 0);
            Assert.IsTrue(sim.Upgrade(turret));
            var pod = sim.TakePod(TurretKind.Repeater, sim.SocketPosition(0) * 1.1f);
            sim.ThrowPod(pod, -sim.SocketPosition(0).normalized * 2f);
            Run(sim, 2f);
            Assert.AreEqual((1, 3, 120), (sim.Turrets.Count, turret.Level, turret.Invested));
            Assert.IsFalse(sim.Upgrade(turret));
            Assert.AreEqual(Balance.StartingFlux - 120, sim.Flux);
        }

        [Test]
        public void MovingKeepsLevelAndDamageAndSellingNeverProfits()
        {
            var sim = NewSim();
            var turret = sim.PlaceTurret(TurretKind.Repeater, 0);
            sim.Upgrade(turret);
            turret.Health *= 0.5f;
            var pod = sim.Recall(turret, sim.SocketPosition(3));
            sim.ThrowPod(pod, Vector3.zero);
            Run(sim, 1f);
            var moved = sim.Turrets.Single();
            Assert.AreEqual(2, moved.Level);
            Assert.That(moved.Health / sim.MaxHealth(moved.Kind, 2), Is.EqualTo(0.5f).Within(0.01f));
            int flux = sim.Flux;
            sim.Scrap(sim.Recall(moved, Vector3.zero));
            Assert.AreEqual(flux + 56, sim.Flux);
            Assert.Less(sim.Flux, Balance.StartingFlux);
            sim.ReadyUp();
            Run(sim, 0.1f);
            Assert.IsNull(sim.Recall(sim.PlaceTurret(TurretKind.Repeater, 0), Vector3.zero), "not during a wave");
        }

        [Test]
        public void TurretsShootWhatIsClosestToTheReactor()
        {
            var sim = NewSim();
            sim.Spawn(EnemyKind.Swarmer, new Vector3(0f, 15f, 0f));
            var urgent = sim.Spawn(EnemyKind.Swarmer, new Vector3(0f, 7f, 0f));
            Assert.AreSame(urgent, sim.Target(new Vector3(0f, 14f, 0f), 30f));
        }

        [Test]
        public void EveryDraftOffersThreeDifferentMods()
        {
            var sim = NewSim();
            for (int draft = 0; draft < Balance.Waves - 1; draft++)
            {
                sim.ReadyUp();
                Run(sim, 0.1f);
                for (int guard = 0; sim.Phase == Phase.Combat && guard < 500; guard++)
                {
                    foreach (var e in sim.Enemies.ToArray()) sim.DamageEnemy(e, 1e6f, Vector3.zero, piercing: true);
                    Run(sim, 0.5f);
                }
                sim.ReadyUp();
                Run(sim, 0.1f);
                Assert.AreEqual(Phase.Draft, sim.Phase);
                Assert.AreEqual(3, sim.Offer.Distinct().Count(), "wave " + sim.Wave);
                sim.ChooseMod(0);
            }
        }

        [Test]
        public void HandThrowOntoATwinUpgradesIt()
        {
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/CoreZero/Scenes/Arena.unity");
            var match = Object.FindFirstObjectByType<Match>();
            var defense = match.defense;
            defense.seed = 5;
            var idle = new HandInput { rotation = Quaternion.identity, position = new Vector3(-0.3f, -0.2f, 0.3f) };
            var right = new HandInput { rotation = Quaternion.identity, position = new Vector3(0.3f, -0.2f, 0.3f) };
            match.Step(Dt, idle, right);
            var sim = defense.Sim;
            var turret = sim.PlaceTurret(TurretKind.Repeater, 0);
            // Gripping it between waves picks it up; letting go beside its socket seats it again.
            right.position = match.player.transform.InverseTransformPoint(sim.Position(turret));
            right.grip = true;
            match.Step(Dt, idle, right);
            Assert.AreEqual((0, 1), (sim.Turrets.Count, sim.Pods.Count));
            right.grip = false;
            for (int i = 0; i < 200; i++) match.Step(Dt, idle, right);
            var seated = sim.Turrets.Single();
            var pod = sim.TakePod(TurretKind.Repeater, sim.Position(seated));
            sim.ThrowPod(pod, Vector3.zero);
            for (int i = 0; i < 200; i++) match.Step(Dt, idle, right);
            Assert.AreEqual(2, seated.Level);
        }

        [Test]
        public void TheBlasterStillCountsOnTheLastWave()
        {
            float health = Balance.Enemies[(int)EnemyKind.Swarmer].Health * Balance.HealthScale(Balance.Waves);
            Assert.LessOrEqual(health / (Balance.BoltDamage * Balance.PlayerScale(Balance.Waves)), 6f);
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
        public void EveryTowerHurtsWhatComesClose()
        {
            foreach (TurretKind frame in System.Enum.GetValues(typeof(TurretKind)))
                foreach (Core core in System.Enum.GetValues(typeof(Core)))
                {
                    var sim = NewSim();
                    sim.Take(Content.Id(Boost.CoreArmour));
                    var turret = sim.PlaceTurret(frame, 0, 0, core);
                    Vector3 muzzle = sim.Position(turret), outward = muzzle.normalized;
                    var bait = Enumerable.Range(0, 3).Select(i => sim.Spawn(EnemyKind.Warden, muzzle + outward * (2.5f + i))).ToArray();
                    float before = bait.Sum(e => e.Health);
                    Run(sim, 6f);
                    Assert.Less(bait.Sum(e => Mathf.Max(0f, e.Health)), before, Content.Name(frame, core));
                    TearDown();
                }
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
        public void EveryUpgradeIsTakenAndStatsFollow()
        {
            var sim = NewSim();
            var turret = sim.PlaceTurret(TurretKind.Repeater, 0);
            float power = sim.Power(turret), reach = sim.Reach(turret), health = sim.MaxHealth(turret);
            int cost = sim.Cost(TurretKind.Repeater);
            foreach (var upgrade in Content.Upgrades)
            {
                sim.Take(upgrade.Id);
                Assert.AreEqual(1, sim.Count(upgrade.Id), upgrade.Name);
            }
            Assert.Greater(sim.Power(turret), power);
            Assert.Greater(sim.Reach(turret), reach);
            Assert.Greater(sim.MaxHealth(turret), health);
            Assert.Less(sim.Cost(TurretKind.Repeater), cost);
            Assert.AreEqual(sim.MaxHealth(turret), turret.Health, 0.01f, "more armour, same damage share");
        }

        /// <summary>A short fixed fight round one tower; the string is everything an upgrade could have changed.</summary>
        string Fight(TurretKind frame, Core core, int upgrade)
        {
            var sim = NewSim();
            if (upgrade >= 0) sim.Take(upgrade);
            var turret = sim.PlaceTurret(frame, 0, 0, core);
            sim.DamageReactor(400f); // room for mending to show
            Vector3 muzzle = sim.Position(turret), outward = muzzle.normalized, side = Vector3.Cross(outward, Vector3.up).normalized;
            var foes = new System.Collections.Generic.List<Enemy>();
            foes.Add(sim.Spawn(EnemyKind.Swarmer, muzzle + outward * 1.2f)); // something to kill at once
            for (int i = 0; i < 24; i++)
            {
                var kind = i % 8 == 0 ? EnemyKind.Breacher : i % 2 == 0 ? EnemyKind.Swarmer : EnemyKind.Warden;
                var e = sim.Spawn(kind, muzzle + outward * (2f + i * 0.7f) + side * (i % 5 - 2), i % 3 == 0 ? Trait.Shielded : Trait.Standard);
                if (kind != EnemyKind.Swarmer) e.Health = e.MaxHealth = 100000f; // swarmers die, so salvage shows
                foes.Add(e);
            }
            var log = new System.Text.StringBuilder($"{sim.Cost(frame, core)} {sim.MaxHealth(turret)} {sim.Reach(turret)} ");
            for (int step = 0; step < 60; step++)
            {
                float health = 0f;
                for (int k = 0; k < 5; k++) // topped back up often enough that no shelling finishes it
                {
                    turret.Health = sim.MaxHealth(turret) * 0.7f; // short of full, so repairs show
                    if (frame == TurretKind.Aegis) turret.Overdrive = 1f; // only an overdriven dome reflects
                    Run(sim, 0.1f);
                    health += turret.Health;
                }
                log.Append($"{foes.Sum(e => e.Dead ? 0f : e.Health):0} {foes.Sum(e => e.Barrier):0} {foes.Count(e => e.Dead)} {foes.Sum(e => e.Position.magnitude):0.0} {sim.Reactor:0.0} {sim.Flux} {health:0.0} " +
                    $"{sim.Mines.Count} {turret.Drones.Count} {sim.Projectiles.Count} {foes.Count(e => e.Stun > 0f)} {foes.Sum(e => e.Burn):0} {foes.Sum(e => e.BurnTime):0.0} " +
                    $"{foes.Sum(e => e.Chill):0.0} {foes.Sum(e => e.Exposed):0.0} {foes.Sum(e => e.Revealed):0.0} {foes.Sum(e => e.SalvageBonus):0.0};");
            }
            TearDown();

            // Then a quiet room (all inside the opening briefing): a few helpless bodies to finish off,
            // and time for a mine layer to reach its limit.
            sim = NewSim();
            if (upgrade >= 0) sim.Take(upgrade);
            turret = sim.PlaceTurret(frame, 0, 0, core);
            sim.DamageReactor(400f);
            muzzle = sim.Position(turret); outward = muzzle.normalized;
            for (int i = 0; i < 6; i++) sim.Spawn(EnemyKind.Swarmer, muzzle + outward * (2f + i * 0.4f)).Stun = 999f;
            turret.Overdrive = 11f;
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
            sim.ReadyUp();
            for (int i = 0; i < 2000 && seen.Count < expected.Count; i++)
            {
                Run(sim, 0.1f);
                foreach (var e in sim.Enemies) seen.Add(e);
            }
            CollectionAssert.AreEquivalent(expected.Select(s => (s.Kind, s.Trait)), seen.Select(e => (e.Kind, e.Trait)));
        }

        [Test]
        public void ThrownCellOverdrivesATurret()
        {
            var sim = NewSim();
            var turret = sim.PlaceTurret(TurretKind.Repeater, 0);
            Assert.IsFalse(sim.CellImpact(sim.Position(turret), Vector3.zero));
            Assert.IsTrue(sim.CellImpact(sim.Position(turret), Vector3.forward * 5f));
            Assert.AreEqual(Balance.OverdriveSeconds, turret.Overdrive);
        }
    }
}
