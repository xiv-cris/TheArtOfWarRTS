// Small UI toolkit: theme, a deferred panel builder that only rebuilds when
// the content changes, bars, and report cards.
using System;
using System.Collections.Generic;
using System.Text;
using Godot;

namespace ArtOfWar
{
    public static class Theme_
    {
        public static readonly Color Paper = Ink.C(0xefe5cc), PaperDark = Ink.C(0xe2d5b3), InkC = Ink.C(0x2b2420), Muted = Ink.C(0x6b5d4c), Bar = Ink.C(0x2b2420), BarText = Ink.C(0xefe5cc);
        public static Font UiFont, UiBold, UiItalic;

        public static StyleBoxFlat Box(Color bg, Color border, int bw = 1, int radius = 3, int pad = 6)
        {
            var s = new StyleBoxFlat { BgColor = bg, BorderColor = border };
            s.SetBorderWidthAll(bw); s.SetCornerRadiusAll(radius); s.SetContentMarginAll(pad);
            return s;
        }

        public static Theme Build()
        {
            SystemFont F(int w, bool it) => new SystemFont { FontNames = new[] { "Georgia", "Palatino Linotype", "Times New Roman", "serif" }, FontWeight = w, FontItalic = it };
            UiFont = F(400, false); UiBold = F(700, false); UiItalic = F(400, true);
            var t = new Theme { DefaultFont = UiFont, DefaultFontSize = 14 };
            t.SetColor("font_color", "Label", InkC);
            t.SetColor("default_color", "RichTextLabel", InkC);
            t.SetFont("bold_font", "RichTextLabel", UiBold);
            t.SetFont("italics_font", "RichTextLabel", UiItalic);
            t.SetFont("normal_font", "RichTextLabel", UiFont);
            foreach (var bt in new[] { "Button", "OptionButton" })
            {
                t.SetStylebox("normal", bt, Box(Ink.C(0xf7f0dc), Ink.C(0x9c8a6c), 1, 3, 5));
                t.SetStylebox("hover", bt, Box(Ink.C(0xfffaea), Ink.C(0x6b5d4c), 1, 3, 5));
                t.SetStylebox("pressed", bt, Box(Ink.C(0xe9d9ad), Ink.C(0x2b2420), 1, 3, 5));
                t.SetStylebox("disabled", bt, Box(Ink.C(0xe6dcc4), Ink.C(0xbcae92), 1, 3, 5));
                t.SetStylebox("focus", bt, new StyleBoxEmpty());
                t.SetColor("font_color", bt, InkC); t.SetColor("font_hover_color", bt, InkC); t.SetColor("font_pressed_color", bt, InkC);
                t.SetColor("font_focus_color", bt, InkC); t.SetColor("font_hover_pressed_color", bt, InkC);
            }
            t.SetStylebox("panel", "PanelContainer", Box(Paper, Ink.C(0xb9a888), 0, 0, 10));
            t.SetStylebox("panel", "PopupMenu", Box(Paper, Ink.C(0x6b5d4c), 1, 3, 4));
            t.SetColor("font_color", "PopupMenu", InkC); t.SetColor("font_hover_color", "PopupMenu", InkC);
            t.SetStylebox("hover", "PopupMenu", Box(Ink.C(0xe9d9ad), Ink.C(0xe9d9ad), 0, 2, 2));
            return t;
        }

        public static Button OnButton(Button b, bool on, bool primary = false)
        {
            if (on) b.AddThemeStyleboxOverride("normal", Box(Ink.C(0xe9cf8a), Ink.C(0x8a6d2a), 2, 3, 5));
            if (primary)
            {
                b.AddThemeStyleboxOverride("normal", Box(Ink.C(0x2f5d8a), Ink.C(0x1d3d5e), 1, 3, 7));
                b.AddThemeStyleboxOverride("hover", Box(Ink.C(0x3a6fa3), Ink.C(0x1d3d5e), 1, 3, 7));
                b.AddThemeStyleboxOverride("pressed", Box(Ink.C(0x1d3d5e), Ink.C(0x1d3d5e), 1, 3, 7));
                foreach (var k in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_focus_color" }) b.AddThemeColorOverride(k, Colors.White);
                b.AddThemeFontOverride("font", UiBold);
            }
            return b;
        }
    }

    public partial class BarCtl : Control
    {
        public float Frac; public Color Col;
        public BarCtl(float frac, Color col, float h = 7) { Frac = Mathf.Clamp(frac, 0, 1); Col = col; CustomMinimumSize = new Vector2(10, h); SizeFlagsHorizontal = SizeFlags.ExpandFill; MouseFilter = MouseFilterEnum.Ignore; }
        public override void _Draw()
        {
            DrawRect(new Rect2(Vector2.Zero, Size), new Color(0, 0, 0, 0.12f));
            DrawRect(new Rect2(Vector2.Zero, new Vector2(Size.X * Frac, Size.Y)), Col);
        }
    }

