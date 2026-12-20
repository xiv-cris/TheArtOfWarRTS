// Simulation rules: orders and riders, movement, combat, morale, supply,
// intelligence, cost of war and victory. Pure C#, no Godot types, so it can be
// run headless for testing.
using System;
using System.Collections.Generic;
using System.Linq;

namespace ArtOfWar
{
    public static partial class Sim
    {
        const double DAY = Data.DaySeconds;
        static readonly HashSet<string> CombatTypes = new() { "spear", "archer", "cavalry" };

        public static GameMap Map = new GameMap();
        public static Dictionary<int, float[]> Fields = new();
        static Dictionary<int, string> fieldPos = new();
        public static Dictionary<int, List<Pt>> SupplyPaths = new();   // derived, not saved
        public static bool[] VisGrid = new bool[Data.W * Data.H];
        public static List<(double T, int Day, string Data)> Snapshots = new();
        public static Action<LogLine> OnLog;
        public static Action<GameState> OnFinish;

        static double Dist(Unit a, Unit b) => GameState.Dist(a, b);
        static double Dist(Unit a, double x, double y) => GameState.Dist(a, x, y);
        static double D(double ax, double ay, double bx, double by) => GameState.Dist(ax, ay, bx, by);
        static double Clamp(double v, double a, double b) => v < a ? a : v > b ? b : v;
        static bool Fighting(Unit u) => GameState.IsFighting(u);
        static bool Real(Unit u) => GameState.IsReal(u);

        public static string PlaceName(double x, double y)
        {
            string best = ""; double bd = 1e9;
            foreach (var l in Data.Landmarks) { double d = D(l.X, l.Y, x, y); if (d < bd) { bd = d; best = l.Name; } }
            return (bd < 3 ? "at " : "near ") + best;
        }

        public static void Log(GameState S, string text, string kind = "info")
        {
            var l = new LogLine { T = S.Time, Day = S.Day, Text = text, Kind = kind };
            S.Log.Add(l); if (S.Log.Count > 150) S.Log.RemoveAt(0);
            OnLog?.Invoke(l);
        }

        public static GameEvent AddEvent(GameState S, string type, bool good, double impact, string principle, string text, string shortText = null, double? x = null, double? y = null, bool logIt = true)
        {
            var e = new GameEvent { Id = S.NextId++, T = S.Time, Day = S.Day, Type = type, Good = good, Impact = impact, Principle = principle, Text = text, Short = shortText, LogIt = logIt };
            if (x.HasValue) { e.HasPos = true; e.X = x.Value; e.Y = y.Value; }
            S.Events.Add(e);
            if (logIt) Log(S, shortText ?? text, good ? "good" : "bad");
            return e;
        }
        static int CountEv(GameState S, string type) => S.Events.Count(e => e.Type == type);

        public static Unit General(GameState S, int side) => S.Units.FirstOrDefault(u => u.Side == side && u.Type == "general" && u.Status != "broken");
        public static double SightOf(Unit u) => Data.Units[u.Type].Sight * Map.TerrainAt(u.X, u.Y).Sight;

        public static double StrNear(GameState S, int side, double x, double y, double r, int visibleTo = -1)
        {
            double s = 0;
            foreach (var v in S.Units)
            {
                if (v.Side != side || v.Status != "ok" || Dist(v, x, y) > r) continue;
                if (visibleTo >= 0 && !v.Vis[visibleTo]) continue;
                if (visibleTo < 0 && v.Fake) continue;
                s += v.Fake ? v.MaxStr : v.Str;
            }
            return s;
        }
        static Unit NearestVisibleEnemy(GameState S, Unit u, double maxD)
        {
            Unit best = null; double bd = maxD;
            foreach (var v in S.Units)
            {
                if (v.Side == u.Side || v.Status == "broken" || !v.Vis[u.Side]) continue;
                double d = Dist(u, v); if (d < bd) { bd = d; best = v; }
            }
            return best;
        }
        static Pt RetreatPoint(GameState S, Unit u)
        {
            if (u.Side == 0 && S.HasFallback) return new Pt(S.FallbackX, S.FallbackY);
            Depot best = null; double bd = 1e9;
            foreach (var d in S.Depots) { if (d.Side != u.Side) continue; double dd = Dist(u, d.X, d.Y); if (dd < bd) { bd = dd; best = d; } }
            return best != null ? new Pt(best.X, best.Y) : new Pt(u.HomeX, u.HomeY);
        }

        public static void RefreshFields(GameState S)
        {
            foreach (var d in S.Depots)
            {
                string key = d.X + "," + d.Y;
                if (!Fields.ContainsKey(d.Id) || fieldPos[d.Id] != key) { Fields[d.Id] = Map.DistanceField(d.X, d.Y); fieldPos[d.Id] = key; }
            }
        }

