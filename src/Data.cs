// Static game data: terrain, units, traits, orders, faults, principles.
// Book passages are from Lionel Giles's 1910 translation (public domain).
// They appear only in the debrief and the field notebook, never during play.
using System.Collections.Generic;

namespace ArtOfWar
{
    public enum Tile { Open, Road, Forest, Hills, Marsh, River, Bridge, Mountain, Town, Shrine }

    public class TerrainInfo
    {
        public string Name, Sun; public double Move, Def, Sight; public bool Pass, Hides; public uint Color;
        public TerrainInfo(string name, string sun, double move, double def, double sight, bool pass, uint color, bool hides = false)
        { Name = name; Sun = sun; Move = move; Def = def; Sight = sight; Pass = pass; Color = color; Hides = hides; }
    }

    public class UnitType
    {
        public string Key, Label; public int Str; public double Atk, Def, Speed, Sight, Range, Ranged, Charge;
    }

    public class OrderInfo { public string Label, Key, Intent; }
    public class FaultInfo { public string Label, Behaviour, Tells, Exploit, Record, Prisoner; }
    public class Principle { public int Ch; public string Chapter, Name, Quote; }

    public static class Data
    {
        public const double DaySeconds = 20;   // real seconds per in-game day at 1x
        public const int MaxDays = 60;
        public const int W = 60, H = 40;
        public const int Player = 0, Enemy = 1;
        public const string EnemyGeneral = "General Ruo Kessan";

        public static readonly TerrainInfo[] Terrain =
        {
            new TerrainInfo("Open ground", "Accessible ground", 1.0, 1.0, 1.0, true, 0xd8cfa8),
            new TerrainInfo("Road", "Accessible ground", 1.35, 0.9, 1.0, true, 0xc9b48a),
            new TerrainInfo("Forest", "Entangling ground", 0.55, 1.25, 0.7, true, 0x8fa27a, true),
            new TerrainInfo("Hills", "Precipitous heights", 0.6, 1.5, 1.4, true, 0xbfa87e),
            new TerrainInfo("Marsh", "Temporizing ground", 0.4, 0.8, 1.0, true, 0xa9b39a),
            new TerrainInfo("River", "Impassable water", 0, 0, 1.0, false, 0x7f9fb0),
            new TerrainInfo("Bridge", "Narrow pass", 0.75, 0.6, 1.0, true, 0x9c7b55),
            new TerrainInfo("Mountain", "Impassable heights", 0, 0, 1.0, false, 0x8d8578),
            new TerrainInfo("Town", "Walled town", 0.9, 1.6, 1.0, true, 0xb9a98e),
            new TerrainInfo("Shrine", "Sacred ground", 0.9, 1.2, 1.0, true, 0xc7a37a),
        };

        public static readonly Dictionary<string, UnitType> Units = new()
        {
            ["general"] = new UnitType { Key = "general", Label = "General", Str = 200, Atk = 0.6, Def = 1.0, Speed = 0.9, Sight = 6 },
            ["spear"] = new UnitType { Key = "spear", Label = "Spearmen", Str = 1200, Atk = 1.0, Def = 1.1, Speed = 0.6, Sight = 5 },
            ["archer"] = new UnitType { Key = "archer", Label = "Archers", Str = 800, Atk = 0.7, Def = 0.7, Speed = 0.6, Sight = 5, Range = 3.2, Ranged = 0.75 },
            ["cavalry"] = new UnitType { Key = "cavalry", Label = "Cavalry", Str = 600, Atk = 1.3, Def = 0.8, Speed = 1.15, Sight = 6, Charge = 1.8 },
            ["scout"] = new UnitType { Key = "scout", Label = "Scouts", Str = 150, Atk = 0.3, Def = 0.6, Speed = 1.5, Sight = 9 },
        };

        public static readonly Dictionary<string, (string Label, string Desc)> Traits = new()
        {
            ["bold"] = ("Bold", "Engages on contact and holds under pressure. Routs later."),
            ["cautious"] = ("Cautious", "Halts on contact and falls back if outmatched. Routs sooner."),
            ["loyal"] = ("Loyal", "Follows the letter of the order. Steady morale near the general."),
            ["ambitious"] = ("Ambitious", "Attacks if the enemy looks weaker, even beyond the order."),
        };
        public static readonly string[] TraitKeys = { "bold", "cautious", "loyal", "ambitious" };

