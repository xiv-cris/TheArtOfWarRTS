// Shared UI state and player actions, used by the map view and the HUD.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;

namespace ArtOfWar
{
    public static class G
    {
        public const float TILE = 24f;
        public static GameState S;
        public static List<int> Selected = new();
        public static string Mode;             // order key, or fallback/depot/decoy/dummy
        public static string ModeLabel = "";
        public static bool Paused = true, Forced, ShowReports = true;
        public static int Speed = 1;
        public static string Tab = "orders", PlanTab = "factors";
        public static double PlanTimer = 240;
        public static int HoverReport = -1;
        public static string Guessed;
        public static bool OverlayOpen;
        public static Action<string, string> PushLog;    // text, kind
        public static Action Dirty;                      // ask HUD to refresh now
        public static Action<double, double> CenterOn;
        public static Action ShowDebrief;

        public static double Day => Data.DaySeconds;

        public static void NewMatch(int seed = 0)
        {
            if (seed == 0) seed = (int)(Time.GetTicksUsec() & 0x7fffffff) | 1;
            S = Sim.NewMatch(seed);
            Draft = false; Drafts.Clear(); Selected.Clear(); Mode = null; PlanTimer = 240; PlanTab = "factors"; Tab = "orders";
            Paused = true; Speed = 1; Guessed = null; Forced = false; S.NewReports = 0;
            Dirty?.Invoke();
        }

        public static List<Unit> SelUnits() =>
            Selected.Select(id => S.UnitById(id)).Where(u => u != null && u.Status != "broken" && !u.Fake).ToList();

        public static void SetSpeed(int sp)
        {
            if (sp == 0) Paused = !Paused; else { Speed = sp; Paused = false; }
            Dirty?.Invoke();
        }

        static readonly Dictionary<string, string> ModeLabels = new()
        {
            ["fallback"] = "Click to set the fallback position", ["depot"] = "Click where to build a forward depot (150)",
            ["decoy"] = "Click where to set a decoy camp (100)", ["dummy"] = "Click where to raise a straw regiment (60)"
        };
        public static void StartMode(string m)
        {
            Mode = m;
            ModeLabel = ModeLabels.TryGetValue(m, out var l) ? l : Data.Orders[m].Label + ": click a target (right-click to cancel)";
            Dirty?.Invoke();
        }

        public static void ModeClick(double x, double y, bool keep, Unit foe)
        {
            string m = Mode, err = null;
            if (!keep) Mode = null;
            if (m == "fallback")
            {
                S.HasFallback = true; S.FallbackX = x; S.FallbackY = y;
                Sim.Log(S, "Fallback position set " + Sim.PlaceName(x, y) + ". Routed troops will rally there.");
            }
            else if (m == "depot") err = Sim.BuildForwardDepot(S, x, y);
            else if (m == "decoy") err = Sim.BuildDecoyCamp(S, x, y);
            else if (m == "dummy") err = Sim.BuildDummy(S, x, y);
            else if (m != null && Data.Orders.ContainsKey(m))
            {
                var o = new Order { Type = m, X = x, Y = y };
                if (m == "attack" && foe != null) { o.TargetId = foe.Id; o.X = foe.X; o.Y = foe.Y; }
                GiveOrder(SelUnits(), o, keep);
                return;
            }
            if (err != null) PushLog?.Invoke(err, "bad");
            Dirty?.Invoke();
        }

        // Drafting: orders are collected per regiment and leave together on SendDrafts().
        public static bool Draft;
        public static readonly Dictionary<int, List<Order>> Drafts = new();
        public static void ToggleDraft()
        {
            if (S?.Phase != "play") return;
            Draft = !Draft;
            if (!Draft) Drafts.Clear();
            Dirty?.Invoke();
        }
        public static void SendDrafts()
        {
            if (Drafts.Count == 0 || S.Phase != "play") return;
            int n = Sim.IssueChains(S, 0, Drafts);
            Drafts.Clear(); Draft = false; Mode = null;
            PushLog?.Invoke("Orders sent to " + n + (n == 1 ? " regiment." : " regiments at once."), "info");
            Dirty?.Invoke();
        }
        static void Issue(int id, Order o)
        {
            if (!Draft || S.Phase != "play") { Sim.IssueOrder(S, 0, new[] { id }, o); return; }
            if (!Drafts.TryGetValue(id, out var chain) || !o.Append) Drafts[id] = chain = new List<Order>();
            chain.Add(o.Clone());
        }

        public static void GiveOrder(List<Unit> units, Order order, bool append)
        {
            if (units.Count == 0) return;
            order.Forced = Forced;
            if (append) order.Append = true;
            var ids = units.Select(u => u.Id).ToList();
            if (ids.Count > 1 && order.TargetId == 0)
            {
                // spread several regiments around the point so they do not stack
                for (int i = 0; i < ids.Count; i++)
                {
                    var o = order.Clone();
                    double ang = i * 2.4, r = i == 0 ? 0 : 1.1 + 0.25 * i;
                    o.X += Math.Cos(ang) * r; o.Y += Math.Sin(ang) * r;
                    if (!Sim.Map.Passable(o.X, o.Y)) { o.X = order.X; o.Y = order.Y; }
                    Issue(ids[i], o);
                }
            }
            else foreach (var id in ids) Issue(id, order);
            if (S.Phase == "plan") foreach (var id in ids) S.Planning.Ordered.Add(id);
            Dirty?.Invoke();
        }

