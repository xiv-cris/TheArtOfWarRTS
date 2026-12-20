// Entry point: builds the HUD (which hosts the map), runs the fixed-step
// simulation, and handles command-line test modes:
//   -- --simtest                 headless balance test (prints results, quits)
//   -- --shot <name> <file.png>  render a scripted moment and save a screenshot
//        names: menu, plan, play, draft, debrief, input (control test); add --3d, --close, --size W H
using System;
using System.Linq;
using Godot;

namespace ArtOfWar
{
    public partial class Main : Node2D
    {
        const double STEP = 0.1;
        double acc;
        Hud hud;
        string shotName, shotFile; int shotFrames = -1;

        public override void _Ready()
        {
            var args = OS.GetCmdlineUserArgs();
            if (Array.IndexOf(args, "--simtest") >= 0)
            {
                GD.Print(SimTest.Run());
                GetTree().Quit();
                return;
            }
            GetWindow().MinSize = new Vector2I(960, 600);
            var layer = new CanvasLayer();
            AddChild(layer);
            hud = new Hud();
            layer.AddChild(hud);
            Sim.OnFinish = s => GetTree().CreateTimer(0.9).Timeout += () => { if (G.S == s) hud.ShowDebrief(); };
            G.NewMatch();   // a match sits behind the menu so the map is visible

            int si = Array.IndexOf(args, "--shot");
            if (si >= 0 && si + 2 < args.Length) { shotName = args[si + 1]; shotFile = args[si + 2]; shotFrames = 0; G.TestRun = true; SetupShot(); if (Array.IndexOf(args, "--3d") >= 0) MapView.I.Set3D(true); }
            else hud.ShowMenu();
        }

        public override void _Process(double delta)
        {
            var S = G.S; if (S == null) return;
            double dt = Math.Min(0.1, delta);
            if (S.Phase == "plan" && !G.OverlayOpen && shotFrames < 0)
            {
                G.PlanTimer -= dt;
                if (G.PlanTimer <= 0) { G.PlanTimer = 0; hud.PushLog("Time for planning is up. The campaign begins.", "info"); G.BeginBattle(); }
            }
            if (S.Phase == "play" && !G.Paused && !G.OverlayOpen)
            {
                acc += dt * G.Speed;
                int n = 0;
                while (acc >= STEP && n++ < 40) { Sim.Step(S, STEP); acc -= STEP; if (S.Phase != "play") break; }
            }
            else acc = 0;
            if (shotFrames == 3)   // optional: --size W H resizes the live window first
            {
                var a = OS.GetCmdlineUserArgs(); int i = Array.IndexOf(a, "--size");
                if (i >= 0 && i + 2 < a.Length) { GetWindow().Mode = Window.ModeEnum.Windowed; GetWindow().Size = new Vector2I(a[i + 1].ToInt(), a[i + 2].ToInt()); }
            }
            if (shotFrames == 8 && Array.IndexOf(OS.GetCmdlineUserArgs(), "--close") >= 0) { MapView.I.CenterOn(35, 12); for (int i = 0; i < 12; i++) { if (MapView.I.Is3D) MapView.I.Three.Zoom(1 / 1.12f, GetViewport().GetVisibleRect().Size * new Vector2(0.4f, 0.45f)); } }
            if (shotFrames >= 0) { ++shotFrames; if (shotName == "perf") PerfTest(); else if (shotName == "input") InputTest(); else if (shotFrames == 20) SaveShot(); }
        }

        // Average frame rate of a running battle (use with --disable-vsync).
        ulong perfStart;
        void PerfTest()
        {
            if (shotFrames == 60) { G.Paused = false; perfStart = Godot.Time.GetTicksMsec(); }
            if (shotFrames < 560) return;
            GD.Print("perf: " + (500000.0 / (Godot.Time.GetTicksMsec() - perfStart)).ToString("0") + " fps, 3D " + MapView.I.Is3D + ", window " + GetWindow().Size + ", mode " + GetWindow().Mode);
            GetTree().Quit();
        }

