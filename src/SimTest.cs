// Headless balance test: plays scripted wars against every enemy fault.
// Run:  Godot_console.exe --headless --path . -- --simtest
using System;
using System.Linq;
using System.Text;

namespace ArtOfWar
{
    public static class SimTest
    {
        public static string Run()
        {
            var sb = new StringBuilder();
            int errors = 0;
            foreach (var fault in Data.FaultKeys)
                foreach (var strat in new[] { "passive", "raid", "assault", "tricks" })
                {
                    try { sb.AppendLine(Play(fault, strat, 11)); }
                    catch (Exception e) { errors++; sb.AppendLine(fault + " " + strat + " ERROR " + e); }
                }
            sb.AppendLine("errors: " + errors);
            return sb.ToString();
        }

        static string Play(string fault, string strat, int seed)
        {
            var S = Sim.NewMatch(seed);
            S.AI.Fault = fault;
            var P = S.Units.Where(u => u.Side == 0).ToList();
            Unit[] By(string t) => P.Where(u => u.Type == t).ToArray();
            void O(Unit u, Order o) => Sim.IssueOrder(S, 0, new[] { u.Id }, o);
            var raiders = By("cavalry").Concat(By("scout").Skip(1)).ToArray();
            if (strat == "raid")
            {
                foreach (var u in raiders) { O(u, new Order { Type = "move", X = 24, Y = 37.5 }); O(u, new Order { Type = "raid", X = 50.5, Y = 21.5, Append = true }); }
                O(By("spear")[2], new Order { Type = "move", X = 22, Y = 37.5 }); O(By("spear")[2], new Order { Type = "move", X = 43, Y = 34, Append = true });
                O(By("spear")[0], new Order { Type = "hold", X = 26, Y = 11 }); O(By("spear")[1], new Order { Type = "hold", X = 23, Y = 7 });
                O(By("archer")[0], new Order { Type = "hold", X = 22, Y = 6 }); O(By("archer")[1], new Order { Type = "hold", X = 25, Y = 13 });
                S.Planning.Objective = "starve"; S.HasFallback = true; S.FallbackX = 15; S.FallbackY = 12;
            }
            else if (strat == "assault")
            {
                foreach (var u in P.Where(u => u.Type != "general" && u.Type != "scout")) O(u, new Order { Type = "attack", X = 35.5, Y = 12 });
                S.Planning.Objective = "decisive";
            }
            else if (strat == "tricks")
            {
                foreach (var u in By("cavalry")) O(u, new Order { Type = "ambush", X = 13, Y = 22 });
                foreach (var u in By("spear")) O(u, new Order { Type = "probe", X = 33, Y = 12 });
                Sim.BuildDecoyCamp(S, 20, 20); Sim.BuildDummy(S, 15, 8); P[1].Campfires = true;
            }
            Sim.StartBattle(S);
            double lastRe = 0;
            for (int i = 0; i < 20000 && S.Phase == "play"; i++)
            {
                Sim.Step(S, 0.1);
                if (strat == "raid" && S.Time - lastRe > 40)
                {
                    lastRe = S.Time;
                    var ash = S.Depots.First(d => d.Name.StartsWith("Ash"));
                    double tx = ash.Side == 1 ? 50.5 : 44, ty = ash.Side == 1 ? 21.5 : 9;
                    foreach (var u in raiders) if (u.Status == "ok" && u.Order.Type == "hold") Sim.IssueOrder(S, 0, new[] { u.Id }, new Order { Type = "raid", X = tx, Y = ty });
                }
            }
            // snapshot round trip must work
            if (Sim.Snapshots.Count > 1) { var R = Sim.RestoreSnapshot(1); if (R.Units.Count == 0) throw new Exception("snapshot restore failed"); }
            var r = S.Result;
            string tp = string.Join(",", S.Events.Where(e => e.Impact >= 4 && e.Type != "plans").Take(8).Select(e => "d" + e.Day + ":" + e.Type));
            return $"{fault,-12}{strat,-8} d{S.Day,-3} {r?.Title ?? S.Phase} | score {r?.Score} | P sup {S.Sides[0].Support:0} cas {S.Sides[0].Cas:0} | E sup {S.Sides[1].Support:0} cas {S.Sides[1].Cas:0} | {tp}";
        }
    }
}