        // ---------------- Orders ----------------
        public static int IssueOrder(GameState S, int side, IEnumerable<int> ids, Order order)
        {
            var gen = General(S, side);
            Pt origin = gen != null ? new Pt(gen.X, gen.Y) : (side == 0 ? Map.PlayerBase : Map.Capital);
            int sent = 0;
            foreach (var id in ids.ToList())
            {
                var u = S.UnitById(id);
                if (u == null || u.Side != side || u.Status == "broken" || u.Fake) continue;
                var o = order.Clone();
                if (S.Phase == "plan" || u.Type == "general" || Dist(u, origin.X, origin.Y) < 2.2) { ApplyOrder(S, u, o); continue; }
                if (!o.Append) S.Messengers.RemoveAll(m => m.UnitId == id && m.Side == side);
                double spd = 3.2;
                if (side == 0) { if (S.Time < S.OrderSlowUntil) spd *= 0.6; if (S.Planning.Calc >= 5) spd *= 1.2; }
                S.Messengers.Add(new Messenger { Id = S.NextId++, Side = side, X = origin.X, Y = origin.Y, UnitId = id, Order = o, Speed = spd, SentAt = S.Time });
                sent++;
            }
            return sent;
        }

        // Several regiments, each with its own chain of orders, sent in one go. One rider carries a regiment's whole chain.
        public static int IssueChains(GameState S, int side, Dictionary<int, List<Order>> chains)
        {
            int n = 0;
            foreach (var (id, chain) in chains)
            {
                var u = S.UnitById(id);
                if (u == null || u.Side != side || u.Status == "broken" || u.Fake || chain.Count == 0) continue;
                var rest = chain.Skip(1).Select(o => o.Clone()).ToList();
                if (IssueOrder(S, side, new[] { id }, chain[0]) > 0) S.Messengers[^1].Rest = rest;
                else AddRest(u, rest);
                n++;
            }
            return n;
        }
        static void AddRest(Unit u, List<Order> rest)
        {
            if (u.Status == "routing") u.PendingRest = rest; else u.Queue.AddRange(rest);
        }

        public static void ApplyOrder(GameState S, Unit u, Order o)
        {
            if (u.Status == "routing") { u.PendingOrder = o; u.PendingRest = null; return; }
            if (o.Append && u.Order != null && u.Order.Type != "hold") { u.Queue.Add(o); return; }
            if (!o.FromQueue) u.Queue = new List<Order>();
            if (o.TargetId != 0) { var tg = S.UnitById(o.TargetId); if (tg != null) { o.X = tg.X; o.Y = tg.Y; } }
            o.Sx = u.X; o.Sy = u.Y; o.Phase = "go"; o.T0 = S.Time;
            bool stay = o.Type == "hold" && Dist(u, o.X, o.Y) < 0.7;
            u.Order = o; u.Hidden = false; u.Feigning = o.Type == "feint"; u.Pursuing = o.Pursue;
            if (!stay) u.Fort = 0;
            u.Path = null;
        }

        static void UpdateMessengers(GameState S, double dt)
        {
            var keep = new List<Messenger>();
            foreach (var m in S.Messengers)
            {
                var u = S.UnitById(m.UnitId);
                if (u == null || u.Status == "broken") continue;
                double dx = u.X - m.X, dy = u.Y - m.Y, d = Math.Sqrt(dx * dx + dy * dy), step = m.Speed * dt;
                if (d <= step + 0.4) { ApplyOrder(S, u, m.Order); AddRest(u, m.Rest); continue; }
                m.X += dx / d * step; m.Y += dy / d * step;
                bool captured = false;
                foreach (var e in S.Units)
                {
                    if (e.Side == m.Side || !Fighting(e) || e.Type == "general") continue;
                    if (Dist(e, m.X, m.Y) < 1.5 && !m.Checked.Contains(e.Id))
                    {
                        m.Checked.Add(e.Id);
                        if (S.Rand() < 0.35) { MessengerCaptured(S, m, u, e); captured = true; break; }
                    }
                }
                if (!captured) keep.Add(m);
            }
            S.Messengers = keep;
        }

        static void MessengerCaptured(GameState S, Messenger m, Unit u, Unit captor)
        {
            string where = PlaceName(m.X, m.Y), what = Data.Orders[m.Order.Type].Label.ToLower();
            if (m.Side == 0)
            {
                S.AI.Leaked.Add(new Leak { UnitId = u.Id, Order = m.Order, T = S.Time, Str = u.Str });
                string text = "Your rider carrying \"" + what + "\" orders to the " + u.Name + " was captured " + where + ". The enemy read your plan.";
                string sh = "A rider carrying orders to the " + u.Name + " has gone missing " + where + ".";
                if (CountEv(S, "messenger_captured") < 2) AddEvent(S, "messenger_captured", false, 3, "spies", text, sh, m.X, m.Y);
                else Log(S, sh, "bad");
            }
            else
            {
                string tgt = PlaceName(m.Order.X, m.Order.Y);
                S.AddReport("Intercept", 5, "Captured enemy rider: the " + u.Name + " is ordered to " + what + " " + tgt + ".", true, m.Order.X, m.Order.Y, u.Str);
                string text = "Your " + captor.Name + " caught an enemy rider " + where + " and learned his orders: " + what + " " + tgt + ".";
                if (CountEv(S, "messenger_intercepted") < 2) AddEvent(S, "messenger_intercepted", true, 3, "spies", text, null, m.X, m.Y);
                else Log(S, text, "good");
            }
        }

