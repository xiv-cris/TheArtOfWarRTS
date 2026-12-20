// Everything on the map that changes: units, supply lines, depots, decoys,
// report markers, riders, orders, ghosts. Redrawn every frame.
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace ArtOfWar
{
    public partial class WorldLayer : InkLayer
    {
        public static bool Seen(GameState S, Unit u) => u.Status != "broken" && (u.Side == 0 || (S.Phase != "plan" && (u.Vis[0] || S.Phase == "over")));
        public static bool DepotKnown(GameState S, Depot d) => d.Side == 0 || d.OrigSide == 0 || d.Kind == "home" || VisAt(d.X, d.Y) || S.Phase == "over" || d.Name.StartsWith("Ash") || d.Name == "Bridge camp";
        public static bool DecoyShown(GameState S, Decoy d) => d.Side == 0 || d.SeenBy[0] || d.Exposed || S.Phase == "over";

        static readonly Dictionary<string, Color> OrderCol = new()
        {
            ["move"] = Ink.C(0x2f5d8a), ["attack"] = Ink.C(0xa8322d), ["hold"] = Ink.C(0x555555), ["probe"] = Ink.C(0x8a5a2f),
            ["feint"] = Ink.C(0x8a2f86), ["ambush"] = Ink.C(0x2f6e3a), ["raid"] = Ink.C(0xb5651d)
        };
        static readonly Color[] RelCol = { Ink.C(0), Ink.C(0xc77d2e), Ink.C(0xc9a227), Ink.C(0x7d9a3a), Ink.C(0x3f8a4a), Ink.C(0x2c6e8a) };

        static bool VisAt(double x, double y)
        {
            int i = (int)Math.Floor(y) * Data.W + (int)Math.Floor(x);
            return i >= 0 && i < Sim.VisGrid.Length && Sim.VisGrid[i];
        }

        public override void _Draw()
        {
            var S = G.S; if (S == null || MapView.I == null) return;
            float z = Z; double time = S.Time + (S.Phase == "play" ? 0 : Godot.Time.GetTicksMsec() / 1000.0);
            var italic = Ink.WorldItalic; var bold = Ink.WorldBold; var reg = Ink.WorldFont;
            if (Part != LayerPart.Tags) DrawGround(S, z, time, italic, bold, reg);
            if (Part != LayerPart.Ground) DrawUnits(S, time, italic, bold);
        }

        void DrawGround(GameState S, float z, double time, Font italic, Font bold, Font reg)
        {

            // deployment zone
            if (S.Phase == "plan")
            {
                DrawRect(new Rect2(0, 0, 14 * T, Data.H * T), new Color(Ink.P, 0.10f));
                DrawDashedLine(V(14, 0), V(14, Data.H), new Color(Ink.P, 0.8f), Px(2), Px(8));
                TextLeft(bold, V(0, 0) + new Vector2(Px(8), Px(18)), "Deployment zone", FS(13, 13), new Color(Ink.PDark, 0.85f));
            }

            // supply lines
            foreach (var u in S.Units)
            {
                if (!Sim.SupplyPaths.TryGetValue(u.Id, out var path) || path == null || path.Count < 2 || u.Status == "broken" || u.Fake) continue;
                bool sel = G.Selected.Contains(u.Id);
                if (u.Side == 0)
                {
                    var c = !u.Supplied ? new Color(0.75f, 0.16f, 0.12f, 0.9f) : u.SupplyEff < 0.6 ? new Color(0.78f, 0.55f, 0.12f, 0.75f) : new Color(0.24f, 0.47f, 0.24f, sel ? 0.9f : 0.45f);
                    Dashed(path.Select(p => V(p.X, p.Y)).ToList(), c, Px(sel ? 2.5f : 1.3f), Px(u.Supplied ? 6 : 3));
                }
                else if (S.Phase != "plan")
                {
                    var c = u.Supplied ? new Color(0.51f, 0.2f, 0.16f, 0.55f) : new Color(0.51f, 0.2f, 0.16f, 0.25f);
                    for (int i = 1; i < path.Count; i++)
                    {
                        bool v0 = S.Phase == "over" || VisAt(path[i - 1].X, path[i - 1].Y), v1 = S.Phase == "over" || VisAt(path[i].X, path[i].Y);
                        if (v0 && v1) DrawDashedLine(V(path[i - 1].X, path[i - 1].Y), V(path[i].X, path[i].Y), c, Px(1.3f), Px(4));
                    }
                }
            }

            // depots
            foreach (var d in S.Depots)
            {
                if (!DepotKnown(S, d)) continue;
                var c = V(d.X, d.Y); float r = 0.55f * T;
                var fill = d.Side == 0 ? Ink.P : Ink.E;
                var roof = new[] { c + new Vector2(-r, -r * 0.2f), c + new Vector2(0, -r), c + new Vector2(r, -r * 0.2f) };
                Poly(fill, roof); DrawPolyline(new[] { roof[0], roof[1], roof[2], roof[0] }, Ink.Ink_, Px(1.5f), true);
                var body = new Rect2(c.X - r * 0.75f, c.Y - r * 0.2f, r * 1.5f, r);
                DrawRect(body, fill); DrawRect(body, Ink.Ink_, false, Px(1.5f));
                if (d.Kind != "home") Text(reg, c + new Vector2(0, r * 1.75f), d.Name, FS(11, 10), new Color(Ink.Ink_, 0.9f));
                else if (d.OrigSide == 0) Text(reg, c + new Vector2(0, -r * 1.3f), "Your base", FS(11, 10), new Color(Ink.Ink_, 0.9f));
                if (d.Capture > 0) Ring(c, r * 1.4f, Ink.Gold, Px(3), -Mathf.Pi / 2, -Mathf.Pi / 2 + Mathf.Tau * Mathf.Min(1, (float)d.Capture));
                if (d.Kind != "home" && d.Side == 0 && !d.Linked && S.Phase == "play") Text(bold, c + new Vector2(0, -r * 1.3f), "cut off", FS(10, 9), Ink.C(0xc0392b));
            }

            // decoy camps
            foreach (var dc in S.Decoys)
            {
                if (!DecoyShown(S, dc)) continue;
                var c = V(dc.X, dc.Y); float r = 0.4f * T; float a = dc.Side == 0 ? 0.6f : 1f;
                var col = new Color(dc.Side == 0 ? Ink.P : Ink.E, a);
                for (int i = 0; i < 3; i++)
                {
                    float tx = c.X + (i - 1) * r * 1.6f;
                    Poly(col, new Vector2(tx - r * 0.8f, c.Y + r * 0.6f), new Vector2(tx, c.Y - r * 0.7f), new Vector2(tx + r * 0.8f, c.Y + r * 0.6f));
                }
                if (!dc.Exposed) DrawCircle(c + new Vector2(0, r * 1.1f), r * 0.35f + Mathf.Sin((float)time * 9) * 1, new Color(Ink.C(0xf2a23a), a));
                if (dc.Exposed)
                {
                    DrawLine(c + new Vector2(-r * 2, -r), c + new Vector2(r * 2, r), Ink.Ink_, Px(2));
                    DrawLine(c + new Vector2(r * 2, -r), c + new Vector2(-r * 2, r), Ink.Ink_, Px(2));
                }
                if (dc.Side == 0) Text(italic, c + new Vector2(0, r * 2.4f), "decoy", FS(10, 9), Ink.PDark);
            }

            // report markers
            if (G.ShowReports)
                foreach (var r in S.Reports)
                {
                    if (!MapView.ReportShown(S, r)) continue;
                    var c = V(r.X, r.Y); float rad = Mathf.Max(Px(7), 0.42f * T); bool hl = G.HoverReport == r.Id;
                    float al = r.Verified == "false" ? 0.55f : 0.9f;
                    var fill = r.Verified == "false" ? new Color(0.53f, 0.53f, 0.53f, al) : new Color(RelCol[Math.Clamp(r.Rel, 0, 5)], al);
                    float rr = hl ? rad * 1.4f : rad;
                    DrawCircle(c, rr, fill); Ring(c, rr, new Color(Ink.Ink_, al), Px(hl ? 2.5f : 1));
                    string sym = r.Verified == "false" ? "✗" : r.Verified == "confirmed" ? "✓" : (r.Src == "Scout" ? "!" : "?");
                    int fs = Mathf.RoundToInt(rad * 1.3f);
                    Text(bold, c + new Vector2(0, rad * 0.45f), sym, fs, new Color(1, 1, 1, al));
                }

            // fallback flag
            if (S.HasFallback)
            {
                var f = V(S.FallbackX, S.FallbackY); float k = Px(1);
                DrawLine(f + new Vector2(0, 10 * k), f + new Vector2(0, -14 * k), Ink.PDark, Px(2));
                var fl = new[] { f + new Vector2(0, -14 * k), f + new Vector2(13 * k, -9 * k), f + new Vector2(0, -4 * k) };
                Poly(Ink.C(0xe9e0c5), fl); DrawPolyline(new[] { fl[0], fl[1], fl[2] }, Ink.PDark, Px(2));
                Text(italic, f + new Vector2(0, 22 * k), "fallback", FS(11, 11), Ink.PDark);
            }

            // order lines for selected units
            foreach (var u in S.Units)
            {
                if (u.Side != 0 || !G.Selected.Contains(u.Id) || u.Status == "broken" || u.Order == null) continue;
                var legs = new List<(Vector2, Vector2, string)>(); var prev = V(u.Order.X, u.Order.Y);
                legs.Add((V(u.X, u.Y), prev, u.Order.Type));
                foreach (var q in u.Queue) { var nq = V(q.X, q.Y); legs.Add((prev, nq, q.Type)); prev = nq; }
                foreach (var (a, b, type) in legs)
                {
                    if ((b - a).Length() < Px(6)) continue;
                    var c = OrderCol.TryGetValue(type, out var oc) ? oc : Ink.Ink_;
                    DrawDashedLine(a, b, c, Px(2), Px(7)); Ring(b, Px(5), c, Px(2));
                }
            }

            // drafted orders, not sent yet
            foreach (var (id, chain) in G.Drafts)
            {
                var u = S.UnitById(id); if (u == null || u.Status == "broken") continue;
                bool add = chain[0].Append && u.Order.Type != "hold";
                var last = add ? (u.Queue.Count > 0 ? u.Queue[^1] : u.Order) : null;
                var from = add ? V(last.X, last.Y) : V(u.X, u.Y);
                foreach (var o in chain)
                {
                    var to = V(o.X, o.Y); var col = OrderCol.TryGetValue(o.Type, out var dcol) ? dcol : Ink.Ink_;
                    DrawDashedLine(from, to, Ink.Gold, Px(4), Px(9)); DrawDashedLine(from, to, col, Px(1.5f), Px(9));
                    DrawCircle(to, Px(6), Ink.Gold); Ring(to, Px(6), col, Px(2));
                    Text(bold, to + new Vector2(0, -Px(10)), Data.Orders[o.Type].Label, FS(11, 10), col, false);
                    from = to;
                }
            }

            // riders
            foreach (var m in S.Messengers)
            {
                if (m.Side != 0 && !VisAt(m.X, m.Y)) continue;
                var c = V(m.X, m.Y);
                if (m.Side == 0)
                {
                    var tu = S.UnitById(m.UnitId);
                    if (tu != null) DrawDashedLine(c, V(tu.X, tu.Y), new Color(Ink.P, 0.35f), Px(1), Px(3));
                }
                float r = Mathf.Max(Px(3), 4);
                DrawCircle(c, r, m.Side == 0 ? Ink.C(0xf8f2e0) : Ink.C(0xf2c9c0)); Ring(c, r, m.Side == 0 ? Ink.P : Ink.E, Px(2));
            }

            // ghosts: last known enemy positions
            if (S.Phase == "play")
                foreach (var kv in S.Ghosts)
                {
                    var u = S.UnitById(kv.Key); if (u != null && u.Vis[0]) continue;
                    var gh = kv.Value; var c = V(gh.X, gh.Y);
                    Counter(S, kv.Key, c, 1, gh.Type, ghost: true, alpha: 0.75f);
                    Text(italic, c + new Vector2(0, 0.95f * T), "seen day " + (1 + (int)Math.Floor(gh.T / Data.DaySeconds)), FS(10, 9), new Color(Ink.EDark, 0.9f));
                }

        }

        // Map position of something standing up: flat on the 2D map, floating over the soldiers in 3D.
        Vector2 At(Unit u) => Part == LayerPart.Tags ? MapView.I.Three.TagPos(u) / Z : V(u.X, u.Y);

        void DrawUnits(GameState S, double time, Font italic, Font bold)
        {
            foreach (var u in S.Units)
            {
                if (!Seen(S, u)) continue;
                var c = At(u);
                bool showFake = u.Fake && (u.Side == 0 || S.Phase == "over");
                Counter(S, u.Id, c, u.Side, u.Type, status: u.Status, str: u.Fake ? u.MaxStr : u.Str, maxStr: u.MaxStr,
                    morale: u.Side == 0 && !u.Fake ? u.Morale : -1, food: u.Side == 0 && !u.Fake ? u.Food : -1,
                    fort: u.Fort, hidden: u.Hidden || showFake, alpha: showFake ? 0.6f : 1f, time: time);
                float w = 1.45f * T, h = 0.95f * T;
                if (showFake) Text(italic, c + new Vector2(0, h * 1.05f), "straw men", FS(10, 9), Ink.Ink_);
                if (G.Selected.Contains(u.Id)) DrawRect(new Rect2(c.X - w / 2 - Px(3), c.Y - h / 2 - Px(3), w + Px(6), h + Px(6)), Ink.Gold, false, Px(3));
                if (u.Engaged && u.Status == "ok")
                    for (int k = 0; k < 3; k++)
                    {
                        float ang = (float)((time * 13 + u.Id * 3 + k * 2.1) % 6.28);
                        DrawCircle(c + new Vector2(Mathf.Cos(ang) * w * 0.6f, Mathf.Sin(ang) * h * 0.7f), 2 + k, new Color(1, (150 + k * 30) / 255f, 60 / 255f, 0.9f));
                    }
                if (u.Firing != 0 && u.Status == "ok")
                {
                    var tg = S.UnitById(u.Firing);
                    if (tg != null && (tg.Side == 0 || tg.Vis[0]))
                    {
                        var tc = At(tg); float ph = (float)((time * 3) % 1);
                        var a = c + (tc - c) * ph;
                        DrawLine(a, a + (tc - c) * 0.06f, new Color(Ink.Ink_, 0.7f), Px(1));
                    }
                }
                if (u.Surrounded == 2 && u.Status == "ok") DashedRing(c, w * 0.85f, Ink.C(0xc0392b), Px(2));
                if (u.Side == 0 && u.Campfires) DrawCircle(c + new Vector2(-w * 0.55f, h * 0.55f), 3 + Px(1), Ink.C(0xf2a23a));
                if (u.Side == 0 && u.Reserve && S.Phase == "plan") Text(bold, c + new Vector2(0, -h * 0.75f), "RESERVE", FS(10, 9), Ink.PDark);
                if (u.Side == 0 && !u.Supplied && !u.Fake && S.Phase == "play") Text(bold, c + new Vector2(0, h * 1.15f), "NO SUPPLY", FS(10, 9), Ink.C(0xc0392b));
            }

            // siege progress
            if (S.SiegeProgress > 0 && S.Phase == "play")
            {
                var c = Part == LayerPart.Tags ? MapView.I.ToScreen(54.5, 11.0) / Z : V(54.5, 11.0);
                DrawRect(new Rect2(c.X - 40, c.Y - 8, 80, 8), new Color(0, 0, 0, 0.5f));
                DrawRect(new Rect2(c.X - 40, c.Y - 8, 80 * Mathf.Min(1, (float)S.SiegeProgress / 6), 8), Ink.Gold);
            }
        }

        void Counter(GameState S, int id, Vector2 c, int side, string type, string status = "ok", double str = -1, double maxStr = 1,
            double morale = -1, double food = -1, double fort = 0, bool ghost = false, bool hidden = false, float alpha = 1, double time = 0)
        {
            float w = 1.45f * T, h = 0.95f * T;
            if (hidden) alpha *= 0.55f;
            bool routing = status == "routing";
            if (routing) DrawSetTransform(c, Mathf.Sin((float)time * 8 + id) * 0.15f, Vector2.One);
            else DrawSetTransform(c, 0, Vector2.One);
            var fill = side == 0 ? Ink.P : Ink.E; var edge = side == 0 ? Ink.PDark : Ink.EDark;
            var rect = new Rect2(-w / 2, -h / 2, w, h);
            if (!ghost) DrawRect(rect, new Color(fill, alpha));
            if (ghost)
            {
                var pts = new[] { rect.Position, rect.Position + new Vector2(w, 0), rect.End, rect.Position + new Vector2(0, h), rect.Position };
                Dashed(pts, new Color(edge, alpha), Px(1.5f), Px(3));
            }
            else DrawRect(rect, new Color(edge, alpha), false, Mathf.Max(1, 1.5f));
            Icon(type, new Vector2(-w * 0.12f, -h * 0.05f), h * 0.62f, ghost ? new Color(fill, alpha) : new Color(Ink.Paper, alpha));
            if (ghost) Text(Ink.WorldBold, new Vector2(w * 0.33f, h * 0.2f), "?", FS(11, 9), new Color(Ink.E, alpha));
            if (str >= 0 && !ghost)
            {
                float bw = w * 0.32f, bx = w * 0.14f, by = -h * 0.32f;
                var dark = new Color(0, 0, 0, 0.35f * alpha);
                DrawRect(new Rect2(bx, by, bw, h * 0.18f), dark); DrawRect(new Rect2(bx, by + h * 0.3f, bw, h * 0.18f), dark);
                DrawRect(new Rect2(bx, by, bw * Mathf.Clamp((float)(str / maxStr), 0, 1), h * 0.18f), new Color(Ink.C(0xefe6cf), alpha));
                if (morale >= 0)
                {
                    float m = (float)morale / 100;
                    var mc = m > 0.55f ? Ink.C(0x8fd17a) : m > 0.32f ? Ink.C(0xe7c14c) : Ink.C(0xe8643c);
                    DrawRect(new Rect2(bx, by + h * 0.3f, bw * m, h * 0.18f), new Color(mc, alpha));
                }
                if (food >= 0)
                {
                    DrawRect(new Rect2(bx, by + h * 0.6f, bw, h * 0.14f), dark);
                    DrawRect(new Rect2(bx, by + h * 0.6f, bw * (float)food / 100, h * 0.14f), new Color(food > 30 ? Ink.C(0xd6b56d) : Ink.C(0xc0392b), alpha));
                }
            }
            if (fort > 0.2) DrawLine(new Vector2(-w / 2 - 2, h / 2 + 3), new Vector2(w / 2 + 2, h / 2 + 3), Ink.Ink_, Mathf.Max(Px(1), 2 * (float)fort));
            DrawSetTransform(Vector2.Zero, 0, Vector2.One);
            if (routing) Text(Ink.WorldBold, c + new Vector2(0, -h * 0.75f), "ROUT", FS(12, 9), Colors.White, true);
        }

        void Icon(string type, Vector2 c, float s, Color col)
        {
            float lw = Mathf.Max(1, s * 0.12f); float x = c.X, y = c.Y;
            switch (type)
            {
                case "spear":
                    DrawLine(new Vector2(x - s * 0.5f, y + s * 0.4f), new Vector2(x + s * 0.5f, y - s * 0.4f), col, lw, true);
                    DrawLine(new Vector2(x + s * 0.5f, y - s * 0.4f), new Vector2(x + s * 0.2f, y - s * 0.35f), col, lw, true);
                    DrawLine(new Vector2(x + s * 0.5f, y - s * 0.4f), new Vector2(x + s * 0.42f, y - s * 0.12f), col, lw, true);
                    break;
                case "archer":
                    {
                        var ac = new Vector2(x - s * 0.15f, y); float r = s * 0.45f;
                        DrawArc(ac, r, -1.2f, 1.2f, 12, col, lw, true);
                        DrawLine(ac + new Vector2(r * Mathf.Cos(-1.2f), r * Mathf.Sin(-1.2f)), ac + new Vector2(r * Mathf.Cos(1.2f), r * Mathf.Sin(1.2f)), col, lw, true);
                        DrawLine(new Vector2(x - s * 0.5f, y), new Vector2(x + s * 0.4f, y), col, lw, true);
                        break;
                    }
                case "cavalry":
                    DrawLine(new Vector2(x - s * 0.55f, y + s * 0.35f), new Vector2(x + s * 0.55f, y - s * 0.35f), col, lw, true);
                    DrawLine(new Vector2(x - s * 0.55f, y - s * 0.35f), new Vector2(x + s * 0.55f, y + s * 0.35f), col, lw, true);
                    break;
                case "scout":
                    {
                        var pts = new Vector2[25];
                        for (int i = 0; i < 25; i++) { float a = i * Mathf.Tau / 24; pts[i] = new Vector2(x + Mathf.Cos(a) * s * 0.5f, y + Mathf.Sin(a) * s * 0.28f); }
                        DrawPolyline(pts, col, lw, true); DrawCircle(c, s * 0.12f, col);
                        break;
                    }
                case "general":
                    DrawLine(new Vector2(x - s * 0.3f, y + s * 0.45f), new Vector2(x - s * 0.3f, y - s * 0.45f), col, lw, true);
                    Poly(col, new Vector2(x - s * 0.3f, y - s * 0.45f), new Vector2(x + s * 0.45f, y - s * 0.25f), new Vector2(x - s * 0.3f, y - s * 0.05f));
                    break;
            }
        }
    }
}
