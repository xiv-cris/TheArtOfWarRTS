// Simulation part 2: supply lines, visibility and intelligence, depots and siege,
// cost of war, victory, and the main step.
using System;
using System.Collections.Generic;
using System.Linq;

namespace ArtOfWar
{
    public static partial class Sim
    {
        // ---------------- Supply lines ----------------
        public static void SupplyStep(GameState S)
        {
            foreach (var u in S.Units)
            {
                if (u.Fake || u.Status == "broken") { SupplyPaths.Remove(u.Id); continue; }
                int idx = (int)Math.Floor(u.Y) * Data.W + (int)Math.Floor(u.X);
                Depot best = null; double bv = 1e9;
                foreach (var d in S.Depots)
                {
                    if (d.Side != u.Side || (d.Kind != "home" && d.Stock <= 0)) continue;
                    if (!Fields.TryGetValue(d.Id, out var f)) continue;
                    if (idx >= 0 && idx < f.Length && f[idx] < bv) { bv = f[idx]; best = d; }
                }
                bool wasSupplied = u.Supplied;
                if (best == null || bv >= 1e9) { u.Supplied = false; u.SupplyEff = 0; SupplyPaths[u.Id] = null; continue; }
                var path = Map.TraceField(Fields[best.Id], u.X, u.Y) ?? new List<Pt>();
                SupplyPaths[u.Id] = path;
                u.SupplyLen = bv; u.SupplyDepot = best.Id; u.SupplyEff = Clamp(1.15 - bv / 45, 0.25, 1);
                Unit cutter = null;
                for (int k = 2; k < path.Count && cutter == null; k++)
                    foreach (var v in S.Units)
                    {
                        if (v.Side == u.Side || !Fighting(v) || v.Type == "general") continue;
                        double r = 1.5;
                        if (v.Order.Type == "raid") r = S.Sides[v.Side].Objective == "starve" ? 3 : 2.5;
                        if (Dist(v, path[k].X, path[k].Y) < r) { cutter = v; break; }
                    }
                u.Supplied = cutter == null; u.CutBy = cutter?.Id ?? -1;
                if (cutter != null && wasSupplied) u.CutSince = S.Time;
                if (cutter == null) { u.CutSince = -1; u.CutReported = false; }
                if (cutter != null && u.CutSince >= 0 && S.Time - u.CutSince > DAY * 0.4 && !u.CutReported)
                {
                    u.CutReported = true;
                    string where = PlaceName(cutter.X, cutter.Y);
                    if (u.Side == 0)
                    {
                        if (S.Once("cut0_" + S.Day))
                            AddEvent(S, "supply_cut", false, 3, "maneuvering", "The supply line to your " + u.Name + " was cut " + where + ".", null, cutter.X, cutter.Y);
                    }
                    else
                    {
                        S.AI.HasRaid = true; S.AI.RaidT = S.Time; S.AI.RaidX = cutter.X; S.AI.RaidY = cutter.Y;
                        if (S.Once("cut1_" + S.Day))
                            AddEvent(S, "enemy_supply_cut", true, 3, "maneuvering",
                                "Your " + cutter.Name + " cut the enemy supply line " + where + ". His " + u.Name + " began to go hungry.",
                                "Your " + cutter.Name + " has cut an enemy supply line " + where + ".", cutter.X, cutter.Y);
                    }
                }
            }
            // forward depots refill from their parent depot (or the home base) while the road is open
            foreach (var d in S.Depots)
            {
                if (d.Kind == "home") continue;
                Depot home = null;
                if (d.Parent != 0 && d.Side == d.OrigSide) { home = S.DepotById(d.Parent); if (home != null && home.Side != d.Side) home = null; }
                else home = S.Depots.FirstOrDefault(h => h.Kind == "home" && h.Side == d.Side);
                if (home == null) { d.Linked = false; continue; }
                var path = Map.TraceField(Fields[home.Id], d.X, d.Y) ?? new List<Pt>();
                bool cut = path.Any(p => S.Units.Any(v => v.Side != d.Side && Fighting(v) && Dist(v, p.X, p.Y) < 1.5));
                d.Linked = !cut;
                if (!cut && d.Stock < 400) d.Stock += 60 / DAY * 0.5;
            }
        }