        // Sends real mouse/key events through the window to check that the map
        // receives them through the SubViewport.
        void InputTest()
        {
            var S = G.S; var mv = MapView.I;
            Vector2 ScreenOf(double x, double y) => GetTree().Root.GetFinalTransform() * mv.GetViewport().GetParent<SubViewportContainer>().GetGlobalTransform() * mv.ToScreen(x, y);
            void Click(Vector2 p, MouseButton b, bool shift = false)
            {
                Input.ParseInputEvent(new InputEventMouseMotion { Position = p, GlobalPosition = p });
                Input.ParseInputEvent(new InputEventMouseButton { Position = p, GlobalPosition = p, ButtonIndex = b, Pressed = true, ShiftPressed = shift });
                Input.ParseInputEvent(new InputEventMouseButton { Position = p, GlobalPosition = p, ButtonIndex = b, Pressed = false, ShiftPressed = shift });
            }
            void Press(Key k) => Input.ParseInputEvent(new InputEventKey { Keycode = k, PhysicalKeycode = k, Pressed = true });
            var spear = S.Units.First(u => u.Side == 0 && u.Type == "spear");
            if (shotFrames == 3) { was3D = mv.Is3D; Press(Key.V); }
            if (shotFrames == 6) { GD.Print("input: V switches view -> " + (mv.Is3D != was3D)); Press(Key.V); }
            if (shotFrames == 9) GD.Print("input: V switches back -> " + (mv.Is3D == was3D));
            if (shotFrames == 10) { G.Selected.Clear(); Click(ScreenOf(spear.X, spear.Y), MouseButton.Left); }
            if (shotFrames == 14) GD.Print("input: left-click selects unit -> " + (G.Selected.Count == 1 && G.Selected[0] == spear.Id));
            if (shotFrames == 16) Click(ScreenOf(10, 20), MouseButton.Right);
            if (shotFrames == 20) GD.Print("input: right-click gives move order -> " + (spear.Order.Type == "move" && Math.Abs(spear.Order.X - 10) < 0.6 && Math.Abs(spear.Order.Y - 20) < 0.6));
            if (shotFrames == 22) { Input.ParseInputEvent(new InputEventKey { Keycode = Key.H, PhysicalKeycode = Key.H, Pressed = true }); Input.ParseInputEvent(new InputEventKey { Keycode = Key.H, PhysicalKeycode = Key.H, Pressed = false }); }
            if (shotFrames == 26) { GD.Print("input: H key starts hold mode -> " + (G.Mode == "hold")); Click(ScreenOf(9, 18), MouseButton.Left); }
            if (shotFrames == 30) GD.Print("input: mode click gives hold order -> " + (spear.Order.Type == "hold" && G.Mode == null));
            if (shotFrames == 32) { float z0 = mv.ZoomLevel; var p = ScreenOf(20, 20); Input.ParseInputEvent(new InputEventMouseButton { Position = p, GlobalPosition = p, ButtonIndex = MouseButton.WheelUp, Pressed = true }); shotZ = z0; }
            if (shotFrames == 36) GD.Print("input: wheel zooms in -> " + (mv.ZoomLevel > shotZ));
            if (shotFrames == 38) { G.BeginBattle(); Input.ParseInputEvent(new InputEventKey { Keycode = Key.Space, PhysicalKeycode = Key.Space, Pressed = true }); }
            if (shotFrames == 42) { GD.Print("input: space pauses -> " + G.Paused); G.Selected.Clear(); G.Selected.Add(spear.Id); Press(Key.Q); }
            // drafting: two regiments, different orders, the second one a chain of two
            var arch = S.Units.First(u => u.Side == 0 && u.Type == "archer");
            if (shotFrames == 45) Click(ScreenOf(14, 18), MouseButton.Right);
            if (shotFrames == 48) Click(ScreenOf(arch.X, arch.Y), MouseButton.Left);
            if (shotFrames == 51) Click(ScreenOf(15, 12), MouseButton.Right);
            if (shotFrames == 54) Click(ScreenOf(17, 9), MouseButton.Right, true);
            if (shotFrames == 57) { GD.Print("input: drafted orders wait -> " + (G.Draft && G.Drafts.Count == 2 && S.Messengers.Count == 0 && spear.Order.Type == "hold")); Press(Key.Enter); }
            if (shotFrames == 60)
            {
                GD.Print("input: Enter sends all at once -> " + (G.Drafts.Count == 0 && S.Messengers.Count(m => m.Side == 0) == 2 && S.Messengers.Where(m => m.Side == 0).Select(m => m.SentAt).Distinct().Count() == 1));
                for (int i = 0; i < 1200 && S.Phase == "play"; i++) Sim.Step(S, STEP);
                GD.Print("input: both regiments arrive, chain finished -> " + (GameState.Dist(spear, 14, 18) < 1.5 && GameState.Dist(arch, 17, 9) < 1.5));
                GetTree().Quit();
            }
        }
        float shotZ; bool was3D;

