using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace CoreZero.Tests
{
    /// <summary>The player's guns, blade and empty hand, the newer towers, and what combines with what.</summary>
    public partial class SimTests
    {
        static readonly Vector3 Lane = new Vector3(0f, 0f, 20f);

        static Enemy Dummy(Sim sim, EnemyKind kind, Vector3 at, float health = 1000f)
        {
            var e = sim.Spawn(kind, at);
            e.Health = e.MaxHealth = health;
            e.Stun = 99f; // it only hangs there
            return e;
        }

        static void Own(Sim sim, Gun gun) => sim.Owned[(int)gun] = true;

        // ---------------------------------------------------------------- guns

        [Test]
        public void PistolTapsOnceAndChargesAShieldBreaker()
        {
            var state = new GunState();
            var def = WeaponRegistry.Of(Gun.Sidearm);
            Assert.AreEqual(1f, state.Pull(def, true, false, Dt));
            for (int i = 0; i < 90; i++) { state.Cool(Dt, false); Assert.AreEqual(0f, state.Pull(def, true, true, Dt), "one pull, one shot"); }
            Assert.AreEqual(4f, state.Pull(def, false, true, Dt), "let go fully charged");

            var sim = NewSim();
            var e = Dummy(sim, EnemyKind.Breacher, Lane);
            e.Shield = true;
            e.Barrier = 500f;
            e.Facing = Vector3.back;
            sim.Fire(Gun.Sidearm, Lane + Vector3.back * 4f, Vector3.forward, 4f);
            Run(sim, 0.3f);
            Assert.IsFalse(e.Shield);
            Assert.AreEqual(0f, e.Barrier);
            Assert.Less(e.Health, 1000f);
        }

        [Test]
        public void RifleOverheatsAndVentsFasterMuzzleUp()
        {
            var state = new GunState();
            var def = WeaponRegistry.Of(Gun.Rifle);
            int shots = 0;
            for (int i = 0; i < 45 * 10 && !state.Overheated; i++) { state.Cool(Dt, false); if (state.Pull(def, true, true, Dt) > 0f) shots++; }
            Assert.IsTrue(state.Overheated);
            Assert.Greater(shots, 15);
            float Wait(bool venting) { state.Heat = 1f; state.Overheated = true; float t = 0f; while (state.Overheated) { state.Cool(Dt, venting); t += Dt; } return t; }
            Assert.AreEqual(0f, state.Pull(def, true, true, Dt), "locked while hot");
            Assert.Greater(Wait(false), 3f * Wait(true));
        }

        [Test]
        public void RailGoesThroughPlateShieldAndFile()
        {
            var sim = NewSim();
            Own(sim, Gun.Rail);
            var first = Dummy(sim, EnemyKind.Breacher, Lane);
            first.Shield = true;
            first.Barrier = 500f;
            first.Facing = Vector3.back;
            var second = Dummy(sim, EnemyKind.Warden, Lane + Vector3.forward * 4f);
            sim.Fire(Gun.Rail, Lane + Vector3.back * 5f, Vector3.forward);
            Assert.AreEqual(1000f - sim.ShotDamage(Gun.Rail), first.Health, 0.1f, "neither plate nor shield");
            Assert.AreEqual(500f, first.Barrier);
            Assert.Less(second.Health, 1000f);

            var state = new GunState();
            var def = WeaponRegistry.Of(Gun.Rail);
            Assert.AreEqual(0f, state.Pull(def, true, false, Dt));
            Assert.AreEqual(0f, state.Pull(def, false, true, Dt), "a twitch is not a charge");
            for (int i = 0; i < 60; i++) state.Pull(def, true, true, Dt);
            Assert.AreEqual(1f, state.Pull(def, false, true, Dt));
        }

        [Test]
        public void ScattergunNeedsItsPumpWorked()
        {
            var (match, defense) = Arena();
            var sim = defense.Sim;
            sim.Owned[(int)Gun.Scattergun] = true;
            Assert.IsTrue(sim.BuyGun(Gun.Scattergun), "an owned gun is put on for nothing");
            Vector3 head = defense.player.head.position, hold = head + new Vector3(0.15f, -0.1f, 0.25f);
            HandInput At(Vector3 world, bool grip, bool trigger = false) =>
                new HandInput { position = match.player.transform.InverseTransformPoint(world), rotation = Quaternion.identity, grip = grip, trigger = trigger };
            match.Step(Dt, Idle(-0.3f), At(defense.Holster(Tool.Scattergun), false));
            match.Step(Dt, Idle(-0.3f), At(defense.Holster(Tool.Scattergun), true));
            Assert.AreEqual(Tool.Scattergun, defense.Hands[1].Tool);
            for (int i = 0; i < 20; i++) match.Step(Dt, Idle(-0.3f), At(Vector3.Lerp(defense.Holster(Tool.Scattergun), hold, i / 19f), true)); // slowly: no flick
            for (int i = 0; i < 8; i++) match.Step(Dt, Idle(-0.3f), At(hold, true));
            sim.Projectiles.Clear();
            match.Step(Dt, Idle(-0.3f), At(hold, true, true));
            Assert.AreEqual(7, sim.Projectiles.Count);
            Assert.Greater(defense.LastBuzz.strength, 0.5f, "it kicks");
            void Again(bool fires, string why)
            {
                for (int i = 0; i < 30; i++) match.Step(Dt, Idle(-0.3f), At(hold, true));
                sim.Projectiles.Clear();
                match.Step(Dt, Idle(-0.3f), At(hold, true, true));
                Assert.AreEqual(fires ? 7 : 0, sim.Projectiles.Count, why);
                match.Step(Dt, Idle(-0.3f), At(hold, true));
            }
            Again(false, "spent");
            Vector3 pump = hold + defense.view.PumpPoint;
            match.Step(Dt, At(pump, false), At(hold, true));
            match.Step(Dt, At(pump, true), At(hold, true));
            Assert.IsTrue(defense.Hands[0].Pump);
            for (int i = 0; i <= 8; i++) match.Step(Dt, At(pump + Vector3.back * 0.01f * i, true), At(hold, true));
            Assert.Greater(defense.Slide, 0.05f);
            for (int i = 8; i >= 0; i--) match.Step(Dt, At(pump + Vector3.back * 0.01f * i, true), At(hold, true));
            match.Step(Dt, At(pump, false), At(hold, true));
            Again(true, "racked");
        }

        // ---------------------------------------------------------------- blade

        static Projectile Shell(Sim sim, Vector3 at, Vector3 velocity)
        {
            var shell = new Projectile { Position = at, Velocity = velocity, Damage = 30f, Life = 6f, Hostile = true };
            sim.Projectiles.Add(shell);
            return shell;
        }

        [Test]
        public void ASwungBladeSendsShotsBackAndAStillOneStopsThem()
        {
            var sim = NewSim();
            var gunner = Dummy(sim, EnemyKind.Warden, Lane);
            Vector3 hilt = new Vector3(0f, 0f, 8f), tip = hilt + Vector3.up;
            sim.SetSaber(true);
            var shell = Shell(sim, new Vector3(0f, 0.5f, 8.2f), Vector3.back * 12f);
            Assert.IsTrue(sim.Slice(hilt, tip, Dt, Vector3.right * 4f, Vector3.forward));
            Assert.IsFalse(shell.Hostile);
            Assert.Greater(shell.Velocity.z, 0f);
            Run(sim, 1f);
            Assert.Less(gunner.Health, 1000f, "it finds the one who fired");

            sim.SetSaber(true);
            float charge = sim.SlashCharge;
            Shell(sim, new Vector3(0f, 0.5f, 8.2f), Vector3.back * 12f);
            sim.Slice(hilt, tip, Dt);
            Assert.AreEqual(0, sim.Projectiles.Count(p => p.Hostile), "stopped");
            Assert.Greater(sim.SlashCharge, charge);
        }

        [Test]
        public void AFullBladeThrowsAWaveThroughAFile()
        {
            var sim = NewSim();
            var near = Dummy(sim, EnemyKind.Warden, new Vector3(0f, 0f, 13f));
            var far = Dummy(sim, EnemyKind.Warden, new Vector3(0.5f, 0f, 17f));
            Vector3 hilt = new Vector3(0f, 0f, 8f), tip = hilt + Vector3.up;
            sim.SetSaber(true);
            for (int i = 0; i < 3; i++) { Shell(sim, new Vector3(0f, 0.5f, 8.1f), Vector3.back * 12f); sim.Slice(hilt, tip, Dt, Vector3.right * 2f, Vector3.forward); }
            Assert.AreEqual(1f, sim.SlashCharge);
            sim.Projectiles.Clear();
            sim.Slice(hilt, tip, Dt, Vector3.right * 3f, Vector3.forward);
            Assert.AreEqual(0, sim.Projectiles.Count, "a light swing keeps it");
            sim.Slice(hilt, tip, Dt, Vector3.right * 7f, Vector3.forward);
            Assert.AreEqual(0f, sim.SlashCharge);
            Run(sim, 0.7f);
            Assert.Less(near.Health, 1000f);
            Assert.AreEqual(near.Health, far.Health, 1f, "once each");
        }

        // ---------------------------------------------------------------- the empty hand

        [Test]
        public void ATetheredDroneIsThrownIntoAnother()
        {
            var sim = NewSim();
            Vector3 hand = new Vector3(0f, 0f, 8f);
            var small = Dummy(sim, EnemyKind.Swarmer, new Vector3(0f, 0f, 14f));
            var big = Dummy(sim, EnemyKind.Warden, new Vector3(0f, 0f, 18f));
            Assert.IsNull(sim.Seize(hand, Vector3.back));
            var held = sim.Seize(hand, Vector3.forward);
            Assert.AreSame(small, held.Body);
            for (int i = 0; i < 30; i++) { Assert.IsTrue(sim.Carry(held, hand + Vector3.forward, Dt)); sim.Step(Dt, FarAway); }
            Assert.Less(Vector3.Distance(small.Position, hand + Vector3.forward), 0.1f);
            sim.Fling(held, Vector3.forward * 20f);
            Run(sim, 1f);
            Assert.Less(small.Health, 1000f);
            Assert.Less(big.Health, 1000f);
            held = sim.Seize(small.Position + Vector3.back * 2f, Vector3.forward);
            Assert.IsNotNull(held);
            int ticks = 0;
            while (sim.Carry(held, hand, Dt)) ticks++;
            Assert.Less(ticks * Dt, 4.1f, "it slips in the end");
            Assert.IsFalse(small.Held);
        }

        [Test]
        public void AShotIsCaughtAndThrownBack()
        {
            var sim = NewSim();
            var gunner = Dummy(sim, EnemyKind.Warden, Lane);
            Vector3 hand = new Vector3(0f, 0f, 8f);
            Shell(sim, new Vector3(0f, 0f, 12f), Vector3.back * 12f);
            var held = sim.Seize(hand, Vector3.forward);
            Assert.IsNotNull(held.Shot);
            for (int i = 0; i < 20; i++) { sim.Carry(held, hand + Vector3.forward, Dt); sim.Step(Dt, FarAway); }
            Assert.AreEqual(sim.ReactorMax, sim.Reactor);
            sim.Fling(held, Vector3.forward * 18f);
            Run(sim, 1f);
            Assert.Less(gunner.Health, 1000f);
        }

        [Test]
        public void TheEmptyHandTapsToShoveAndHoldsToReel()
        {
            var (match, defense) = Arena();
            var sim = defense.Sim;
            Vector3 palm = defense.player.head.position + new Vector3(0.2f, 0.3f, 0.5f);
            HandInput Right(bool trigger) => new HandInput { position = match.player.transform.InverseTransformPoint(palm), rotation = Quaternion.identity, trigger = trigger };
            match.Step(Dt, Idle(-0.3f), Right(false));
            var close = Dummy(sim, EnemyKind.Warden, palm + Vector3.forward * 3f); // too heavy to catch
            var small = Dummy(sim, EnemyKind.Swarmer, palm + new Vector3(2.2f, 0f, 3.4f)); // clear of the other, or it breaks on it
            match.Step(Dt, Idle(-0.3f), Right(true));
            match.Step(Dt, Idle(-0.3f), Right(false));
            Assert.Greater(small.Velocity.z, 5f, "shoved");
            Assert.Less(close.Velocity.magnitude, 0.1f);
            sim.Enemies.Clear();
            int flux = sim.Flux;
            sim.Pickups.Add(new Pickup { Position = palm + Vector3.forward * 12f, Value = 9 });
            for (int i = 0; i < 60; i++) match.Step(Dt, Idle(-0.3f), Right(true));
            Assert.AreEqual(flux + 9, sim.Flux);
        }

        // ---------------------------------------------------------------- towers and traps

        [Test]
        public void TeslaArcsGoOnThroughARelay()
        {
            var sim = NewSim();
            var coil = Mount(sim, TurretKind.Arc, 0);
            sim.Relays.Clear();
            Vector3 near = coil.Position + new Vector3(-Mathf.Sign(coil.Position.x) * 4f, 0f, 2f);
            var first = Dummy(sim, EnemyKind.Warden, near);
            var beyond = Dummy(sim, EnemyKind.Warden, near + new Vector3(0f, 0f, 12f));
            Run(sim, 1.5f);
            Assert.Less(first.Health, 1000f);
            Assert.AreEqual(1000f, beyond.Health, "out of a jump's reach");
            sim.Relays.Add(near + new Vector3(0f, 0f, 5f));
            Run(sim, 1.5f);
            Assert.Less(beyond.Health, 1000f);
        }

        [Test]
        public void TeslaJumpsThroughFour()
        {
            var sim = NewSim();
            var coil = Mount(sim, TurretKind.Arc, 0);
            sim.Relays.Clear();
            Vector3 near = coil.Position + new Vector3(-Mathf.Sign(coil.Position.x) * 4f, 0f, 0f);
            var file = Enumerable.Range(0, 6).Select(i => Dummy(sim, EnemyKind.Swarmer, near + Vector3.forward * i * 2f)).ToArray();
            for (int i = 0; i < 45 * 2 && file.All(e => e.Health == 1000f); i++) sim.Step(Dt, FarAway);
            Assert.AreEqual(4, file.Count(e => e.Health < 1000f));
        }

        [Test]
        public void StasisDrawsDronesTogetherAndBlastsCrushThem()
        {
            var sim = NewSim();
            var well = Mount(sim, TurretKind.Stasis, 0);
            Vector3 eye = Sim.WellEye(well);
            var drones = new[] { new Vector3(0f, 2.5f, 0f), new Vector3(0f, -2.5f, 0f), new Vector3(0f, 0f, 3f) }.Select(o => Dummy(sim, EnemyKind.Dart, eye + o)).ToArray();
            float Spread() => drones.Max(a => drones.Max(b => Vector3.Distance(a.Position, b.Position)));
            float before = Spread();
            Run(sim, 2f);
            Assert.Less(Spread(), before * 0.6f);
            Assert.Greater(drones[0].Stasis, 0f);
            sim.Events.Clear();
            sim.DamageEnemy(drones[0], 10f, eye, strike: Strike.Blast);
            Assert.IsTrue(sim.Events.Any(f => f.Kind == FxKind.Crush));
            Run(sim, Sim.GripSeconds);
            Assert.AreEqual(0f, drones[0].Stasis, "it works loose in the end");
        }

        [Test]
        public void FlakBurstsBesideTheFirstBodyItPasses()
        {
            var sim = NewSim();
            var mortar = Mount(sim, TurretKind.Mortar, 0);
            Vector3 from = mortar.Position, way = new Vector3(-Mathf.Sign(from.x), 0f, 0f);
            var passed = Dummy(sim, EnemyKind.Swarmer, from + way * 5f + Vector3.up * 1.2f);
            sim.Projectiles.Add(new Projectile { Position = from, Velocity = way * 16f, Damage = 40f, Life = 1f, Blast = 3f, Source = mortar });
            mortar.Cooldown = 99f;
            Run(sim, 0.5f);
            Assert.Less(passed.Health, 1000f);
            Assert.AreEqual(0, sim.Projectiles.Count);
        }

        [Test]
        public void NanitesMendWeaponsThenTheReactor()
        {
            var sim = NewSim();
            var bay = Mount(sim, TurretKind.Repair, 0);
            var hurt = Mount(sim, TurretKind.Repeater, 2);
            hurt.Health = 20f;
            Run(sim, 8f);
            Assert.Greater(hurt.Health, 60f);
            hurt.Health = sim.MaxHealth(hurt);
            sim.DamageReactor(300f);
            sim.StartRound();
            float low = sim.Reactor;
            Run(sim, 3f);
            Assert.AreEqual(low, sim.Reactor, 0.01f, "not while it is being hit");
            Run(sim, 4f);
            Assert.Greater(sim.Reactor, low);
            Assert.Greater(bay.Drones.Count, 1);
        }

        [Test]
        public void AnEmpMineStripsAndStuns()
        {
            var sim = NewSim();
            sim.GetType().GetProperty("Flux").GetSetMethod(true).Invoke(sim, new object[] { 100 });
            var pod = sim.Buy(PodKind.Emp, Lane + Vector3.left * 2f);
            Assert.AreEqual(100 - Balance.EmpCost, sim.Flux);
            sim.Release(pod, Vector3.zero, Vector3.forward);
            Assert.AreEqual(0, sim.Pods.Count);
            Run(sim, 2f);
            Assert.AreEqual(1, sim.Traps.Count, "it waits");
            var plated = sim.Spawn(EnemyKind.Breacher, Lane);
            plated.Health = plated.MaxHealth = 1000f;
            plated.Barrier = 200f;
            Run(sim, Dt * 2f);
            Assert.AreEqual(0, sim.Traps.Count);
            Assert.IsFalse(plated.Shield);
            Assert.AreEqual(0f, plated.Barrier);
            Assert.Greater(plated.Stun, 1f);
            Assert.Greater(plated.Jolt, 3f);
        }

        // ---------------------------------------------------------------- combinations

        [Test]
        public void ShatterAndOverloadHappenOnceAndAskForTheirCause()
        {
            var sim = NewSim();
            var e = Dummy(sim, EnemyKind.Warden, Lane);
            var by = Dummy(sim, EnemyKind.Warden, Lane + Vector3.right * 2f);
            sim.DamageEnemy(e, 10f, Vector3.zero, strike: Strike.Kinetic);
            Assert.AreEqual(990f, e.Health, 0.01f, "not frozen: a plain blow");
            e.Chill = 2f;
            sim.DamageEnemy(e, 10f, Vector3.zero, strike: Strike.Kinetic);
            Assert.AreEqual(990f - 20f - 120f, e.Health, 0.01f);
            Assert.AreEqual(940f, by.Health, 0.01f, "and its neighbour catches splinters");
            e.Chill = 2f;
            sim.DamageEnemy(e, 10f, Vector3.zero, strike: Strike.Kinetic);
            Assert.AreEqual(840f, e.Health, 0.01f, "then a pause");

            e.Combo = 0f;
            e.Jolt = 2f;
            sim.Events.Clear();
            for (int i = 0; i < 20; i++) sim.DamageEnemy(e, 1f, Vector3.zero, strike: Strike.Heat);
            Assert.AreEqual(1, sim.Events.Count(f => f.Kind == FxKind.Overload), "a beam hits every tick, and overloads once");
            Assert.AreEqual(0f, e.Jolt);
            Assert.AreEqual(860f, by.Health, 0.01f);
        }

        [TestCase(TurretKind.Pulse, Core.Cryo, TurretKind.Repeater, FxKind.Shatter)]
        [TestCase(TurretKind.Arc, Core.Kinetic, TurretKind.Laser, FxKind.Overload)]
        [TestCase(TurretKind.Stasis, Core.Kinetic, TurretKind.Mortar, FxKind.Crush)]
        [TestCase(TurretKind.Stasis, Core.Kinetic, TurretKind.Flak, FxKind.Crush)]
        public void TowersFeedTheCombinations(TurretKind first, Core core, TurretKind second, FxKind made)
        {
            var sim = NewSim();
            Mount(sim, first, 0, core);
            var gun = Mount(sim, second, 2, Core.Kinetic);
            var e = Dummy(sim, EnemyKind.Warden, (gun.Position + sim.Turrets[0].Position) * 0.5f);
            bool seen = false;
            for (int i = 0; i < 45 * 6; i++) { sim.Step(Dt, FarAway); seen |= sim.Events.Any(f => f.Kind == made); sim.Events.Clear(); e.Health = 1000f; }
            Assert.IsTrue(seen);
        }

        // ---------------------------------------------------------------- hands on the towers

        [Test]
        public void ACoreIsCarriedFromTheShelfToAWeapon()
        {
            var (match, defense) = Arena();
            var sim = defense.Sim;
            var turret = Mount(sim, TurretKind.Repeater, 0);
            sim.Inventory.Add(new Part { Upgrade = Content.Id(Boost.Potency, Core.Kinetic), Tier = 1 });
            Assert.IsTrue(sim.Fit(turret, sim.Inventory[0]));
            var shelf = defense.shopBench.Cast<Transform>().Where(t => t.name == "Core").ElementAt(System.Array.IndexOf(Shop.CoreShelves, Core.Cryo));
            Reach(match, shelf.position, false);
            int flux = sim.Flux;
            Reach(match, shelf.position, true);
            Assert.AreEqual(1, sim.Pods.Count);
            Assert.AreEqual(Core.Cryo, sim.Pods[0].Core);
            Assert.AreEqual(flux - Content.CoreCost[(int)Core.Cryo], sim.Flux);
            Assert.AreEqual(Core.Kinetic, defense.Shop.Core, "lifting it is not choosing it");
            match.player.transform.position = turret.Position + turret.Up * 0.5f + Vector3.back * 0.5f;
            Vector3 over = turret.Position + turret.Up * 0.4f;
            Reach(match, over, true);
            Assert.AreEqual(1, sim.Pods.Count, "still in the hand");
            defense.Buzz(0, 0f, 0f);
            Reach(match, over, false);
            Assert.AreEqual((1, 0.8f), defense.LastBuzz, "it snaps home in the hand that held it");
            Assert.AreEqual(Core.Cryo, turret.Core);
            Assert.AreEqual(1, sim.Inventory.Count, "the old core's part comes back");
            Assert.AreEqual(0, sim.Pods.Count);
        }

        [Test]
        public void ACoreThatMissesCostsNothing()
        {
            var sim = NewSim();
            int flux = sim.Flux;
            var pod = sim.Buy(PodKind.Core, new Vector3(0f, 0f, 20f), core: Core.Cryo);
            Assert.AreEqual(flux - Content.CoreCost[(int)Core.Cryo], sim.Flux);
            sim.Release(pod, Vector3.zero, Vector3.forward);
            Run(sim, 7f);
            Assert.AreEqual(0, sim.Pods.Count);
            Assert.AreEqual(flux, sim.Flux);
        }

        [Test]
        public void OverclockSurgesSagsAndRecharges()
        {
            var sim = NewSim();
            var gun = Mount(sim, TurretKind.Repeater, 0);
            var e = Dummy(sim, EnemyKind.Warden, gun.Position + new Vector3(-Mathf.Sign(gun.Position.x) * 4f, 0f, 0f), 1e6f);
            Assert.IsFalse(sim.Overclock(), "only in a fight");
            sim.StartRound();
            float Hurt(float seconds) { float h = e.Health; for (float t = 0f; t < seconds; t += Dt) { sim.Step(Dt, FarAway); e.Stun = 99f; } return h - e.Health; }
            float plain = Hurt(3f);
            Assert.IsTrue(sim.Overclock());
            Assert.IsFalse(sim.Overclock());
            Assert.Greater(Hurt(3f), plain * 1.8f);
            Hurt(Balance.SurgeSeconds - 3f + 0.1f);
            Assert.Less(Hurt(3f), plain * 0.8f);
            Assert.Greater(sim.SurgeWait, 20f);
        }

        [Test]
        public void EveryRegistryRowIsComplete()
        {
            Assert.AreEqual(System.Enum.GetValues(typeof(TurretKind)).Length, TurretRegistry.All.Length);
            Assert.AreEqual(System.Enum.GetValues(typeof(Gun)).Length, WeaponRegistry.All.Length);
            Assert.AreEqual(System.Enum.GetValues(typeof(Tool)).Length, WeaponRegistry.All.Length + 2);
            Assert.AreEqual(System.Enum.GetValues(typeof(EnemyKind)).Length, EnemyRegistry.All.Length);
            Assert.AreEqual(Content.Bodies, EnemyRegistry.All.Count(d => !d.Special));
            Assert.IsTrue(EnemyRegistry.All.All(d => d.Health > 0f && d.Radius > 0f && (d.Special || d.Cost > 0f && d.Impact > 0f && d.Wave > 0)));
            Assert.AreEqual(System.Enum.GetValues(typeof(Augment)).Length, AugmentRegistry.All.Length);
            Assert.AreEqual(AugmentRegistry.All.Length, AugmentRegistry.All.Select(d => d.Name).Distinct().Count());
            foreach (var def in TurretRegistry.All)
            {
                Assert.AreEqual(6, def.Parts.Length, def.Name);
                foreach (var text in new[] { def.Name, def.Label, def.Class, def.Role, def.Model }) Assert.IsNotEmpty(text);
                Assert.Greater(def.Cost * def.Health * def.Range * def.Damage * def.Interval, 0f, def.Name);
            }
        }
    }
}