        // ---------------- Visibility and intelligence ----------------
        public static void Visibility(GameState S)
        {
            Array.Clear(VisGrid);
            for (int s = 0; s <= 1; s++)
            {
                var obs = S.Units.Where(o => o.Side == s && !o.Fake && o.Status != "broken").ToList();
                var sights = obs.Select(SightOf).ToList();
                foreach (var v in S.Units.ToList())
                {
                    if (v.Side == s || v.Status == "broken") continue;
                    double hr = v.Hidden ? 1.5 : (Map.TileAt(v.X, v.Y) == Tile.Forest ? 2.3 : 1e9);
                    bool seen = false; double closest = 1e9;
                    for (int i = 0; i < obs.Count; i++)
                    {
                        double d = Dist(obs[i], v);
                        if (d < closest) closest = d;
                        if (d < Math.Min(sights[i], hr)) seen = true;
                    }
                    v.Vis[s] = seen;
                    if (v.Fake && seen && closest < 2.5) ExposeFake(S, v);
                }
                if (s == 0)
                {
                    for (int i = 0; i < obs.Count; i++)
                    {
                        var o = obs[i]; double r = sights[i], r2 = r * r;
                        for (int y = Math.Max(0, (int)Math.Floor(o.Y - r)); y <= Math.Min(Data.H - 1, (int)Math.Ceiling(o.Y + r)); y++)
                            for (int x = Math.Max(0, (int)Math.Floor(o.X - r)); x <= Math.Min(Data.W - 1, (int)Math.Ceiling(o.X + r)); x++)
                            {
                                double dx = x + 0.5 - o.X, dy = y + 0.5 - o.Y;
                                if (dx * dx + dy * dy <= r2) VisGrid[y * Data.W + x] = true;
                            }
                    }
                }
                foreach (var dc in S.Decoys)
                {
                    if (dc.Side == s || dc.Exposed) continue;
                    double closest = 1e9; bool seen = false;
                    for (int i = 0; i < obs.Count; i++) { double d = Dist(obs[i], dc.X, dc.Y); if (d < closest) closest = d; if (d < sights[i]) seen = true; }
                    dc.SeenBy[s] = seen;
                    if (closest < 3)
                    {
                        dc.Exposed = true;
                        if (s == 0)
                        {
                            Log(S, "The \"camp\" " + PlaceName(dc.X, dc.Y) + " is empty: a few men tending extra fires.", "good");
                            AddEvent(S, "decoy_exposed", true, 3, "deception", "You found the enemy camp " + PlaceName(dc.X, dc.Y) + " was a decoy: empty tents and extra campfires.", null, dc.X, dc.Y, false);
                        }
                        else
                        {
                            S.AI.DecoyBeliefs.Remove(dc.Id);
                            Log(S, "Enemy scouts have found your decoy camp " + PlaceName(dc.X, dc.Y) + " is empty.", "bad");
                        }
                    }
                    else if (seen && s == 1) S.AI.DecoyBeliefs[dc.Id] = new Belief { Id = dc.Id, X = dc.X, Y = dc.Y, Str = dc.Apparent, T = S.Time };
                }
            }
            // Player's last-known positions of enemy regiments
            foreach (var v in S.Units)
            {
                if (v.Side != 1) continue;
                if (v.Status == "broken") { S.Ghosts.Remove(v.Id); continue; }
                if (v.Vis[0]) S.Ghosts[v.Id] = new Ghost { X = v.X, Y = v.Y, T = S.Time, Type = v.Type, Apparent = v.Fake ? v.MaxStr : v.Str, Status = v.Status };
                else if (S.Ghosts.TryGetValue(v.Id, out var g))
                {
                    if (VisGrid[(int)Math.Floor(g.Y) * Data.W + (int)Math.Floor(g.X)] && Map.TileAt(g.X, g.Y) != Tile.Forest) S.Ghosts.Remove(v.Id);
                }
            }
            // Enemy beliefs about the player's regiments
            var ai = S.AI;
            foreach (var v in S.Units)
            {
                if (v.Side != 0) continue;
                if (v.Status == "broken") { ai.Beliefs.Remove(v.Id); continue; }
                if (v.Vis[1])
                    ai.Beliefs[v.Id] = new Belief { Id = v.Id, X = v.X, Y = v.Y, T = S.Time, Type = v.Type, Str = (v.Fake ? v.MaxStr : v.Str) * (v.Campfires ? 2 : 1), Routing = v.Status == "routing" || v.Feigning, Fake = v.Fake };
            }
            // A belief is dropped only when his own troops look at the spot and find it empty.
            var aiObs = S.Units.Where(o => o.Side == 1 && !o.Fake && o.Status != "broken").ToList();
            foreach (var k in ai.Beliefs.Keys.ToList())
            {
                var b = ai.Beliefs[k]; var u = S.UnitById(k);
                if (u != null && u.Vis[1]) continue;
                if (Map.TileAt(b.X, b.Y) == Tile.Forest) continue;
                if (aiObs.Any(o => Dist(o, b.X, b.Y) < SightOf(o) - 1)) ai.Beliefs.Remove(k);
            }
            // Check reports against what our own eyes see
            foreach (var r in S.Reports)
            {
                if (r.Verified != null || !r.HasPos || r.Src == "Intercept") continue;
                int gi = (int)Math.Floor(r.Y) * Data.W + (int)Math.Floor(r.X);
                if (gi >= 0 && gi < VisGrid.Length && VisGrid[gi] && S.Units.Any(o => o.Side == 0 && !o.Fake && o.Status != "broken" && Dist(o, r.X, r.Y) < SightOf(o) - 1))
                    VerifyReport(S, r);
            }
        }