        public static readonly string[] OrderKeys = { "move", "attack", "hold", "probe", "feint", "ambush", "raid" };
        public static readonly Dictionary<string, OrderInfo> Orders = new()
        {
            ["move"] = new OrderInfo { Label = "Move", Key = "M", Intent = "Advance to the point. On contact the captain acts on his character." },
            ["attack"] = new OrderInfo { Label = "Attack", Key = "A", Intent = "Close with and engage the enemy at the target." },
            ["hold"] = new OrderInfo { Label = "Hold", Key = "H", Intent = "Defend this ground. Digs in over time. Cautious captains fall back if outmatched." },
            ["probe"] = new OrderInfo { Label = "Probe", Key = "P", Intent = "Advance until contact, fight briefly, then pull back. Forces the enemy to show his true strength." },
            ["feint"] = new OrderInfo { Label = "Feigned retreat", Key = "F", Intent = "Fall back toward the point in apparent disorder, to draw pursuers." },
            ["ambush"] = new OrderInfo { Label = "Ambush", Key = "B", Intent = "Hide at the point (forest is best) and strike whatever comes close." },
            ["raid"] = new OrderInfo { Label = "Raid", Key = "R", Intent = "Strike supply lines or a depot, avoid pitched battle, withdraw if threatened." },
        };

        public static readonly string[] ObjectiveKeys = { "starve", "decisive", "capital", "stratagem" };
        public static readonly Dictionary<string, (string Label, string Desc)> Objectives = new()
        {
            ["starve"] = ("Starve them out", "Cut supply lines and take depots. Raids are 25% more effective."),
            ["decisive"] = ("Decisive battle", "Break the enemy army in one blow. Charges hit 20% harder."),
            ["capital"] = ("Take the capital", "Besiege the enemy town. Siege progress 50% faster."),
            ["stratagem"] = ("Subdue without fighting", "Pressure, threaten and isolate. Enemy resolve falls 25% faster under pressure."),
        };

        public static readonly string[] FaultKeys = { "reckless", "cowardice", "hasty", "honour", "overconcern" };
        public static readonly Dictionary<string, FaultInfo> Faults = new()
        {
            ["reckless"] = new FaultInfo { Label = "Recklessness", Behaviour = "Attacks fast and commits reserves early.", Tells = "Advances without scouting; chases retreating units.", Exploit = "Feigned retreat into an ambush.",
                Record = "Won at Fen Crossing by marching before his scouts returned.", Prisoner = "Prisoners grumble that their general marches before the scouts come back." },
            ["cowardice"] = new FaultInfo { Label = "Cowardice", Behaviour = "Avoids risk and retreats when threatened.", Tells = "Holds back reserves; falls back from probes.", Exploit = "Bold advance and pressure on supply until he gives ground.",
                Record = "Lost the Willow Pass after withdrawing from a force half his size.", Prisoner = "Prisoners say the general keeps his best men back by the capital." },
            ["hasty"] = new FaultInfo { Label = "Hasty temper", Behaviour = "Reacts to provocation with anger.", Tells = "Answers raids with large, rushed counterattacks.", Exploit = "Insults, raids and taunts to pull him off good ground.",
                Record = "Crushed a raiding party at Red Ford, then lost the ford itself the same night.", Prisoner = "Prisoners say the general flew into a rage at the last raid." },
            ["honour"] = new FaultInfo { Label = "Delicacy of honour", Behaviour = "Cannot tolerate disgrace.", Tells = "Defends symbolic sites far beyond their worth.", Exploit = "Threaten a shrine, banner or city to fix his army in place.",
                Record = "Held the old temple at Sanmen for forty days while the province fell around him.", Prisoner = "Prisoners speak of the general's oath to guard the Ancestral Shrine." },
            ["overconcern"] = new FaultInfo { Label = "Over-concern for his men", Behaviour = "Avoids casualties at all costs.", Tells = "Abandons positions under heavy pressure; protects villages and wounded.", Exploit = "Steady attrition and threats to the villages in his rear make him withdraw.",
                Record = "Gave up the walls of Dun to evacuate his wounded and the townsfolk.", Prisoner = "Prisoners say the general weeps over every wounded man." },
        };