        public static void BeginBattle()
        {
            if (S.Phase != "plan") return;
            Sim.StartBattle(S);
            Tab = "orders"; Paused = false; Speed = 1; Mode = null;
            Dirty?.Invoke();
        }

        public static void ChangeObjective(string k)
        {
            if (S.Phase == "plan") { S.Planning.Objective = k; S.Sides[0].Objective = k; Dirty?.Invoke(); return; }
            if (S.Phase != "play" || S.Sides[0].Objective == k) return;
            S.Sides[0].Objective = k;
            S.OrderSlowUntil = S.Time + Day * 2;
            Sim.Log(S, "You changed the plan to \"" + Data.Objectives[k].Label + "\". Riders will be slower for two days while officers re-learn it.", "bad");
            Dirty?.Invoke();
        }

        public static void ReplayFrom(double t)
        {
            int idx = -1;
            for (int i = 0; i < Sim.Snapshots.Count; i++) if (Sim.Snapshots[i].T <= t + 1e-6) idx = i;
            if (idx < 0) return;
            int day = Sim.Snapshots[idx].Day;
            S = Sim.RestoreSnapshot(idx);
            S.Phase = "play"; S.Result = null;
            Sim.Visibility(S); Sim.SupplyStep(S);
            Draft = false; Drafts.Clear(); Selected.Clear(); Paused = true; Guessed = null; Mode = null;
            PushLog?.Invoke("Replaying from day " + day + ". The game is paused: try a different decision.", "info");
            Dirty?.Invoke();
        }

        // ---------------- Debrief helpers ----------------
        public static List<GameEvent> TurningPoints(GameState s)
        {
            var evs = s.Events.Where(e => e.Principle != null && Data.Principles.ContainsKey(e.Principle)).ToList();
            var weights = evs.ToDictionary(e => e.Id, e => e.Impact);
            foreach (var e in evs)
                if (e.Type == "fault" && (s.AI.Exploited.Contains(s.AI.Fault) || (s.Result != null && s.Result.Win))) weights[e.Id] = Math.Max(e.Impact, 6);
            evs = evs.OrderByDescending(e => weights[e.Id]).ThenBy(e => e.T).ToList();
            var outl = new List<GameEvent>(); var perType = new Dictionary<string, int>();
            foreach (var e in evs)
            {
                if (outl.Count >= 5) break;
                perType.TryGetValue(e.Type, out int c);
                if (c >= 2) continue;
                perType[e.Type] = c + 1; outl.Add(e);
            }
            if (outl.Count > 3) outl = outl.Where((e, i) => i < 3 || weights[e.Id] >= 4).ToList();
            return outl.OrderBy(e => e.T).ToList();
        }

        // ---------------- Field notebook (saved in user://) ----------------
        public class NotebookEntry { public int Match, Day; public string Date, Text; }
        public class HistoryEntry { public int N, Score; public string Title, Date; public List<string> Principles = new(); }
        public class Notebook
        {
            public Dictionary<string, NotebookEntry> Principles = new();
            public List<HistoryEntry> History = new();
            public int Matches; public List<string> Recorded = new();
        }
        const string NotebookPath = "user://notebook.json";

        public static Notebook LoadNotebook()
        {
            try
            {
                if (!FileAccess.FileExists(NotebookPath)) return new Notebook();
                using var f = FileAccess.Open(NotebookPath, FileAccess.ModeFlags.Read);
                return JsonSerializer.Deserialize<Notebook>(f.GetAsText(), GameState.JsonOpts) ?? new Notebook();
            }
            catch { return new Notebook(); }
        }
        static void SaveNotebook(Notebook n)
        {
            try
            {
                using var f = FileAccess.Open(NotebookPath, FileAccess.ModeFlags.Write);
                f.StoreString(JsonSerializer.Serialize(n, GameState.JsonOpts));
            }
            catch (Exception e) { GD.PrintErr("Could not save notebook: " + e.Message); }
        }
        public static bool TestRun;   // test runs never touch the player's notebook
        public static void RecordNotebook(GameState s)
        {
            if (TestRun) return;
            var nb = LoadNotebook(); string key = s.Seed + ":" + Math.Round(s.Time);
            if (nb.Recorded.Contains(key)) return;
            nb.Recorded.Add(key); if (nb.Recorded.Count > 50) nb.Recorded.RemoveAt(0);
            nb.Matches++;
            string date = DateTime.Now.ToShortDateString();
            foreach (var e in s.Events)
            {
                if (!e.Good || e.Principle == null || !Data.Principles.ContainsKey(e.Principle) || nb.Principles.ContainsKey(e.Principle)) continue;
                nb.Principles[e.Principle] = new NotebookEntry { Match = nb.Matches, Date = date, Text = e.Text, Day = e.Day };
            }
            var names = TurningPoints(s).Select(e => Data.Principles[e.Principle].Name).Distinct().Take(3).ToList();
            nb.History.Add(new HistoryEntry { N = nb.Matches, Title = s.Result.Title, Score = s.Result.Score, Principles = names, Date = date });
            if (nb.History.Count > 30) nb.History.RemoveAt(0);
            SaveNotebook(nb);
        }
    }
}
