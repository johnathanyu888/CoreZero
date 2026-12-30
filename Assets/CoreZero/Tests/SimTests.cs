using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace CoreZero.Tests
{
    public class SimTests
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

        /// <summary>Stand-in player: builds whatever it can afford, takes the first card, never aims or repairs.</summary>
        static void Bot(Sim sim)
        {
            var order = new[] { TurretKind.Repeater, TurretKind.Repeater, TurretKind.Arc, TurretKind.Rail, TurretKind.Siphon, TurretKind.Aegis };
            var kind = order[sim.Turrets.Count % order.Length];
            // Inner ring first: it covers the reactor.
            for (int s = 0; s < sim.Sockets.Length; s++)
                if (sim.Sockets[s].Turret == null) { sim.PlaceTurret(kind, s); break; }
            if (sim.Phase == Phase.Draft) sim.ChooseMod(0);
            if (sim.Phase == Phase.Intermission) sim.ReadyUp();
            foreach (var p in sim.Pickups.ToArray()) sim.CollectFlux(p);
            foreach (var leech in sim.Enemies.Where(e => e.Clamped != null).ToArray()) sim.RipLeech(leech);
        }

        static Sim Play(int seed, bool build)
        {
            var sim = NewSim(seed);
            for (int tick = 0; tick < 45 * 60 * 30 && sim.Phase != Phase.Won && sim.Phase != Phase.Lost; tick++)
            {
                if (build) Bot(sim);
                else if (sim.Phase == Phase.Draft) sim.ChooseMod(0);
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
        public void BreacherShieldBlocksFrontOnly()
        {
            var sim = NewSim();
            var e = sim.Spawn(EnemyKind.Breacher, new Vector3(0f, 0f, 20f));
            float full = e.Health;
            sim.DamageEnemy(e, 10f, new Vector3(0f, 0f, 10f));
            Assert.AreEqual(full, e.Health);
            sim.DamageEnemy(e, 10f, new Vector3(0f, 0f, 27f));
            Assert.AreEqual(full - 10f, e.Health);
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
            right.position = match.player.transform.InverseTransformPoint(defense.PaletteSlots[0].position);
            match.Step(Dt, idle, right);
            right.grip = true;
            match.Step(Dt, idle, right);
            Assert.AreEqual(1, defense.Sim.Pods.Count, "grip on a palette pod takes it");
            Assert.AreEqual(Balance.StartingFlux - 40, defense.Sim.Flux);
            Assert.IsNull(match.player.GrabbedSurface);
            right.grip = false;
            for (int i = 0; i < 400; i++) match.Step(Dt, idle, right);
            Assert.AreEqual(0, defense.Sim.Pods.Count, "pod either deploys or is refunded");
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
