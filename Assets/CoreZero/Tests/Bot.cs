using System.Linq;

namespace CoreZero.Tests
{
    /// <summary>A modest stand-in player: one action every two seconds, never shoots or throws cells.</summary>
    static class Bot
    {
        public static void Act(Sim sim, TurretKind[] order, bool upgrade = true)
        {
            var leech = sim.Enemies.FirstOrDefault(e => e.Clamped != null);
            if (leech != null) { sim.RipLeech(leech); return; }
            var hurt = sim.Turrets.FirstOrDefault(t => t.Health < sim.MaxHealth(t) * 0.6f);
            if (hurt != null) { sim.RepairTurret(hurt, 60f); return; }
            // Mid ring first, then inner and outer by turns, as a player spreading cover would.
            int socket = -1;
            foreach (int ring in new[] { 1, 0, 2 })
            {
                for (int i = ring * 6; i < ring * 6 + 6 && socket < 0; i++)
                    if (sim.Sockets[i].Turret == null && sim.Turrets.Count(t => t.Ring == ring) <= sim.Turrets.Count / 3) socket = i;
            }
            if (socket < 0) socket = System.Array.FindIndex(sim.Sockets, s => s.Turret == null);
            var weakest = sim.Turrets.Where(t => t.Level < Balance.MaxLevel).OrderBy(t => t.Level).ThenBy(t => t.Ring).FirstOrDefault();
            // Build out the inner two rings first, then alternate with upgrades.
            if (socket >= 0 && (!upgrade || weakest == null || sim.Turrets.Count < 9 || sim.Turrets.Count % 2 == 0 && sim.Flux < 100))
                sim.PlaceTurret(order[sim.Turrets.Count % order.Length], socket, core: (Core)(sim.Turrets.Count * 4 % Content.Cores));
            else if (upgrade && weakest != null) sim.Upgrade(weakest);
        }
    }
}