        static void VerifyReport(GameState S, Report r)
        {
            r.Verified = r.Truth ? "confirmed" : "false";
            if (!r.Truth)
            {
                Log(S, "The " + r.Src.ToLower() + " report from day " + r.Day + " (" + PlaceName(r.X, r.Y) + ") proved false.", "good");
                if (S.Once("false_report"))
                    AddEvent(S, "false_report", true, 2, "spies", "You checked a " + r.Src.ToLower() + "'s report of enemy troops " + PlaceName(r.X, r.Y) + " with your own eyes and found it was false.", null, r.X, r.Y, false);
            }
        }

        static void ReportStep(GameState S)
        {
            var obs = S.Units.Where(o => o.Side == 0 && !o.Fake && o.Status != "broken").ToList();
            var recent = S.Reports.Where(r => S.Time - r.T < DAY * 1.2 && r.HasPos).ToList();
            bool Dup(double x, double y) => recent.Any(r => D(r.X, r.Y, x, y) < 4.5);
            double Jit() => (S.Rand() - 0.5) * 2;
            foreach (var v in S.Units.ToList())
            {
                if (v.Side != 1 || !Real(v) || v.Vis[0]) continue;
                bool spotted = obs.Any(o => Dist(o, v) < SightOf(o) * (o.Type == "scout" ? 2.1 : 1.7));
                if (!spotted || Dup(v.X, v.Y)) continue;
                double x = v.X + Jit(), y = v.Y + Jit(); string where = PlaceName(x, y), text;
                double local = StrNear(S, 1, v.X, v.Y, 3);
                if (v.Moving) text = v.Type == "cavalry" ? "Dust rising in a high, narrow column " + where + "." : "Dust hanging low and spread wide " + where + ".";
                else if (Map.TileAt(v.X, v.Y) == Tile.Forest) text = "Birds rose suddenly from the trees " + where + ".";
                else text = (local > 2000 ? "Many campfires burn " : "A few campfires flicker ") + where + ".";
                recent.Add(S.AddReport("Scout", 4, text, true, x, y, local));
            }
            foreach (var dc in S.Decoys)
            {
                if (dc.Side != 1 || dc.Exposed || Dup(dc.X, dc.Y)) continue;
                if (!obs.Any(o => Dist(o, dc.X, dc.Y) < SightOf(o) * 2.1)) continue;
                recent.Add(S.AddReport("Scout", 4, "Many campfires burn " + PlaceName(dc.X, dc.Y) + ". A large camp.", false, dc.X, dc.Y, dc.Apparent));
            }
            foreach (var v in S.Units)
            {
                if (v.Side != 1 || !Real(v) || !v.Vis[0] || v.Food > 30) continue;
                if (!S.Once("hunger_" + v.Id + "_" + S.Day / 3)) continue;
                S.AddReport("Scout", 5, "Enemy soldiers " + PlaceName(v.X, v.Y) + " stand leaning on their spears, and the water-carriers drink first.", true, v.X, v.Y);
            }
            int day = S.Day;
            if (day - S.LastInformantDay >= 2 && S.Rand() < 0.6)
            {
                S.LastInformantDay = day;
                var real = S.Units.Where(v => v.Side == 1 && Fighting(v)).ToList();
                if (S.Rand() < 0.62 && real.Count > 0)
                {
                    var v = S.Pick(real); double n = Math.Round(StrNear(S, 1, v.X, v.Y, 3.5) * (0.7 + S.Rand() * 0.6) / 100) * 100;
                    S.AddReport("Informant", 2, "Villagers say about " + n + " men are camped " + PlaceName(v.X, v.Y) + ".", true, v.X, v.Y, n);
                }
                else
                {
                    var spots = new[] { new Pt(42.5, 26), new Pt(47, 5), new Pt(52, 25), new Pt(40.5, 6) };
                    var sp = S.Pick(spots); double n2 = 1500 + Math.Round(S.Rand() * 15) * 100;
                    bool occupied = S.Units.Any(v => v.Side == 1 && Fighting(v) && Dist(v, sp.X, sp.Y) < 4);
                    S.AddReport("Informant", 2, "Villagers say a fresh force of " + n2 + " men has arrived " + PlaceName(sp.X, sp.Y) + ".", occupied, sp.X, sp.Y, n2);
                }
            }
        }