        // ---------------- Behaviour ----------------
        static bool Arrived(Unit u, double x, double y) => Dist(u, x, y) < 0.6;
        static void SetGoal(Unit u, double x, double y) { u.Goal = new Pt(x, y); u.HasGoal = true; }

        static void ToHold(GameState S, Unit u, double x, double y)
        {
            u.Order = new Order { Type = "hold", X = x, Y = y, Sx = x, Sy = y, Phase = "go", T0 = S.Time };
            u.Feigning = false; u.Pursuing = false; u.Path = null; u.Queue = new List<Order>();
        }
        // order finished: take the next queued waypoint order, or hold here
        static void Done(GameState S, Unit u, double x, double y)
        {
            if (u.Queue.Count > 0)
            {
                var q = u.Queue[0]; u.Queue.RemoveAt(0); q.FromQueue = true; q.Append = false;
                var rest = u.Queue; ApplyOrder(S, u, q); u.Queue = rest;
                return;
            }
            ToHold(S, u, x, y);
        }

        static void Behave(GameState S, Unit u)
        {
            u.HasGoal = false;
            if (u.Fake || u.Status == "broken") return;
            u.WantFight = true;
            if (u.Status == "routing") { var rp = RetreatPoint(S, u); SetGoal(u, rp.X, rp.Y); u.WantFight = false; return; }
            var o = u.Order; Unit near;
            switch (o.Type)
            {
                case "hold":
                    if (u.Queue.Count > 0 && Arrived(u, o.X, o.Y)) { Done(S, u, o.X, o.Y); break; }   // a hold with orders after it is a waypoint
                    if (!Arrived(u, o.X, o.Y)) SetGoal(u, o.X, o.Y);
                    // zone of control: step out to meet enemies that come close to the held ground
                    if (!u.Engaged && u.Type != "archer" && u.Type != "general" && u.Type != "scout")
                    {
                        Unit intr = null; double idist = 3.2;
                        foreach (var v in S.Units)
                        {
                            if (v.Side == u.Side || v.Status != "ok" || !v.Vis[u.Side]) continue;
                            double d = Dist(u, v);
                            if (d < idist && Dist(v, o.X, o.Y) < 3) { idist = d; intr = v; }
                        }
                        if (intr != null) SetGoal(u, intr.X, intr.Y);
                    }
                    if (u.Trait == "cautious" && u.Engaged && u.Type != "general")
                    {
                        double foe = StrNear(S, 1 - u.Side, u.X, u.Y, 3), mine = StrNear(S, u.Side, u.X, u.Y, 3);
                        if (foe > mine * 2.2)
                        {
                            var rp = RetreatPoint(S, u);
                            if (u.Side == 0) Log(S, "Your " + u.Name + " (cautious) falls back, badly outnumbered.");
                            ApplyOrder(S, u, new Order { Type = "move", X = rp.X, Y = rp.Y });
                        }
                    }
                    break;
                case "move":
                    SetGoal(u, o.X, o.Y);
                    near = NearestVisibleEnemy(S, u, 3);
                    if (near != null && o.Phase == "go" && near.Status == "ok")
                    {
                        o.Phase = "contact";
                        double foeStr = near.Fake ? near.MaxStr : near.Str;
                        if (u.Trait == "bold" || (u.Trait == "ambitious" && foeStr < u.Str))
                        {
                            if (u.Type != "scout" && u.Type != "general")
                            {
                                ApplyOrder(S, u, new Order { Type = "attack", TargetId = near.Id, X = near.X, Y = near.Y, Forced = o.Forced });
                                if (u.Side == 0) Log(S, "Your " + u.Name + " (" + u.Trait + ") meets the enemy and attacks.");
                            }
                        }
                        else if (u.Trait == "cautious")
                        {
                            ToHold(S, u, u.X, u.Y);
                            if (u.Side == 0) Log(S, "Your " + u.Name + " (cautious) halts on contact and holds.");
                        }
                    }
                    if (u.Order == o && Arrived(u, o.X, o.Y)) Done(S, u, o.X, o.Y);
                    break;
                case "attack":
                    {
                        var tg = o.TargetId != 0 ? S.UnitById(o.TargetId) : null;
                        if (tg != null && tg.Status != "broken" && tg.Vis[u.Side]) { o.X = tg.X; o.Y = tg.Y; SetGoal(u, tg.X, tg.Y); }
                        else
                        {
                            SetGoal(u, o.X, o.Y);
                            if (Arrived(u, o.X, o.Y) || (tg != null && tg.Status == "broken"))
                            {
                                near = NearestVisibleEnemy(S, u, 5);
                                if (near != null && near.Status == "ok") { o.TargetId = near.Id; o.X = near.X; o.Y = near.Y; }
                                else Done(S, u, u.X, u.Y);
                            }
                        }
                        break;
                    }
                case "probe":
                    if (o.Phase == "go")
                    {
                        SetGoal(u, o.X, o.Y);
                        if (u.Engaged) { o.Phase = "fight"; o.T0 = S.Time; ProbeReveal(S, u); }
                        else if (Arrived(u, o.X, o.Y)) { ProbeReveal(S, u); o.Phase = "back"; }
                    }
                    else if (o.Phase == "fight")
                    {
                        if (S.Time - o.T0 > 8 || u.Morale < 45) o.Phase = "back";
                    }
                    else
                    {
                        SetGoal(u, o.Sx, o.Sy); u.WantFight = false;
                        if (Arrived(u, o.Sx, o.Sy)) Done(S, u, o.Sx, o.Sy);
                    }
                    break;
                case "feint":
                    SetGoal(u, o.X, o.Y); u.WantFight = false;
                    if (Arrived(u, o.X, o.Y)) { Done(S, u, o.X, o.Y); u.Morale = Math.Max(0, u.Morale - 3); }
                    break;
                case "ambush":
                    {
                        if (!Arrived(u, o.X, o.Y)) { SetGoal(u, o.X, o.Y); u.Hidden = false; break; }
                        u.Hidden = Map.TileAt(u.X, u.Y) == Tile.Forest;
                        Unit prey = null; double pd = 2.7;
                        foreach (var v in S.Units)
                        {
                            if (v.Side == u.Side || v.Fake || v.Status == "broken") continue;
                            double d = Dist(u, v); if (d < pd) { pd = d; prey = v; }
                        }
                        if (prey != null) SpringAmbush(S, u, prey);
                        break;
                    }
                case "raid":
                    if (o.Phase == "back")
                    {
                        SetGoal(u, o.Sx, o.Sy); u.WantFight = false;
                        if (Arrived(u, o.Sx, o.Sy)) Done(S, u, o.Sx, o.Sy);
                        break;
                    }
                    if (!Arrived(u, o.X, o.Y)) SetGoal(u, o.X, o.Y);
                    if (u.Trait != "bold")
                    {
                        double threat = 0;
                        foreach (var v in S.Units)
                            if (v.Side != u.Side && v.Status == "ok" && v.Vis[u.Side] && Dist(u, v) < 4.5) threat += v.Fake ? v.MaxStr : v.Str;
                        if (threat > u.Str * 1.3)
                        {
                            o.Phase = "back";
                            if (u.Side == 0) Log(S, "Your " + u.Name + " breaks off the raid before a stronger force.");
                        }
                    }
                    break;
            }
        }

