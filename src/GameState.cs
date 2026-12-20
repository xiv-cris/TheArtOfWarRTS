// Match state. Everything about a match lives in one plain object graph (GameState)
// so it can be snapshotted each day and restored for "replay from a moment".
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace ArtOfWar
{
    public class Order
    {
        public string Type = "hold";
        public double X, Y, Sx, Sy, T0;
        public int TargetId;
        public string Phase = "go";
        public bool Forced, Append, FromQueue, Pursue;
        public Order Clone() => (Order)MemberwiseClone();
    }

    public class Unit
    {
        public int Id, Side; public string Type, Name, Captain, Trait, Role = "line";
        public double X, Y, Px, Py, Str, MaxStr, Morale = 70, Fatigue, Food = 100, Fort, Facing;
        public string Status = "ok";            // ok | routing | broken
        public Order Order = new Order();
        public List<Order> Queue = new();
        public Order PendingOrder; public List<Order> PendingRest;
        public List<Pt> Path; public int PathIdx; public Pt PathGoal; public bool HasPathGoal; public double PathT;
        public Pt Goal; public bool HasGoal; public bool WantFight = true;
        public bool Reserve, Fake, Campfires, Exposed, Hidden;
        public bool[] Vis = new bool[2];
        public bool Engaged, WasEngaged, Flanked, Moving, WasMoving, Pursuing, Feigning;
        public int Surrounded;                  // 0 none, 1 mostly (escape open), 2 fully
        public bool Supplied = true, CutReported; public double SupplyLen, SupplyEff = 1, CutSince = -1; public int SupplyDepot = -1, CutBy = -1;
        public double ChargeT, SurpriseT, RoutedAt = -1, LastCombat = -100, Kills, HomeX, HomeY;
        public int LastHitBy, Firing, Dispersed;
        public List<int> Contacts = new();
    }

    public class Depot { public int Id, Side, OrigSide, Parent; public double X, Y, Stock, Capture; public string Kind, Name; public bool Linked = true; }
    public class Decoy { public int Id, Side; public double X, Y, Apparent; public string Kind, Name; public bool Exposed; public bool[] SeenBy = new bool[2]; }
    public class Messenger { public int Id, Side, UnitId; public double X, Y, Speed, SentAt; public Order Order; public List<Order> Rest = new(); public List<int> Checked = new(); }

    public class Report
    {
        public int Id, Day; public double T; public string Src, Text, FaultHint; public int Rel;
        public bool HasPos; public double X, Y; public bool Truth; public double Claim;
        public string Verified;                 // null | confirmed | false
    }

    public class GameEvent
    {
        public int Id, Day; public double T; public string Type, Text, Short, Principle; public double Impact; public bool Good;
        public bool HasPos; public double X, Y; public bool LogIt = true;
    }

    public class LogLine { public double T; public int Day; public string Text, Kind; }
    public class Ghost { public double X, Y, T, Apparent; public string Type, Status; public bool Probed; }
    public class Belief { public int Id; public double X, Y, T, Str; public string Type; public bool Routing, Fake; }
    public class Leak { public int UnitId; public Order Order; public double T, Str; }

    public class SideState
    {
        public string Name; public double Treasury = 1500, Treasury0 = 1500, Support = 70, Cas, StartStr, Deserted, MoraleBonus;
        public string Objective; public bool Desert;
    }

    public class Planning
    {
        public bool ReadIntel, ReadRecord; public string Objective; public HashSet<int> Ordered = new(); public int Calc;
    }

    public class AIState
    {
        public string Fault; public string[] RecordFaults; public string Posture = "defend";
        public double ThinkT, CounterUntil = -1, CounterCooldown, CounterStart, ShrineUntil = -1, VillageUntil = -1, ToldAt = -1e9;
        public Pt CounterTarget; public int Patrol;
        public Dictionary<int, AIOrderMemo> Last = new();
        public Dictionary<int, Belief> Beliefs = new();
        public Dictionary<int, Belief> DecoyBeliefs = new();
        public List<Leak> Leaked = new();
        public Dictionary<string, double> Triggered = new();
        public HashSet<string> Exploited = new();
        public bool HasRaid; public double RaidT, RaidX, RaidY; public bool DepotLost, DecoyDeterred;
    }
    public class AIOrderMemo { public string Type; public double X, Y, T; public int TargetId; }

    public class Result
    {
        public bool Win; public string How, Title; public int Rank, Days, Score, CombatDays; public double PLoss, ELoss;
        public List<string> PartNames = new(); public List<int> PartValues = new();
    }

    public class GameState
    {
        public int Seed; public uint Rng; public double Time; public string Phase = "plan"; public int NextId = 1;
        public List<Unit> Units = new();
        public List<Depot> Depots = new();
        public List<Decoy> Decoys = new();
        public List<Messenger> Messengers = new();
        public List<Report> Reports = new();
        public List<GameEvent> Events = new();
        public List<LogLine> Log = new();
        public Dictionary<int, Ghost> Ghosts = new();
        public SideState[] Sides = new SideState[2];
        public bool HasFallback; public double FallbackX, FallbackY;
        public Result Result;
        public double SiegeProgress, SiegeStartedAt = -1; public bool SiegeActive;
        public double OrderSlowUntil = -1;
        public HashSet<int> CombatDays = new();
        public double[] DayCas = new double[2]; public int[] DayRouts = new int[2];
        public Planning Planning = new();
        public Dictionary<string, double> Flags = new();
        public int LastInformantDay;
        public double TimerSupply, TimerVis, TimerReport = Data.DaySeconds / 2;
        public AIState AI = new();

        // ---------------- helpers ----------------
        public double Rand()
        {
            unchecked
            {
                Rng += 0x6D2B79F5;
                uint t = Rng;
                t = (t ^ (t >> 15)) * (t | 1);
                t ^= t + (t ^ (t >> 7)) * (t | 61);
                return (t ^ (t >> 14)) / 4294967296.0;
            }
        }
        public T Pick<T>(IList<T> list) => list[(int)Math.Floor(Rand() * list.Count)];
        public int Day => 1 + (int)Math.Floor(Time / Data.DaySeconds);
        public Unit UnitById(int id) { foreach (var u in Units) if (u.Id == id) return u; return null; }
        public Depot DepotById(int id) { foreach (var d in Depots) if (d.Id == id) return d; return null; }
        public bool Flag(string k) => Flags.ContainsKey(k);
        public bool Once(string k) { if (Flags.ContainsKey(k)) return false; Flags[k] = 1; return true; }

        public static bool IsReal(Unit u) => !u.Fake && u.Status != "broken";
        public static bool IsFighting(Unit u) => !u.Fake && u.Status == "ok";
        public static double Dist(Unit a, Unit b) { double dx = a.X - b.X, dy = a.Y - b.Y; return Math.Sqrt(dx * dx + dy * dy); }
        public static double Dist(Unit a, double x, double y) { double dx = a.X - x, dy = a.Y - y; return Math.Sqrt(dx * dx + dy * dy); }
        public static double Dist(double ax, double ay, double bx, double by) { double dx = ax - bx, dy = ay - by; return Math.Sqrt(dx * dx + dy * dy); }

        public static readonly JsonSerializerOptions JsonOpts = new() { IncludeFields = true };
        public string Serialize() => JsonSerializer.Serialize(this, JsonOpts);
        public static GameState Deserialize(string s) => JsonSerializer.Deserialize<GameState>(s, JsonOpts);

        // ---------------- new match ----------------
        static readonly string[] Ord = { "1st", "2nd", "3rd", "4th", "5th", "6th" };

        Unit MakeUnit(int side, string type, double x, double y, int idx, string trait = null)
        {
            var ut = Data.Units[type];
            var u = new Unit
            {
                Id = NextId++, Side = side, Type = type,
                Name = type == "general" ? (side == 0 ? "Headquarters" : Data.EnemyGeneral) : Ord[idx] + " " + ut.Label,
                Captain = Data.CaptainNames[(NextId * 7 + side * 3) % Data.CaptainNames.Length],
                Trait = trait ?? Pick(Data.TraitKeys),
                X = x, Y = y, Str = ut.Str, MaxStr = ut.Str, Facing = side == 0 ? 0 : Math.PI, HomeX = x, HomeY = y,
            };
            u.Order = new Order { Type = "hold", X = x, Y = y };
            u.Vis[side] = true;
            return u;
        }

        public static GameState NewGame(int seed, GameMap map)
        {
            var S = new GameState { Seed = seed, Rng = (uint)seed };
            S.Sides[0] = new SideState { Name = "Your army", Support = 70 };
            S.Sides[1] = new SideState { Name = "Enemy", Support = 65, Objective = "defend" };

            var P = new (string, double, double)[]
            {
                ("general", 7, 12.5), ("spear", 11, 11), ("spear", 11, 13.5), ("spear", 9, 15),
                ("archer", 9, 10), ("archer", 9, 12.5), ("cavalry", 7, 9), ("cavalry", 7, 16),
                ("scout", 12, 8), ("scout", 12, 17)
            };
            var counts = new Dictionary<string, int>();
            foreach (var (t, x, y) in P)
            {
                counts.TryGetValue(t, out int c); counts[t] = c + 1;
                S.Units.Add(S.MakeUnit(0, t, x, y, c));
            }
            var E = new (string, double, double, string)[]
            {
                ("general", 43, 12.5, "reserve"),
                ("spear", 34.5, 10, "line"), ("spear", 34.5, 14, "line"), ("spear", 37, 12, "line"), ("spear", 44, 15, "reserve"),
                ("archer", 36, 11, "line"), ("archer", 36, 15, "line"),
                ("cavalry", 42, 17, "mobile"), ("cavalry", 49, 20, "mobile"),
                ("scout", 39, 30, "scout")
            };
            counts.Clear();
            foreach (var (t, x, y, role) in E)
            {
                counts.TryGetValue(t, out int c); counts[t] = c + 1;
                var u = S.MakeUnit(1, t, x, y, c); u.Role = role; S.Units.Add(u);
            }
            // Enemy deception: straw-men regiments that look like spearmen from afar
            var fakes = new[] { (33.5, 16.5, "6th Spearmen"), (37.0, 7.5, "5th Spearmen") };
            foreach (var (x, y, name) in fakes)
            {
                var u = S.MakeUnit(1, "spear", x, y, 0); u.Name = name; u.Fake = true; u.Role = "dummy"; S.Units.Add(u);
            }
            S.Decoys.Add(new Decoy { Id = S.NextId++, Side = 1, X = 40.5, Y = 6, Kind = "camp", Apparent = 2400, Name = "North camp" });
            foreach (var u in S.Units) if (!u.Fake) S.Sides[u.Side].StartStr += u.MaxStr;

            S.Depots.Add(new Depot { Id = S.NextId++, Side = 0, OrigSide = 0, X = map.PlayerBase.X, Y = map.PlayerBase.Y, Kind = "home", Stock = 99999, Name = "Your base" });
            S.Depots.Add(new Depot { Id = S.NextId++, Side = 1, OrigSide = 1, X = map.Capital.X, Y = map.Capital.Y, Kind = "home", Stock = 99999, Name = "Enemy capital (Kessa)" });
            int ashId = S.NextId + 1;
            S.Depots.Add(new Depot { Id = S.NextId++, Side = 1, OrigSide = 1, X = 42.5, Y = 13.5, Kind = "forward", Stock = 250, Name = "Bridge camp", Parent = ashId });
            S.Depots.Add(new Depot { Id = S.NextId++, Side = 1, OrigSide = 1, X = 50.5, Y = 21.5, Kind = "forward", Stock = 400, Name = "Ash Hollow granary" });

            var fault = S.Pick(Data.FaultKeys);
            var others = Data.FaultKeys.Where(f => f != fault).ToArray();
            var decoyFault = others[(int)Math.Floor(S.Rand() * 4)];
            S.AI.Fault = fault;
            S.AI.RecordFaults = S.Rand() < 0.5 ? new[] { fault, decoyFault } : new[] { decoyFault, fault };

            S.AddReport("Informant", 2, "Villagers say a large army, perhaps 4,000 men, holds the heights east of the bridge.", true, 35.5, 12, 4000);
            S.AddReport("Scout", 3, "Many campfires seen at night north of the bridge heights. A second camp?", false, 40.5, 6, 2400);
            S.AddReport("Informant", 2, "A woodcutter swears a strong force is hidden in the southern forest.", false, 42.5, 26, 2500);
            S.AddReport("Merchant", 3, "The granary at Ash Hollow feeds the enemy's bridge camp. It is lightly guarded.", true, 50.5, 21.5, 600);
            foreach (var r in S.Reports) r.Day = 0;
            return S;
        }

        public Report AddReport(string src, int rel, string text, bool truth, double? x = null, double? y = null, double claim = 0, string faultHint = null)
        {
            var r = new Report { Id = NextId++, T = Time, Day = Day, Src = src, Rel = rel, Text = text, Truth = truth, Claim = claim, FaultHint = faultHint };
            if (x.HasValue) { r.HasPos = true; r.X = x.Value; r.Y = y.Value; }
            Reports.Add(r);
            NewReports++;
            return r;
        }
        [System.Text.Json.Serialization.JsonIgnore] public int NewReports;
    }
}
