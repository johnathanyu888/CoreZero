using System.Linq;
using System.Text;
using NUnit.Framework;
using UnityEngine;

namespace CoreZero.Tests
{
    public partial class SimTests
    {
        /// <summary>Run by hand after changing Balance: 5 seeds of each build, written to Logs/balance.txt.</summary>
        [Test, Explicit, Timeout(900000)]
        public void BalanceReport()
        {
            var plans = System.Enum.GetValues(typeof(TurretKind)).Cast<TurretKind>().Where(k => k != TurretKind.Repair && k != TurretKind.Stasis) // those two only help others
                .Select(k => (name: k.ToString(), order: new[] { k }, fight: false, run: new RunConfig())).ToList();
            plans.Insert(0, ("mixed", Mixed, false, new RunConfig()));
            plans.Insert(1, ("mixed+support", Mixed.Take(6).Concat(new[] { TurretKind.Stasis, TurretKind.Repair }).Concat(Mixed.Skip(6)).ToArray(), false, new RunConfig()));
            plans.Add(("mixed+guns", Mixed, true, new RunConfig()));
            foreach (var d in new[] { Difficulty.Veteran, Difficulty.Corebreach }) plans.Add(($"guns+{d}", Mixed, true, new RunConfig { Difficulty = d, Class = ReactorClass.Vanguard }));
            plans.Add(("guns+endless", Mixed, true, new RunConfig { Mode = Mode.Endless, Class = ReactorClass.ArcTech }));
            var runs = plans.SelectMany((plan, p) => Enumerable.Range(1, plan.name.StartsWith("mixed") ? 10 : plan.fight ? 6 : 3).Select(seed => (plan, p, seed))).ToArray();
            var lines = new string[runs.Length];
            // A run touches nothing but its own Sim, so they can share the machine; half of it, to leave room for other work.
            System.Threading.Tasks.Parallel.For(0, runs.Length, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = Mathf.Max(1, System.Environment.ProcessorCount / 2) },
                i => lines[i] = Report(runs[i].plan.order, runs[i].plan.fight, runs[i].seed, runs[i].plan.run));
            var report = new StringBuilder();
            for (int p = 0; p < plans.Count; p++) report.AppendLine(plans[p].name + string.Concat(runs.Select((r, i) => r.p == p ? lines[i] : "")));
            System.IO.File.WriteAllText("Logs/balance.txt", report.ToString());
            if (bossLog.Length > 0) System.IO.File.WriteAllText("Logs/bosses.txt", bossLog.ToString());
        }

        static readonly StringBuilder bossLog = new StringBuilder();

        static string Report(TurretKind[] order, bool fight, int seed, RunConfig run)
        {
            var sim = new Sim(seed, 1, run);
            float taken = 0f;
            int destroyed = 0;
            float came = 0f, core = 0f;
            Enemy boss = null;
            var heights = new int[3];
            for (int tick = 0; tick < 45 * 60 * 40 && sim.Phase != Phase.Won && sim.Phase != Phase.Lost; tick++)
            {
                if (tick % 45 == 0)
                {
                    if (fight) Bot.Arm(sim);
                    Bot.Act(sim, order);
                    foreach (var p in sim.Pickups.ToArray()) sim.CollectFlux(p);
                    if (fight && sim.Phase == Phase.Combat) Bot.Fight(sim);
                }
                var health = sim.Turrets.ToDictionary(t => t, t => t.Health);
                if (sim.Boss != boss)
                {
                    if (boss != null) lock (bossLog) bossLog.AppendLine($"{(fight ? "fight" : "towers")} seed {seed} wave {sim.Wave} {boss.Boss.Name}: {sim.Time - came:0} s, reactor {core - sim.Reactor:0}, stage {boss.Stage + 1}");
                    (boss, came, core) = (sim.Boss, sim.Time, sim.Reactor);
                }
                if (tick % 45 == 0) foreach (var e in sim.Enemies) heights[e.Position.y < -1.2f ? 0 : e.Position.y < Sim.PurgeTop ? 1 : 2]++;
                bool combat = sim.Phase == Phase.Combat;
                sim.Step(Dt, FarAway);
                sim.Events.Clear();
                if (!combat) continue;
                foreach (var pair in health)
                {
                    if (!sim.Turrets.Contains(pair.Key)) destroyed++;
                    taken += Mathf.Max(0f, pair.Value - pair.Key.Health);
                }
            }
            return $"  {(sim.Phase == Phase.Won ? "W" : "L")}{sim.Wave} core{100f * sim.Reactor / sim.ReactorMax:0}% hurt{taken:0} lost{destroyed} {sim.Time / 60f:0}min low{100 * heights[0] / System.Math.Max(1, heights.Sum())}/{100 * heights[1] / System.Math.Max(1, heights.Sum())}";
        }
    }
}