        // ---------------- Depots and siege ----------------
        static void DepotStep(GameState S, double dt)
        {
            foreach (var d in S.Depots.ToList())
            {
                var att = S.Units.Where(v => v.Side != d.Side && Fighting(v) && v.Type != "scout" && Dist(v, d.X, d.Y) < 1.6).ToList();
                bool def = S.Units.Any(v => v.Side == d.Side && Fighting(v) && Dist(v, d.X, d.Y) < (d.Kind == "home" ? 4 : 3));
                if (att.Count > 0 && !def)
                {
                    if (d.Kind == "home" && d.Side == 1) continue; // the capital needs a siege
                    double rate = att.Any(v => v.Order.Type == "raid") ? 1.5 : 1;
                    if (d.Kind == "home") rate = 0.4;
                    d.Capture += dt / (DAY * 0.4) * rate;
                    if (d.Capture >= 1)
                    {
                        if (d.Kind == "home") { Finish(S, "base"); return; }
                        CaptureDepot(S, d, att[0]);
                    }
                }
                else d.Capture = Math.Max(0, d.Capture - dt / DAY);
            }
            var cap = S.Depots.First(d => d.Kind == "home" && d.OrigSide == 1);
            var besiegers = S.Units.Where(v => v.Side == 0 && Fighting(v) && CombatTypes.Contains(v.Type) && Dist(v, cap.X, cap.Y) < 3).ToList();
            bool defenders = S.Units.Any(v => v.Side == 1 && Fighting(v) && Dist(v, cap.X, cap.Y) < 4);
            if (besiegers.Count > 0 && !defenders)
            {
                if (!S.SiegeActive)
                {
                    S.SiegeActive = true;
                    if (S.Once("siege"))
                    {
                        S.SiegeStartedAt = S.Time;
                        AddEvent(S, "siege", false, 4, "siege", "You laid siege to Kessa, the enemy capital: the slowest and most costly way to win.",
                            "Your army lays siege to Kessa. Sieges cost dearly every day.", cap.X, cap.Y);
                    }
                }
                double men = besiegers.Sum(v => v.Str);
                S.SiegeProgress += dt / DAY * (men / 1500) * (S.Sides[0].Objective == "capital" ? 1.5 : 1);
                if (S.SiegeProgress >= 6) Finish(S, "siege");
            }
            else S.SiegeActive = false;
        }

