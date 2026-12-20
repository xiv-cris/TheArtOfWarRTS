// The enemy general. Competent, but carries one hidden fault from chapter 8.
// He acts only on what his own troops have seen (beliefs), so he can be deceived,
// and his orders also travel by rider, so they can be intercepted.
using System;
using System.Collections.Generic;
using System.Linq;

namespace ArtOfWar
{
    public static class AI
    {
        const double DAY = Data.DaySeconds;

        static readonly Dictionary<string, string> FaultText = new()
        {
            ["reckless"] = "The enemy general rushed to attack and chased what looked like a beaten enemy, with no scouting.",
            ["cowardice"] = "The enemy general gave ground rather than risk a fair fight.",
            ["hasty"] = "Provoked by your raid, the enemy general threw much of his army off good ground in an angry counterattack.",
            ["honour"] = "To protect the Ancestral Shrine, the enemy general pinned a large part of his army far from the bridge.",
            ["overconcern"] = "To spare his men and villages, the enemy general pulled regiments out of the line.",
        };
        static readonly Dictionary<string, string> Tells = new()
        {
            ["reckless"] = "Enemy regiments are advancing fast, without scouts ahead.",
            ["cowardice"] = "The enemy regiment pulls back before your troops.",
            ["hasty"] = "Enemy regiments are pouring off the heights toward your raiders!",
            ["honour"] = "Enemy troops are marching hard toward the Ancestral Shrine.",
            ["overconcern"] = "An enemy regiment withdraws, carrying its wounded.",
        };

        static void Trigger(GameState S, string f, double x, double y, bool visible)
        {
            var ai = S.AI;
            if (ai.Fault != f) return;
            if (!ai.Triggered.ContainsKey(f))
            {
                ai.Triggered[f] = S.Time;
                Sim.AddEvent(S, "fault", true, 4, "variation", FaultText[f], null, x, y, false);
            }
            if (visible && S.Time - ai.ToldAt > DAY) { ai.ToldAt = S.Time; Sim.Log(S, Tells[f]); }
        }

        static double Dist(double ax, double ay, double bx, double by) => GameState.Dist(ax, ay, bx, by);