        static void SpringAmbush(GameState S, Unit u, Unit prey)
        {
            u.Hidden = false; u.SurpriseT = 6;
            ApplyOrder(S, u, new Order { Type = "attack", TargetId = prey.Id, X = prey.X, Y = prey.Y });
            prey.Morale = Math.Max(0, prey.Morale - 15);
            if (u.Side == 0)
            {
                bool baited = prey.Pursuing;
                AddEvent(S, "ambush", true, baited ? 6 : 5, baited ? "bait" : "energy",
                    "Your " + u.Name + " sprang an ambush " + PlaceName(u.X, u.Y) + " on the enemy " + prey.Name + (baited ? ", which was chasing what it took for a fleeing enemy." : "."), null, u.X, u.Y);
                if (baited && S.AI.Fault == "reckless") S.AI.Exploited.Add("reckless");
            }
            else
            {
                AddEvent(S, "ambushed", false, 4, "march", "Your " + prey.Name + " marched into an enemy ambush " + PlaceName(u.X, u.Y) + ".", null, u.X, u.Y);
            }
        }

        static void ProbeReveal(GameState S, Unit u)
        {
            if (u.Side != 0) return;
            int fakes = 0, seen = 0;
            foreach (var v in S.Units.ToList())
            {
                if (v.Side == 0 || v.Status == "broken" || Dist(u, v) > 5.5) continue;
                if (v.Fake) { ExposeFake(S, v); fakes++; continue; }
                seen++;
                S.Ghosts[v.Id] = new Ghost { X = v.X, Y = v.Y, T = S.Time, Type = v.Type, Apparent = v.Str, Status = v.Status, Probed = true };
            }
            foreach (var r in S.Reports) if (r.Verified == null && r.HasPos && Dist(u, r.X, r.Y) < 6) VerifyReport(S, r);
            if (S.Once("probe_" + Math.Round(u.X / 6) + "_" + Math.Round(u.Y / 6)))
                AddEvent(S, "probe", true, fakes > 0 ? 4 : 2, "probe",
                    "Your " + u.Name + " probed " + PlaceName(u.X, u.Y) + " and forced the enemy to show himself: " + seen + " real regiment" + (seen == 1 ? "" : "s") + (fakes > 0 ? ", and " + fakes + " made of straw." : "."), null, u.X, u.Y);
        }

        static void ExposeFake(GameState S, Unit v)
        {
            v.Exposed = true; v.Status = "broken";
            if (v.Side == 1)
            {
                S.Ghosts.Remove(v.Id);
                Log(S, "The \"" + v.Name + "\" " + PlaceName(v.X, v.Y) + " was straw men and banners. A dummy regiment.", "good");
                if (S.Once("fake_exposed"))
                    AddEvent(S, "fake_exposed", true, 3, "deception", "You found that the enemy regiment " + PlaceName(v.X, v.Y) + " was a dummy. His real strength was smaller than it looked.", null, v.X, v.Y, false);
            }
            else
            {
                S.AI.Beliefs.Remove(v.Id);
                Log(S, "The enemy discovered your straw-men regiment " + PlaceName(v.X, v.Y) + ".", "bad");
            }
        }

