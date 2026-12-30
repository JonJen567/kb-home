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

    // A lighter wallpaper, so that the edge of a dark panel can be seen on it.
    static void Wallpaper(DrawingContext dc, Rect r, Theme t)
    {
        Color c = t.High.A == 0 ? Color.FromRgb(66, 78, 112) : Full(t.High);
        dc.DrawRectangle(Down(Ui.Mix(c, Colors.White, 0.16), Ui.Mix(c, Colors.White, 0.3)), null, r);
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
            bool centre = text("align") == "Centre", right = text("align") == "Right", middle = text("place") == "Middle" && text("middle") != HomeWindow.Anywhere;
            Brush panel = Down(t.Top, t.Bottom), white = Ui.White(235), dim = Ui.White(120), accent = own == null ? Ui.Accent : Ui.Solid(own.Own ?? Ui.Lamps);
            const double edge = 88, wide = 1920 - 2 * edge;
            Func<double, double> at = size => centre ? (1920 - size) / 2 : right ? 1920 - edge - size : edge;

            if (on("tabs")) Box(dc, panel, right ? 1920 - edge - 250 : edge, 56, 250, 60, 30);
            if (text("clock") == "Corner") Box(dc, white, right ? edge : 1920 - edge - 150, 62, 150, 50, 12);
            if (text("clock") == "Centre" && text("middle") != HomeWindow.Anywhere) { if (text("middle") == "Nothing") Letters(dc, "12:30", face ?? Fonts.Big, 190, white, 0, middle ? 90 : 200, 1920, 200); else Box(dc, white, 885, 62, 150, 50, 12); }

            double tile = text("tiles") == "Small" ? 156 : text("tiles") == "Large" ? 268 : 208, card = Math.Max(250, Math.Min(540, 1080 - 544 - tile));
            string what = text("middle");
            double block = what == "Games" ? card : what == "Widgets" ? Cells.Height(2) : 0;
            double tall = (on("greeting") ? 84 : 0) + (block > 0 ? block + 42 : 0) + (on("names") ? 56 : block > 0 ? 20 : 0) + tile;
            double y = middle ? (1080 - tall) / 2 + 30 : 1080 - (on("buttons") || on("music") ? 200 : 110) - tall;
            double start = y;   // where a page full of widgets ends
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
            if (what == HomeWindow.Anywhere) { double above = text("clock") == "Corner" || on("tabs") ? 150 : 44; int rows = Math.Max(1, (int)((start - 16 - above + Cells.Gap) / (Cells.High + Cells.Gap))); Spots(dc, Board.Of(home, "home", text("screens"), text("strip"), 12, rows), 12, rows, new Rect(edge, above, wide, start - 16 - above), t, face); }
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
            double corner = text("corners") == "Square" ? 0.12 : text("corners") == "Soft" ? 0.55 : 1;
            // Those with nothing on the wallpaper would all be the same picture. What sets them apart is the app menu, so there it is open.
            if (!on("row") && text("middle") == "Nothing") Menu(dc, s, t, accent, corner, false);
            if (on("topLine")) TopLine(dc, panel, ink, 1920);
            if (text("barShow") == "At the edge") Box(dc, ink, 660, 1034, 600, 26, 13);   // larger than it is, or it would not be seen
            if (text("barShow") == "Always") Bar(dc, s, t, Full(((SolidColorBrush)accent).Color), corner, 1920, 1080, 7);
            dc.Pop();
        });
    }

    // ---- The bar, on its own or on a picture of a style ----

    static void TopLine(DrawingContext dc, Brush panel, Brush ink, double wide) { Box(dc, panel, 0, 0, wide, 44, 0); Box(dc, ink, 30, 14, 150, 16, 8); Box(dc, ink, wide - 180, 14, 150, 16, 8); }

    // Drawn larger than it is, so that the shape can be seen: buttons, so many programs of which two are open, and the time.
    static void Bar(DrawingContext dc, Map s, Theme t, Color accent, double corner, double wide, double high, int programs)
    {
        Func<string, string> text = key => (string)s[key];
        Func<string, bool> on = key => (bool)s[key];
        // At the left it is the one from the top with across and down changed about, and at the right the one from the bottom.
        if (text("barPlace") == "Left" || text("barPlace") == "Right")
        {
            const double small_ = 0.8;   // there is less room along the side
            var lying = new Map(s); lying["barPlace"] = text("barPlace") == "Left" ? "Top" : "Bottom"; lying["barNames"] = false; lying["topLine"] = false;
            dc.PushTransform(new MatrixTransform(0, small_, small_, 0, 0, 0));
            Bar(dc, lying, t, accent, corner, high / small_, wide / small_, programs > 5 ? 7 : 4);
            dc.Pop();
            return;
        }
        bool full = text("barShape") == "Full width", apart = text("barShape") == "Islands", top = text("barPlace") == "Top", names = on("barNames");
        double k = text("barSize") == "Small" ? 0.8 : text("barSize") == "Large" ? 1.2 : 1, tall = (full ? 84 : 104) * k, icon = 56 * k, step = 76 * k, edge = 22 * k, space = apart ? 18 * k : 0;
        string fill = text("barFill");
        byte thick = (byte)(fill == "Glass" ? 200 : fill == "Clear" ? 110 : 255);
        Color a = fill == "Tinted" ? Ui.Mix(t.Top, accent, Ui.Tint * 1.6) : t.Top, b = fill == "Tinted" ? Ui.Mix(t.Bottom, accent, Ui.Tint * 1.6) : t.Bottom;
        Brush panel = Down(Color.FromArgb(thick, a.R, a.G, a.B), Color.FromArgb(thick, b.R, b.G, b.B)), ink = Solid(t.Light ? Color.FromRgb(22, 24, 30) : Colors.White, 170), soft = Solid(t.Light ? Color.FromRgb(22, 24, 30) : Colors.White, 60), strong = Ui.Solid(accent);
        int buttons = (on("barHome") ? 1 : 0) + (on("barApps") ? 1 : 0), signs = (on("barMenu") ? 1 : 0) + (on("barQuick") ? 1 : 0) + (on("barTray") ? 1 : 0);
        bool time = on("barClock") || on("barDate");
        double small = 30 * k, name = names ? 84 * k : 0;
        double first = buttons * (small + 16 * k), middle = programs * step - (step - icon) + 2 * name, last = signs * (small + 16 * k) + (time ? 100 * k : 0);
        double all = (first > 0 ? first + (apart ? 2 * edge + space : edge) : 0) + middle + (last > 0 ? last + (apart ? 2 * edge + space : edge) : 0) + 2 * edge;
        double y = top ? (on("topLine") ? 44 : 0) + (full ? 0 : 16) : high - tall - (full ? 0 : 16), x = full || text("barSide") == "Left" ? 20 : text("barSide") == "Right" ? wide - all - 20 : (wide - all) / 2;
        Action<double, double> piece = (from, size) => Box(dc, panel, from, y, size, tall, 40 * k * corner);
        if (full)
        {
            Box(dc, panel, 0, y, wide, tall, 0);
            double left = first + (first > 0 ? edge : 0) + middle;
            x = text("barSide") == "Left" ? 10 : text("barSide") == "Right" ? wide - left - 10 - 2 * edge : (wide - left) / 2 - edge;
        }
        else if (!apart) piece(x, all);
        x += edge;
        if (first > 0)
        {
            if (apart) piece(x - edge, first + 2 * edge - 16 * k);
            for (int i = 0; i < buttons; i++) Box(dc, ink, x + i * (small + 16 * k), y + (tall - small) / 2, small, small, small / 2);
            x += first + (apart ? 2 * edge + space - 16 * k : edge);
        }
        if (apart) piece(x - edge, middle + 2 * edge);
        for (int i = 0; i < programs; i++)
        {
            bool open = i < 2, front = i == 1;
            // The one in the middle is larger when they grow under the mouse.
            double size = on("barGrow") ? icon + Math.Max(0, 34 * k - Math.Abs(i - programs / 2) * 14 * k) : icon, beside = open ? name : 0, foot = y + (tall + icon) / 2;
            if (open && on("barDots"))
            {
                string mark = text("barMark");
                if (mark == "Frame") { Box(dc, front ? strong : soft, x - 7 * k, y + (tall - icon) / 2 - 7 * k, icon + beside + 14 * k, icon + 14 * k, 20 * k * corner); if (front) Box(dc, Ui.Solid(a), x - 2 * k, y + (tall - icon) / 2 - 2 * k, icon + beside + 4 * k, icon + 4 * k, 17 * k * corner); }
                else Box(dc, front ? strong : ink, x + (mark == "Line" ? 0 : (icon - (front ? 30 : 12) * k) / 2), top ? y + 4 * k : y + tall - 12 * k, mark == "Line" ? icon + beside : (front ? 30 : 12) * k, 8 * k, 4 * k);
            }
            Box(dc, i == programs / 2 && !(open && on("barDots") && text("barMark") == "Frame") ? strong : ink, x + (icon - size) / 2, top ? y + (tall - icon) / 2 : foot - size, size, size, 16 * k * corner);
            if (beside > 0) Box(dc, ink, x + icon + 10 * k, y + tall / 2 - 8 * k, 58 * k, 16 * k, 6 * k);
            x += step + beside;
        }
        x += icon - step;
        if (last > 0)
        {
            if (full) x = text("barSide") == "Right" ? 24 : wide - last - 24; else x += apart ? 2 * edge + space : edge;
            if (apart) piece(x - edge, last + 2 * edge);
            for (int i = 0; i < signs; i++) Box(dc, ink, x + i * (small + 16 * k), y + (tall - small) / 2, small, small, small / 2);
            if (time) Box(dc, ink, x + signs * (small + 16 * k), y + tall / 2 - 12 * k, 100 * k, 24 * k, 10 * k);
        }
    }

    // Half a screen, so that the bar is large enough to see.
    public static Sample OfBar(Map s, double w, double h)
    {
        return new Sample(w, h, delegate(DrawingContext dc, Rect r)
        {
            Theme t = Look.Theme;
            Wallpaper(dc, r, t);
            dc.PushTransform(new ScaleTransform(w / 1100, h / 618.75));
            if ((bool)s["topLine"]) TopLine(dc, Down(t.Top, t.Bottom), Solid(t.Light ? Color.FromRgb(22, 24, 30) : Colors.White, 170), 1100);
            Bar(dc, s, t, Ui.Room, Look.Corner, 1100, 618.75, 5);
            dc.Pop();
        });
    }

    // ---- The app menu. The measures are those of AppsWindow.Shape on a screen of 1920 x 1080. ----

    public static Sample OfMenu(Map s, double w, double h)
    {
        return new Sample(w, h, delegate(DrawingContext dc, Rect r)
        {
            Theme t = Look.Theme;
            Wallpaper(dc, r, t);
            dc.PushTransform(new ScaleTransform(w / 1920, h / 1080));
            Menu(dc, s, t, Ui.Accent, Look.Corner, true);
            dc.Pop();
        });
    }

    static void Menu(DrawingContext dc, Map s, Theme t, Brush accent, double corner, bool bar)
    {
        Func<string, string> text = key => (string)s[key];
        Func<string, bool> on = key => (bool)s[key];
        string size = text("menuSize"), view = text("menuView"), icons = text("menuIcons");
        bool full = size == "Full screen", side = size == "Side";
        double pw = full ? 1920 : side ? 520 : size == "Wide" ? 1400 : size == "Normal" ? 1040 : 660, ph = full ? 1080 : side ? 950 : size == "Wide" ? 560 : size == "Small" ? 420 : size == "Compact" ? 680 : 780;
        double x = text("menuPlace") == "Left" ? 24 : text("menuPlace") == "Right" ? 1920 - pw - 24 : (1920 - pw) / 2, y = full ? 0 : 1080 - ph - 106;
        Brush ink = Solid(t.Light ? Color.FromRgb(22, 24, 30) : Colors.White, 190), soft = Solid(t.Light ? Color.FromRgb(22, 24, 30) : Colors.White, 90), thin = Solid(t.Light ? Color.FromRgb(22, 24, 30) : Colors.White, 36);
        Box(dc, Down(t.Top, t.Bottom), x, y, pw, ph, full ? 0 : 50 * corner);
        if (bar && !full) Box(dc, ink, 760, 1010, 400, 46, 23);   // the bar below it
        double edge = full ? 320 : 44, left = x + edge, wide = pw - 2 * edge, at = y + (full ? 110 : 44), end = y + ph - 40;
        Box(dc, thin, left, at, wide, 64, 32 * corner); Box(dc, ink, left + 26, at + 22, 150, 20, 10);
        at += 100;
        // Every part has a heading and a row or two of what it shows.
        var parts = new[] { "menuRecent", "menuHome", "menuFolders", "menuAll" }.Where(on).ToList();
        double icon = (icons == "Small" ? 52 : icons == "Large" ? 92 : 70) * (view == "Tiles" ? 1 : 0.72), step = view == "Tiles" ? icon + 62 : icon + (view == "Cards" ? 44 : 26);
        int across = Math.Max(1, (int)(wide / (view == "Tiles" ? icon + 84 : view == "Cards" ? 320 : 480))), count = 0;
        foreach (string part in parts)
        {
            if (at + 30 + step > end) break;
            Box(dc, soft, left, at, 130, 18, 9); at += 40;
            int rows = part == parts.Last() ? 99 : view == "List" ? 3 : 1;
            for (int row = 0; row < rows && at + step <= end; row++, at += step)
                for (int i = 0; i < across; i++, count++)
                {
                    double cell = wide / across, cx = left + i * cell;
                    Brush face = count == 0 ? accent : ink;
                    if (view == "Tiles") { Box(dc, face, cx + (cell - icon) / 2, at, icon, icon, icon * 0.27); Box(dc, soft, cx + (cell - icon) / 2 - 6, at + icon + 14, icon + 12, 14, 7); continue; }
                    if (view == "Cards") Box(dc, thin, cx + 6, at, cell - 12, step - 14, 24 * corner);
                    Box(dc, face, cx + (view == "Cards" ? 22 : 4), at + (view == "Cards" ? (step - 14 - icon) / 2 : 0), icon, icon, icon * 0.27);
                    Box(dc, soft, cx + icon + (view == "Cards" ? 40 : 26), at + (view == "Cards" ? (step - 14) / 2 - 8 : icon / 2 - 8), Math.Min(190, cell - icon - 60), 16, 8);
                }
            at += 22;
        }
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