        public static void Think(GameState S, double dt)
        {
            var ai = S.AI;
            ai.ThinkT -= dt;
            if (ai.ThinkT > 0) return;
            ai.ThinkT = 1.5;
            var map = Sim.Map; string f = ai.Fault; double now = S.Time; int day = S.Day;
            var mine = S.Units.Where(u => u.Side == 1 && !u.Fake && u.Status == "ok").ToList();
            var fighters = mine.Where(u => u.Type != "general" && u.Type != "scout").ToList();
            var beliefs = ai.Beliefs.Values.ToList();
            var decoys = ai.DecoyBeliefs.Values.ToList();
            var camp = S.Depots.First(d => d.Name == "Bridge camp");
            var capital = S.Depots.First(d => d.Kind == "home" && d.OrigSide == 1);
            var fallback = camp.Side == 1 ? camp : capital;
            var assigned = new HashSet<int>();

            void Give(Unit u, Order o)
            {
                if (assigned.Contains(u.Id)) return;
                assigned.Add(u.Id);
                if (ai.Last.TryGetValue(u.Id, out var last) && last.Type == o.Type && Dist(last.X, last.Y, o.X, o.Y) < 1.5 && last.TargetId == o.TargetId && now - last.T < 25) return;
                ai.Last[u.Id] = new AIOrderMemo { Type = o.Type, X = o.X, Y = o.Y, TargetId = o.TargetId, T = now };
                Sim.IssueOrder(S, 1, new[] { u.Id }, o);
            }
            Belief Nearest(double x, double y, double maxD, Func<Belief, bool> filter = null)
            {
                Belief best = null; double bd = maxD;
                foreach (var b in beliefs) { if (filter != null && !filter(b)) continue; double d = Dist(b.X, b.Y, x, y); if (d < bd) { bd = d; best = b; } }
                return best;
            }
            void AttackBelief(Unit u, Belief b, bool pursue = false)
            {
                if (b.Id != 0 && S.UnitById(b.Id) != null) Give(u, new Order { Type = "attack", TargetId = b.Id, X = b.X, Y = b.Y, Pursue = pursue });
                else Give(u, new Order { Type = "attack", X = b.X, Y = b.Y });
            }

            double myStr = fighters.Sum(u => u.Str);
            double theirStr = beliefs.Where(b => !b.Routing).Sum(b => b.Str) + decoys.Sum(b => b.Str);
            var threats = beliefs.Where(b => !b.Routing && b.X > 32 && now - b.T < DAY * 1.5).ToList();
            foreach (var l in ai.Leaked.Where(l => now - l.T < DAY * 2))
                if (l.Order.X > 31) threats.Add(new Belief { X = l.Order.X, Y = l.Order.Y, Str = l.Str });
            Belief raid = ai.HasRaid && now - ai.RaidT < DAY ? new Belief { X = ai.RaidX, Y = ai.RaidY, Str = 800 } : null;

            // --- Over-concern for his men ---
            if (f == "overconcern")
            {
                foreach (var u in fighters)
                    if (u.Str < u.MaxStr * 0.72 || (u.Engaged && u.Morale < 50))
                    {
                        Give(u, new Order { Type = "move", X = capital.X - 1.5, Y = capital.Y + 1 });
                        Trigger(S, "overconcern", u.X, u.Y, u.Vis[0]);
                    }
                foreach (var vl in map.Villages)
                {
                    if (vl.Side != 1) continue;
                    var b = Nearest(vl.X, vl.Y, 5.5);
                    if (b == null) continue;
                    ai.VillageUntil = now + DAY * 2;
                    var guards = fighters.Where(u => !assigned.Contains(u.Id)).OrderBy(u => Dist(u.X, u.Y, vl.X, vl.Y)).Take(2).ToList();
                    foreach (var g in guards) AttackBelief(g, b);
                    if (guards.Count > 0) Trigger(S, "overconcern", vl.X, vl.Y, guards.Any(g => g.Vis[0]));
                }
            }

            // --- Cowardice ---
            if (f == "cowardice")
            {
                foreach (var u in fighters)
                {
                    if (!u.Engaged) continue;
                    double foe = Sim.StrNear(S, 0, u.X, u.Y, 3), own = Sim.StrNear(S, 1, u.X, u.Y, 3);
                    if (foe > own * 0.75) { Give(u, new Order { Type = "move", X = fallback.X, Y = fallback.Y }); Trigger(S, "cowardice", u.X, u.Y, u.Vis[0]); }
                }
                int hungry = mine.Count(u => !u.Supplied);
                if ((ai.DepotLost || hungry >= 2) && ai.Posture != "withdraw") { ai.Posture = "withdraw"; Trigger(S, "cowardice", camp.X, camp.Y, false); }
            }

            // --- Delicacy of honour ---
            if (f == "honour")
            {
                var sb = Nearest(map.Shrine.X, map.Shrine.Y, 6.5);
                if (sb != null) ai.ShrineUntil = now + DAY * 2;
                if (ai.ShrineUntil > now)
                {
                    var defenders = fighters.Where(u => !assigned.Contains(u.Id) && (u.Role == "reserve" || u.Role == "mobile" || u.HomeY > 11.5)).ToList();
                    for (int i = 0; i < defenders.Count; i++)
                    {
                        var u = defenders[i];
                        if (sb != null && Dist(u.X, u.Y, sb.X, sb.Y) < 6) AttackBelief(u, sb);
                        else Give(u, new Order { Type = "hold", X = map.Shrine.X - 1.5 + (i % 3) * 1.3, Y = map.Shrine.Y - 1.5 - (i / 3) * 1.2 });
                    }
                    if (defenders.Count > 0) Trigger(S, "honour", map.Shrine.X, map.Shrine.Y, defenders.Any(u => u.Vis[0]));
                }
            }

            // --- Hasty temper ---
            if (f == "hasty")
            {
                Pt? provoked = raid != null ? new Pt(raid.X, raid.Y) : (Pt?)null;
                if (provoked == null)
                {
                    foreach (var u in fighters) if (u.Engaged && u.Role != "line" && provoked == null) provoked = new Pt(u.X, u.Y);
                    foreach (var d in S.Depots) if (d.Side == 1 && d.Capture > 0.1 && provoked == null) provoked = new Pt(d.X, d.Y);
                }
                if (provoked != null && ai.CounterUntil < now && now > ai.CounterCooldown)
                {
                    ai.CounterUntil = now + DAY * 2; ai.CounterCooldown = now + DAY * 4;
                    ai.CounterTarget = provoked.Value; ai.CounterStart = now;
                }
                if (ai.CounterUntil > now)
                {
                    var tgt = ai.CounterTarget; var nb = Nearest(tgt.X, tgt.Y, 8);
                    if (nb != null) { ai.CounterTarget = new Pt(nb.X, nb.Y); tgt = ai.CounterTarget; }
                    var sorted = fighters.Where(u => !assigned.Contains(u.Id)).OrderBy(u => Dist(u.X, u.Y, tgt.X, tgt.Y)).ToList();
                    var chosen = sorted.Take((int)Math.Ceiling(sorted.Count * 0.7)).ToList();
                    foreach (var u in chosen) { if (nb != null) AttackBelief(u, nb, true); else Give(u, new Order { Type = "attack", X = tgt.X, Y = tgt.Y }); }
                    Trigger(S, "hasty", tgt.X, tgt.Y, chosen.Any(u => u.Vis[0]));
                    if (S.Events.Any(e => (e.Type == "rout" || e.Type == "depot_captured" || e.Type == "ambush") && e.T > ai.CounterStart)) ai.Exploited.Add("hasty");
                }
            }

            // --- Defend the capital ---
            var capThreat = Nearest(capital.X, capital.Y, 7);
            if (capThreat != null)
                foreach (var u in fighters.Where(u => !assigned.Contains(u.Id)).OrderBy(u => Dist(u.X, u.Y, capital.X, capital.Y)).Take(f == "honour" ? 99 : 3).ToList())
                    AttackBelief(u, capThreat);

            // --- Pursuit of (apparently) routing enemies ---
            foreach (var b in beliefs.Where(b => b.Routing && now - b.T < 4))
            {
                double range = f == "reckless" ? 12 : 3.5; int chasers = 0;
                foreach (var u in fighters)
                {
                    if (assigned.Contains(u.Id) || chasers >= 2) continue;
                    if (f != "reckless" && (b.X < 31 || (u.Role == "line" && Dist(u.X, u.Y, u.HomeX, u.HomeY) > 5))) continue;
                    if (Dist(u.X, u.Y, b.X, b.Y) < range)
                    {
                        AttackBelief(u, b, true); chasers++;
                        if (f == "reckless") Trigger(S, "reckless", u.X, u.Y, u.Vis[0]);
                    }
                }
            }

            // --- Answer raiders and crossers with the mobile force ---
            var mobile = fighters.Where(u => !assigned.Contains(u.Id) && (u.Role == "mobile" || u.Role == "reserve")).ToList();
            Belief target = raid != null ? (Nearest(raid.X, raid.Y, 5) ?? raid) : null;
            if (target == null && threats.Count > 0) target = threats.OrderBy(t => Dist(t.X, t.Y, camp.X, camp.Y)).First();
            if (target == null)
                foreach (var d in S.Depots) if (target == null && d.OrigSide == 1 && d.Side == 0) target = new Belief { X = d.X, Y = d.Y, Str = 600 };
            if (target != null && f != "cowardice")
            {
                var resp = mobile.Where(u => u.Role == "mobile").ToList();
                double need = (target.Str > 0 ? target.Str : 800) * 1.3;
                if (resp.Sum(u => u.Str) < need) resp.AddRange(mobile.Where(u => u.Role == "reserve"));
                foreach (var u in resp) AttackBelief(u, target);
            }

            // --- Posture: attack across the river? ---
            double ratioNeed = f switch { "reckless" => 0.95, "cowardice" => 2.6, "hasty" => 1.5, "honour" => 1.6, _ => 2.0 };
            double ratio = myStr / Math.Max(1, theirStr);
            int minDay = f == "reckless" ? 1 : 4;
            if (ai.Posture != "withdraw")
            {
                if (ai.Posture == "defend" && day >= minDay && ratio >= ratioNeed)
                {
                    ai.Posture = "attack";
                    Sim.Log(S, "Your scouts sense the enemy is preparing to advance.");
                    if (f == "reckless") Trigger(S, "reckless", camp.X, camp.Y, false);
                }
                else if (ai.Posture == "attack" && ratio < ratioNeed * 0.7) ai.Posture = "defend";
                if (ai.Posture == "defend" && day >= minDay && ratio < ratioNeed && !ai.DecoyDeterred)
                {
                    double trueStr = S.Units.Where(u => u.Side == 0 && !u.Fake && u.Status == "ok" && u.Type != "general" && ai.Beliefs.ContainsKey(u.Id)).Sum(u => u.Str);
                    bool usedDeception = S.Decoys.Any(d => d.Side == 0) || S.Units.Any(u => u.Side == 0 && (u.Fake || u.Campfires));
                    if (usedDeception && trueStr > 0 && myStr / trueStr >= ratioNeed)
                    {
                        ai.DecoyDeterred = true;
                        Sim.AddEvent(S, "decoy_worked", true, 4, "deception", "Your decoys and extra campfires made the enemy believe you were stronger than you were. He stayed on the defensive when he could have attacked.", null, null, null, false);
                    }
                }
            }

            if (ai.Posture == "withdraw")
            {
                foreach (var u in fighters) if (!assigned.Contains(u.Id)) Give(u, new Order { Type = "hold", X = capital.X - 2 - (u.Id % 3), Y = capital.Y - 1 + (u.Id % 4) });
            }
            else if (ai.Posture == "attack")
            {
                Belief aim = null; double best = 0;
                foreach (var b in beliefs) { if (b.Routing) continue; double s = Sim.StrNear(S, 0, b.X, b.Y, 4); if (s >= best) { best = s; aim = b; } }
                aim ??= new Belief { X = map.PlayerBase.X, Y = map.PlayerBase.Y };
                foreach (var u in fighters)
                {
                    if (assigned.Contains(u.Id)) continue;
                    if (u.Role == "reserve" && f != "reckless") continue;
                    AttackBelief(u, aim);
                }
            }

            // --- Everyone else: hold good ground, defend locally ---
            foreach (var u in fighters)
            {
                if (assigned.Contains(u.Id)) continue;
                var local = Nearest(u.X, u.Y, 4, b => !b.Routing && b.X > 30);
                if (local != null && Dist(local.X, local.Y, u.HomeX, u.HomeY) < 7) { AttackBelief(u, local); continue; }
                if (u.Morale < 35) { Give(u, new Order { Type = "move", X = fallback.X, Y = fallback.Y }); continue; }
                Give(u, new Order { Type = "hold", X = u.HomeX, Y = u.HomeY });
            }

            // --- Scouts patrol (a reckless general does not bother) ---
            foreach (var u in mine.Where(u => u.Type == "scout"))
            {
                if (f == "reckless") { Give(u, new Order { Type = "hold", X = camp.X + 1, Y = camp.Y + 2 }); continue; }
                if (Nearest(u.X, u.Y, 4, b => !b.Routing) != null) { Give(u, new Order { Type = "move", X = camp.X, Y = camp.Y + 3 }); continue; }
                var route = new[] { new Pt(39, 30), new Pt(35, 37), new Pt(44, 33), new Pt(37, 21) };
                var wp = route[ai.Patrol % route.Length];
                if (Dist(u.X, u.Y, wp.X, wp.Y) < 1.2) { ai.Patrol++; wp = route[ai.Patrol % route.Length]; }
                Give(u, new Order { Type = "move", X = wp.X, Y = wp.Y });
            }
        }
    }
}
