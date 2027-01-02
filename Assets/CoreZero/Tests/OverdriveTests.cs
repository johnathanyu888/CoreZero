using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace CoreZero.Tests
{
    /// <summary>Archetypes, bosses, the bay's events, augments and run choices.</summary>
    public partial class SimTests
    {
        static Enemy BossAt(Sim sim, int which, Vector3 at, bool bare = true)
        {
            var boss = sim.SpawnBoss(BossRegistry.All[which], at);
            if (bare) foreach (var pod in sim.Enemies.Where(e => e.Parent == boss)) { pod.Dead = true; }
            return boss;
        }

        static void Rich(Sim sim) => sim.CollectFlux(new Pickup { Value = 9999 });

        static Projectile Bomb(Sim sim, Vector3 at, Vector3 velocity)
        {
            var bomb = new Projectile { Position = at, Velocity = velocity, Damage = 70f, Life = 9f, Hostile = true, Bomb = true, Health = 6f };
            sim.Projectiles.Add(bomb);
            return bomb;
        }

        // ---------------------------------------------------------------- archetypes

        [Test]
        public void WaspsFlankAlongTheFloorAndRoof()
        {
            var sim = NewSim();
            var wasps = new[] { sim.Spawn(EnemyKind.Dart, new Vector3(0f, 0f, 48f)), sim.Spawn(EnemyKind.Dart, new Vector3(0f, 0f, 48f)) };
            float high = 0f, low = 0f;
            for (int i = 0; i < 45 * 20 && wasps.Any(w => !w.Dead); i++)
            {
                sim.Step(Dt, FarAway);
                foreach (var w in wasps) { high = Mathf.Max(high, w.Position.y); low = Mathf.Min(low, w.Position.y); }
            }
            Assert.Greater(high, 3f);
            Assert.Less(low, -3f);
            Assert.IsTrue(wasps.All(w => w.Position.magnitude < 16f), "they close in to shoot");
            Assert.Less(sim.Reactor, sim.ReactorMax);
        }

        [Test]
        public void SwarmsArriveInWedges()
        {
            var sim = NewSim(3);
            sim.StartRound();
            while (sim.Enemies.Count == 0) sim.Step(Dt, FarAway);
            var wing = sim.Enemies.Where(e => e.Kind == EnemyKind.Swarmer).ToList();
            Assert.AreEqual(3, wing.Count);
            Assert.Greater(wing.Max(e => e.Position.y) - wing.Min(e => e.Position.y), 1f);
        }

        [Test]
        public void AFieldScreensWhoeverIsBehindIt()
        {
            var sim = NewSim();
            var bearer = Dummy(sim, EnemyKind.Breacher, Lane);
            bearer.Stun = 0f;
            bearer.Facing = Vector3.back;
            bearer.Field = 1e6f;
            var friend = Dummy(sim, EnemyKind.Warden, Lane + Vector3.forward * 4f);
            Vector3 from = Lane + Vector3.back * 6f;
            float Hurt(System.Action shot) { float was = friend.Health; shot(); return was - friend.Health; }
            Assert.Less(Hurt(() => sim.DamageEnemy(friend, 100f, from)), 30f, "screened");
            Assert.AreEqual(100f, Hurt(() => sim.DamageEnemy(friend, 100f, Lane + Vector3.forward * 9f)), 1f, "from behind");
            Assert.AreEqual(100f, Hurt(() => sim.DamageEnemy(friend, 100f, from, piercing: true)), 1f, "rail");
            bearer.Chill = 1f;
            Assert.AreEqual(100f, Hurt(() => sim.DamageEnemy(friend, 100f, from)), 1f, "frozen open");
            bearer.Chill = 0f;
            sim.Seize(from, Vector3.forward);
            Assert.Greater(bearer.Turned, 0f, "hauled aside by hand");
            Assert.AreEqual(100f, Hurt(() => sim.DamageEnemy(friend, 100f, from)), 1f, "pulled open");
            bearer.Turned = 0f;
            sim.Emp(bearer.Position);
            Assert.IsFalse(bearer.Shield, "an EMP drops it");
            bearer.Shield = true;
            bearer.Stun = bearer.Jolt = 0f;
            bearer.Field = 50f;
            sim.DamageEnemy(friend, 200f, from);
            Assert.IsFalse(bearer.Shield, "and enough fire wears it out");
        }

        [Test]
        public void ShotsInTheAirStopAtAField()
        {
            var sim = NewSim();
            var bearer = Dummy(sim, EnemyKind.Breacher, Lane);
            bearer.Stun = 0f;
            bearer.Facing = Vector3.back;
            bearer.Field = 1e6f;
            var friend = Dummy(sim, EnemyKind.Warden, Lane + Vector3.forward * 4f);
            sim.Projectiles.Add(new Projectile { Position = Lane + new Vector3(1.5f, 0f, -6f), Velocity = Vector3.forward * 60f, Damage = 50f, Life = 2f });
            Run(sim, 0.4f);
            Assert.AreEqual(1000f, friend.Health);
            Assert.IsEmpty(sim.Projectiles);
        }

        [Test]
        public void SappersGoForWeaponsNotTheReactor()
        {
            var sim = NewSim();
            var mount = Bot.Mounts[0];
            Rich(sim);
            var gun = sim.PlaceTurret(TurretKind.Repair, mount.at, mount.up);
            var sapper = sim.Spawn(EnemyKind.Leech, new Vector3(0f, 0f, 48f));
            sapper.Health = sapper.MaxHealth = 1e6f;
            for (int i = 0; i < 45 * 40 && sapper.Clamped == null && !sapper.Dead; i++) sim.Step(Dt, FarAway);
            Assert.AreSame(gun, sapper.Clamped);
            Assert.AreEqual(sim.ReactorMax, sim.Reactor);

            var bare = NewSim();
            var lost = bare.Spawn(EnemyKind.Leech, new Vector3(0f, 0f, 48f));
            for (int i = 0; i < 45 * 60 && !lost.Dead; i++) bare.Step(Dt, FarAway);
            Assert.IsTrue(lost.Dead, "with nothing to latch on to it flies on");
        }

        [Test]
        public void ArtilleryLobsBombsThatCanBeShotDownOrBattedBack()
        {
            var sim = NewSim();
            var gun = sim.Spawn(EnemyKind.Artillery, new Vector3(0f, 0f, 38f));
            gun.Health = gun.MaxHealth = 1e6f;
            Projectile bomb = null;
            for (int i = 0; i < 45 * 8 && bomb == null; i++) { sim.Step(Dt, FarAway); bomb = sim.Projectiles.FirstOrDefault(p => p.Bomb); }
            Assert.IsNotNull(bomb);
            float peak = bomb.Position.y, full = sim.Reactor;
            for (int i = 0; i < 45 * 9 && sim.Reactor == full; i++) { sim.Step(Dt, FarAway); if (sim.Projectiles.Contains(bomb)) peak = Mathf.Max(peak, bomb.Position.y); }
            Assert.Greater(peak, 1.5f, "it arcs");
            Assert.AreEqual(full - 50f, sim.Reactor, 1f, "and arrives");

            sim = NewSim();
            bomb = Bomb(sim, Lane, Vector3.back * 3f);
            sim.Fire(Gun.Sidearm, Lane + Vector3.back * 6f, Vector3.forward);
            Run(sim, 0.3f);
            Assert.IsFalse(sim.Projectiles.Contains(bomb), "shot down");
            bomb = Bomb(sim, Lane, Vector3.back * 3f);
            Own(sim, Gun.Rail);
            sim.Fire(Gun.Rail, Lane + Vector3.back * 6f, Vector3.forward);
            Run(sim, 0.1f);
            Assert.IsFalse(sim.Projectiles.Contains(bomb), "rail");

            sim = NewSim();
            sim.SetSaber(true);
            var e = Dummy(sim, EnemyKind.Warden, Lane);
            bomb = Bomb(sim, Lane + Vector3.back * 6f, Vector3.back * 6f);
            Vector3 hilt = bomb.Position + new Vector3(-0.5f, 0f, -0.1f);
            for (int i = 0; i < 20 && bomb.Hostile; i++) { sim.Slice(hilt, hilt + Vector3.right, Dt, Vector3.up * 3f, Vector3.forward); sim.Step(Dt, FarAway); }
            Assert.IsFalse(bomb.Hostile, "batted");
            Run(sim, 1.5f);
            Assert.Less(e.Health, 1000f, "and it went off among them");
        }

        [Test]
        public void ABruiserArmsRushesAndChains()
        {
            var sim = NewSim();
            var e = sim.Spawn(EnemyKind.Bruiser, new Vector3(0f, 0f, 20f));
            e.Health = e.MaxHealth = 1000f;
            sim.DamageEnemy(e, 100f, Vector3.zero);
            Assert.AreEqual(940f, e.Health, 0.5f, "shuttered");
            float slow = 0f, fast = 0f;
            for (int i = 0; i < 45 * 30 && !e.Dead; i++)
            {
                sim.Step(Dt, FarAway);
                if (e.Fuse <= 0f) slow = Mathf.Max(slow, e.Velocity.magnitude); else fast = Mathf.Max(fast, e.Velocity.magnitude);
            }
            Assert.Greater(fast, slow * 1.6f);
            var boom = Dummy(sim, EnemyKind.Bruiser, Lane, 900f);
            var near = Dummy(sim, EnemyKind.Warden, Lane + Vector3.right * 3f);
            sim.DamageEnemy(boom, 1e5f, Vector3.zero, piercing: true);
            Assert.AreEqual(730f, near.Health, 1f);
        }

        // ---------------------------------------------------------------- bosses

        [Test]
        public void EveryFifthRoundBringsItsOwnBossAndEndlessBringsThemRound()
        {
            for (int wave = 1; wave <= 40; wave++)
                Assert.AreEqual(wave % 5 == 0 ? 1 : 0, Content.Wave(4, wave).Count(s => s.Kind == EnemyKind.Boss), "wave " + wave);
            Assert.AreEqual(4, new[] { 5, 10, 15, 20 }.Select(BossRegistry.For).Distinct().Count());
            Assert.AreEqual("DREADNOUGHT", BossRegistry.For(20).Name);
            Assert.AreSame(BossRegistry.For(5), BossRegistry.For(25));
        }

        [Test]
        public void ABossCoreOpensWhenItsPodsAreGoneAndClosesAtEachStage()
        {
            for (int which = 0; which < BossRegistry.All.Length; which++)
            {
                var sim = NewSim();
                var boss = BossAt(sim, which, Lane, bare: false);
                float full = boss.Health;
                int seen = 0;
                for (int stage = 0; stage < boss.Boss.Stages; stage++)
                {
                    Assert.AreEqual(stage, boss.Stage);
                    Assert.AreEqual(boss.Boss.Pods.Length, sim.PodsLeft(boss));
                    float was = boss.Health;
                    sim.DamageEnemy(boss, 1e6f, Vector3.zero, piercing: true);
                    Assert.AreEqual(was, boss.Health, "sealed");
                    foreach (var pod in sim.Enemies.Where(e => e.Parent == boss && !e.Dead).ToArray()) { sim.DamageEnemy(pod, 1e6f, Vector3.zero, piercing: true); seen++; }
                    sim.DamageEnemy(boss, 1e6f, Vector3.zero, piercing: true); // shield phase first
                    sim.DamageEnemy(boss, 1e6f, Vector3.zero, piercing: true); // then, at most, one stage
                    if (stage < boss.Boss.Stages - 1) { Assert.IsFalse(boss.Dead); Assert.AreEqual(full * (1f - (stage + 1f) / boss.Boss.Stages), boss.Health, 1f); }
                }
                Assert.IsTrue(boss.Dead, boss.Boss.Name);
                Assert.IsNull(sim.Boss);
                Assert.AreEqual(boss.Boss.Stages * boss.Boss.Pods.Length, seen);
            }
        }

        [Test]
        public void ABossTelegraphsItsBeamThenSweepsIt()
        {
            var sim = NewSim();
            var boss = BossAt(sim, 0, new Vector3(0f, 0f, 37f));
            while (boss.Beam < 0f) sim.Step(Dt, FarAway);
            float before = sim.Reactor;
            while (boss.Beam >= 0f && boss.Beam < Sim.BeamWarning - 2f * Dt) { sim.Step(Dt, FarAway); sim.Projectiles.Clear(); foreach (var e in sim.Enemies) if (e != boss) e.Dead = true; }
            Assert.AreEqual(before, sim.Reactor, "the warning does not hurt");
            while (boss.Beam >= 0f) { sim.Step(Dt, FarAway); foreach (var e in sim.Enemies) if (e != boss) e.Dead = true; }
            Assert.Less(sim.Reactor, before - 5f);
            Assert.Greater(sim.Reactor, before - 200f);
        }

        [Test]
        public void TheBeamLocksTheGunsOfWhoeverItCrosses()
        {
            var sim = NewSim();
            var boss = BossAt(sim, 0, new Vector3(0f, 0f, 37f));
            bool caught = false;
            for (int i = 0; i < 45 * 30 && !caught; i++)
            {
                sim.Step(Dt, boss.Beam > Sim.BeamWarning ? Vector3.Lerp(boss.Position, boss.BeamAt, 0.5f) : FarAway);
                caught = sim.Jammed > 0f;
            }
            Assert.IsTrue(caught);
            sim.SetSaber(true);
            Assert.IsFalse(sim.SaberLit);
            boss.Dead = true;
            Run(sim, 2f);
            sim.SetSaber(true);
            Assert.IsTrue(sim.SaberLit);
        }

        [Test]
        public void NothingShovesABoss()
        {
            var sim = NewSim();
            var boss = BossAt(sim, 3, new Vector3(0f, 0f, 68f), bare: false); // at its station
            Run(sim, 1f);
            float z = boss.Position.z;
            sim.Emp(boss.Position);
            sim.Repulse(boss.Position + Vector3.back * 3f, Vector3.forward);
            Run(sim, 1f);
            Assert.AreEqual(z, boss.Position.z, 1f);
            foreach (var pod in sim.Enemies.Where(e => e.Parent == boss)) Assert.AreEqual(pod.Mount.magnitude, Vector3.Distance(pod.Position, boss.Position), 0.2f);
            foreach (var box in Layout.Obstacles) // its way down the middle is clear
                for (float at = 23f; at < 98f; at += 0.5f) Assert.IsFalse(box.Contains(new Vector3(7f, 1f, at)) || box.Contains(new Vector3(-7f, -1f, at)), $"{box.Center} at {at}");
        }

        // ---------------------------------------------------------------- the bay

        [Test]
        public void TheGridFailsOnSomeRoundsAndShortensSight()
        {
            var dark = Enumerable.Range(1, 20).Where(Sim.DarkRound).ToArray();
            CollectionAssert.AreEqual(new[] { 7, 13, 19 }, dark);
            var sim = NewSim();
            Rich(sim);
            var gun = sim.PlaceTurret(TurretKind.Repeater, Bot.Mounts[0].at, Bot.Mounts[0].up);
            float lit = sim.Reach(gun);
            sim.SkipTo(7);
            Assert.IsFalse(sim.Blackout);
            sim.StartRound();
            Assert.IsTrue(sim.Blackout);
            Assert.AreEqual(lit * 0.85f, sim.Reach(gun), 0.01f);
        }

        [Test]
        public void ThePurgeSweepsTheLowerBayOnce()
        {
            var sim = NewSim();
            Assert.IsFalse(sim.Purge(), "only in a round");
            sim.StartRound();
            var low = Dummy(sim, EnemyKind.Warden, new Vector3(0f, -3f, 20f));
            var high = Dummy(sim, EnemyKind.Warden, new Vector3(0f, 5f, 20f));
            Assert.IsTrue(sim.Purge());
            Assert.IsFalse(sim.Purge(), "then it has to refill");
            Run(sim, 1.2f);
            Assert.AreEqual(940f, low.Health, 1f);
            Assert.Greater(low.Chill, 0f);
            Assert.AreEqual(1000f, high.Health);
            Run(sim, 3f);
            Assert.Less(sim.PurgeFront, 0f);
            Assert.AreEqual(940f, low.Health, 1f);
        }

        // ---------------------------------------------------------------- augments

        [Test]
        public void EveryThirdRoundDealsThreeCardsAndWaitsForAChoice()
        {
            var sim = NewSim();
            for (int wave = 1; wave <= 6; wave++)
            {
                sim.StartRound();
                sim.FinishRound();
                if (wave % 3 != 0) { Assert.IsEmpty(sim.Draft); continue; }
                Assert.AreEqual(3, sim.Draft.Distinct().Count());
                sim.StartRound();
                Assert.AreEqual(Phase.Build, sim.Phase, "the round waits");
                var want = sim.Draft[1];
                Assert.IsTrue(sim.Pick(1));
                Assert.IsTrue(sim.Has(want));
                Assert.IsEmpty(sim.Draft);
            }
            Assert.AreEqual(2, sim.Augmented);
        }

        [Test]
        public void EveryAugmentDoesWhatItsCardSays()
        {
            Sim With(Augment a) { var s = NewSim(); s.Grant(a); return s; }

            // Ricochet: a laser reaches the one behind its target's shoulder.
            foreach (bool has in new[] { false, true })
            {
                var s = has ? With(Augment.Ricochet) : NewSim();
                Rich(s);
                var gun = s.PlaceTurret(TurretKind.Laser, Bot.Mounts[0].at, Bot.Mounts[0].up);
                var a = Dummy(s, EnemyKind.Warden, gun.Position + gun.Up * 3f, 1e5f);
                var b = Dummy(s, EnemyKind.Warden, gun.Position + gun.Up * 5f + Vector3.forward, 1e5f);
                Run(s, 2f);
                Assert.AreEqual(has, a.Health < 1e5f && b.Health < 1e5f, "ricochet " + has);
            }

            var sim = With(Augment.Vampiric);
            sim.DamageReactor(100f);
            sim.SetSaber(true);
            var shell = Shell(sim, new Vector3(0f, 0f, 5f), Vector3.back * 10f);
            float was = sim.Reactor;
            for (int i = 0; i < 10 && shell.Hostile; i++) { var hilt = shell.Position + new Vector3(-0.5f, 0f, -0.1f); sim.Slice(hilt, hilt + Vector3.right, Dt, Vector3.up * 3f, Vector3.forward); }
            Assert.AreEqual(was + 8f, sim.Reactor, 0.1f);

            sim = With(Augment.CryoNova);
            var e = Dummy(sim, EnemyKind.Warden, Lane);
            var by = Dummy(sim, EnemyKind.Warden, Lane + Vector3.right * 4f);
            e.Chill = 2f;
            sim.DamageEnemy(e, 100f, Vector3.zero, strike: Strike.Kinetic);
            Assert.Greater(by.Chill, 0f);

            sim = With(Augment.VolatileFlux);
            e = Dummy(sim, EnemyKind.Swarmer, Lane);
            by = Dummy(sim, EnemyKind.Warden, Lane + Vector3.right * 2f);
            sim.DamageEnemy(e, 1e5f, Vector3.zero);
            Assert.AreEqual(880f, by.Health, 1f);

            float Surge(Sim s) { s.StartRound(); s.Overclock(); return s.Surge; }
            Assert.AreEqual(2f * Surge(NewSim()), Surge(With(Augment.TwinOverclock)), 0.01f);

            float Overload(Sim s) { var t = Dummy(s, EnemyKind.Warden, Lane); var n = Dummy(s, EnemyKind.Warden, Lane + Vector3.right * 2f); t.Jolt = 2f; s.DamageEnemy(t, 100f, Vector3.zero, strike: Strike.Heat); return 1000f - n.Health; }
            Assert.Greater(Overload(With(Augment.Conductor)), Overload(NewSim()) * 1.3f);

            float Crush(Sim s) { var t = Dummy(s, EnemyKind.Warden, Lane); t.Stasis = 2f; s.DamageEnemy(t, 100f, Vector3.zero, strike: Strike.Blast); return 1000f - t.Health; }
            Assert.AreEqual(1.5f, Crush(With(Augment.Horizon)) / Crush(NewSim()), 0.02f);

            sim = With(Augment.WideField);
            e = sim.Spawn(EnemyKind.Warden, Lane + Vector3.right * (Sim.EmpRadius * 1.3f));
            sim.Emp(Lane);
            Assert.Greater(e.Stun, 3.5f);

            float Wait(Sim s) { s.StartRound(); s.Purge(); return s.PurgeWait; }
            Assert.AreEqual(0.5f * Wait(NewSim()), Wait(With(Augment.DeepVent)), 0.01f);
            Assert.Greater(With(Augment.HairTrigger).GunPace, 1.3f);

            float Throw(Sim s)
            {
                var ball = Dummy(s, EnemyKind.Swarmer, Lane + Vector3.back * 4f, 1e5f);
                var wall = Dummy(s, EnemyKind.Warden, Lane, 1e5f);
                var held = s.Seize(Lane + Vector3.back * 7f, Vector3.forward);
                Assert.IsNotNull(held);
                s.Fling(held, Vector3.forward * 15f);
                Run(s, 1f);
                return 1e5f - wall.Health;
            }
            Assert.Greater(Throw(With(Augment.Palm)), Throw(NewSim()) * 1.8f);

            sim = NewSim();
            Rich(sim);
            var mount = sim.PlaceTurret(TurretKind.Repeater, Bot.Mounts[0].at, Bot.Mounts[0].up);
            float tough = sim.MaxHealth(mount);
            sim.Grant(Augment.HardMounts);
            Assert.AreEqual(tough * 1.4f, sim.MaxHealth(mount), 0.1f);
            Assert.AreEqual(sim.MaxHealth(mount), mount.Health, 0.1f);

            sim = With(Augment.SecondWind);
            sim.DamageReactor(1e6f);
            Assert.AreNotEqual(Phase.Lost, sim.Phase);
            Assert.AreEqual(sim.ReactorMax * 0.3f, sim.Reactor, 1f);
            sim.DamageReactor(1e6f);
            Assert.AreEqual(Phase.Lost, sim.Phase, "once");

            Assert.AreEqual(NewSim().ReactorMax + 200f, With(Augment.Weave).ReactorMax);
        }

        // ---------------------------------------------------------------- run choices

        [Test]
        public void EndlessGoesPastTheLastRoundAndSectorEndsThere()
        {
            foreach (var mode in new[] { Mode.Sector, Mode.Endless })
            {
                var sim = new Sim(1, 1, new RunConfig { Mode = mode });
                sim.SkipTo(Balance.Waves);
                sim.StartRound();
                sim.FinishRound();
                Assert.AreEqual(mode == Mode.Sector ? Phase.Won : Phase.Build, sim.Phase);
            }
            Assert.Less(Content.Wave(1, 61).Count, Content.Wave(1, 22).Count * 1.5f, "tougher, not more crowded");
            Assert.Greater(Balance.HealthScale(40), Balance.HealthScale(20) * 2f);
        }

        [Test]
        public void DifficultyAndClassChangeTheRun()
        {
            Sim Make(Difficulty d = Difficulty.Standard, ReactorClass c = ReactorClass.None) => new Sim(1, 1, new RunConfig { Difficulty = d, Class = c });
            float last = 0f;
            foreach (Difficulty d in System.Enum.GetValues(typeof(Difficulty)))
            {
                var sim = Make(d);
                float health = sim.Spawn(EnemyKind.Warden, Lane).MaxHealth;
                sim.DamageReactor(100f);
                Assert.Greater(health, last);
                Assert.AreEqual(100f * sim.Run.Harm, sim.ReactorMax - sim.Reactor, 0.1f);
                last = health;
            }
            float Shot(Sim sim) { var e = Dummy(sim, EnemyKind.Warden, Lane); sim.Fire(Gun.Sidearm, Lane + Vector3.back * 4f, Vector3.forward); Run(sim, 0.3f); return 1000f - e.Health; }
            Assert.AreEqual(1.25f, Shot(Make(c: ReactorClass.Vanguard)) / Shot(Make()), 0.01f);
            Assert.AreEqual(Make().Flux + 120, Make(c: ReactorClass.Architect).Flux);
            Assert.Less(Make(c: ReactorClass.Architect).Cost(TurretKind.Laser), Make().Cost(TurretKind.Laser));
            float Burst(Sim sim) { var e = Dummy(sim, EnemyKind.Warden, Lane); var n = Dummy(sim, EnemyKind.Warden, Lane + Vector3.right * 2f); e.Chill = 2f; sim.DamageEnemy(e, 100f, Vector3.zero, strike: Strike.Kinetic); return 1000f - n.Health; }
            Assert.AreEqual(1.5f, Burst(Make(c: ReactorClass.ArcTech)) / Burst(Make()), 0.02f);
        }

        [Test]
        public void RecordsAreKeptForEachModeAndDifficulty()
        {
            var run = new RunConfig { Mode = Mode.Endless, Difficulty = Difficulty.Corebreach };
            var keys = new[] { "topWave_Endless_Corebreach", "topScore_Endless_Corebreach" };
            var was = keys.Select(k => PlayerPrefs.GetInt(k, -1)).ToArray();
            try
            {
                foreach (var k in keys) PlayerPrefs.DeleteKey(k);
                Assert.IsTrue(run.Record(12, 3000));
                Assert.IsFalse(run.Record(9, 2000));
                Assert.IsTrue(run.Record(9, 4000));
                Assert.AreEqual((12, 4000), (run.BestWave, run.BestScore));
            }
            finally { for (int i = 0; i < 2; i++) if (was[i] < 0) PlayerPrefs.DeleteKey(keys[i]); else PlayerPrefs.SetInt(keys[i], was[i]); PlayerPrefs.Save(); }
        }

        [Test]
        public void TheReviewNeverShowsLessThanTheRunJustPlayed()
        {
            var sim = new Sim(1);
            sim.SkipTo(9999); // far past any record on this machine, and never written to it
            StringAssert.Contains("WAVE 9999", Menu.Best(sim, false));
        }

        // ---------------------------------------------------------------- in the real scene

        [Test]
        public void EveryEffectHasItsOwnRecordedSound()
        {
            var kinds = System.Enum.GetValues(typeof(FxKind)).Cast<FxKind>().ToArray();
            foreach (var kind in kinds) Assert.IsNotNull(GameAudio.Clip(GameAudio.Sounds(kind).Item1), kind.ToString());
            Assert.AreEqual(kinds.Length, kinds.Select(GameAudio.Sounds).Distinct().Count());
            foreach (Augment a in System.Enum.GetValues(typeof(Augment))) Assert.IsNotNull(Resources.Load<Texture2D>("UI/Augments/" + a), a.ToString());
        }

        [Test]
        public void ACardIsChosenByPointingAndPulling()
        {
            var (match, defense) = Arena();
            var sim = defense.Sim;
            sim.SkipTo(3);
            sim.StartRound();
            sim.FinishRound();
            var want = sim.Draft[2];
            for (int i = 0; i < 40; i++) { match.Step(Dt, Idle(-0.3f), Idle(0.3f)); defense.Render(Dt); }
            Assert.IsTrue(defense.view.Draft.Open);
            var hand = Idle(0.3f);
            Vector3 from = match.player.transform.TransformPoint(hand.position);
            hand.rotation = Quaternion.Inverse(match.player.transform.rotation) * Quaternion.LookRotation(defense.view.Draft.CardPosition(2) - from);
            match.Step(Dt, Idle(-0.3f), hand);
            Assert.AreEqual(0, sim.Augmented, "pointing is not choosing");
            hand.trigger = true;
            match.Step(Dt, Idle(-0.3f), hand);
            Assert.IsTrue(sim.Has(want));
            defense.Render(Dt);
            Assert.IsFalse(defense.view.Draft.Open);
        }

        [Test]
        public void ThePurgeKeyVentsTheLowerBay()
        {
            var (match, defense) = Arena();
            defense.Sim.StartRound();
            Reach(match, defense.purge.position, false);
            Assert.Greater(defense.Sim.PurgeWait, 0f);
            Assert.Greater(defense.LastBuzz.strength, 0.8f);
        }

        [Test]
        public void TheLaunchScreenSetsUpTheRun()
        {
            var keys = new[] { "mode", "difficulty", "class" };
            var was = keys.Select(k => PlayerPrefs.GetInt(k, -1)).ToArray();
            try
            {
                foreach (var k in keys) PlayerPrefs.DeleteKey(k);
                var run = RunConfig.Saved();
                Assert.AreEqual((Mode.Sector, Difficulty.Standard, ReactorClass.Vanguard), (run.Mode, run.Difficulty, run.Class));
                PlayerPrefs.SetInt("mode", 1); PlayerPrefs.SetInt("difficulty", 2); PlayerPrefs.SetInt("class", 2);
                run = RunConfig.Saved();
                Assert.AreEqual((Mode.Endless, Difficulty.Corebreach, ReactorClass.ArcTech), (run.Mode, run.Difficulty, run.Class));
                var (_, defense) = Arena();
                Assert.AreEqual(Mode.Sector, defense.Sim.Run.Mode, "a fixed seed ignores them");
                defense.Menu.Show(Screen.Launch);
                foreach (var id in new[] { "mode", "difficulty", "class", "Deploy", "Back" }) Assert.DoesNotThrow(() => defense.Menu.ButtonPosition(id), id);
            }
            finally { for (int i = 0; i < 3; i++) if (was[i] < 0) PlayerPrefs.DeleteKey(keys[i]); else PlayerPrefs.SetInt(keys[i], was[i]); PlayerPrefs.Save(); }
        }

        [Test]
        public void EveryFramesEventsReachTheHands()
        {
            var (match, defense) = Arena();
            defense.Hands[1].Tool = Tool.Sidearm;
            var right = Idle(0.3f);
            right.grip = true;
            for (int i = 0; i < 3; i++)
            {
                defense.Both(0.9f, 0f);
                defense.Sim.Events.Add(new Fx(FxKind.Hit, Lane)); // one a frame, every frame
                match.Step(Dt, Idle(-0.3f), right);
                Assert.AreEqual((1, 0.12f), defense.LastBuzz, "frame " + i);
            }
        }

        [Test]
        public void AJamLosesTheChargeInsteadOfFiringIt()
        {
            foreach (bool jam in new[] { false, true })
            {
                var (match, defense) = Arena();
                var sim = defense.Sim;
                Own(sim, Gun.Rail);
                defense.Hands[1].Tool = Tool.Rail;
                defense.Hands[1].Claimed = true;
                var right = Idle(0.3f);
                right.grip = right.trigger = true;
                for (int i = 0; i < 90; i++) match.Step(Dt, Idle(-0.3f), right);
                Assert.Greater(defense.Guns[(int)Gun.Rail].Charge, 0.9f);
                if (jam) sim.Jam();
                right.trigger = jam;
                match.Step(Dt, Idle(-0.3f), right);
                Assert.AreEqual(!jam, defense.Guns[(int)Gun.Rail].Cooldown > 0f, "fired, jam " + jam);
                Assert.AreEqual(0f, defense.Guns[(int)Gun.Rail].Charge);
                TearDown();
            }
        }

        [Test]
        public void PausingHidesTheCardsAndTheBeamAndClosingBringsThemBack()
        {
            var (match, defense) = Arena();
            var sim = defense.Sim;
            sim.SkipTo(3);
            sim.StartRound();
            sim.FinishRound();
            var boss = BossAt(sim, 0, new Vector3(0f, 0f, 37f));
            boss.Beam = Sim.BeamWarning + 0.5f;
            (boss.BeamFrom, boss.BeamTo) = (new Vector3(-9f, 0f, 2f), new Vector3(9f, 0f, 2f));
            int Lines() => Object.FindObjectsByType<LineRenderer>(FindObjectsSortMode.None).Count(l => l.enabled && l.transform.parent == defense.view.transform && l.name == "line" && l.widthMultiplier > 1.5f);
            void Frame(bool menu) { var left = Idle(-0.3f); left.menu = menu; match.Step(Dt, left, Idle(0.3f)); }
            for (int i = 0; i < 10; i++) Frame(false);
            Assert.IsTrue(defense.view.Draft.Open);
            Assert.Greater(Lines(), 0, "the beam");
            Frame(true);
            Assert.IsTrue(defense.Menu.Open);
            for (int i = 0; i < 5; i++) Frame(false);
            Assert.IsFalse(defense.view.Draft.Open);
            Assert.AreEqual(0, Lines());
            Frame(true);
            for (int i = 0; i < 3; i++) Frame(false);
            Assert.IsFalse(defense.Menu.Open);
            Assert.IsTrue(defense.view.Draft.Open);
            Assert.Greater(Lines(), 0);
        }

        [Test]
        public void ABossComesInWithoutFoulingAnything()
        {
            foreach (var (mouth, _) in Layout.Openings.Take(2))
            {
                var sim = NewSim();
                var boss = BossAt(sim, 3, mouth, bare: false);
                for (int i = 0; i < 45 * 130; i++)
                {
                    sim.Step(Dt, FarAway);
                    sim.Enemies.RemoveAll(e => e != boss && e.Parent != boss);
                    Vector3 half = new Vector3(6f, 5f, 18f);
                    foreach (var box in Layout.Obstacles)
                    {
                        Vector3 gap = boss.Position - box.Center;
                        Assert.IsFalse(Mathf.Abs(gap.x) < half.x + box.Half.x && Mathf.Abs(gap.y) < half.y + box.Half.y && Mathf.Abs(gap.z) < half.z + box.Half.z, $"{boss.Position} meets {box.Center}");
                    }
                }
                Assert.Less(Sim.Nose(boss).z, 22f, "and ends with its bow within reach of every weapon");
            }
        }
    }
}