        public static readonly Dictionary<string, Principle> Principles = new()
        {
            ["plans"] = new Principle { Ch = 1, Chapter = "Laying Plans", Name = "Calculate before battle",
                Quote = "Now the general who wins a battle makes many calculations in his temple ere the battle is fought. The general who loses a battle makes but few calculations beforehand." },
            ["deception"] = new Principle { Ch = 1, Chapter = "Laying Plans", Name = "All warfare is based on deception",
                Quote = "All warfare is based on deception. Hence, when able to attack, we must seem unable; when using our forces, we must seem inactive." },
            ["bait"] = new Principle { Ch = 1, Chapter = "Laying Plans", Name = "Hold out baits",
                Quote = "Hold out baits to entice the enemy. Feign disorder, and crush him." },
            ["waging"] = new Principle { Ch = 2, Chapter = "Waging War", Name = "Long wars ruin the state",
                Quote = "There is no instance of a country having benefited from prolonged warfare." },
            ["forage"] = new Principle { Ch = 2, Chapter = "Waging War", Name = "Forage on the enemy",
                Quote = "Hence a wise general makes a point of foraging on the enemy. One cartload of the enemy's provisions is equivalent to twenty of one's own." },
            ["stratagem"] = new Principle { Ch = 3, Chapter = "Attack by Stratagem", Name = "Win without fighting",
                Quote = "Hence to fight and conquer in all your battles is not supreme excellence; supreme excellence consists in breaking the enemy's resistance without fighting." },
            ["siege"] = new Principle { Ch = 3, Chapter = "Attack by Stratagem", Name = "Sieges are the worst policy",
                Quote = "The highest form of generalship is to balk the enemy's plans; the next best is to prevent the junction of the enemy's forces; the next in order is to attack the enemy's army in the field; and the worst policy of all is to besiege walled cities." },
            ["dispositions"] = new Principle { Ch = 4, Chapter = "Tactical Dispositions", Name = "First make yourself unbeatable",
                Quote = "The good fighters of old first put themselves beyond the possibility of defeat, and then waited for an opportunity of defeating the enemy." },
            ["energy"] = new Principle { Ch = 5, Chapter = "Energy", Name = "Direct and indirect forces",
                Quote = "In all fighting, the direct method may be used for joining battle, but indirect methods will be needed in order to secure victory." },
            ["probe"] = new Principle { Ch = 6, Chapter = "Weak Points and Strong", Name = "Make the enemy show himself",
                Quote = "Rouse him, and learn the principle of his activity or inactivity. Force him to reveal himself, so as to find out his vulnerable spots." },
            ["maneuvering"] = new Principle { Ch = 7, Chapter = "Maneuvering", Name = "An army without supplies is lost",
                Quote = "We may take it then that an army without its baggage-train is lost; without provisions it is lost; without bases of supply it is lost." },
            ["outlet"] = new Principle { Ch = 7, Chapter = "Maneuvering", Name = "Leave a surrounded enemy a way out",
                Quote = "When you surround an army, leave an outlet free. Do not press a desperate foe too hard." },
            ["variation"] = new Principle { Ch = 8, Chapter = "Variation in Tactics", Name = "The five faults of a general",
                Quote = "There are five dangerous faults which may affect a general: recklessness, which leads to destruction; cowardice, which leads to capture; a hasty temper, which can be provoked by insults; a delicacy of honor which is sensitive to shame; over-solicitude for his men, which exposes him to worry and trouble." },
            ["march"] = new Principle { Ch = 9, Chapter = "The Army on the March", Name = "Read the signs",
                Quote = "When there is dust rising in a high column, it is the sign of chariots advancing; when the dust is low, but spread over a wide area, it betokens the approach of infantry." },
            ["river"] = new Principle { Ch = 9, Chapter = "The Army on the March", Name = "Strike when half has crossed",
                Quote = "When an invading force crosses a river in its onward march, do not advance to meet it in mid-stream. It will be best to let half the army get across, and then deliver your attack." },
            ["terrain"] = new Principle { Ch = 10, Chapter = "Terrain", Name = "Ground decides what is possible",
                Quote = "The natural formation of the country is the soldier's best ally." },
            ["situations"] = new Principle { Ch = 11, Chapter = "The Nine Situations", Name = "Desperate ground",
                Quote = "Throw your soldiers into positions whence there is no escape, and they will prefer death to flight." },
            ["spies"] = new Principle { Ch = 13, Chapter = "The Use of Spies", Name = "Foreknowledge comes from people",
                Quote = "Knowledge of the enemy's dispositions can only be obtained from other men." },
        };

        public static readonly string[] CaptainNames = { "Lu Wen", "Han Bo", "Shen Ka", "Mei Lan", "Tao Ren", "Jin Yu", "Kai Sung", "Ro Fen", "Yan Ti", "Bao Lin", "Qiu Ma", "Ping Ho", "Sora Tan", "Wei Ko", "Lio Shan", "Fen Da" };

        public static readonly (string Name, double X, double Y)[] Landmarks =
        {
            ("the bridge", 30.5, 12), ("the east heights", 35.5, 12), ("the west heights", 22.5, 6), ("the Bridge camp", 42.5, 13.5),
            ("Ash Hollow", 50.5, 21.5), ("Kessa, the enemy capital", 54, 13), ("your base", 4, 12.5), ("the southern marsh", 30, 31),
            ("the southern forest", 42.5, 26), ("the west forest", 13, 22), ("the Ancestral Shrine", 45, 35), ("Lowen village", 50, 31),
            ("Tarsk village", 56, 26), ("Hollin village", 7, 24), ("the northern forest", 47, 5), ("the south road", 22, 37),
            ("the Tarsk hills", 52, 25), ("the reed wood", 20, 34), ("the south-west knoll", 10, 31), ("the river woods", 25, 17),
        };
    }
}