        static void CaptureDepot(GameState S, Depot d, Unit by)
        {
            int old = d.Side, nw = by.Side;
            d.Side = nw; d.Capture = 0;
            double loot = Math.Max(150, d.Stock);
            S.Sides[nw].Treasury += 250 + Math.Round(loot * 0.5);
            S.Sides[nw].Support = Math.Min(100, S.Sides[nw].Support + 6);
            S.Sides[old].Support -= 12;
            d.Stock = loot;
            foreach (var v in S.Units) if (v.Side == nw && !v.Fake && Dist(v, d.X, d.Y) < 8) v.Food = 100;
            if (nw == 0)
            {
                AddEvent(S, "depot_captured", true, 6, "forage", "Your " + by.Name + " captured the " + d.Name + ". Its stores now feed your army, and the enemy's do not.",
                    "You have captured the " + d.Name + "! Its stores are yours.", d.X, d.Y);
                S.AI.DepotLost = true;
            }
            else AddEvent(S, "depot_lost", false, 6, "dispositions", "The enemy captured your " + d.Name + " and its stores.", null, d.X, d.Y);
        }

        // Player tools that cost treasury. Return an error message or null.
        public static string BuildForwardDepot(GameState S, double x, double y)
        {
            if (S.Sides[0].Treasury < 150) return "Not enough treasury (150 needed).";
            if (!Map.Passable(x, y)) return "Choose open ground.";
            if (!S.Units.Any(v => v.Side == 0 && Fighting(v) && Dist(v, x, y) < 3)) return "A regiment must be within 3 tiles to build a depot.";
            if (S.Units.Any(v => v.Side == 1 && Fighting(v) && Dist(v, x, y) < 5)) return "Too close to the enemy.";
            S.Sides[0].Treasury -= 150;
            S.Depots.Add(new Depot { Id = S.NextId++, Side = 0, OrigSide = 0, X = Math.Floor(x) + 0.5, Y = Math.Floor(y) + 0.5, Kind = "forward", Stock = 200, Name = "Forward depot " + PlaceName(x, y).Replace("near ", "").Replace("at ", "") });
            RefreshFields(S);
            Log(S, "A forward depot is set up " + PlaceName(x, y) + ".", "good");
            return null;
        }
        public static string BuildDecoyCamp(GameState S, double x, double y)
        {
            if (S.Sides[0].Treasury < 100) return "Not enough treasury (100 needed).";
            if (!Map.Passable(x, y)) return "Choose open ground.";
            S.Sides[0].Treasury -= 100;
            S.Decoys.Add(new Decoy { Id = S.NextId++, Side = 0, X = x, Y = y, Kind = "camp", Apparent = 2400, Name = "Decoy camp" });
            Log(S, "Men set out empty tents and extra fires " + PlaceName(x, y) + ".");
            return null;
        }
        public static string BuildDummy(GameState S, double x, double y)
        {
            if (S.Sides[0].Treasury < 60) return "Not enough treasury (60 needed).";
            if (!Map.Passable(x, y)) return "Choose open ground.";
            var u = new Unit
            {
                Id = S.NextId++, Side = 0, Type = "spear", Name = "Straw regiment", Captain = "-", Trait = "loyal", X = x, Y = y, HomeX = x, HomeY = y,
                Str = 1200, MaxStr = 1200, Fake = true, Role = "dummy", Order = new Order { Type = "hold", X = x, Y = y }
            };
            u.Vis[0] = true;
            S.Units.Add(u); S.Sides[0].Treasury -= 60;
            Log(S, "Straw soldiers and banners raised " + PlaceName(x, y) + ".");
            return null;
        }

