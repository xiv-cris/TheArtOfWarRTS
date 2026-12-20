// The HUD: top bar, map area (SubViewport with the map, feed, tooltip),
// side panel (planning / orders / intelligence / supply & tricks) and the
// full-screen sheets (menu, how to play, debrief, field notebook).
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace ArtOfWar
{
    public partial class Hud : Control
    {
        public static Hud I;
        public SubViewport MapViewport;
        SubViewportContainer mapBox;
        Control mapArea;
        VBoxContainer side, feed, sheetBox;
        ScrollContainer sideScroll, sheetScroll;
        Control sheetLayer;
        PanelContainer tip; RichTextLabel tipText;
        Label tDay, tTreas, tSupN, tRes, pausedBadge;
        BarCtl tSup;
        OptionButton tObj;
        Button bPause, b1, b2, b4, bReports, b3D;
        string sideKey = "", currentSheet;
        double sideT;

        static string Stars(int n) => new string('★', n) + "[color=#cbbd9c]" + new string('★', 5 - n) + "[/color]";
        static string Pct(double v) => Math.Round(v) + "%";
        static Color MoraleCol(double m) => m > 55 ? Ink.C(0x5aa055) : m > 32 ? Ink.C(0xd4a52a) : Ink.C(0xd2553a);
        static readonly Color[] RelCol = { Ink.C(0), Ink.C(0xc77d2e), Ink.C(0xc9a227), Ink.C(0x7d9a3a), Ink.C(0x3f8a4a), Ink.C(0x2c6e8a) };
        static string Esc(string s) => s?.Replace("[", "[lb]") ?? "";

        public override void _Ready()
        {
            I = this;
            Theme = Theme_.Build();
            SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            var bg = new ColorRect { Color = Ink.C(0x3a3128) }; bg.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect); AddChild(bg);
            var root = new VBoxContainer(); root.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect); root.AddThemeConstantOverride("separation", 0); AddChild(root);
            root.AddChild(BuildTopBar());
            var mid = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill }; mid.AddThemeConstantOverride("separation", 0); root.AddChild(mid);

            // map area
            mapArea = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill, ClipContents = true };
            mid.AddChild(mapArea);
            mapBox = new SubViewportContainer { Stretch = true }; mapArea.AddChild(mapBox);
            MapViewport = new SubViewport { HandleInputLocally = true };
            mapBox.AddChild(MapViewport);
            MapViewport.AddChild(new MapView());
            mapBox.MouseExited += () => MapView.I?.MouseLeft();

            feed = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            feed.SetAnchorsPreset(LayoutPreset.BottomLeft); feed.GrowVertical = GrowDirection.Begin;
            feed.OffsetLeft = 12; feed.OffsetBottom = -12; feed.CustomMinimumSize = new Vector2(520, 0);
            feed.AddThemeConstantOverride("separation", 4);
            mapArea.AddChild(feed);

            pausedBadge = new Label { Text = "PAUSED · press Space to continue", MouseFilter = MouseFilterEnum.Ignore, HorizontalAlignment = HorizontalAlignment.Center };
            pausedBadge.AddThemeStyleboxOverride("normal", Theme_.Box(new Color(0.17f, 0.14f, 0.125f, 0.85f), Ink.Gold, 1, 4, 6));
            pausedBadge.AddThemeColorOverride("font_color", Ink.C(0xf5e7c0)); pausedBadge.AddThemeFontOverride("font", Theme_.UiBold);
            pausedBadge.SetAnchorsPreset(LayoutPreset.CenterTop); pausedBadge.OffsetTop = 10; pausedBadge.GrowHorizontal = GrowDirection.Both;
            mapArea.AddChild(pausedBadge);

            tip = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore, Visible = false };
            tip.AddThemeStyleboxOverride("panel", Theme_.Box(new Color(0.17f, 0.14f, 0.125f, 0.94f), Ink.C(0x8a7a5c), 1, 4, 8));
            tipText = Pb.Rich("", 13, Ink.C(0xf3ead3)); tipText.CustomMinimumSize = new Vector2(280, 0); tipText.MouseFilter = MouseFilterEnum.Ignore;
            tip.AddChild(tipText); mapArea.AddChild(tip);

            // side panel
            var sidePanel = new PanelContainer { CustomMinimumSize = new Vector2(390, 0), SizeFlagsVertical = SizeFlags.ExpandFill };
            sidePanel.AddThemeStyleboxOverride("panel", Theme_.Box(Theme_.Paper, Ink.C(0x8a7a5c), 0, 0, 12));
            mid.AddChild(sidePanel);
            sideScroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
            sidePanel.AddChild(sideScroll);
            side = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill }; side.AddThemeConstantOverride("separation", 6);
            sideScroll.AddChild(side);

            // sheets (menu, help, debrief, notebook)
            sheetLayer = new Control { Visible = false }; sheetLayer.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect); AddChild(sheetLayer);
            var dim = new ColorRect { Color = new Color(0.1f, 0.08f, 0.06f, 0.72f) }; dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect); sheetLayer.AddChild(dim);
            var center = new CenterContainer(); center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect); sheetLayer.AddChild(center);
            var sheet = new PanelContainer { CustomMinimumSize = new Vector2(920, 0) };
            sheet.AddThemeStyleboxOverride("panel", Theme_.Box(Theme_.Paper, Ink.C(0x6b5d4c), 2, 6, 26));
            center.AddChild(sheet);
            sheetScroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, CustomMinimumSize = new Vector2(860, 600) };
            sheet.AddChild(sheetScroll);
            sheetBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill }; sheetBox.AddThemeConstantOverride("separation", 8);
            sheetScroll.AddChild(sheetBox);
            GetViewport().SizeChanged += FitSheet; FitSheet();

            G.PushLog = PushLog;
            G.Dirty = () => { RenderSide(true); UpdateTop(); };
            G.CenterOn = (x, y) => MapView.I?.CenterOn(x, y);
            G.ShowDebrief = ShowDebrief;
            Sim.OnLog = l => PushLog(l.Text, l.Kind);
        }

        // Render the map at real screen resolution, whatever the UI scale is.
        void FitMap()
        {
            float k = Mathf.Max(0.1f, GetTree().Root.GetFinalTransform().Scale.X);
            var want = (mapArea.Size * k).Round();
            if (MapView.K == k && mapBox.Size == want) return;
            MapView.K = k; mapBox.Scale = Vector2.One / k; mapBox.Size = want;
        }

        public void Toggle3D() { MapView.I?.Set3D(!MapView.I.Is3D); UpdateTop(); }

        void FitSheet()
        {
            var vs = GetViewportRect().Size;
            sheetScroll.CustomMinimumSize = new Vector2(Mathf.Min(860, vs.X - 120), Mathf.Max(300, vs.Y - 140));
        }

        Control BuildTopBar()
        {
            var bar = new PanelContainer();
            bar.AddThemeStyleboxOverride("panel", Theme_.Box(Theme_.Bar, Ink.C(0x15110e), 0, 0, 7));
            var h = new HBoxContainer(); h.AddThemeConstantOverride("separation", 9); bar.AddChild(h);
            Label L(string t, bool b = false) { var l = new Label { Text = t, VerticalAlignment = VerticalAlignment.Center }; l.AddThemeColorOverride("font_color", Theme_.BarText); if (b) l.AddThemeFontOverride("font", Theme_.UiBold); return l; }
            var title = L("The Art of War", true); title.AddThemeFontSizeOverride("font_size", 17); title.AddThemeColorOverride("font_color", Ink.C(0xe7c56a)); h.AddChild(title);
            tDay = L("", true); tDay.CustomMinimumSize = new Vector2(170, 0); h.AddChild(tDay);
            h.AddChild(L("Treasury")); tTreas = L("", true); tTreas.CustomMinimumSize = new Vector2(44, 0); h.AddChild(tTreas);
            h.AddChild(L("Public support"));
            tSup = new BarCtl(0.7f, Ink.C(0x8fd17a), 10) { CustomMinimumSize = new Vector2(90, 10), SizeFlagsHorizontal = SizeFlags.ShrinkBegin, SizeFlagsVertical = SizeFlags.ShrinkCenter }; h.AddChild(tSup);
            tSupN = L("", true); h.AddChild(tSupN);
            h.AddChild(L("Enemy resolve")); tRes = L("", true); tRes.CustomMinimumSize = new Vector2(96, 0); h.AddChild(tRes);
            h.AddChild(L("Objective"));
            tObj = new OptionButton { FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(190, 0) };
            foreach (var k in Data.ObjectiveKeys) tObj.AddItem(Data.Objectives[k].Label);
            tObj.ItemSelected += i => { if (G.S != null) G.ChangeObjective(Data.ObjectiveKeys[i]); };
            h.AddChild(tObj);
            h.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
            Button TB(string t, Action a, string tipText) { var b = Pb.Btn(t, a, false, tipText); h.AddChild(b); return b; }
            bPause = TB("❚❚", () => { if (G.S?.Phase == "play") G.SetSpeed(0); }, "Pause (Space)");
            b1 = TB("1×", () => G.SetSpeed(1), "Normal speed (1)");
            b2 = TB("2×", () => G.SetSpeed(2), "Fast (2)");
            b4 = TB("4×", () => G.SetSpeed(4), "Fastest (3)");
            bReports = TB("Reports", () => { G.ShowReports = !G.ShowReports; UpdateTop(); }, "Show or hide intelligence markers on the map");
            b3D = TB("3D view", Toggle3D, "Switch between the flat map and the 3D view (V)");
            TB("How to play", ShowHelp, "Rules and controls");
            TB("Menu", () => { G.Paused = true; ShowMenu(); }, "Main menu");
            return bar;
        }

        void SetOn(Button b, bool on) { b.RemoveThemeStyleboxOverride("normal"); if (on) Theme_.OnButton(b, true); }

        public void UpdateTop()
        {
            var s = G.S; if (s == null) return;
            var P = s.Sides[0]; var E = s.Sides[1];
            tDay.Text = s.Phase == "plan" ? "Planning · " + (int)(G.PlanTimer / 60) + ":" + ((int)(G.PlanTimer % 60)).ToString("00") + " left" : "Day " + s.Day + " of " + Data.MaxDays;
            tTreas.Text = Math.Round(P.Treasury).ToString();
            tTreas.AddThemeColorOverride("font_color", P.Treasury < 300 ? Ink.C(0xff9a7a) : Theme_.BarText);
            tSup.Frac = (float)P.Support / 100; tSup.Col = P.Support > 45 ? Ink.C(0x8fd17a) : P.Support > 25 ? Ink.C(0xe7c14c) : Ink.C(0xe8643c); tSup.QueueRedraw();
            tSupN.Text = Math.Round(P.Support).ToString();
            double r = E.Support;
            tRes.Text = r > 55 ? "Firm" : r > 38 ? "Wavering" : r > 22 ? "Shaken" : "Near collapse";
            string obj = s.Phase == "plan" ? s.Planning.Objective : P.Objective;
            int idx = Array.IndexOf(Data.ObjectiveKeys, obj ?? "decisive");
            if (s.Phase == "plan" && s.Planning.Objective == null) { if (tObj.Selected != -1) tObj.Selected = -1; tObj.Text = "Choose…"; }
            else if (tObj.Selected != idx) tObj.Selected = idx;
            tObj.Disabled = s.Phase == "over";
            SetOn(bPause, G.Paused && s.Phase == "play"); SetOn(b1, !G.Paused && G.Speed == 1 && s.Phase == "play"); SetOn(b2, !G.Paused && G.Speed == 2); SetOn(b4, !G.Paused && G.Speed == 4);
            SetOn(bReports, G.ShowReports); SetOn(b3D, MapView.I?.Is3D == true);
            int nd = G.Drafts.Count;
            pausedBadge.Text = G.Draft ? "DRAFTING ORDERS · " + (nd == 0 ? "give each regiment its orders" : nd + (nd == 1 ? " regiment" : " regiments") + " ready · press Enter to send") + (G.Paused ? " · paused" : "") : "PAUSED · press Space to continue";
            pausedBadge.Visible = (G.Paused || G.Draft) && s.Phase == "play" && !G.OverlayOpen;
        }

        // ---------------- feed ----------------
        public void PushLog(string text, string kind)
        {
            if (feed == null) return;
            var l = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(520, 0), MouseFilter = MouseFilterEnum.Ignore };
            var border = kind == "good" ? Ink.C(0x5aa055) : kind == "bad" ? Ink.C(0xd2553a) : Ink.C(0xb9a888);
            var sb = Theme_.Box(new Color(0.17f, 0.14f, 0.125f, 0.86f), border, 0, 3, 6); sb.BorderWidthLeft = 4;
            l.AddThemeStyleboxOverride("normal", sb); l.AddThemeColorOverride("font_color", Ink.C(0xf3ead3)); l.AddThemeFontSizeOverride("font_size", 13);
            feed.AddChild(l);
            while (feed.GetChildCount() > 6) { var c = feed.GetChild(0); feed.RemoveChild(c); c.QueueFree(); }
            GetTree().CreateTimer(12.5).Timeout += () => { if (IsInstanceValid(l)) l.QueueFree(); };
        }
        public void ClearFeed() { foreach (Node c in feed.GetChildren()) c.QueueFree(); }

        // ---------------- per frame ----------------
        public override void _Process(double delta)
        {
            FitMap();
            sideT -= delta;
            if (sideT <= 0) { sideT = 0.4; RenderSide(false); UpdateTop(); }
            var mv = MapView.I;
            if (mv != null && mv.MouseInside && !G.OverlayOpen && !string.IsNullOrEmpty(mv.TipText) && !mv.DragBox && !mv.DragPan)
            {
                if (tipText.Text != mv.TipText) tipText.Text = mv.TipText;
                tip.Visible = true; tip.ResetSize(); var mouse = mv.MouseScreen / MapView.K;
                var p = mouse + new Vector2(16, 14); var sz = tip.Size; var area = mapArea.Size;
                if (p.X + sz.X > area.X) p.X = mouse.X - sz.X - 10;
                if (p.Y + sz.Y > area.Y) p.Y = mouse.Y - sz.Y - 10;
                tip.Position = p;
            }
            else tip.Visible = false;
        }

        public override void _UnhandledKeyInput(InputEvent ev)
        {
            if (ev is not InputEventKey k || !k.Pressed || k.Echo) return;
            var s = G.S; if (s == null) return;
            if (k.Keycode == Key.F11)
            {
                var w = GetWindow();
                if (w.Mode == Window.ModeEnum.Fullscreen) { w.Mode = Window.ModeEnum.Windowed; w.Mode = Window.ModeEnum.Maximized; }
                else w.Mode = Window.ModeEnum.Fullscreen;
                return;
            }
            if (G.OverlayOpen)
            {
                if (k.Keycode == Key.Escape) { if (currentSheet == "menu" && s.Phase == "play") HideSheet(); else if (currentSheet != "menu") CloseSheet(); }
                return;
            }
            switch (k.Keycode)
            {
                case Key.Space: if (s.Phase == "play") G.SetSpeed(0); return;
                case Key.Key1: G.SetSpeed(1); return;
                case Key.Key2: G.SetSpeed(2); return;
                case Key.Key3: G.SetSpeed(4); return;
                case Key.V: Toggle3D(); return;
                case Key.Home: MapView.I?.Fit(); return;
                case Key.Q: G.ToggleDraft(); return;
                case Key.Enter: case Key.KpEnter: G.SendDrafts(); return;
                case Key.Escape: G.Mode = null; G.Selected.Clear(); G.Dirty(); return;
            }
            string up = OS.GetKeycodeString(k.Keycode).ToUpper();
            foreach (var key in Data.OrderKeys)
                if (Data.Orders[key].Key == up && G.SelUnits().Count > 0 && s.Phase != "over") { G.StartMode(key); return; }
        }

        // ================================================================ side panel
        public void RenderSide(bool force)
        {
            var s = G.S; if (s == null) return;
            var pb = new Pb();
            if (s.Phase == "plan") PlanPanel(pb, s); else PlayPanel(pb, s);
            string key = pb.K.ToString();
            if (force || key != sideKey)
            {
                if (key == sideKey && !force) return;
                float scroll = sideScroll.ScrollVertical;
                pb.BuildInto(side); sideKey = key;
                Callable.From(() => sideScroll.ScrollVertical = (int)scroll).CallDeferred();
            }
        }

        void ReportsList(Pb pb, GameState s, int limit = 60)
        {
            var list = s.Reports.AsEnumerable().Reverse().Take(limit).ToList();
            if (list.Count == 0) { pb.Hint("No reports yet."); return; }
            foreach (var r in list)
            {
                string ver = r.Verified == "false" ? " · proved false" : r.Verified == "confirmed" ? " · confirmed" : "";
                bool isNew = s.Time - r.T < Data.DaySeconds * 0.5 && s.Phase == "play";
                int id = r.Id;
                pb.Card("rep" + r.Id + ver + isNew + (G.HoverReport == r.Id), r.Verified == "false" ? Ink.C(0x999999) : RelCol[Math.Clamp(r.Rel, 0, 5)], v =>
                {
                    v.AddChild(Pb.Rich("[b]" + r.Src + "[/b] " + Stars(r.Rel) + "   [color=#6b5d4c]" + (r.Day > 0 ? "day " + r.Day : "before war") + ver + (isNew ? " · [b]new[/b]" : "") + "[/color]", 12));
                    v.AddChild(Pb.Rich(r.Verified == "false" ? "[color=#8a8070]" + Esc(r.Text) + "[/color]" : Esc(r.Text), 13));
                }, () => { if (r.HasPos) G.CenterOn(r.X, r.Y); G.HoverReport = id; }, () => G.HoverReport = id,
                G.HoverReport == r.Id ? Ink.C(0xfff6d8) : (Color?)null);
            }
        }

        List<(string Name, string Desc, string You, string Them, string Lead)> Factors(GameState s)
        {
            int good = s.Units.Count(u => u.Side == 0 && u.Type != "general" && !u.Fake && (Sim.Map.TileAt(u.X, u.Y) == Tile.Hills || Sim.Map.TileAt(u.X, u.Y) == Tile.Forest));
            int calc = Sim.CalcItems(s).Count(c => c.Done);
            return new()
            {
                ("The Way", "Loyalty and public support", "Support " + Math.Round(s.Sides[0].Support), "Support ~" + Math.Round(s.Sides[1].Support / 5) * 5, "you"),
                ("Heaven", "Weather and season", "Clear autumn, dry roads", "Same sky", "even"),
                ("Earth", "Terrain", good >= 2 ? good + " regiments on strong ground" : "Mostly open ground", "Holds the heights over the bridge", good >= 2 ? "even" : "enemy"),
                ("The Commander", "Preparation of the general", calc + " of 7 calculations", "Experienced, character unknown", calc >= 5 ? "you" : calc >= 3 ? "even" : "enemy"),
                ("Method", "Supply and discipline", "Short lines from your base", "Stocked forward camps", "even"),
            };
        }

        void PlanPanel(Pb pb, GameState s)
        {
            var pl = s.Planning; string t = G.PlanTab;
            if (t == "intel") pl.ReadIntel = true;
            if (t == "general") pl.ReadRecord = true;
            pb.H2("Planning in the temple");
            pb.Hint("The war has not begun. Orders given now take effect instantly when it starts. Once it starts, every order travels by rider.");
            pb.Button("Begin the campaign", G.BeginBattle, primary: true);
            var items = Sim.CalcItems(s);
            pb.H3("Calculations (" + items.Count(i => i.Done) + " of 7)");
            pb.Text(string.Join("\n", items.Select(i => (i.Done ? "[color=#3f8a4a]✔[/color] " : "[color=#a8987a]○[/color] ") + i.Text)), 13);
            pb.Hint("Each calculation raises starting morale. Five or more also gives prepared positions and faster riders.");
            var tabs = new[] { ("intel", "Intelligence"), ("general", "Enemy general"), ("factors", "Five factors"), ("objective", "Objective"), ("deploy", "Deploy") };
            pb.Flow("ptabs" + t, tabs.Select(x => (x.Item2, (Action)(() => { G.PlanTab = x.Item1; G.Dirty(); }), t == x.Item1, (string)null)).ToArray());
            if (t == "intel")
            {
                pb.Hint("Every report has a source and a reliability rating. Some are false. Markers show on the map; hover for details.");
                ReportsList(pb, s);
            }
            else if (t == "general")
            {
                pb.Card("gen", Ink.E, v => { v.AddChild(Pb.Rich("[b]" + Data.EnemyGeneral + "[/b]", 16)); v.AddChild(Pb.Rich("Commander of the Kessa army", 12, Theme_.Muted)); });
                pb.H3("Known record (hearsay)");
                foreach (var f in s.AI.RecordFaults) pb.Card("rec" + f, Ink.C(0xc9a227), v => v.AddChild(Pb.Rich(Data.Faults[f].Record, 13)));
                pb.Hint("Every general has a weakness. His will show in how he fights, not in what people say about him. Watch what he does.");
            }
            else if (t == "factors")
            {
                var fs = Factors(s);
                var rows = fs.Select(f => new[] { "[b]" + f.Name + "[/b]\n[color=#6b5d4c]" + f.Desc + "[/color]", (f.Lead == "you" ? "[color=#2f5d8a][b]" : "") + f.You + (f.Lead == "you" ? "[/b][/color]" : ""), (f.Lead == "enemy" ? "[color=#a8322d][b]" : "") + f.Them + (f.Lead == "enemy" ? "[/b][/color]" : "") }).ToList();
                pb.Table("factors", new[] { "Factor", "You", "Enemy" }, rows, new float[] { 110, 100, 100 });
                pb.Hint("You lead in [b]" + fs.Count(f => f.Lead == "you") + "[/b], the enemy in [b]" + fs.Count(f => f.Lead == "enemy") + "[/b]. Deploy well and plan fully to change this.");
            }
            else if (t == "objective")
            {
                foreach (var k in Data.ObjectiveKeys)
                {
                    var o = Data.Objectives[k]; string kk = k;
                    pb.Button(o.Label + "  ·  " + o.Desc, () => G.ChangeObjective(kk), pl.Objective == k, key: "obj");
                }
                pb.Hint("You can change the objective during the war, but your officers need time to adjust: riders travel slower for two days.");
            }
            else
            {
                pb.Hint("Drag regiments anywhere inside the blue zone. Hills and forest are strong ground. Select a regiment, then use the buttons below, or right-click the map to give it an opening order.");
                pb.Flow("deploybtns" + (G.Mode == "fallback"),
                    ("Mark selected as reserve", () => { foreach (var u in G.SelUnits()) if (u.Type != "general") u.Reserve = !u.Reserve; G.Dirty(); }, false, "Reserves start with extra morale. Keep one back to answer surprises."),
                    ("Set fallback position", () => G.StartMode("fallback"), G.Mode == "fallback", "Where routed troops rally."));
                SelectedPanel(pb, s, true);
            }
        }

        void SelectedPanel(Pb pb, GameState s, bool planning)
        {
            var us = G.SelUnits();
            if (us.Count == 0)
            {
                pb.H3("Your regiments");
                pb.Hint("Click a regiment or drag a box to select. Right-click the map to move or attack.");
                foreach (var u in s.Units.Where(u => u.Side == 0 && !u.Fake && u.Status != "broken"))
                {
                    int id = u.Id; int m = (int)Math.Round(u.Morale);
                    string st = u.Status == "routing" ? "[color=#a8322d][b]ROUTING[/b][/color]" : Data.Orders[u.Order.Type].Label;
                    pb.Card("ul" + id + st + m / 3 + u.Reserve, u.Status == "routing" ? Ink.E : Ink.P, v =>
                    {
                        v.AddChild(Pb.Rich("[b]" + u.Name + "[/b]   [color=#6b5d4c]" + st + (u.Reserve ? " · reserve" : "") + "[/color]", 13));
                        v.AddChild(new BarCtl((float)u.Morale / 100, MoraleCol(u.Morale), 5));
                    }, () => { G.Selected.Clear(); G.Selected.Add(id); G.Dirty(); });
                }
                return;
            }
            pb.H3("Selected (" + us.Count + ")");
            foreach (var u in us.Take(4))
            {
                var msg = s.Messengers.FirstOrDefault(m => m.UnitId == u.Id && m.Side == 0);
                var dep = s.DepotById(u.SupplyDepot);
                var tr = Data.Traits[u.Trait];
                string supply = planning ? "" : "Supply: " + (!u.Supplied ? "[color=#a8322d][b]line cut![/b][/color]" : (dep != null ? dep.Name : "none") + ", " + Pct(u.SupplyEff * 100) + " delivered");
                string ord = "Order: [b]" + Data.Orders[u.Order.Type].Label + "[/b]" + (u.Order.Forced ? " (forced march)" : "") + (u.Fort > 0.1 ? " · dug in " + Pct(u.Fort * 100) : "") +
                    (u.Surrounded == 2 ? " · [b]surrounded[/b]" : "") + (u.Flanked ? " · [b]flanked[/b]" : "") + (u.Queue.Count > 0 ? " · then " + string.Join(", ", u.Queue.Select(q => Data.Orders[q.Type].Label.ToLower())) : "");
                string key = "sel" + u.Id + (int)u.Str / 20 + (int)u.Morale + (int)u.Food + (int)u.Fatigue / 3 + supply + ord + (msg?.Order.Type ?? "") + u.Status;
                pb.Card(key, u.Status == "routing" ? Ink.E : Ink.P, v =>
                {
                    v.AddChild(Pb.Rich("[b]" + u.Name + "[/b]   [color=#6b5d4c]" + Math.Round(u.Str) + " / " + u.MaxStr + " men[/color]", 14));
                    v.AddChild(Pb.Rich("Captain " + u.Captain + " · [b]" + tr.Label + "[/b]: " + tr.Desc, 12, Theme_.Muted));
                    void Row(string label, double val, double max, Color c, string extra = "")
                    {
                        v.AddChild(Pb.Rich(label + "  [b]" + Math.Round(val) + "[/b]" + extra, 12));
                        v.AddChild(new BarCtl((float)(val / max), c, 5));
                    }
                    Row("Morale", u.Morale, 100, MoraleCol(u.Morale), u.Status == "routing" ? "  [color=#a8322d][b]ROUTING[/b][/color]" : "");
                    Row("Food", u.Food, 100, u.Food > 30 ? Ink.C(0xc9a24d) : Ink.C(0xc0392b));
                    Row("Fatigue", u.Fatigue, 100, Ink.C(0x8a7f9a));
                    if (!planning) v.AddChild(Pb.Rich(supply, 12));
                    v.AddChild(Pb.Rich(ord, 12));
                    if (msg != null) v.AddChild(Pb.Rich("[color=#2f5d8a]A rider is on the way with new orders: " + Data.Orders[msg.Order.Type].Label + ".[/color]", 12));
                });
            }
            if (us.Count > 4) pb.Hint("…and " + (us.Count - 4) + " more.");
            var btns = Data.OrderKeys.Select(k => (Data.Orders[k].Label + " [" + Data.Orders[k].Key + "]", (Action)(() => G.StartMode(k)), G.Mode == k, Data.Orders[k].Intent)).ToList();
            btns.Add(("Forced march " + (G.Forced ? "on" : "off"), () => { G.Forced = !G.Forced; G.Dirty(); }, G.Forced, "Units move 50% faster but tire quickly. Tired troops fight badly."));
            pb.Flow("orders" + G.Mode + G.Forced, btns.ToArray());
            var mode = G.Mode != null && Data.Orders.ContainsKey(G.Mode) ? Data.Orders[G.Mode] : null;
            pb.Hint(mode != null ? "[b]" + mode.Label + ":[/b] " + mode.Intent : "Hover over an order to see its intent. Captains act on the intent when things change. Hold Shift while giving an order to add it as a waypoint.");
            if (!planning)
            {
                bool cf = us.All(u => u.Campfires);
                pb.Button("Extra campfires " + (cf ? "on" : "off") + " (15/day each)", () => { bool on = !G.SelUnits().All(u => u.Campfires); foreach (var u in G.SelUnits()) u.Campfires = on; G.Dirty(); }, cf,
                    "The enemy will think these regiments are twice as strong. Costs 15 treasury per regiment per day.");
            }
        }

        void DraftPanel(Pb pb, GameState s)
        {
            pb.Button(G.Draft ? "Stop drafting and discard [Q]" : "Draft several orders [Q]", G.ToggleDraft, G.Draft, "Give different orders to different regiments, then send them all at the same moment.");
            if (!G.Draft) return;
            if (G.Drafts.Count == 0) { pb.Hint("Nothing is sent yet. Select a regiment, give it an order, then do the next one. Hold Shift to chain orders."); return; }
            foreach (var (id, chain) in G.Drafts)
            {
                var u = s.UnitById(id); if (u == null) continue;
                pb.Text("• [b]" + u.Name + "[/b]: " + string.Join(", then ", chain.Select(o => Data.Orders[o.Type].Label.ToLower() + " " + Sim.PlaceName(o.X, o.Y))), 13);
            }
            pb.Button("Send all orders [Enter]", G.SendDrafts, primary: true);
        }

        void PlayPanel(Pb pb, GameState s)
        {
            if (s.Phase == "over")
            {
                pb.H2("The war is over");
                pb.Text(Esc(s.Result?.Title ?? ""));
                pb.Button("Open the debrief", ShowDebrief, primary: true);
                return;
            }
            string t = G.Tab;
            if (t == "intel") s.NewReports = 0;
            pb.Flow("tabs" + t + s.NewReports,
                ("Orders", () => { G.Tab = "orders"; G.Dirty(); }, t == "orders", null),
                ("Intelligence" + (s.NewReports > 0 ? " (" + s.NewReports + " new)" : ""), () => { G.Tab = "intel"; G.Dirty(); }, t == "intel", null),
                ("Supply & tricks", () => { G.Tab = "tools"; G.Dirty(); }, t == "tools", null));
            if (t == "orders") { DraftPanel(pb, s); SelectedPanel(pb, s, false); }
            else if (t == "intel")
            {
                pb.Hint("Click a report to look at that place. Trust what is expensive to fake. Check rumours with your own eyes.");
                ReportsList(pb, s);
            }
            else
            {
                pb.H3("Supply");
                pb.Hint("Regiments draw food along the dashed lines. Green is good, amber means the line is long and carries less, red means it is cut. Hungry troops lose morale, then strength, then desert.");
                pb.Button("Build forward depot (150)", () => G.StartMode("depot"), G.Mode == "depot");
                foreach (var d in s.Depots.Where(d => d.Side == 0))
                    pb.Text("• " + d.Name + (d.Kind == "home" ? "" : ": stock " + Math.Round(d.Stock / 10) * 10 + (d.Linked ? "" : " [color=#a8322d](cut off)[/color]")), 13);
                pb.H3("Deception");
                pb.Hint("The enemy only knows what his own troops see. A trick can be exposed if his scouts come close.");
                pb.Flow("decep" + G.Mode, ("Decoy camp (100)", () => G.StartMode("decoy"), G.Mode == "decoy", "Empty tents and extra fires. The enemy counts it as 2,400 men."),
                    ("Straw regiment (60)", () => G.StartMode("dummy"), G.Mode == "dummy", "Banners and straw men. Fools distant eyes only."));
                pb.Hint("Also: give a regiment the [b]Feigned retreat[/b] order, or turn on [b]Extra campfires[/b] in its Orders panel.");
                pb.H3("Command");
                pb.Button("Move fallback position", () => G.StartMode("fallback"), G.Mode == "fallback");
                pb.Hint("Orders travel by rider from your headquarters (the flag). Keep it close to the action, but safe. Riders can be captured.");
            }
        }

        // ================================================================ sheets
        void ShowSheet(string name, Pb pb)
        {
            pb.BuildInto(sheetBox);
            currentSheet = name; sheetLayer.Visible = true; G.OverlayOpen = true;
            Callable.From(() => sheetScroll.ScrollVertical = 0).CallDeferred();
            UpdateTop();
        }
        public void HideSheet() { sheetLayer.Visible = false; G.OverlayOpen = false; currentSheet = null; UpdateTop(); }
        void CloseSheet()
        {
            HideSheet();
            if (G.S?.Phase == "over") ShowDebrief();
            else if (G.S == null || (G.S.Phase == "plan" && !started)) ShowMenu();
        }
        bool started;

        public void ShowMenu()
        {
            var nb = G.LoadNotebook(); var s = G.S;
            var pb = new Pb();
            pb.H1("The Art of War");
            pb.Text("A pausable strategy game about commanding, not clicking. Plan before battle, read an enemy who lies to you, keep your army fed, break morale instead of killing every soldier, and score highest when you win without fighting.", 15);
            pb.Gap(4);
            if (s != null && (s.Phase == "play" || (s.Phase == "plan" && started))) pb.Button("Return to the war", HideSheet, primary: true);
            pb.Button("Begin a new war", () => { started = true; HideSheet(); ClearFeed(); G.NewMatch(); MapView.I?.Fit(); }, primary: !(s != null && s.Phase == "play"));
            pb.Button("How to play", ShowHelp);
            pb.Button("Field notebook (" + nb.Principles.Count + " of " + Data.Principles.Count + " principles)", ShowNotebook);
            pb.Button("Quit", () => GetTree().Quit());
            if (nb.History.Count > 0)
            {
                pb.H2("Your last wars");
                pb.Table("hist", new[] { "#", "Result", "Score", "What decided it" },
                    nb.History.AsEnumerable().Reverse().Take(5).Select(m => new[] { m.N.ToString(), Esc(m.Title), m.Score.ToString(), Esc(string.Join(", ", m.Principles)) }).ToList(),
                    new float[] { 20, 330, 50, 260 });
            }
            pb.Hint("Prototype build: one map, one river crossing, one enemy general with a hidden fault. Supply, morale and routing, and deception with intelligence reports.");
            ShowSheet("menu", pb);
        }

        void ShowHelp()
        {
            G.Paused = true;
            var pb = new Pb();
            pb.H1("How to play");
            pb.H2("Your job");
            pb.Text("You are the general, not every soldier. You beat the enemy by making him give up: break his supply, his morale and his court's will to fight. A bloodless win scores highest. A long or costly war can lose even if you win the battles.");
            pb.H2("The war in four phases");
            pb.Text("1. [b]Plan.[/b] Read the reports, study the enemy general, pick an objective, deploy, set a fallback and a reserve, and give opening orders.\n2. [b]Maneuver.[/b] Scout, probe, deceive and guard your supply lines.\n3. [b]Battle.[/b] Orders go out by rider. Break morale, do not count bodies.\n4. [b]Debrief.[/b] See what really decided the war, and replay any turning point.");
            pb.H2("Winning and losing");
            pb.Text("Best to worst: the enemy surrenders without battle; his army routs after a short fight; it is destroyed in long fighting; his capital falls to siege; a pyrrhic win that ruins your treasury or support. You lose if public support hits zero, your army breaks, or your base falls.");
            pb.H2("Controls");
            pb.Text("• [b]Left-click[/b] or drag a box: select regiments. Shift adds to the selection.\n• [b]Right-click[/b]: move, or attack an enemy under the cursor. Hold [b]Shift[/b] while giving an order to add it as a waypoint after the current one, so you can send troops the long way round.\n• [b]Order keys[/b]: M move, A attack, H hold, P probe, F feigned retreat, B ambush, R raid. Then click the target. Right-click cancels.\n• [b]Q[/b]: draft orders for several regiments, then press [b]Enter[/b] to send them all at once.\n• [b]V[/b]: switch between the flat map and the 3D view. In 3D, hold [b]Shift[/b] and middle-drag to turn and tilt the camera. [b]Home[/b] resets the view.\n• [b]F11[/b]: switch between fullscreen and a window.\n• [b]Space[/b] pause (always allowed), [b]1 2 3[/b] speed, [b]mouse wheel[/b] zoom, [b]arrow keys[/b] or middle-drag to pan. [b]Esc[/b] clears the selection.");
            pb.H2("What to watch");
            pb.Text("• [b]Riders[/b]: orders travel from your headquarters at rider speed, and riders can be caught.\n• [b]Captains[/b]: bold, cautious, loyal or ambitious. They act on your intent when things change.\n• [b]Supply lines[/b]: dashed lines to your depots. Cut ones turn red. Hungry troops lose morale and then desert.\n• [b]Morale[/b]: units break and run long before they die. Flank attacks, hunger, fatigue and nearby routs lower it. A surrounded unit with no way out fights to the end.\n• [b]Fog and reports[/b]: you see only what your troops see. Everything else is a report with a source and reliability. Some are lies. Ghost counters mark where enemies were last seen.\n• [b]Terrain[/b]: hover the map. Heights defend well, forests hide troops, the bridge is a deathtrap.\n• [b]Cost[/b]: each day costs treasury and public support.");
            pb.Gap(6);
            pb.Button("Back", CloseSheet, primary: true);
            ShowSheet("help", pb);
        }

        public void ShowDebrief()
        {
            var s = G.S; var r = s?.Result; if (r == null) return;
            G.Paused = true;
            G.RecordNotebook(s);
            var P = s.Sides[0]; var E = s.Sides[1]; var ai = s.AI; var F = Data.Faults[ai.Fault];
            var pb = new Pb();
            pb.H1(Esc(r.Title));
            pb.Text("[font_size=40][b]" + r.Score + "[/b][/font_size]  points");
            pb.Table("score", new[] { "Score", "" }, r.PartNames.Select((n, i) => new[] { n, r.PartValues[i].ToString() }).ToList(), new float[] { 260, 60 });
            pb.Table("stats", new[] { "", "You", "Enemy" }, new List<string[]>
            {
                new[] { "Men lost", Math.Round(P.Cas + P.Deserted) + " (" + Pct(r.PLoss * 100) + ")", Math.Round(E.Cas + E.Deserted) + " (" + Pct(r.ELoss * 100) + ")" },
                new[] { "Treasury left", Math.Round(P.Treasury) + " / " + P.Treasury0, Math.Round(E.Treasury).ToString() },
                new[] { "Public support", Math.Round(P.Support).ToString(), Math.Round(E.Support).ToString() },
                new[] { "Days of war", r.Days + " (" + r.CombatDays + " with fighting)", "" },
            }, new float[] { 160, 200, 200 });
            var ranks = new[] { "Enemy surrenders without battle", "Enemy gives up after a short, decisive fight", "Enemy beaten only after prolonged fighting", "Enemy capital taken by siege", "Pyrrhic victory: you won, but ruined your state" };
            pb.Text(string.Join("\n", ranks.Select((x, i) => (r.Rank == i + 1 ? "[b][color=#2f5d8a]" : "[color=#6b5d4c]") + (i + 1) + ". " + x + (r.Rank == i + 1 ? "  ← you[/color][/b]" : "[/color]"))), 13);

            pb.H2("Turning points");
            var tps = G.TurningPoints(s);
            if (tps.Count == 0) pb.Hint("Nothing decisive happened.");
            foreach (var e in tps)
            {
                var pr = Data.Principles[e.Principle]; double t = e.T; var ev = e;
                pb.Card("tp" + e.Id, e.Good ? Ink.C(0x5aa055) : Ink.C(0xd2553a), v =>
                {
                    v.AddChild(Pb.Rich("[color=#6b5d4c][b]Day " + ev.Day + "[/b][/color]", 12));
                    v.AddChild(Pb.Rich(Esc(ev.Text), 14));
                    v.AddChild(Pb.Rich("[color=#6b5d4c]Ch. " + pr.Ch + " · " + pr.Chapter + "[/color]   [b]" + pr.Name + "[/b]", 13));
                    v.AddChild(Pb.Rich("[i]“" + pr.Quote + "”[/i]", 13, Ink.C(0x5a4a38)));
                    if (ev.Type != "surrender" && ev.Type != "plans")
                    {
                        var b = Pb.Btn("Replay from day " + ev.Day, () => { HideSheet(); ClearFeed(); G.ReplayFrom(t); });
                        b.SizeFlagsHorizontal = SizeFlags.ShrinkBegin; v.AddChild(b);
                    }
                });
            }

            pb.H2("The enemy general's hidden fault");
            if (G.Guessed == null)
            {
                pb.Text("Before the reveal: which fault do you think " + Data.EnemyGeneral + " had?");
                var btns = Data.FaultKeys.Select(k => (Data.Faults[k].Label, (Action)(() => { G.Guessed = k; ShowDebrief(); }), false, (string)null)).ToList();
                btns.Add(("I could not tell", () => { G.Guessed = "none"; ShowDebrief(); }, false, null));
                pb.Flow("guess", btns.ToArray());
            }
            else
            {
                bool right = G.Guessed == ai.Fault;
                bool used = ai.Exploited.Contains(ai.Fault) || (ai.Triggered.ContainsKey(ai.Fault) && r.Win);
                pb.Text("[b]" + F.Label + ".[/b] " + F.Behaviour + " " + (G.Guessed == "none" ? "You did not name a fault." : right ? "[color=#3f8a4a][b]You read him correctly.[/b][/color]" : "You guessed " + Data.Faults[G.Guessed].Label.ToLower() + "."));
                pb.Table("fault", new[] { "", "" }, new List<string[]>
                {
                    new[] { "Tells to watch for", F.Tells }, new[] { "How to exploit it", F.Exploit },
                    new[] { "Did it show?", ai.Triggered.TryGetValue(ai.Fault, out var tt) ? "Yes, on day " + (1 + (int)Math.Floor(tt / Data.DaySeconds)) + "." : "No. You never pressed him in the way that would reveal it." },
                    new[] { "Did you use it?", used ? "Yes." : "No." },
                }, new float[] { 160, 560 });
                pb.Text("[i]“" + Data.Principles["variation"].Quote + "”[/i]", 13);
            }

            pb.H2("What the enemy really had");
            var rows = s.Units.Where(u => u.Side == 1).Select(u => new[]
            {
                u.Name, u.Fake ? "[b]Dummy[/b]: straw men and banners" : Data.Units[u.Type].Label + ", " + u.MaxStr + " men",
                u.Fake ? (u.Exposed ? "You exposed it" : "Never exposed") : u.Status == "broken" ? "Scattered" : u.Status == "routing" ? "Routing" : Math.Round(u.Str) + " men left"
            }).ToList();
            rows.AddRange(s.Decoys.Where(d => d.Side == 1).Select(d => new[] { d.Name, "[b]Decoy[/b]: empty tents and extra fires", d.Exposed ? "You exposed it" : "Never exposed" }));
            pb.Table("truth", new[] { "Force", "Truth", "Fate" }, rows, new float[] { 200, 300, 200 });
            var lies = s.Reports.Where(x => !x.Truth).ToList();
            pb.H3("Reports that were lies (" + lies.Count + " of " + s.Reports.Count + ")");
            if (lies.Count == 0) pb.Hint("None.");
            foreach (var x in lies)
                pb.Card("lie" + x.Id, Ink.E, v =>
                {
                    v.AddChild(Pb.Rich("[b]" + x.Src + "[/b] " + Stars(x.Rel) + "   [color=#6b5d4c]" + (x.Day > 0 ? "day " + x.Day : "before war") + (x.Verified == "false" ? " · you checked it" : " · never checked") + "[/color]", 12));
                    v.AddChild(Pb.Rich(Esc(x.Text) + (x.FaultHint != null ? " [i](misleading hint about the general)[/i]" : ""), 13));
                });
            pb.Gap(10);
            pb.Flow("end", ("Fight another war", () => { HideSheet(); ClearFeed(); started = true; G.NewMatch(); MapView.I?.Fit(); }, false, null),
                ("Field notebook", ShowNotebook, false, null), ("Main menu", ShowMenu, false, null), ("Look at the map", HideSheet, false, "Close the debrief and look at the final map, with the fog lifted."));
            ShowSheet("debrief", pb);
            RenderSide(true);
        }

        void ShowNotebook()
        {
            var nb = G.LoadNotebook();
            var pb = new Pb();
            pb.H1("Field notebook");
            pb.Hint("Each entry fills in the first time you use a principle well in a war. Wars fought: " + nb.Matches + ".");
            foreach (var kv in Data.Principles.OrderBy(k => k.Value.Ch))
            {
                var p = kv.Value;
                if (nb.Principles.TryGetValue(kv.Key, out var e))
                    pb.Card("nb" + kv.Key, Ink.C(0x5aa055), v =>
                    {
                        v.AddChild(Pb.Rich("[color=#6b5d4c]Ch. " + p.Ch + " · " + p.Chapter + "[/color]   [b]" + p.Name + "[/b]", 14));
                        v.AddChild(Pb.Rich("[i]“" + p.Quote + "”[/i]", 13, Ink.C(0x5a4a38)));
                        v.AddChild(Pb.Rich("First used well in war #" + e.Match + " (" + e.Date + "), day " + e.Day + ": " + Esc(e.Text), 12, Theme_.Muted));
                    });
                else
                    pb.Card("nb" + kv.Key, Ink.C(0xb9a888), v => v.AddChild(Pb.Rich("[color=#8a7a5c]Ch. " + p.Ch + " · " + p.Chapter + "   [b]Not yet discovered[/b][/color]", 14)), bg: Ink.C(0xe9dfc6));
            }
            pb.Gap(6);
            pb.Button("Back", () => { if (G.S?.Phase == "over") { HideSheet(); ShowDebrief(); } else ShowMenu(); }, primary: true);
            ShowSheet("notebook", pb);
        }
    }
}
