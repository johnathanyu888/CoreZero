using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace CoreZero.Tests
{
    /// <summary>A modest stand-in player. Between rounds it spends; with fight on, it also shoots once a second.</summary>
    static class Bot
    {
        /// <summary>Two seats on every hardpoint, nearest the reactor first.</summary>
        public static readonly (Vector3 at, Vector3 up)[] Mounts = Layout.Hardpoints
            .SelectMany(h => new[] { -0.75f, 0.75f }.Select(z => (at: h.At + Vector3.forward * z, up: h.Up, rank: h.At.z + (z > 0f ? 1000f : 0f))))
            .OrderBy(m => m.rank).Select(m => (m.at, m.up)).ToArray();

        public static void Act(Sim sim, TurretKind[] order, bool upgrade = true)
        {
            var leech = sim.Enemies.FirstOrDefault(e => e.Clamped != null);
            if (leech != null) { sim.RipLeech(leech); return; }
            var hurt = sim.Turrets.FirstOrDefault(t => t.Health < sim.MaxHealth(t) * 0.6f);
            if (hurt != null) { sim.RepairTurret(hurt, 60f); return; }
            if (sim.Phase != Phase.Build) return;
            if (sim.Pick(0)) return;

            // Width first (eight weapons), then a part for every other purchase.
            bool wantsPart = upgrade && sim.Turrets.Count >= 8;
            if (wantsPart && Improve(sim)) return;
            var mount = Mounts.FirstOrDefault(m => sim.CanPlace(m.at, m.up));
            var kind = order[sim.Turrets.Count % order.Length];
            var core = (Core)(sim.Turrets.Count * 4 % Content.Cores);
            if (mount.up != Vector3.zero && sim.PlaceTurret(kind, mount.at, mount.up, core) != null) return;
            sim.StartRound();
        }

        static bool Improve(Sim sim)
        {
            foreach (var boost in new[] { Boost.Damage, Boost.Rate, Boost.Range })
                foreach (var t in sim.Turrets)
                {
                    var slot = Sim.SlotOf(boost);
                    int fitted = t.Parts[(int)slot]?.Tier ?? 0;
                    if (fitted >= sim.TierOnSale) continue;
                    var part = sim.BuyPart(Content.Id(boost, t.Kind), sim.TierOnSale);
                    if (part == null) return false;
                    if (fitted > 0) { sim.Unplug(t, slot); sim.Pull(t, slot); }
                    sim.Fit(t, part);
                    sim.Plug(t, slot);
                    return true;
                }
            return false;
        }

        /// <summary>Between rounds from the tenth on, a fighting player spends part of the purse on their own gun.</summary>
        public static void Arm(Sim sim)
        {
            if (sim.Phase != Phase.Build || sim.Wave < 10) return;
            if (!sim.Owned[(int)Gun.Scattergun]) sim.BuyGun(Gun.Scattergun);
            else sim.UpgradeGuns();
        }

        /// <summary>The player flies to the enemy nearest the reactor and shoots it. Call about once a second.</summary>
        public static void Fight(Sim sim)
        {
            var target = sim.Enemies.Where(e => !sim.Sealed(e)).OrderBy(e => e.Remaining).FirstOrDefault();
            var gunNow = sim.Owned[(int)Gun.Scattergun] ? Gun.Scattergun : Gun.Sidearm;
            var bomb = sim.Projectiles.FirstOrDefault(p => p.Bomb && p.Hostile && p.Position.magnitude < 24f);
            if (bomb != null) { sim.Fire(gunNow, bomb.Position + Vector3.up * 1.5f, Vector3.down + bomb.Velocity / 60f); return; }
            if (target == null) return;
            var from = target.Position + Vector3.up * 2f;
            var gun = sim.Owned[(int)Gun.Scattergun] ? Gun.Scattergun : Gun.Sidearm;
            sim.Fire(gun, from, target.Position - from);
            sim.Overclock();
            if (sim.Enemies.Count(e => e.Position.y < Sim.PurgeTop) > 6) sim.Purge();
        }
    }
}
