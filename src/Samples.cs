using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using Map = System.Collections.Generic.Dictionary<string, object>;

// Small pictures of what a choice looks like, drawn from the same numbers as the real thing. They are shown where a layout
// or a theme is chosen.
class Sample : FrameworkElement
{
    readonly Action<DrawingContext, Rect> draw;
    Sample(double w, double h, Action<DrawingContext, Rect> how) { Width = w; Height = h; draw = how; SnapsToDevicePixels = true; IsHitTestVisible = false; }

    protected override void OnRender(DrawingContext dc)
    {
        var all = new Rect(0, 0, Width, Height);
        double r = 7 * Math.Max(0.3, Look.Corner);
        dc.PushClip(new RectangleGeometry(all, r, r));
        draw(dc, all);
        dc.Pop();
        dc.DrawRoundedRectangle(null, new Pen(Ui.Fill(60), 1), new Rect(0.5, 0.5, Width - 1, Height - 1), r, r);
    }

    static Brush Solid(Color c, byte alpha) { return Ui.Solid(Color.FromArgb(alpha, c.R, c.G, c.B)); }
    static Brush Down(Color a, Color b) { var g = new LinearGradientBrush(a, b, 90); g.Freeze(); return g; }
    static Color Full(Color c) { return Color.FromRgb(c.R, c.G, c.B); }
    static void Box(DrawingContext dc, Brush fill, double x, double y, double w, double h, double r) { if (w > 0 && h > 0) dc.DrawRoundedRectangle(fill, null, new Rect(x, y, w, h), r, r); }
    static void Letters(DrawingContext dc, string text, FontFamily font, double size, Brush brush, double x, double y, double w, double h)
    {
        var t = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(font, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), size, brush);
        dc.DrawText(t, new Point(x + (w - t.Width) / 2, y + (h - t.Height) / 2));
    }

    // The wallpaper under the theme's own colours.
    static void Ground(DrawingContext dc, Rect r, Theme t)
    {
        dc.DrawRectangle(t.High.A == 0 ? Down(Color.FromRgb(52, 62, 90), Color.FromRgb(17, 20, 30)) : Down(Full(t.High), Full(t.Low)), null, r);
    }

    // ---- A theme: a panel with text, a button in the accent, and two cards beside it ----

    public static Sample OfTheme(string name, double w, double h)
    {
        Theme t = Look.Themes.First(x => x.Name == name);
        return new Sample(w, h, delegate(DrawingContext dc, Rect r)
        {
            Ground(dc, r, t);
            Brush panel = Down(t.Top, t.Bottom), ink = Ui.Solid(t.Light ? Color.FromRgb(22, 24, 30) : Colors.White), soft = Solid(t.Light ? Color.FromRgb(84, 89, 102) : Color.FromRgb(184, 191, 206), 200);
            Brush accent = Ui.Solid(Look.Text("accent") == "Automatic" ? t.Own ?? Ui.Lamps : Ui.Room);
            double k = w / 120, c = 5 * k * Look.Corner;
            Box(dc, panel, 8 * k, 9 * k, 62 * k, h - 18 * k, c);
            Box(dc, ink, 15 * k, 16 * k, 34 * k, 5 * k, 2 * k);
            Box(dc, soft, 15 * k, 25 * k, 46 * k, 3 * k, 1.5 * k);
            Box(dc, soft, 15 * k, 31 * k, 38 * k, 3 * k, 1.5 * k);
            Box(dc, accent, 15 * k, h - 24 * k, 26 * k, 9 * k, 4.5 * k * Look.Corner);
            Box(dc, panel, 76 * k, 9 * k, 36 * k, (h - 24 * k) / 2, c);
            Box(dc, accent, 81 * k, 14 * k, 10 * k, 10 * k, 3 * k * Look.Corner);
            Box(dc, panel, 76 * k, 15 * k + (h - 24 * k) / 2, 36 * k, (h - 24 * k) / 2, c);
            Box(dc, soft, 81 * k, 22 * k + (h - 24 * k) / 2, 24 * k, 3 * k, 1.5 * k);
        });
    }

    // ---- The main screen with a layout. The measures are those of HomeWindow.Arrange on a screen of 1920 x 1080. ----

    public static Sample OfHome(Map parts, HomeWindow home, double w, double h, FontFamily face = null, Theme own = null)
    {
        return new Sample(w, h, delegate(DrawingContext dc, Rect r)
        {
            Func<string, string> text = key => (string)parts[key];
            Func<string, bool> on = key => (bool)parts[key];
            Theme t = own ?? Look.Theme;
            object tint;
            if (parts.TryGetValue("tint", out tint) && (string)tint == "Off") dc.DrawRectangle(Down(Color.FromRgb(88, 120, 178), Color.FromRgb(214, 163, 176)), null, r); else Ground(dc, r, t);
            dc.PushTransform(new ScaleTransform(w / 1920, h / 1080));
            double round = 30 * Look.Corner;
            bool centre = text("align") == "Centre", right = text("align") == "Right", middle = text("place") == "Middle";
            Brush panel = Down(t.Top, t.Bottom), white = Ui.White(235), dim = Ui.White(120), accent = own == null ? Ui.Accent : Ui.Solid(own.Own ?? Ui.Lamps);
            const double edge = 88, wide = 1920 - 2 * edge;
            Func<double, double> at = size => centre ? (1920 - size) / 2 : right ? 1920 - edge - size : edge;

            if (on("tabs")) Box(dc, panel, right ? 1920 - edge - 250 : edge, 56, 250, 60, 30);
            if (text("clock") == "Corner") Box(dc, white, right ? edge : 1920 - edge - 150, 62, 150, 50, 12);
            if (text("clock") == "Centre") { if (text("middle") == "Nothing") Letters(dc, "12:30", face ?? Fonts.Big, 190, white, 0, middle ? 90 : 200, 1920, 200); else Box(dc, white, 885, 62, 150, 50, 12); }

            double tile = text("tiles") == "Small" ? 156 : text("tiles") == "Large" ? 268 : 208, card = Math.Max(250, Math.Min(540, 1080 - 544 - tile));
            string what = text("middle");
            double block = what == "Games" ? card : what == "Widgets" ? Math.Max(380, card) : 0;
            double tall = (on("greeting") ? 84 : 0) + (block > 0 ? block + 42 : 0) + (on("names") ? 56 : block > 0 ? 20 : 0) + tile;
            double y = middle ? (1080 - tall) / 2 + 30 : 1080 - (on("buttons") || on("music") ? 200 : 110) - tall;
            if (on("greeting")) { Box(dc, white, at(340), y + 8, 340, 46, 12); y += 84; }
            if (what == "Games")
            {
                double first = Math.Min(720, card * 2.2), other = card * 0.72, all = first;
                int count = 0;
                while (all + 20 + other <= wide + 1 && count < 5) { all += 20 + other; count++; }
                double x = at(all);
                for (int i = 0; i <= count; i++) { Box(dc, Ui.White((byte)(i == 0 ? 150 : 105 - i * 12)), x, y, i == 0 ? first : other, card, round); x += (i == 0 ? first : other) + 20; }
            }
            if (what == "Widgets") Spots(dc, Board.Of(home, "strip", text("screens"), text("strip"), 12, 2), 12, 2, new Rect(edge, y, wide, block), t, face);
            if (block > 0) y += block + 42;
            if (on("names")) { Box(dc, white, at(170), y, 170, 30, 9); y += 56; }
            else if (block > 0) y += 20;
            if (on("row"))
            {
                double small = tile * 0.72, row = tile + 7 * (small + 30), from = at(row);
                Box(dc, white, from - 8, y - 8, tile + 16, tile + 16, round + 4);
                Box(dc, accent, from, y, tile, tile, round);
                for (int i = 0; i < 7; i++) Box(dc, Ui.White(95), from + tile + 30 + i * (small + 30), y + (tile - small) / 2, small, small, round * 0.8);
            }

            if (on("buttons")) { Box(dc, panel, 779, 940, 362, 78, 39); for (int i = 0; i < 5; i++) Box(dc, t.Light ? Solid(Color.FromRgb(22, 24, 30), 120) : dim, 802 + i * 70, 966, 26, 26, 13); }
            if (on("music")) { double x = right ? 1920 - edge - 340 : edge; Box(dc, accent, x, 946, 58, 58, 12); Box(dc, dim, x + 78, 958, 260, 34, 10); }
            dc.Pop();
        });
    }

    // ---- A style: the home screen with its bar, in its own colours ----

    public static Sample OfStyle(Map s, HomeWindow home, double w, double h)
    {
        Func<string, string> text = key => (string)s[key];
        Func<string, bool> on = key => (bool)s[key];
        Theme t = Look.Themes.First(x => x.Name == text("theme"));
        Sample under = OfHome(s, home, w, h, Fonts.Family(Look.FontsOf(text("screens"))[0]), t);
        return new Sample(w, h, delegate(DrawingContext dc, Rect r)
        {
            under.draw(dc, r);
            dc.PushTransform(new ScaleTransform(w / 1920, h / 1080));
            Brush panel = Down(t.Top, t.Bottom), ink = Solid(t.Light ? Color.FromRgb(22, 24, 30) : Colors.White, 170), accent = Ui.Solid(t.Own ?? Ui.Lamps);
            if (on("topLine")) { Box(dc, panel, 0, 0, 1920, 44, 0); Box(dc, ink, 30, 14, 150, 16, 8); Box(dc, ink, 1740, 14, 150, 16, 8); }
            double corner = text("corners") == "Square" ? 0.12 : text("corners") == "Soft" ? 0.55 : 1;
            if (text("barShow") == "At the edge") Box(dc, ink, 760, 1062, 400, 8, 4);
            if (text("barShow") == "Always")
            {
                bool wide = text("barShape") == "Full width", left = text("barSide") == "Left";
                double high = wide ? 84 : 104, y = wide ? 1080 - high : 1080 - high - 16, icon = 56, x = left ? 40 : 960 - 7 * 76 / 2 + 10;
                if (wide) Box(dc, panel, 0, y, 1920, high, 0); else Box(dc, panel, x - 30, y, 7 * 76 + 40, high, 40 * corner);
                for (int i = 0; i < 7; i++)
                {
                    // The one in the middle is larger when they grow under the mouse.
                    double size = on("barGrow") ? icon + Math.Max(0, 34 - Math.Abs(i - 3) * 14) : icon;
                    Box(dc, i == 3 ? accent : ink, x + i * 76 + (icon - size) / 2, y + (high + icon) / 2 - size, size, size, 16 * corner);
                }
                if (wide) Box(dc, ink, 1740, y + 30, 140, 24, 10);
            }
            dc.Pop();
        });
    }

    // ---- The second screen with its widgets ----

    public static Sample OfSide(string layout, HomeWindow home, double w, double h, FontFamily face = null)
    {
        return new Sample(w, h, delegate(DrawingContext dc, Rect r)
        {
            int cols = home == null ? 12 : home.SideCols, rows = home == null ? 5 : home.SideRows;
            Ground(dc, r, Look.Theme);
            dc.PushTransform(new ScaleTransform(w / 1920, h / 1080));
            Spots(dc, Board.Of(home, "side", layout, "Standard", cols, rows), cols, rows, new Rect(80, 80, 1760, 920), Look.Theme, face);
            dc.Pop();
        });
    }

    static void Spots(DrawingContext dc, List<Spot> all, int cols, int rows, Rect room, Theme t, FontFamily face)
    {
        double cw = room.Width / cols, ch = room.Height / rows, gap = 22;
        Brush card = Down(t.Top, t.Bottom), ink = Solid(t.Light ? Color.FromRgb(22, 24, 30) : Colors.White, 215);
        foreach (Spot s in all)
        {
            double x = room.X + s.X * cw + gap / 2, y = room.Y + s.Y * ch + gap / 2, w = s.W * cw - gap, h = s.H * ch - gap;
            if (s.Kind == "clock") { Letters(dc, "12:30", face ?? Fonts.Big, Math.Min(h * 0.8, w / 2.6), Ui.White(235), x, y, w, h); continue; }
            Box(dc, s.Kind == "photos" ? Down(Full(Ui.Room), t.Bottom) : card, x, y, w, h, 34 * Look.Corner);
            WidgetKind kind = Widgets.Find(s.Kind);
            if (kind != null) Letters(dc, kind.Glyph, Ui.Icons, Math.Min(130, Math.Min(h, w) * 0.6), s.Kind == "music" ? Ui.Accent : ink, x, y, w, h);
        }
    }
}