        // ---------------- Movement ----------------
        public static double SpeedOf(Unit u)
        {
            var ut = Data.Units[u.Type]; var tile = Map.TileAt(u.X, u.Y); var tr = Data.Terrain[(int)tile];
            double m = Math.Max(tr.Move, 0.35);
            if (u.Status == "routing") return ut.Speed * Math.Max(m, 0.5) * 1.15;
            double s = ut.Speed * m;
            if (u.Type == "cavalry" && (tile == Tile.Forest || tile == Tile.Marsh)) s *= 0.7;
            if (u.Order.Forced) s *= 1.5;
            if (u.Fatigue > 80) s *= 0.7;
            if (u.Feigning) s *= 1.1;
            return s;
        }

        static void Move(GameState S, Unit u, double dt)
        {
            u.Moving = false;
            if (u.Fake || u.Status == "broken" || !u.HasGoal) return;
            if (u.Engaged && u.WantFight && u.Status == "ok") return;
            var g = u.Goal;
            if (u.Path == null || !u.HasPathGoal || Pt.Dist(u.PathGoal, g) > 1.0 || (S.Time - u.PathT > 4 && Dist(u, g.X, g.Y) > 1.5))
            {
                u.Path = Map.FindPath(u.X, u.Y, g.X, g.Y, u.Type == "cavalry" ? 0.7 : 1) ?? new List<Pt> { g };
                u.PathIdx = 0; u.PathGoal = g; u.HasPathGoal = true; u.PathT = S.Time;
            }
            double step = SpeedOf(u) * dt;
            while (step > 0 && u.PathIdx < u.Path.Count)
            {
                var p = u.Path[u.PathIdx]; double dx = p.X - u.X, dy = p.Y - u.Y, d = Math.Sqrt(dx * dx + dy * dy);
                if (d < 1e-4) { u.PathIdx++; continue; }
                if (d <= step) { u.X = p.X; u.Y = p.Y; step -= d; u.PathIdx++; }
                else { u.X += dx / d * step; u.Y += dy / d * step; step = 0; }
                u.Facing = Math.Atan2(dy, dx);
                u.Moving = true;
            }
        }

        static void Separate(GameState S)
        {
            var us = S.Units;
            for (int i = 0; i < us.Count; i++)
            {
                var a = us[i]; if (a.Status == "broken") continue;
                for (int j = i + 1; j < us.Count; j++)
                {
                    var b = us[j]; if (b.Status == "broken") continue;
                    if (a.Fake != b.Fake && a.Side == b.Side) continue;
                    double min = a.Side == b.Side ? 0.8 : 0.95;
                    double dx = b.X - a.X, dy = b.Y - a.Y, d = Math.Sqrt(dx * dx + dy * dy);
                    if (d < min && d > 1e-4)
                    {
                        double push = (min - d) / 2, nx = dx / d, ny = dy / d;
                        if (!a.Fake) { a.X -= nx * push; a.Y -= ny * push; }
                        if (!b.Fake) { b.X += nx * push; b.Y += ny * push; }
                    }
                    else if (d <= 1e-4) a.X += 0.05;
                }
            }
            foreach (var u in us) if (u.Status != "broken" && !Map.Passable(u.X, u.Y)) { u.X = u.Px; u.Y = u.Py; }
        }

        // ---------------- Combat ----------------
        static double AtkPower(GameState S, Unit u)
        {
            var ut = Data.Units[u.Type];
            double f = 0.0042 * u.Str;
            f *= 0.55 + 0.45 * u.Morale / 100;
            if (u.Fatigue > 60) f *= 1 - (u.Fatigue - 60) / 110;
            if (u.Food < 15) f *= 0.7;
            if (u.ChargeT > 0) f *= (ut.Charge > 0 ? ut.Charge : 1) * (S.Sides[u.Side].Objective == "decisive" ? 1.2 : 1);
            if (u.SurpriseT > 0) f *= 2;
            if (u.Surrounded == 2) f *= 1.3;
            var tile = Map.TileAt(u.X, u.Y);
            if (u.Type == "cavalry" && (tile == Tile.Forest || tile == Tile.Marsh)) f *= 0.6;
            return f;
        }
        static double DefPower(Unit v, Unit a)
        {
            var ut = Data.Units[v.Type]; var vt = Map.TileAt(v.X, v.Y);
            double d = ut.Def * Data.Terrain[(int)vt].Def * (1 + 0.5 * v.Fort);
            if (Map.TileAt(a.X, a.Y) == Tile.Hills && vt != Tile.Hills) d *= 0.87;
            if (v.Flanked) d /= 1.5;
            if (v.Status == "routing") d /= 2;
            return d;
        }
        static double NormAng(double a) { while (a > Math.PI) a -= 2 * Math.PI; while (a < -Math.PI) a += 2 * Math.PI; return a; }

