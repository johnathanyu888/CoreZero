using System.Linq;
using System.Text;
using NUnit.Framework;
using UnityEngine;

namespace CoreZero.Tests
{
    public partial class SimTests
    {
        /// <summary>Run by hand after changing Balance: 5 seeds of each build, written to Logs/balance.txt.</summary>
        [Test, Explicit]
        public void BalanceReport()
        {
            var plans = System.Enum.GetValues(typeof(TurretKind)).Cast<TurretKind>()
                .Select(k => (name: k.ToString(), order: new[] { k }, upgrade: true)).ToList();
            plans.Insert(0, ("mixed", Mixed, true));
            plans.Add(("noupgrade", Mixed, false));
            var report = new StringBuilder();
            foreach (var plan in plans)
            {
                report.Append(plan.name);
                for (int seed = 1; seed <= 3; seed++)
                {
                    var sim = NewSim(seed);
                    var health = new System.Collections.Generic.Dictionary<Turret, float>();
                    float taken = 0f;
                    int destroyed = 0;
                    for (int tick = 0; tick < 45 * 60 * 40 && sim.Phase != Phase.Won && sim.Phase != Phase.Lost; tick++)
                    {
                        if (sim.Phase == Phase.Draft) sim.ChooseMod(0);
                        if (tick % 90 == 0) Bot.Act(sim, plan.order, plan.upgrade);
                        foreach (var ring in sim.Rings) ring.SetTime(sim.Time);
                        health = sim.Turrets.ToDictionary(t => t, t => t.Health);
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
                    report.Append($"  {(sim.Phase == Phase.Won ? "W" : "L")}{sim.Wave} core{100f * sim.Reactor / sim.ReactorMax:0}% hurt{taken:0} lost{destroyed} {sim.Time / 60f:0}min;");
                    TearDown();
                }
                report.AppendLine();
                System.IO.File.WriteAllText("Logs/balance.txt", report.ToString());
            }
            System.IO.File.WriteAllText("Logs/balance.txt", report.ToString());
        }
    }
}