        // ---------------- screenshots for checking the visuals ----------------
        void SetupShot()
        {
            G.NewMatch(7); var S = G.S;
            if (shotName == "menu") { hud.ShowMenu(); return; }
            var P = S.Units.Where(u => u.Side == 0).ToList();
            G.Selected.Clear(); G.Selected.Add(P[1].Id);
            if (shotName == "plan" || shotName == "input") { G.PlanTab = shotName == "plan" ? "intel" : "deploy"; G.Dirty(); return; }
            // scripted opening: raid the granary by the southern road, hold the west heights
            void O(Unit u, Order o) => Sim.IssueOrder(S, 0, new[] { u.Id }, o);
            var cav = P.Where(u => u.Type == "cavalry").ToList();
            foreach (var u in cav) { O(u, new Order { Type = "move", X = 24, Y = 37.5 }); O(u, new Order { Type = "raid", X = 50.5, Y = 21.5, Append = true }); }
            O(P[1], new Order { Type = "hold", X = 26, Y = 11 }); O(P[2], new Order { Type = "hold", X = 23, Y = 7 });
            O(P[3], new Order { Type = "probe", X = 33, Y = 12 });
            O(P[8], new Order { Type = "move", X = 30, Y = 6 });
            S.Planning.Objective = "starve"; S.HasFallback = true; S.FallbackX = 15; S.FallbackY = 12;
            Sim.BuildDecoyCamp(S, 20, 22);
            G.BeginBattle();
            double until = shotName == "debrief" ? 1e9 : Data.DaySeconds * 4.3;
            for (int i = 0; i < 40000 && S.Phase == "play" && S.Time < until; i++) Sim.Step(S, STEP);
            if (shotName == "debrief") { if (S.Phase != "over") Sim.Finish(S, "time"); G.Guessed = "hasty"; hud.ShowDebrief(); }
            else { G.Paused = true; G.Selected.Clear(); G.Selected.AddRange(cav.Select(u => u.Id)); G.Tab = "orders"; G.Dirty(); }
            if (shotName == "draft")
            {
                G.ToggleDraft();
                G.GiveOrder(new() { P[1] }, new Order { Type = "attack", X = 34.5, Y = 10 }, false);
                G.GiveOrder(new() { P[2] }, new Order { Type = "move", X = 26, Y = 9 }, false); G.GiveOrder(new() { P[2] }, new Order { Type = "hold", X = 28, Y = 14 }, true);
                G.GiveOrder(new() { P[8] }, new Order { Type = "ambush", X = 25, Y = 17 }, false);
            }
        }

        void SaveShot()
        {
            var img = GetViewport().GetTexture().GetImage();
            var err = img.SavePng(shotFile);
            GD.Print("screenshot " + shotName + " -> " + shotFile + " " + err);
            GetTree().Quit();
        }
    }
}