        static void Combat(GameState S, double dt)
        {
            var us = S.Units;
            foreach (var x in us) { x.Contacts.Clear(); x.Engaged = false; x.Flanked = false; }
            for (int i = 0; i < us.Count; i++)
            {
                var u = us[i]; if (u.Status == "broken") continue;
                for (int j = i + 1; j < us.Count; j++)
                {
                    var v = us[j]; if (v.Status == "broken" || v.Side == u.Side) continue;
                    if (Dist(u, v) > 1.15) continue;
                    if (u.Fake || v.Fake)
                    {
                        var fk = u.Fake ? u : v; var real = u.Fake ? v : u;
                        if (!real.Fake) ExposeFake(S, fk);
                        continue;
                    }
                    u.Contacts.Add(v.Id); v.Contacts.Add(u.Id);
                }
            }
            foreach (var x in us)
            {
                if (x.Status != "ok" || x.Fake) continue;
                var foes = x.Contacts.Select(S.UnitById).Where(f => f != null && f.Status == "ok").ToList();
                x.Engaged = foes.Count > 0;
                if (foes.Count > 0)
                {
                    if (!x.WasEngaged) x.Facing = Math.Atan2(foes[0].Y - x.Y, foes[0].X - x.X);
                    var angs = foes.Select(f => Math.Atan2(f.Y - x.Y, f.X - x.X)).ToList();
                    for (int a = 0; a < angs.Count; a++)
                    {
                        if (Math.Abs(NormAng(angs[a] - x.Facing)) > 2.0) x.Flanked = true;
                        for (int b = a + 1; b < angs.Count; b++) if (Math.Abs(NormAng(angs[a] - angs[b])) > 1.75) x.Flanked = true;
                    }
                }
                if (x.Engaged && !x.WasEngaged && x.Type == "cavalry" && x.WasMoving)
                {
                    x.ChargeT = 3;
                    foreach (var f in foes) f.Morale = Math.Max(0, f.Morale - 6);
                }
            }
            var hits = new List<(Unit, Unit, double)>();
            foreach (var x in us)
            {
                if (x.Status != "ok" || x.Fake) continue;
                if (x.Feigning || (x.Order.Phase == "back" && (x.Order.Type == "probe" || x.Order.Type == "raid"))) continue;
                var targets = x.Contacts.Select(S.UnitById).Where(t => t != null).ToList();
                var ut = Data.Units[x.Type];
                if (targets.Count > 0)
                {
                    double p = AtkPower(S, x) * ut.Atk / targets.Count;
                    foreach (var t in targets) hits.Add((x, t, p / DefPower(t, x) * dt));
                }
                else if (ut.Range > 0)
                {
                    Unit best = null; double bd = ut.Range;
                    foreach (var t in us)
                    {
                        if (t.Side == x.Side || t.Fake || t.Status == "broken" || !t.Vis[x.Side]) continue;
                        double d = Dist(x, t); if (d < bd) { bd = d; best = t; }
                    }
                    if (best != null)
                    {
                        double rp = AtkPower(S, x) * ut.Ranged * (Map.TileAt(best.X, best.Y) == Tile.Forest ? 0.6 : 1);
                        hits.Add((x, best, rp / DefPower(best, x) * dt));
                        x.Firing = best.Id;
                    }
                    else x.Firing = 0;
                }
            }
            foreach (var (a, t, c) in hits) ApplyHit(S, a, t, c);
            foreach (var x in us) { x.WasEngaged = x.Engaged; x.WasMoving = x.Moving; }
        }

        static void ApplyHit(GameState S, Unit a, Unit v, double cas)
        {
            if (cas <= 0 || v.Status == "broken") return;
            cas = Math.Min(cas, v.Str);
            v.Str -= cas; a.Kills += cas;
            S.Sides[v.Side].Cas += cas; S.DayCas[v.Side] += cas;
            S.CombatDays.Add(S.Day);
            v.LastCombat = S.Time; a.LastCombat = S.Time; v.LastHitBy = a.Id;
            double deep = DeepGround(v) ? 0.7 : 1;
            v.Morale -= cas / v.MaxStr * 230 * deep;
            if (v.Status == "routing") v.Morale -= cas / v.MaxStr * 100;
            v.Hidden = false;
            if (Map.TileAt(v.X, v.Y) == Tile.Bridge)
            {
                string key = "bridgecas_" + v.Side;
                S.Flags[key] = (S.Flags.TryGetValue(key, out var cur) ? cur : 0) + cas;
                if (S.Flags[key] > 120 && S.Once("bridge_ev_" + v.Side))
                {
                    if (v.Side == 1) AddEvent(S, "river", true, 4, "river", "The enemy " + v.Name + " was caught crowded on the bridge and cut up before it could form.", null, v.X, v.Y);
                    else AddEvent(S, "river", false, 4, "river", "Your " + v.Name + " was caught on the narrow bridge and cut up before it could form.", null, v.X, v.Y);
                }
            }
        }

        static bool DeepGround(Unit u) => (u.Side == 0 ? u.X > 32 : u.X < 29) && u.SupplyLen > 30;