        // ---------------- Cost of war: daily ----------------
        static int Hungry(GameState S, int s) => S.Units.Count(u => u.Side == s && Real(u) && (!u.Supplied || u.Food < 40));

        static void NewDay(GameState S)
        {
            for (int s = 0; s <= 1; s++)
            {
                var side = S.Sides[s];
                var units = S.Units.Where(u => u.Side == s && Real(u)).ToList();
                // the invader pays far more than an army fed from its own fields
                double cost = units.Count * (s == 0 ? 4 : 2) + units.Count(u => u.Campfires) * 15;
                if (s == 0 && S.SiegeActive) cost += 60;
                side.Treasury -= cost;
                bool wasBroke = side.Desert;
                side.Desert = side.Treasury <= 0;
                if (side.Treasury < 0) side.Treasury = 0;
                if (s == 0 && side.Desert && !wasBroke)
                    AddEvent(S, "treasury_empty", false, 5, "waging", "Your treasury ran dry. Unpaid soldiers began to desert.");
            }
            var P = S.Sides[0]; var E = S.Sides[1];
            P.Support += -0.7 - S.DayCas[0] * 0.004 + S.DayRouts[1] * 1.5 - Hungry(S, 0) * 0.3 - (S.SiegeActive ? 1.5 : 0) - (P.Desert ? 2 : 0);
            double pressure = 0;
            foreach (var vl in Map.Villages)
                if (vl.Side == 1 && S.Units.Any(v => v.Side == 0 && Fighting(v) && Dist(v, vl.X, vl.Y) < 5)) pressure += 1;
            if (S.Units.Any(v => v.Side == 0 && Fighting(v) && Dist(v, Map.Shrine.X, Map.Shrine.Y) < 3.5)) pressure += S.AI.Fault == "honour" ? 3 : 1.5;
            double mult = P.Objective == "stratagem" ? 1.25 : 1;
            E.Support += -0.25 - S.DayCas[1] * 0.005 + S.DayRouts[0] * 1.2 - pressure * mult - Hungry(S, 1) * 0.6 * mult - (E.Desert ? 2 : 0);
            P.Support = Clamp(P.Support, 0, 100); E.Support = Clamp(E.Support, 0, 100);
            S.DayCas = new double[2]; S.DayRouts = new int[2];
            TakeSnapshot(S);

            if (P.Support <= 0) { Finish(S, "support"); return; }
            var enemies = S.Units.Where(u => u.Side == 1 && Real(u)).ToList();
            double avgFood = enemies.Count > 0 ? enemies.Average(u => u.Food) : 0;
            double thr = S.AI.Fault == "cowardice" ? 32 : S.AI.Fault == "overconcern" ? 27 : 20;
            bool squeezed = avgFood < 35 || S.AI.DepotLost || Hungry(S, 1) >= enemies.Count / 2.0;
            if (E.Support <= 0 || (E.Support < thr && squeezed)) { Finish(S, "surrender"); return; }
            if (S.Day > Data.MaxDays) Finish(S, "time");
        }

        static void CheckArmies(GameState S)
        {
            var e = S.Units.Where(u => u.Side == 1 && !u.Fake && CombatTypes.Contains(u.Type)).ToList();
            var p = S.Units.Where(u => u.Side == 0 && !u.Fake && CombatTypes.Contains(u.Type)).ToList();
            if (p.All(u => u.Status != "ok")) { Finish(S, "army"); return; }
            if (e.All(u => u.Status != "ok")) Finish(S, e.All(u => u.Status == "broken") ? "destroyed" : "rout");
        }