    /// Builds a list of controls lazily and remembers a text key, so a panel is
    /// only rebuilt when what it shows has changed (keeps hover and clicks stable).
    public class Pb
    {
        public readonly StringBuilder K = new();
        public readonly List<Func<Control>> Items = new();
        public void Add(string key, Func<Control> f) { K.Append(key).Append('\u0001'); Items.Add(f); }

        public static RichTextLabel Rich(string bb, int size = 14, Color? col = null)
        {
            var r = new RichTextLabel { BbcodeEnabled = true, Text = bb, FitContent = true, ScrollActive = false, AutowrapMode = TextServer.AutowrapMode.WordSmart, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Pass };
            r.AddThemeFontSizeOverride("normal_font_size", size); r.AddThemeFontSizeOverride("bold_font_size", size); r.AddThemeFontSizeOverride("italics_font_size", size);
            if (col.HasValue) r.AddThemeColorOverride("default_color", col.Value);
            return r;
        }
        public static Button Btn(string text, Action a, bool on = false, string tip = null, bool primary = false)
        {
            var b = new Button { Text = text, FocusMode = Control.FocusModeEnum.None, TooltipText = tip ?? "" };
            b.Pressed += () => a();
            Theme_.OnButton(b, on, primary);
            return b;
        }

        public void H1(string t) => Add("h1" + t, () => Rich("[font_size=26][b]" + t + "[/b][/font_size]"));
        public void H2(string t) => Add("h2" + t, () => Rich("[font_size=19][b]" + t + "[/b][/font_size]"));
        public void H3(string t) => Add("h3" + t, () => Rich("[b]" + t + "[/b]", 15));
        public void Hint(string bb) => Add("hi" + bb, () => Rich(bb, 13, Theme_.Muted));
        public void Text(string bb, int size = 14) => Add("tx" + bb, () => Rich(bb, size));
        public void Gap(int h = 6) => Add("gap" + h, () => new Control { CustomMinimumSize = new Vector2(1, h) });
        public void Bar(float frac, Color c, string key) => Add("bar" + key, () => new BarCtl(frac, c));
        public void Button(string text, Action a, bool on = false, string tip = null, bool primary = false, string key = null)
            => Add("bt" + text + on + primary + (key ?? ""), () => { var b = Btn(text, a, on, tip, primary); b.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill; return b; });
        public void Flow(string key, params (string Text, Action A, bool On, string Tip)[] btns)
        {
            var sb = new StringBuilder(key); foreach (var b in btns) sb.Append(b.Text).Append(b.On);
            Add("fl" + sb, () =>
            {
                var f = new HFlowContainer(); f.AddThemeConstantOverride("h_separation", 4); f.AddThemeConstantOverride("v_separation", 4);
                foreach (var b in btns) f.AddChild(Btn(b.Text, b.A, b.On, b.Tip));
                return f;
            });
        }
        public void Card(string key, Color border, Action<VBoxContainer> fill, Action click = null, Action hover = null, Color? bg = null)
            => Add("cd" + key, () =>
            {
                var p = new PanelContainer();
                var sb = Theme_.Box(bg ?? Ink.C(0xf7f0dc), border, 1, 3, 7); sb.BorderWidthLeft = 4;
                p.AddThemeStyleboxOverride("panel", sb);
                var v = new VBoxContainer(); v.AddThemeConstantOverride("separation", 2); p.AddChild(v); fill(v);
                if (click != null)
                {
                    p.MouseDefaultCursorShape = Control.CursorShape.PointingHand;
                    p.GuiInput += e => { if (e is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left) click(); };
                }
                if (hover != null) p.MouseEntered += hover;
                return p;
            });
        public void Table(string key, string[] header, List<string[]> rows, float[] widths = null)
        {
            var sb = new StringBuilder(key); foreach (var r in rows) sb.Append(string.Join("¦", r));
            Add("tb" + sb, () =>
            {
                var gc = new GridContainer { Columns = header.Length, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
                gc.AddThemeConstantOverride("h_separation", 12); gc.AddThemeConstantOverride("v_separation", 4);
                void Cell(string bb, int i, bool head)
                {
                    var r = Rich(head ? "[b]" + bb + "[/b]" : bb, 13);
                    if (widths != null) r.CustomMinimumSize = new Vector2(widths[i], 0);
                    r.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                    gc.AddChild(r);
                }
                for (int i = 0; i < header.Length; i++) Cell(header[i], i, true);
                foreach (var row in rows) for (int i = 0; i < row.Length; i++) Cell(row[i], i, false);
                return gc;
            });
        }

        public void BuildInto(Container target)
        {
            foreach (Node c in target.GetChildren()) { target.RemoveChild(c); c.QueueFree(); }
            foreach (var f in Items) target.AddChild(f());
        }
    }
}