        static void Encirclement(GameState S, Unit u)
        {
            var sectors = new int[8]; int enemySec = 0; bool any = false;
            foreach (var v in S.Units)
            {
                if (v.Side == u.Side || !Fighting(v) || Dist(u, v) > 3.2) continue;
                any = true;
                double a = Math.Atan2(v.Y - u.Y, v.X - u.X);
                int k = (((int)Math.Round(a / (Math.PI / 4)) % 8) + 8) % 8;
                if (sectors[k] == 0) { sectors[k] = 2; enemySec++; }
            }
            if (!any) { u.Surrounded = 0; return; }
            for (int k = 0; k < 8; k++)
            {
                if (sectors[k] != 0) continue;
                double a = k * Math.PI / 4;
                if (!Map.Passable(u.X + Math.Cos(a) * 1.5, u.Y + Math.Sin(a) * 1.5)) sectors[k] = 1;
            }
            int blocked = sectors.Count(s => s > 0);
            int prev = u.Surrounded;
            u.Surrounded = (blocked >= 7 && enemySec >= 3) ? 2 : (blocked >= 5 && enemySec >= 2) ? 1 : 0;
            if (u.Surrounded == 2 && prev != 2 && u.Engaged && S.Once("surr_" + u.Id))
            {
                if (u.Side == 1) AddEvent(S, "surrounded", false, 4, "outlet", "You closed every way out around the enemy " + u.Name + ". With nowhere to run, it fought like cornered men instead of breaking.", null, u.X, u.Y);
                else AddEvent(S, "desperate", true, 2, "situations", "Your " + u.Name + ", trapped with no way out, fought with the fury of desperate men.", null, u.X, u.Y);
            }
        }

        // ---------------- Morale and routing ----------------
        static void MoraleStep(GameState S, Unit u, double dt)
        {
            if (u.Fake || u.Status == "broken") return;
            var gen = General(S, u.Side); bool nearGen = gen != null && gen != u && Dist(gen, u) < 5;
            double bonus = S.Sides[u.Side].MoraleBonus;
            if (u.Status == "ok")
            {
                Encirclement(S, u);
                if (!u.Engaged && S.Time - u.LastCombat > 3)
                {
                    double rec = 0;
                    if (u.Supplied && u.Food > 30) rec = 0.12 + (nearGen ? 0.06 : 0) + (nearGen && u.Trait == "loyal" ? 0.06 : 0);
                    double cap = 80 + bonus;
                    if (u.Morale < cap) u.Morale = Math.Min(cap, u.Morale + rec * dt);
                }
                if (u.Food < 30) u.Morale -= 0.12 * dt;
                if (u.Food <= 0) u.Morale -= 0.25 * dt;
                if (u.Fatigue > 70) u.Morale -= 0.1 * dt;
                if (u.Flanked) u.Morale -= 1.0 * dt;
                if (u.Surrounded == 2) u.Morale = Math.Min(95, u.Morale + 0.6 * dt);
                double thr = u.Trait == "bold" ? 18 : u.Trait == "cautious" ? 32 : 25;
                if (u.Surrounded == 1) thr += 15;
                if (u.Surrounded == 2) thr = 3;
                u.Morale = Clamp(u.Morale, 0, 100);
                if (u.Str < u.MaxStr * 0.08) { BreakUnit(S, u); return; }
                if (u.Type != "general" && u.Morale < thr) Rout(S, u);
                else if (u.Type == "general" && u.Morale < 15) Rout(S, u);
            }
            else if (u.Status == "routing")
            {
                bool close = S.Units.Any(v => v.Side != u.Side && Fighting(v) && Dist(u, v) < 5);
                var rp = RetreatPoint(S, u);
                if (!close) u.Morale += 0.35 * dt * (Dist(u, rp.X, rp.Y) < 3 ? 2 : 1);
                u.Morale = Clamp(u.Morale, 0, 100);
                if (u.Str < u.MaxStr * 0.15 || (u.Morale <= 0 && u.Str < u.MaxStr * 0.3)) { BreakUnit(S, u); return; }
                if (u.Morale >= 45 && !close) Rally(S, u);
            }
        }

        static string RoutCause(GameState S, Unit u)
        {
            var attacker = u.LastHitBy != 0 ? S.UnitById(u.LastHitBy) : null;
            if (u.Food < 30) return "maneuvering";
            if (u.Surrounded == 1) return "outlet";
            if (u.Fatigue > 80) return "maneuvering";
            if (Map.TileAt(u.X, u.Y) == Tile.Bridge) return "river";
            if (attacker != null && Map.TileAt(attacker.X, attacker.Y) == Tile.Hills && Map.TileAt(u.X, u.Y) != Tile.Hills) return "terrain";
            if (u.Flanked) return "energy";
            return u.Side == 1 ? "energy" : "dispositions";
        }
        static readonly Dictionary<string, string> CauseText = new()
        {
            ["maneuvering"] = "hungry and worn out", ["outlet"] = "with an escape route open behind it", ["river"] = "caught on the bridge",
            ["terrain"] = "attacking uphill", ["energy"] = "struck from more than one side", ["dispositions"] = "in a fight it could not win"
        };