        // ---------------- End of match ----------------
        public static void Finish(GameState S, string how)
        {
            if (S.Phase == "over") return;
            S.Phase = "over";
            bool win = how == "surrender" || how == "rout" || how == "destroyed" || how == "siege";
            int days = S.Day; var P = S.Sides[0]; var E = S.Sides[1];
            double pLoss = P.Cas / P.StartStr, eLoss = E.Cas / E.StartStr;
            int combatDays = S.CombatDays.Count;
            int rank = 0; string title;
            if (win)
            {
                if (how == "surrender")
                {
                    rank = (P.Cas + E.Cas) / (P.StartStr + E.StartStr) < 0.08 ? 1 : combatDays <= 8 ? 2 : 3;
                    title = rank == 1 ? "The enemy surrendered without a battle" : rank == 2 ? "The enemy surrendered after a short fight" : "The enemy surrendered after long, costly fighting";
                }
                else if (how == "rout") { rank = combatDays <= 6 ? 2 : 3; title = rank == 2 ? "The enemy army routed after a short, decisive fight" : "The enemy army routed after long fighting"; }
                else if (how == "destroyed") { rank = 3; title = "The enemy army was destroyed"; }
                else { rank = 4; title = "Kessa fell to your siege"; }
                if (P.Treasury < P.Treasury0 * 0.1 || P.Support < 15) { rank = 5; title = "Pyrrhic victory: " + char.ToLower(title[0]) + title.Substring(1) + ", but the war has ruined your state"; }
            }
            else
            {
                title = how switch
                {
                    "support" => "Defeat: public support collapsed and the war was called off",
                    "army" => "Defeat: your army broke and fled",
                    "base" => "Defeat: the enemy took your base",
                    _ => "Defeat: the war dragged on until the state could bear no more"
                };
            }
            var r = new Result { Win = win, How = how, Rank = rank, Title = title, Days = days, PLoss = pLoss, ELoss = eLoss, CombatDays = combatDays };
            int baseScore = win ? new[] { 0, 1000, 800, 600, 400, 200 }[rank] : 0;
            void Part(string n, double v) { r.PartNames.Add(n); r.PartValues.Add((int)Math.Round(v)); }
            double k = win ? 1 : 0.3;
            Part("Outcome", baseScore);
            Part("Enemy lives spared", 250 * (1 - eLoss) * k);
            Part("Your losses kept low", 300 * (1 - pLoss) * k);
            Part("Short war", Math.Max(0, 250 * (1 - days / 40.0)) * k);
            Part("Public support left", P.Support * 2 * k);
            Part("Treasury left", 150 * P.Treasury / P.Treasury0 * k);
            r.Score = r.PartValues.Sum();
            S.Result = r;
            if (win && how == "surrender" && rank <= 2)
                AddEvent(S, "surrender", true, rank == 1 ? 8 : 5, "stratagem",
                    rank == 1 ? "The enemy surrendered with his army still in the field. You won without a pitched battle." : "The enemy, squeezed and hungry, surrendered.", null, null, null, false);
            OnFinish?.Invoke(S);
        }

        // ---------------- Main step ----------------
        public static void Step(GameState S, double dt)
        {
            if (S.Phase != "play") return;
            int d0 = S.Day;
            S.Time += dt;
            UpdateMessengers(S, dt);
            AI.Think(S, dt);
            foreach (var u in S.Units) { u.Px = u.X; u.Py = u.Y; }
            foreach (var u in S.Units.ToList()) Behave(S, u);
            foreach (var u in S.Units) Move(S, u, dt);
            Separate(S);
            Combat(S, dt);
            foreach (var u in S.Units.ToList()) MoraleStep(S, u, dt);
            foreach (var u in S.Units.ToList()) Upkeep(S, u, dt);
            if ((S.TimerSupply -= dt) <= 0) { S.TimerSupply = 0.5; SupplyStep(S); }
            if ((S.TimerVis -= dt) <= 0) { S.TimerVis = 0.25; Visibility(S); }
            if ((S.TimerReport -= dt) <= 0) { S.TimerReport = DAY / 2; ReportStep(S); }
            DepotStep(S, dt);
            if (S.Phase != "play") return;
            if (S.Day > d0) NewDay(S);
            if (S.Phase != "play") return;
            CheckArmies(S);
        }

