using NUnit.Framework;
using UnityEngine;

namespace CoreZero.Tests
{
    public class ZeroGTests
    {
        const float Dt = 1f / 90f;
        Match match;
        PlayerRig rig;
        Surface ring;

        static T Make<T>(string name) where T : Component => new GameObject(name).AddComponent<T>();

        [SetUp]
        public void SetUp()
        {
            ring = Make<Surface>("ring");
            ring.shape = Surface.Shape.Ring;
            ring.radius = 20f;
            ring.spinSpeed = 8f;
            ring.spinAxis = new Vector3(0f, 1f, 0.3f);

            rig = Make<PlayerRig>("rig");
            rig.head = new GameObject("head").transform;
            rig.head.SetParent(rig.transform, false);
            rig.head.localPosition = new Vector3(0f, 1.5f, 0f);
            rig.transform.position = new Vector3(0f, -1.5f, -20.8f);

            match = Make<Match>("match");
            match.player = rig;
            match.surfaces = new[] { ring };
            match.cells = new EnergyCell[0];
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var go in Object.FindObjectsByType<GameObject>(FindObjectsSortMode.None)) Object.DestroyImmediate(go);
        }

        static HandInput Idle => new HandInput { rotation = Quaternion.identity, position = new Vector3(0f, 1f, 0f) };

        static HandInput Grip(float z) => new HandInput { rotation = Quaternion.identity, position = new Vector3(0f, 1.5f, z), grip = true };

        void Run(int ticks, HandInput right) { for (int i = 0; i < ticks; i++) match.Step(Dt, Idle, right); }

        [Test]
        public void HandStaysOnMovingRingWhileGripped()
        {
            Run(1, Grip(0.4f));
            Assert.AreSame(ring, rig.GrabbedSurface);
            Vector3 local = ring.transform.InverseTransformPoint(rig.transform.TransformPoint(Grip(0.4f).position));
            Run(180, Grip(0.4f));
            Vector3 hand = rig.transform.TransformPoint(Grip(0.4f).position);
            Assert.Less(Vector3.Distance(hand, ring.transform.TransformPoint(local)), 0.001f);
        }

        [Test]
        public void ReleasingKeepsRingVelocity()
        {
            Run(20, Grip(0.4f));
            Vector3 point = rig.transform.TransformPoint(Grip(0.4f).position);
            var open = Grip(0.4f);
            open.grip = false;
            Run(1, open);
            // The ring moved during the release tick, so compare with a small tolerance.
            Assert.Less(Vector3.Distance(rig.Velocity, ring.VelocityAt(point)), 0.2f);
            Assert.Greater(rig.Velocity.magnitude, 2f);
        }

        [Test]
        public void PushingOffLaunchesBodyAway()
        {
            ring.spinSpeed = 0f;
            float z = 0.6f; // push the hand forward, away goes the body
            Run(1, Grip(z));
            for (int i = 0; i < 12; i++) Run(1, Grip(z += 3f * Dt));
            var open = Grip(z += 3f * Dt);
            open.grip = false;
            Run(1, open);
            Assert.That(rig.Velocity.z, Is.EqualTo(-3f).Within(0.1f));
        }

        [Test]
        public void ThrownCellTakesBodyPlusHandVelocity()
        {
            var cell = Make<EnergyCell>("cell");
            match.surfaces = new Surface[0];
            match.cells = new[] { cell };
            rig.drag = 0f;
            float z = 0.3f;
            cell.transform.position = rig.transform.TransformPoint(Grip(z).position);
            rig.Velocity = new Vector3(1f, 0f, 0f);
            Run(1, Grip(z));
            Assert.IsTrue(cell.held);
            for (int i = 0; i < 8; i++) Run(1, Grip(z += 5f * Dt));
            var open = Grip(z += 5f * Dt);
            open.grip = false;
            Run(1, open);
            Assert.IsFalse(cell.held);
            Assert.That(cell.velocity.x, Is.EqualTo(1f).Within(0.05f));
            Assert.That(cell.velocity.z, Is.EqualTo(5f).Within(0.1f));
        }

        [Test]
        public void HeldCellStaysInTheHandAtSpeed()
        {
            var cell = Make<EnergyCell>("cell");
            match.surfaces = new Surface[0];
            match.cells = new[] { cell };
            cell.transform.position = rig.transform.TransformPoint(Grip(0.3f).position);
            rig.Velocity = new Vector3(9f, 0f, 0f);
            Run(10, Grip(0.3f));
            Assert.Less(Vector3.Distance(cell.transform.position, rig.transform.TransformPoint(Grip(0.3f).position)), 0.001f);
        }

        [Test]
        public void SoftCapEasesWithoutOvershooting()
        {
            var v = Vector3.forward * 20f;
            for (int i = 0; i < 900; i++) v = ZeroG.SoftCap(v, 9f, 3f, Dt);
            Assert.That(v.magnitude, Is.EqualTo(9f).Within(0.01f));
        }

        [Test]
        public void BoostHasCooldown()
        {
            match.surfaces = new Surface[0];
            var press = Idle;
            press.boost = true;
            Run(1, press);
            float first = rig.Velocity.magnitude;
            Run(1, Idle);
            Run(1, press);
            Assert.Less(rig.Velocity.magnitude, first + 0.1f);
            Assert.Greater(rig.BoostReadyIn, 2.9f);
        }

        [Test]
        public void ShellKeepsBodyInside()
        {
            var shell = Make<Surface>("shell");
            shell.shape = Surface.Shape.InsideSphere;
            shell.radius = 28f;
            match.surfaces = new[] { shell };
            rig.Velocity = new Vector3(0f, 0f, -9f);
            Run(400, Idle);
            Assert.LessOrEqual(rig.head.position.magnitude, 28f - rig.bodyRadius + 0.001f);
        }

        [Test]
        public void CellBouncesOffCore()
        {
            var core = Make<Surface>("core");
            core.shape = Surface.Shape.Sphere;
            core.radius = 4f;
            var cell = Make<EnergyCell>("cell");
            cell.transform.position = new Vector3(0f, 0f, -5f);
            cell.velocity = new Vector3(0f, 0f, 20f);
            for (int i = 0; i < 30; i++) cell.Simulate(Dt, new[] { core });
            Assert.Less(cell.velocity.z, 0f);
            Assert.Greater(cell.transform.position.magnitude, 4f);
        }
    }
}