        static void Rout(GameState S, Unit u)
        {
            string cause = RoutCause(S, u);
            u.Status = "routing"; u.RoutedAt = S.Time; u.Feigning = false; u.Hidden = false; u.Pursuing = false; u.Path = null; u.Fort = 0;
            S.DayRouts[u.Side]++;
            foreach (var v in S.Units) if (v != u && v.Side == u.Side && v.Status == "ok" && !v.Fake && Dist(v, u) < 4) v.Morale -= 8;
            string evType = u.Side == 1 ? "rout" : "own_rout";
            int recent = S.Events.Count(e => e.Type == evType && S.Time - e.T < DAY);
            string why = CauseText[cause];
            if (u.Side == 1)
            {
                AddEvent(S, "rout", true, 3 + recent * 1.5, cause == "dispositions" ? "energy" : cause,
                    "The enemy " + u.Name + " broke and ran " + PlaceName(u.X, u.Y) + ", " + why + (recent > 0 ? ", and the panic spread." : "."),
                    "The enemy " + u.Name + " breaks and runs!", u.X, u.Y);
                if (u.Contacts.Count > 0 && S.Rand() < 0.6) PrisonerReport(S);
                if (u.Surrounded == 1 && S.Once("outlet_" + u.Id))
                    AddEvent(S, "outlet", true, 3, "outlet", "You left the enemy " + u.Name + " one way out. It took the escape and broke instead of fighting to the end.", null, u.X, u.Y, false);
            }
            else
            {
                AddEvent(S, "own_rout", false, 3 + recent * 1.5, cause, "Your " + u.Name + " broke and ran " + PlaceName(u.X, u.Y) + ", " + why + ".",
                    "Your " + u.Name + " breaks and runs!", u.X, u.Y);
            }
        }

        static void Rally(GameState S, Unit u)
        {
            u.Status = "ok";
            ToHold(S, u, u.X, u.Y);
            Log(S, (u.Side == 0 ? "Your " : "Enemy ") + u.Name + " has rallied.", u.Side == 0 ? "good" : "info");
            if (u.PendingOrder != null) { var o = u.PendingOrder; u.PendingOrder = null; var rest = u.PendingRest; u.PendingRest = null; ApplyOrder(S, u, o); if (rest != null) u.Queue.AddRange(rest); }
        }

        static void BreakUnit(GameState S, Unit u)
        {
            if (u.Status == "broken") return;
            u.Status = "broken"; u.Dispersed = (int)Math.Round(u.Str);
            Log(S, (u.Side == 0 ? "Your " : "The enemy ") + u.Name + " has scattered and is gone from the field.", u.Side == 0 ? "bad" : "good");
        }

        static void PrisonerReport(GameState S)
        {
            var enemies = S.Units.Where(v => v.Side == 1 && Real(v)).ToList();
            double avgFood = enemies.Count > 0 ? enemies.Average(v => v.Food) : 100;
            if (S.Rand() < 0.5)
                S.AddReport("Prisoner", 3, avgFood < 50 ? "Prisoners say rations are short and the men grumble." : "Prisoners say their granaries are full and the men eat well.", true);
            else
            {
                bool trueHint = S.Rand() < 0.7;
                string f = trueHint ? S.AI.Fault : S.Pick(Data.FaultKeys.Where(k => k != S.AI.Fault).ToList());
                S.AddReport("Prisoner", 3, Data.Faults[f].Prisoner, trueHint, null, null, 0, f);
            }
        }

        // ---------------- Upkeep ----------------
        static void Upkeep(GameState S, Unit u, double dt)
        {
            if (u.Fake || u.Status == "broken") return;
            var side = S.Sides[u.Side];
            u.Food -= 10 / DAY * dt;
            if (u.Supplied)
            {
                var dep = S.DepotById(u.SupplyDepot);
                if (dep != null && (dep.Kind == "home" || dep.Stock > 0))
                {
                    double gain = 25 * u.SupplyEff / DAY * dt;
                    if (u.Food < 100) { u.Food += gain; if (dep.Kind != "home") dep.Stock -= gain; }
                }
            }
            u.Food = Clamp(u.Food, 0, 100);
            double loss = 0;
            if (u.Food <= 0) loss += u.MaxStr * 0.02 / DAY * dt;
            if (side.Desert) loss += u.MaxStr * 0.015 / DAY * dt;
            if (loss > 0) { u.Str -= loss; side.Deserted += loss; }
            if (u.Moving && u.Status == "ok") u.Fatigue += (u.Order.Forced ? 14 : 3) / DAY * dt;
            else if (u.Engaged) u.Fatigue += 15 / DAY * dt;
            else u.Fatigue -= 20 / DAY * dt;
            u.Fatigue = Clamp(u.Fatigue, 0, 100);
            if (u.Fatigue > 90 && u.Engaged && u.Side == 0 && S.Once("tired_" + u.Id))
                AddEvent(S, "exhausted", false, 3, "maneuvering", "Your " + u.Name + " reached the fight exhausted from forced marching.", null, u.X, u.Y);
            if (u.Order.Type == "hold" && !u.Moving && !u.Engaged && u.Status == "ok") u.Fort = Math.Min(1, u.Fort + dt / (DAY * 1.5));
            if (u.ChargeT > 0) u.ChargeT -= dt;
            if (u.SurpriseT > 0) u.SurpriseT -= dt;
        }
    }
}