        // ---------------- Planning and snapshots ----------------
        public static List<(string Text, bool Done)> CalcItems(GameState S)
        {
            var pl = S.Planning;
            int good = S.Units.Count(u => u.Side == 0 && u.Type != "general" && !u.Fake && (Map.TileAt(u.X, u.Y) == Tile.Hills || Map.TileAt(u.X, u.Y) == Tile.Forest));
            return new List<(string, bool)>
            {
                ("Read the intelligence reports", pl.ReadIntel),
                ("Studied the enemy general's record", pl.ReadRecord),
                ("Chose an objective", pl.Objective != null),
                ("Set a fallback position", S.HasFallback),
                ("Kept a regiment in reserve", S.Units.Any(u => u.Side == 0 && u.Reserve)),
                ("Gave initial orders to 3+ regiments", pl.Ordered.Count >= 3),
                ("Placed 2+ regiments on strong ground", good >= 2),
            };
        }

        public static void StartBattle(GameState S)
        {
            int c = CalcItems(S).Count(i => i.Done);
            S.Planning.Calc = c;
            S.Sides[0].Objective = S.Planning.Objective ?? "decisive";
            S.Sides[0].MoraleBonus = c * 2;
            foreach (var u in S.Units)
            {
                if (u.Side != 0 || u.Fake) continue;
                u.Morale = 70 + c * 2 + (u.Reserve ? 8 : 0);
                u.HomeX = u.X; u.HomeY = u.Y;
                var t = Map.TileAt(u.X, u.Y);
                if (c >= 5 && (t == Tile.Hills || t == Tile.Forest) && u.Order.Type == "hold") u.Fort = 0.6;
            }
            S.Phase = "play";
            // the enemy has watched your deployment
            foreach (var v in S.Units.Where(v => v.Side == 0))
                S.AI.Beliefs[v.Id] = new Belief { Id = v.Id, X = v.X, Y = v.Y, T = 0, Type = v.Type, Str = (v.Fake ? v.MaxStr : v.Str) * (v.Campfires ? 2 : 1), Fake = v.Fake };
            foreach (var dc in S.Decoys.Where(d => d.Side == 0))
                S.AI.DecoyBeliefs[dc.Id] = new Belief { Id = dc.Id, X = dc.X, Y = dc.Y, Str = dc.Apparent };
            if (c >= 5)
                AddEvent(S, "plans", true, 2 + c * 0.5, "plans", "You made " + c + " of 7 calculations before battle. Your troops started better prepared, with higher morale and faster riders.", null, null, null, false);
            else
                AddEvent(S, "plans", false, c <= 2 ? 4 : 2, "plans", "You made only " + c + " of 7 calculations before battle, and went to war less prepared than you could have.", null, null, null, false);
            Log(S, "The campaign begins. Orders now travel by rider from your headquarters.");
            Visibility(S); SupplyStep(S);
            TakeSnapshot(S);
        }

        public static void TakeSnapshot(GameState S) => Snapshots.Add((S.Time, S.Day, S.Serialize()));

        public static GameState RestoreSnapshot(int index)
        {
            var snap = Snapshots[index];
            var S = GameState.Deserialize(snap.Data);
            Snapshots = Snapshots.Take(index + 1).ToList();
            RefreshFields(S);
            return S;
        }

        public static GameState NewMatch(int seed)
        {
            Snapshots.Clear(); SupplyPaths.Clear(); Fields.Clear(); fieldPos.Clear();
            var S = GameState.NewGame(seed, Map);
            RefreshFields(S);
            Visibility(S); SupplyStep(S);
            return S;
        }
    }
}
