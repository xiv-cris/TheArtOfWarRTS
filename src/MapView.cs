// The campaign map: an ink-on-parchment world drawn with Godot's 2D canvas.
// Lives inside a SubViewport so the HUD never covers it. Layers:
//   TerrainLayer (drawn once) -> WorldLayer (every frame) -> FogLayer -> TopLayer (selection box)
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace ArtOfWar
{
    public static class Ink
    {
        public static Color C(uint hex, float a = 1f) => new Color(((hex >> 16) & 255) / 255f, ((hex >> 8) & 255) / 255f, (hex & 255) / 255f, a);
        public static readonly Color P = C(0x2f5d8a), PDark = C(0x1d3d5e), E = C(0xa8322d), EDark = C(0x6e1d1a), Ink_ = C(0x2b2420), Gold = C(0xd9a521), Paper = C(0xf4ecd8);
        public static Font WorldFont, WorldBold, WorldItalic;
        public static void InitFonts()
        {
            if (WorldFont != null) return;
            SystemFont Make(int weight, bool italic)
            {
                var f = new SystemFont { FontNames = new[] { "Georgia", "Palatino Linotype", "Times New Roman", "serif" }, FontWeight = weight, FontItalic = italic };
                f.MultichannelSignedDistanceField = true;
                return f;
            }
            WorldFont = Make(400, false); WorldBold = Make(700, false); WorldItalic = Make(400, true);
        }
    }

    public enum LayerPart { All, Ground, Tags }   // 2D map; ground texture for 3D; floating counters for 3D

    public partial class MapView : Node2D
    {
        public const float T = G.TILE;
        public static MapView I;
        public Camera2D Cam;
        TerrainLayer terrain; WorldLayer world; FogLayer fog; TopLayer top; WorldLayer tags;
        public View3D Three; public bool Is3D { get; private set; }
        public float ZoomLevel => Is3D ? 1 / Three.Dist : Z;
        public float Z => Cam.Zoom.X;
        public static float K = 1f;   // physical pixels per UI unit, so thin lines and small text scale with the window
        public float MinZ = 0.3f;
        Vector2 lastSize;

        // input state
        public bool DragPan, DragBox, DragDeploy, DeployMoved;
        public Vector2 DragStart = Vector2.Inf, DragNow, PanCamStart; public int DragUnit;
        public Vector2 MouseScreen; public bool MouseInside;
        public string TipText;

        public override void _Ready()
        {
            I = this;
            Ink.InitFonts();
            terrain = new TerrainLayer(); AddChild(terrain);
            world = new WorldLayer(); AddChild(world);
            fog = new FogLayer(); AddChild(fog);
            var screen = new CanvasLayer(); AddChild(screen);   // fixed to the screen
            tags = new WorldLayer { Part = LayerPart.Tags, Visible = false }; screen.AddChild(tags);
            top = new TopLayer(); screen.AddChild(top);
            Cam = new Camera2D(); AddChild(Cam); Cam.MakeCurrent();
            Three = new View3D(); AddChild(Three); Three.Setup(fog.Texture);
            Fit();
        }

        public void Set3D(bool on)
        {
            Is3D = on; DragPan = DragBox = DragDeploy = false; DragStart = Vector2.Inf;
            terrain.Visible = world.Visible = fog.Visible = !on; tags.Visible = on;
            GetViewport().Msaa3D = Viewport.Msaa.Msaa4X;
            Three.SetActive(on); if (on) Three.Fit();
        }

        public void Fit()
        {
            var vs = GetViewportRect().Size;
            if (vs.X < 10) return;
            float z = Mathf.Min(vs.X / (Data.W * T), vs.Y / (Data.H * T));
            MinZ = z * 0.9f;
            Cam.Zoom = new Vector2(z, z);
            Cam.Position = new Vector2(Data.W * T / 2, Data.H * T / 2);
            lastSize = vs;
            Three?.Fit();
        }

        // window resized: keep the same part of the map in view at the new size
        void Refit(Vector2 vs)
        {
            if (lastSize.X < 10) { Fit(); return; }
            float oldFit = MinZ / 0.9f, fit = Mathf.Min(vs.X / (Data.W * T), vs.Y / (Data.H * T)), z = Z / oldFit * fit;
            MinZ = fit * 0.9f; Cam.Zoom = new Vector2(z, z); lastSize = vs; ClampCam();
        }

        void ClampCam()
        {
            var vs = GetViewportRect().Size; float z = Z;
            float ww = Data.W * T, hh = Data.H * T, vw = vs.X / z, vh = vs.Y / z;
            var p = Cam.Position;
            p.X = vw >= ww ? ww / 2 : Mathf.Clamp(p.X, vw / 2 - 40, ww - vw / 2 + 40);
            p.Y = vh >= hh ? hh / 2 : Mathf.Clamp(p.Y, vh / 2 - 40, hh - vh / 2 + 40);
            Cam.Position = p;
        }

        public Vector2 ToWorldPx(Vector2 screen) => GetCanvasTransform().AffineInverse() * screen;
        public Vector2 ToTiles(Vector2 screen) => Is3D ? Three.Pick(screen) : ToWorldPx(screen) / T;
        public Vector2 ToScreen(double x, double y) => Is3D ? Three.ToScreen(x, y) : GetCanvasTransform() * new Vector2((float)x * T, (float)y * T);

        public void CenterOn(double x, double y) { if (Is3D) { Three.CenterOn(x, y); return; } Cam.Position = new Vector2((float)x * T, (float)y * T); ClampCam(); }

        public override void _Process(double delta)
        {
            var vs = GetViewportRect().Size;
            if ((vs - lastSize).Length() > 2)
            {
                Refit(vs);
            }
            // keyboard panning (arrow keys)
            if (!G.OverlayOpen)
            {
                float sp = Is3D ? 1 : 600f * K * (float)delta / Z; var d = Vector2.Zero;
                if (Input.IsKeyPressed(Key.Left)) d.X -= sp;
                if (Input.IsKeyPressed(Key.Right)) d.X += sp;
                if (Input.IsKeyPressed(Key.Up)) d.Y -= sp;
                if (Input.IsKeyPressed(Key.Down)) d.Y += sp;
                if (d != Vector2.Zero && Is3D) Three.PanBy(d, (float)delta);
                else if (d != Vector2.Zero) { Cam.Position += d; ClampCam(); }
            }
            if (Is3D) { tags.Scale = Vector2.One * tags.LayerZ; tags.QueueRedraw(); } else world.QueueRedraw();
            fog.UpdateFog(); top.QueueRedraw();
            if (MouseInside) TipText = BuildTip(MouseScreen);
        }

        // ---------------- picking ----------------
        public Unit UnitAt(Vector2 w, int side = -1)
        {
            var s = G.S; Unit best = null; double bd = 0.85;
            if (Is3D)   // the floating counters can be clicked too
            {
                float hw = 0.75f * T * tags.LayerZ, hh = 0.5f * T * tags.LayerZ, near = 1e9f;
                foreach (var u in s.Units)
                {
                    if (!WorldLayer.Seen(s, u) || (side >= 0 && u.Side != side)) continue;
                    var o = (Three.TagPos(u) - MouseScreen).Abs();
                    if (o.X <= hw && o.Y <= hh && o.Length() < near) { near = o.Length(); best = u; }
                }
                if (best != null) return best;
            }
            foreach (var u in s.Units)
            {
                if (u.Status == "broken") continue;
                if (u.Side == 1 && (!u.Vis[0] || s.Phase == "plan") && s.Phase != "over") continue;
                if (side >= 0 && u.Side != side) continue;
                double d = Math.Sqrt((u.X - w.X) * (u.X - w.X) + (u.Y - w.Y) * (u.Y - w.Y) * 1.96);
                if (d < bd) { bd = d; best = u; }
            }
            return best;
        }
        public (int Id, Ghost G)? GhostAt(Vector2 w)
        {
            (int, Ghost)? best = null; double bd = 0.85;
            foreach (var kv in G.S.Ghosts)
            {
                var g = kv.Value; double d = Math.Sqrt((g.X - w.X) * (g.X - w.X) + (g.Y - w.Y) * (g.Y - w.Y) * 1.96);
                if (d < bd) { bd = d; best = (kv.Key, g); }
            }
            return best;
        }
        public static bool ReportShown(GameState s, Report r) => r.HasPos && !(s.Time - r.T > Data.DaySeconds * 4 && r.Verified != null);
        public Report ReportAt(Vector2 screen)
        {
            if (!G.ShowReports) return null;
            Report best = null;
            foreach (var r in G.S.Reports)
            {
                if (!ReportShown(G.S, r)) continue;
                if ((ToScreen(r.X, r.Y) - screen).Length() < Mathf.Max(9 * K, (ToScreen(r.X + 0.42, r.Y) - ToScreen(r.X, r.Y)).Length())) best = r;
            }
            return best;
        }

        // ---------------- input ----------------
        public override void _UnhandledInput(InputEvent ev)
        {
            var s = G.S; if (s == null || G.OverlayOpen) return;
            if (ev is InputEventMouseMotion mm)
            {
                MouseScreen = mm.Position; MouseInside = true;
                if (DragPan && Is3D) { if (mm.ShiftPressed) { Three.Turn(mm.Relative / K); PanCamStart = Three.Flat(mm.Position); } else Three.DragTo(PanCamStart, mm.Position); return; }
                if (DragPan) { Cam.Position = PanCamStart - (mm.Position - DragStart) / Z; ClampCam(); return; }
                if (DragDeploy)
                {
                    var u = s.UnitById(DragUnit); var w = ToTiles(mm.Position);
                    if ((mm.Position - DragStart).Length() > 4) DeployMoved = true;
                    if (u != null && DeployMoved && w.X > 1 && w.X < 13.8 && w.Y > 0.6 && w.Y < Data.H - 0.6 && Sim.Map.Passable(w.X, w.Y))
                    {
                        u.X = w.X; u.Y = w.Y; u.HomeX = w.X; u.HomeY = w.Y; u.Order = new Order { Type = "hold", X = w.X, Y = w.Y }; u.Path = null;
                    }
                    return;
                }
                if (DragBox || DragStart != Vector2.Inf)
                {
                    DragNow = mm.Position;
                    if (!DragBox && DragStart != Vector2.Inf && (DragNow - DragStart).Length() > 6 && Input.IsMouseButtonPressed(MouseButton.Left)) DragBox = true;
                }
                return;
            }
            if (ev is InputEventMouseButton mb)
            {
                bool shift = mb.ShiftPressed; MouseScreen = mb.Position;
                if (mb.Pressed && (mb.ButtonIndex == MouseButton.WheelUp || mb.ButtonIndex == MouseButton.WheelDown))
                {
                    if (Is3D) { Three.Zoom(mb.ButtonIndex == MouseButton.WheelUp ? 1 / 1.12f : 1.12f, mb.Position); return; }
                    var before = ToWorldPx(mb.Position);
                    float z = Mathf.Clamp(Z * (mb.ButtonIndex == MouseButton.WheelUp ? 1.12f : 1 / 1.12f), MinZ, 3f * K);
                    Cam.Zoom = new Vector2(z, z);
                    var after = ToWorldPx(mb.Position);
                    Cam.Position += before - after; ClampCam();
                    return;
                }
                if (mb.ButtonIndex == MouseButton.Middle)
                {
                    DragPan = mb.Pressed; DragStart = mb.Pressed ? mb.Position : Vector2.Inf; PanCamStart = Is3D ? Three.Flat(mb.Position) : Cam.Position; return;
                }
                if (mb.ButtonIndex == MouseButton.Right && mb.Pressed) { OnRight(mb.Position, shift); return; }
                if (mb.ButtonIndex != MouseButton.Left) return;
                var w = ToTiles(mb.Position);
                if (mb.Pressed)
                {
                    if (G.Mode != null) return;
                    var u = UnitAt(w, 0);
                    if (s.Phase == "plan" && u != null && !u.Fake)
                    {
                        DragDeploy = true; DeployMoved = false; DragUnit = u.Id; DragStart = mb.Position;
                        if (!G.Selected.Contains(u.Id)) { if (!shift) G.Selected.Clear(); G.Selected.Add(u.Id); }
                        G.Dirty?.Invoke();
                        return;
                    }
                    DragStart = mb.Position; DragNow = mb.Position; DragBox = false;
                    return;
                }
                // released
                if (G.Mode != null) { G.ModeClick(w.X, w.Y, shift, UnitAt(w, 1)); return; }
                if (DragDeploy)
                {
                    DragDeploy = false;
                    if (DeployMoved) { Sim.Visibility(s); Sim.SupplyStep(s); }
                    G.Dirty?.Invoke(); return;
                }
                if (DragStart == Vector2.Inf) return;
                if ((mb.Position - DragStart).Length() > 6) DragBox = true;
                if (DragBox)
                {
                    var box = new Rect2(DragStart, mb.Position - DragStart).Abs();
                    var ids = s.Units.Where(u => u.Side == 0 && !u.Fake && u.Status != "broken" && box.HasPoint(ToScreen(u.X, u.Y))).Select(u => u.Id).ToList();
                    if (!shift) G.Selected.Clear();
                    foreach (var id in ids) if (!G.Selected.Contains(id)) G.Selected.Add(id);
                }
                else
                {
                    var rep = ReportAt(mb.Position); var u = UnitAt(w);
                    if (u != null && u.Side == 0 && !u.Fake)
                    {
                        if (shift) { if (!G.Selected.Remove(u.Id)) G.Selected.Add(u.Id); }
                        else { G.Selected.Clear(); G.Selected.Add(u.Id); }
                    }
                    else if (rep != null) { if (s.Phase == "play") G.Tab = "intel"; else G.PlanTab = "intel"; G.HoverReport = rep.Id; }
                    else if (!shift) G.Selected.Clear();
                }
                DragBox = false; DragStart = Vector2.Inf;
                G.Dirty?.Invoke();
            }
        }

        void OnRight(Vector2 screen, bool shift)
        {
            var s = G.S; if (s.Phase == "over") return;
            if (G.Mode != null) { G.Mode = null; G.Dirty?.Invoke(); return; }
            var units = G.SelUnits(); if (units.Count == 0) return;
            var w = ToTiles(screen);
            var foe = UnitAt(w, 1);
            var gh = foe == null ? GhostAt(w) : null;
            Order o = foe != null ? new Order { Type = "attack", TargetId = foe.Id, X = foe.X, Y = foe.Y }
                : gh != null ? new Order { Type = "attack", X = gh.Value.G.X, Y = gh.Value.G.Y }
                : new Order { Type = "move", X = w.X, Y = w.Y };
            G.GiveOrder(units, o, shift);
        }

        public void MouseLeft() { MouseInside = false; TipText = null; }

        // ---------------- tooltip ----------------
        static string Stars(int n) => new string('★', n) + "[color=#cbbd9c]" + new string('★', 5 - n) + "[/color]";
        string BuildTip(Vector2 screen)
        {
            var s = G.S; if (s == null) return null;
            var w = ToTiles(screen);
            var rep = ReportAt(screen); var u = UnitAt(w); var gh = u == null ? GhostAt(w) : null;
            if (rep != null)
                return "[b]" + rep.Src + "[/b] " + Stars(rep.Rel) + " · " + (rep.Day > 0 ? "day " + rep.Day : "before war") + "\n" + rep.Text +
                    (rep.Verified != null ? "\n[i]" + (rep.Verified == "false" ? "Proved false" : "Confirmed by your troops") + "[/i]" : "");
            if (u != null && u.Side == 0) return UnitTip(u);
            if (u != null)
            {
                var ut = Data.Units[u.Type];
                return "[b]Enemy " + u.Name + "[/b]\n" + ut.Label + ", about " + Math.Round((u.Fake ? u.MaxStr : u.Str) / 100) * 100 + " men" +
                    (u.Status == "routing" || u.Feigning ? "\n[b]Fleeing in disorder[/b]" : "") + (u.Engaged ? "\nEngaged in battle" : "");
            }
            if (gh != null)
            {
                var g = gh.Value.G;
                return "[b]Enemy " + Data.Units[g.Type].Label + "[/b] (last seen day " + (1 + (int)Math.Floor(g.T / Data.DaySeconds)) + ")\nAbout " + Math.Round(g.Apparent / 100) * 100 + " men when seen. It may have moved.";
            }
            if (w.X < 0 || w.Y < 0 || w.X >= Data.W || w.Y >= Data.H) return null;
            var tr = Sim.Map.TerrainAt(w.X, w.Y);
            string h = "[b]" + tr.Name + "[/b] [i](" + tr.Sun + ")[/i]";
            if (tr.Pass) h += "\nMovement ×" + tr.Move + " · Defence ×" + tr.Def + (tr.Sight != 1 ? " · Sight ×" + tr.Sight : "") + (tr.Hides ? "\nHides troops from distant eyes. Good for ambush." : "");
            else h += "\nImpassable";
            if (!Sim.VisGrid[(int)w.Y * Data.W + (int)w.X] && s.Phase == "play") h += "\n[i]Not seen by your troops[/i]";
            return h;
        }
        public static string UnitTip(Unit u)
        {
            if (u.Fake) return "[b]Straw regiment[/b]\nBanners and straw men. Fools distant eyes only.";
            return "[b]" + u.Name + "[/b]\nCaptain " + u.Captain + " (" + Data.Traits[u.Trait].Label + ")\n" +
                Math.Round(u.Str) + " / " + u.MaxStr + " men · morale " + Math.Round(u.Morale) + " · food " + Math.Round(u.Food) +
                "\nFatigue " + Math.Round(u.Fatigue) + (u.Fort > 0.1 ? " · dug in " + Math.Round(u.Fort * 100) + "%" : "") +
                "\nOrder: " + Data.Orders[u.Order.Type].Label + (u.Status == "routing" ? " · [b]ROUTING[/b]" : "") +
                (!u.Supplied ? "\n[b][color=#ff9a7a]Supply line cut[/color][/b]" : "");
        }
    }

    // ------------------------------------------------------------------ drawing helpers
    public partial class InkLayer : Node2D
    {
        protected const float T = G.TILE;
        public LayerPart Part;
        // how many screen pixels one drawing unit covers
        protected virtual float Z => Part == LayerPart.Ground ? MapView.K / 1.5f : Part == LayerPart.Tags ? MapView.K * 0.9f : MapView.I?.Z ?? 1f;
        public float LayerZ => Z;
        protected float Px(float p) => p * MapView.K / Z;
        protected static Vector2 V(double x, double y) => new Vector2((float)x * T, (float)y * T);
        protected int FS(float basePx, float minPx) => Mathf.Max(4, Mathf.RoundToInt(Mathf.Max(minPx * MapView.K, basePx * Z) / Z));

        protected void Text(Font f, Vector2 center, string s, int size, Color c, bool outline = false)
        {
            float w = f.GetStringSize(s, HorizontalAlignment.Left, -1, size).X;
            var p = new Vector2(center.X - w / 2, center.Y);
            if (outline) DrawStringOutline(f, p, s, HorizontalAlignment.Left, -1, size, Mathf.Max(2, size / 5), Ink.Ink_);
            DrawString(f, p, s, HorizontalAlignment.Left, -1, size, c);
        }
        protected void TextLeft(Font f, Vector2 p, string s, int size, Color c) => DrawString(f, p, s, HorizontalAlignment.Left, -1, size, c);

        protected void Poly(Color c, params Vector2[] pts) => DrawColoredPolygon(pts, c);
        protected void Dashed(IList<Vector2> pts, Color c, float width, float dash)
        {
            for (int i = 1; i < pts.Count; i++) DrawDashedLine(pts[i - 1], pts[i], c, width, dash);
        }
        protected void Ring(Vector2 c, float r, Color col, float width, float a0 = 0, float a1 = Mathf.Tau) => DrawArc(c, r, a0, a1, 32, col, width, true);
        protected void DashedRing(Vector2 c, float r, Color col, float width, int segs = 16)
        {
            for (int i = 0; i < segs; i++) { float a = i * Mathf.Tau / segs; DrawArc(c, r, a, a + Mathf.Tau / segs * 0.55f, 4, col, width, true); }
        }
    }

    // ------------------------------------------------------------------ terrain (drawn once)
    public partial class TerrainLayer : InkLayer
    {
        ImageTexture baseTex;

        public override void _Ready()
        {
            TextureFilter = TextureFilterEnum.Linear;
            int pw = Data.W * (int)T, ph = Data.H * (int)T;
            var img = Image.CreateEmpty(pw, ph, false, Image.Format.Rgba8);
            var map = Sim.Map;
            for (int y = 0; y < Data.H; y++)
                for (int x = 0; x < Data.W; x++)
                {
                    var t = (Tile)map.Tiles[y * Data.W + x];
                    var bt = (t == Tile.Road || t == Tile.Town || t == Tile.Shrine) ? Tile.Open : t;
                    var col = Ink.C(Data.Terrain[(int)bt].Color);
                    float n = (float)(0.025 + GameMap.Hash(x, y) * 0.03) * (GameMap.Hash(y, x) > 0.5 ? 1 : -1);
                    col = n > 0 ? col.Lerp(Colors.White, n) : col.Lerp(Colors.Black, -n);
                    img.FillRect(new Rect2I(x * (int)T, y * (int)T, (int)T, (int)T), col);
                }
            // paper speckle
            for (int i = 0; i < 9000; i++)
            {
                int px = (int)(GameMap.Hash(i, 1) * (pw - 2)), py = (int)(GameMap.Hash(i, 2) * (ph - 2));
                float a = (float)(0.04 + GameMap.Hash(i, 7) * 0.06);
                var c0 = img.GetPixel(px, py);
                img.SetPixel(px, py, c0.Lerp(Ink.C(0x3c2814), a));
            }
            baseTex = ImageTexture.CreateFromImage(img);
        }

        public override void _Draw()
        {
            var map = Sim.Map; var font = Ink.WorldItalic; bool solid = Part == LayerPart.Ground;   // 3D models replace these drawings
            DrawTexture(baseTex, Vector2.Zero);
            // roads
            bool IsRoad(int x, int y) { var tt = map.TileAt(x + 0.5, y + 0.5); return tt == Tile.Road || tt == Tile.Bridge || tt == Tile.Town || tt == Tile.Shrine; }
            var roadCol = Ink.C(0xa88d62);
            for (int y = 0; y < Data.H; y++)
                for (int x = 0; x < Data.W; x++)
                {
                    if ((Tile)map.Tiles[y * Data.W + x] != Tile.Road) continue;
                    foreach (var (dx, dy) in new[] { (1, 0), (0, 1), (1, 1), (1, -1) })
                    {
                        if (!IsRoad(x + dx, y + dy)) continue;
                        if (dx != 0 && dy != 0 && (IsRoad(x + dx, y) || IsRoad(x, y + dy))) continue;
                        var a = new Vector2(x * T + 12, y * T + 12); var b = new Vector2((x + dx) * T + 12, (y + dy) * T + 12);
                        DrawLine(a, b, roadCol, 5, true); DrawCircle(a, 2.5f, roadCol); DrawCircle(b, 2.5f, roadCol);
                    }
                }
            for (int y = 0; y < Data.H; y++)
                for (int x = 0; x < Data.W; x++)
                {
                    var t = (Tile)map.Tiles[y * Data.W + x]; float px = x * T, py = y * T;
                    if (solid && (t is Tile.Forest or Tile.Mountain or Tile.Town or Tile.Shrine or Tile.Bridge)) continue;
                    switch (t)
                    {
                        case Tile.Forest:
                            for (int i = 0; i < 3; i++)
                            {
                                float tx = px + 4 + (float)GameMap.Hash(x, y, i) * 16, ty = py + 6 + (float)GameMap.Hash(y, x, i + 3) * 14;
                                DrawRect(new Rect2(tx - 0.7f, ty + 3, 1.4f, 4), Ink.C(0x3f5636));
                                DrawCircle(new Vector2(tx, ty), 4 + (float)GameMap.Hash(x, i, y) * 2, Ink.C(0x56704a));
                            }
                            break;
                        case Tile.Hills:
                            DrawArc(new Vector2(px + 12, py + 18), 8, Mathf.Pi * 1.1f, Mathf.Pi * 1.9f, 10, Ink.C(0x6e502d, 0.75f), 1.4f, true);
                            if (GameMap.Hash(x, y) > 0.5) DrawArc(new Vector2(px + 6, py + 11), 5, Mathf.Pi * 1.1f, Mathf.Pi * 1.9f, 8, Ink.C(0x6e502d, 0.75f), 1.4f, true);
                            break;
                        case Tile.Marsh:
                            for (int i = 0; i < 3; i++) { float my = py + 5 + i * 7, mx = px + 3 + (float)GameMap.Hash(x, y, i) * 8; DrawLine(new Vector2(mx, my), new Vector2(mx + 8, my), Ink.C(0x46645a, 0.7f), 1.2f, true); }
                            DrawLine(new Vector2(px + 15, py + 20), new Vector2(px + 15, py + 13), Ink.C(0x3c5a32, 0.8f), 1.2f, true);
                            DrawLine(new Vector2(px + 15, py + 20), new Vector2(px + 18, py + 14), Ink.C(0x3c5a32, 0.8f), 1.2f, true);
                            break;
                        case Tile.River:
                            {
                                float sy = py + 8 + (float)GameMap.Hash(x, y) * 6;
                                var pts = new Vector2[7];
                                for (int i = 0; i < 7; i++) { float tt = i / 6f; var p0 = new Vector2(px + 3, sy); var p1 = new Vector2(px + 9, py + 4); var p2 = new Vector2(px + 15, py + 10); pts[i] = (1 - tt) * (1 - tt) * p0 + 2 * (1 - tt) * tt * p1 + tt * tt * p2; }
                                DrawPolyline(pts, new Color(0.9f, 0.94f, 0.96f, 0.55f), 1, true);
                                break;
                            }
                        case Tile.Mountain:
                            Poly(Ink.C(0x6e675d), new Vector2(px + 2, py + 22), new Vector2(px + 12, py + 3), new Vector2(px + 22, py + 22));
                            Poly(Ink.C(0xeee8dc), new Vector2(px + 9, py + 9), new Vector2(px + 12, py + 3), new Vector2(px + 15, py + 9));
                            break;
                        case Tile.Bridge:
                            DrawRect(new Rect2(px - 2, py + 6, T + 4, 12), Ink.C(0x7f5d3a));
                            for (int i = 0; i < 6; i++) DrawLine(new Vector2(px - 2 + i * 5, py + 6), new Vector2(px - 2 + i * 5, py + 18), Ink.C(0x4e3822), 1);
                            DrawRect(new Rect2(px - 2, py + 6, T + 4, 12), Ink.C(0x4e3822), false, 1);
                            break;
                        case Tile.Town:
                            for (int i = 0; i < 3; i++)
                            {
                                float hx = px + 3 + (float)GameMap.Hash(x, y, i) * 13, hy = py + 4 + (float)GameMap.Hash(y, x, i) * 12;
                                DrawRect(new Rect2(hx, hy, 6, 5), Ink.C(0x8a6d4d)); DrawRect(new Rect2(hx, hy, 6, 5), Ink.Ink_, false, 1);
                                Poly(Ink.C(0x5b3f2a), new Vector2(hx - 1, hy), new Vector2(hx + 3, hy - 3), new Vector2(hx + 7, hy));
                            }
                            break;
                        case Tile.Shrine:
                            {
                                var c = Ink.C(0x8b1e1e);
                                DrawLine(new Vector2(px + 3, py + 7), new Vector2(px + 21, py + 7), c, 2.5f); DrawLine(new Vector2(px + 5, py + 11), new Vector2(px + 19, py + 11), c, 2.5f);
                                DrawLine(new Vector2(px + 7, py + 7), new Vector2(px + 7, py + 22), c, 2.5f); DrawLine(new Vector2(px + 17, py + 7), new Vector2(px + 17, py + 22), c, 2.5f);
                                break;
                            }
                    }
                }
            // enemy capital walls
            var wall = new Rect2(53 * T - 2, 12 * T - 2, 3 * T + 4, 3 * T + 4);
            Dashed(new[] { wall.Position, wall.Position + new Vector2(wall.Size.X, 0), wall.End, wall.Position + new Vector2(0, wall.Size.Y), wall.Position }, Ink.Ink_, 2, 4);
            // landmark labels
            var labels = new (string, float, float)[]
            {
                ("East heights", 35.5f, 7.2f), ("West heights", 22.5f, 2.6f), ("Kessa", 54.5f, 11.4f), ("Southern marsh", 30, 25.8f),
                ("Southern forest", 42.5f, 31.2f), ("West forest", 13, 27.2f), ("Ancestral Shrine", 45.5f, 36.9f), ("Northern forest", 47, 9.2f),
                ("Lowen", 50.5f, 32.9f), ("Tarsk", 56.5f, 27.9f), ("Hollin", 7.5f, 25.9f), ("Bridge", 30.5f, 13.9f), ("Reed wood", 20, 31.3f), ("Tarsk hills", 52.5f, 27.0f)
            };
            foreach (var (n, lx, ly) in labels) Text(font, new Vector2(lx * T, ly * T), n, 12, new Color(0.17f, 0.14f, 0.125f, 0.78f));
            DrawRect(new Rect2(1.5f, 1.5f, Data.W * T - 3, Data.H * T - 3), new Color(0.17f, 0.14f, 0.125f, 0.6f), false, 3);
        }
    }

    // ------------------------------------------------------------------ fog of war
    public partial class FogLayer : InkLayer
    {
        Image img; ImageTexture tex; public Texture2D Texture => tex;
        public override void _Ready()
        {
            TextureFilter = TextureFilterEnum.Linear;
            img = Image.CreateEmpty(Data.W, Data.H, false, Image.Format.Rgba8);
            tex = ImageTexture.CreateFromImage(img);
        }
        public void UpdateFog()
        {
            var s = G.S; if (s == null) return;
            var vis = Sim.VisGrid; float a = s.Phase == "over" ? 0 : 105 / 255f;
            var fogc = new Color(40 / 255f, 32 / 255f, 24 / 255f, a); var clear = new Color(40 / 255f, 32 / 255f, 24 / 255f, 0);
            for (int y = 0; y < Data.H; y++)
                for (int x = 0; x < Data.W; x++) img.SetPixel(x, y, vis[y * Data.W + x] ? clear : fogc);
            tex.Update(img);
            QueueRedraw();
        }
        public override void _Draw() => DrawTextureRect(tex, new Rect2(0, 0, Data.W * T, Data.H * T), false);
    }

    // ------------------------------------------------------------------ selection box and mode hint
    public partial class TopLayer : InkLayer
    {
        protected override float Z => 1;   // draws in screen pixels
        public override void _Draw()
        {
            var mv = MapView.I; if (mv == null || G.S == null) return;
            if (mv.DragBox)
            {
                var a = mv.DragStart; var b = mv.DragNow;
                var r = new Rect2(new Vector2(Mathf.Min(a.X, b.X), Mathf.Min(a.Y, b.Y)), (a - b).Abs());
                Dashed(new[] { r.Position, r.Position + new Vector2(r.Size.X, 0), r.End, r.Position + new Vector2(0, r.Size.Y), r.Position }, Ink.Gold, Px(1.5f), Px(4));
            }
            if (G.Mode != null && mv.MouseInside)
            {
                var p = mv.MouseScreen + new Vector2(14, -8) * MapView.K;
                int fs = Mathf.RoundToInt(Px(13));
                DrawStringOutline(Ink.WorldBold, p, G.ModeLabel, HorizontalAlignment.Left, -1, fs, Mathf.RoundToInt(Px(4)), new Color(0.96f, 0.93f, 0.85f, 0.9f));
                DrawString(Ink.WorldBold, p, G.ModeLabel, HorizontalAlignment.Left, -1, fs, Ink.Ink_);
            }
        }
    }
}
