using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Map = System.Collections.Generic.Dictionary<string, object>;

// Where a widget stands, in cells.
class Spot
{
    public string Kind;
    public int X, Y, W, H;
    public Spot Copy() { return (Spot)MemberwiseClone(); }
    public bool Hits(Spot o) { return X < o.X + o.W && o.X < X + W && Y < o.Y + o.H && o.Y < Y + H; }
}

// The sums behind the board, apart from anything on screen.
static class Cells
{
    public const double Wide = 121, High = 161, Gap = 28;
    public static double Width(int cells) { return cells * (Wide + Gap) - Gap; }
    public static double Height(int cells) { return cells * (High + Gap) - Gap; }

    // How many cells fit, and how much to enlarge them so that they fill the width.
    public static void Measure(double width, double height, double wanted, out int cols, out int rows, out double scale)
    {
        cols = Math.Max(3, (int)Math.Round((width / wanted + Gap) / (Wide + Gap)));
        scale = Math.Min(width / Width(cols), height / High);
        rows = Math.Max(1, (int)((height / scale + Gap + 0.5) / (High + Gap)));
    }

    static bool Inside(Spot s, int cols, int rows) { return s.X >= 0 && s.Y >= 0 && s.X + s.W <= cols && s.Y + s.H <= rows; }
    public static bool Free(List<Spot> all, Spot s, int cols, int rows) { return Inside(s, cols, rows) && !all.Any(o => o != s && o.Hits(s)); }

    // Moves a spot to the free place nearest to where it was. False when there is none.
    public static bool Settle(List<Spot> all, Spot s, int cols, int rows)
    {
        int bestX = -1, bestY = -1, best = int.MaxValue, x0 = s.X, y0 = s.Y;
        for (int y = 0; y + s.H <= rows; y++)
            for (int x = 0; x + s.W <= cols; x++)
            {
                int far = Math.Abs(x - x0) + 3 * Math.Abs(y - y0);
                if (far >= best) continue;
                s.X = x; s.Y = y;
                if (Free(all, s, cols, rows)) { best = far; bestX = x; bestY = y; }
            }
        s.X = bestX < 0 ? x0 : bestX; s.Y = bestX < 0 ? y0 : bestY;
        return bestX >= 0;
    }

    // Puts them one after another in the first place with room, as reading goes. Leaves out what does not fit.
    public static List<Spot> Pack(IEnumerable<Spot> wanted, int cols, int rows)
    {
        var done = new List<Spot>();
        foreach (Spot w in wanted)
        {
            Spot s = w.Copy();
            if (cols < 12 && s.W >= 6) s.W = cols;   // half of a wide screen is all of a narrow one
            s.W = Math.Min(s.W, cols); s.H = Math.Min(s.H, rows);
            bool found = s.X >= 0 && Free(done, s, cols, rows);
            if (found) { done.Add(s); continue; }
            for (s.Y = 0; s.Y + s.H <= rows && !found; s.Y++)
                for (s.X = 0; s.X + s.W <= cols && !found; s.X++)
                    if (Free(done, s, cols, rows)) { done.Add(s.Copy()); found = true; }
        }
        return done;
    }

    // Where a widget ends up when its middle (or its corner) is dragged this far, in the board's own units.
    public static Spot Target(Spot s, bool resize, double byX, double byY, int minW, int minH, int cols, int rows)
    {
        int x = (int)Math.Round(byX / (Wide + Gap)), y = (int)Math.Round(byY / (High + Gap));
        Spot now = s.Copy();
        if (resize) { now.W = Math.Max(minW, Math.Min(cols - s.X, s.W + x)); now.H = Math.Max(minH, Math.Min(rows - s.Y, s.H + y)); }
        else { now.X = Math.Max(0, Math.Min(cols - s.W, s.X + x)); now.Y = Math.Max(0, Math.Min(rows - s.H, s.Y + y)); }
        return now;
    }

    // A widget goes where it is put and the ones in the way move aside. Null when they have nowhere to go.
    public static List<Spot> Place(List<Spot> all, Spot what, Spot to, int cols, int rows)
    {
        if (!Inside(to, cols, rows)) return null;
        List<Spot> next = all.Where(s => s != what).Select(s => s.Copy()).ToList(), inWay = next.Where(s => s.Hits(to)).ToList();
        next = next.Except(inWay).ToList();
        next.Add(to);
        foreach (Spot s in inWay.OrderByDescending(s => s.W * s.H)) { if (!Settle(next, s, cols, rows)) return null; next.Add(s); }
        return next;
    }
}

// A surface with widgets. Each surface has its own: every extra screen, the page Widgets, and the strip on the home page.
class Board : Canvas
{
    public readonly HomeWindow Home;
    public readonly string Surface;
    // The other screens have their own widgets with each layout, so that changing the layout never throws away what was made.
    string Key { get { return KeyOf(Surface, Look.Text("screens"), Look.Text("strip")); } }
    static string KeyOf(string surface, string screens, string strip)
    {
        return "board." + surface + (surface.StartsWith("side") && screens != "Console" ? "@" + screens : surface == "strip" && strip != "Standard" ? "@" + strip : "");
    }
    public int Cols { get { return cols; } }
    readonly List<Widget> widgets = new List<Widget>();
    readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
    readonly Canvas ground = new Canvas(), above = new Canvas();
    List<Spot> spots = new List<Spot>();
    int cols, rows;
    long count;
    string made;   // what is shown now, or null when that has to be looked at again. An empty board is ""
    bool running;
    TrayWindow tray;
    public event Action Edited = delegate { };

    public Board(HomeWindow home, string name)
    {
        Home = home; Surface = name;
        HorizontalAlignment = HorizontalAlignment.Left; VerticalAlignment = VerticalAlignment.Top;
        Children.Add(ground); Children.Add(above);
        timer.Tick += delegate { count++; foreach (Widget w in widgets) if (w.Every > 0 && count % w.Every == 0) w.Tick(); };
    }

    // Takes this much room. A wanted scale above 1 makes everything larger, for a large or distant screen.
    public void Fill(double width, double height, double wanted)
    {
        double scale;
        Cells.Measure(width, height, wanted, out cols, out rows, out scale);
        Width = Cells.Width(cols); Height = Cells.Height(rows);
        LayoutTransform = new ScaleTransform(scale, scale);
        made = null;
        Sync();
    }
    public int Rows { get { return rows; } }
    public double Scale { get { return ((ScaleTransform)LayoutTransform).ScaleX; } }

    // Only a board that can be seen keeps its widgets up to date.
    public bool Running
    {
        get { return running; }
        set
        {
            if (running == value) return;
            running = value;
            if (value) { Refresh(); timer.Start(); } else timer.Stop();
        }
    }
    public void Refresh() { foreach (Widget w in widgets) w.Tick(); }
    public void Recolour() { foreach (Widget w in widgets) w.Recolour(); }

    static string Describe(IEnumerable<Spot> all) { return string.Join(";", all.Select(s => s.Kind + "," + s.X + "," + s.Y + "," + s.W + "," + s.H)); }

    List<Spot> Wanted() { return Of(Home, Surface, Look.Text("screens"), Look.Text("strip"), cols, rows); }

    // What a surface shows with a layout: what was made there, or else what comes with the layout. Without a window, as in
    // the tests, every kind of widget fits.
    public static List<Spot> Of(HomeWindow home, string surface, string screens, string strip, int cols, int rows)
    {
        object[] saved = Look.List(KeyOf(surface, screens, strip));
        if (saved == null) return Widgets.Usual(surface, home, screens, strip, cols, rows);
        var list = new List<Spot>();
        foreach (object o in saved)
        {
            var m = o as Map;
            if (m == null) continue;
            try
            {
                var s = new Spot { Kind = (string)m["kind"], X = (int)m["x"], Y = (int)m["y"], W = (int)m["w"], H = (int)m["h"] };
                WidgetKind k = Widgets.Find(s.Kind);
                if (k == null || home != null && !k.Fits(home) || list.Any(x => x.Kind == s.Kind)) continue;
                s.W = Math.Min(cols, Math.Max(k.MinW, s.W)); s.H = Math.Min(rows, Math.Max(k.MinH, s.H));
                if (Cells.Free(list, s, cols, rows) || Cells.Settle(list, s, cols, rows)) list.Add(s);   // made on a larger screen: moved to where there is room
            }
            catch (Exception) { }   // edited by hand, and not right
        }
        return list;
    }

    // Shows what is saved. Widgets that stay as they are, are kept.
    public void Sync()
    {
        if (cols == 0) return;
        List<Spot> next = Wanted();
        string now = Describe(next);
        if (now == made) return;
        made = now; spots = next;
        foreach (Widget w in widgets.ToList())
        {
            Spot same = next.FirstOrDefault(s => s.Kind == w.Spot.Kind);
            if (same != null && same.W == w.Spot.W && same.H == w.Spot.H) { w.Spot = same; continue; }
            widgets.Remove(w); ground.Children.Remove(w.Frame); w.Leave();
        }
        foreach (Spot s in next)
        {
            Widget w = widgets.FirstOrDefault(x => x.Spot == s);
            if (w == null)
            {
                w = Widgets.Find(s.Kind).Make();
                w.Enter(this, s);
                widgets.Add(w); ground.Children.Add(w.Frame);
                if (running || Ui.Still) w.Tick();
            }
            SetLeft(w.Frame, s.X * (Cells.Wide + Cells.Gap)); SetTop(w.Frame, s.Y * (Cells.High + Cells.Gap));
        }
        if (Editing) Handles();
    }

    public void Close() { Editing = false; Running = false; foreach (Widget w in widgets) w.Leave(); widgets.Clear(); ground.Children.Clear(); made = null; }

    // ---- Changing it ----

    void Save(List<Spot> all)
    {
        // Widgets that are not shown now, because what they need is away, keep their place.
        object[] old = Look.List(Key) ?? new object[0];
        var hidden = old.OfType<Map>().Where(m => m.ContainsKey("kind") && m["kind"] is string && Widgets.Find((string)m["kind"]) != null && !Widgets.Find((string)m["kind"]).Fits(Home) && all.All(s => s.Kind != (string)m["kind"]));
        Look.Set(Key, all.Select(s => new Map { { "kind", s.Kind }, { "x", s.X }, { "y", s.Y }, { "w", s.W }, { "h", s.H } }).Concat(hidden).Cast<object>().ToArray());
        Sync(); Edited();
    }

    public bool Any { get { return spots.Count > 0; } }
    public bool Has(string kind) { return spots.Any(s => s.Kind == kind); }

    // False when there is no room for it.
    public bool Add(string kind)
    {
        WidgetKind k = Widgets.Find(kind);
        if (Has(kind)) return true;
        foreach (var size in new[] { Tuple.Create(k.W, k.H), Tuple.Create(Math.Max(k.MinW, k.W - 1), k.H), Tuple.Create(k.MinW, k.MinH) })
        {
            var s = new Spot { Kind = kind, W = Math.Min(cols, size.Item1), H = Math.Min(rows, size.Item2) };
            if (!Cells.Settle(spots, s, cols, rows)) continue;
            Save(spots.Concat(new[] { s }).ToList());
            return true;
        }
        return false;
    }
    public void Remove(string kind) { Save(spots.Where(s => s.Kind != kind).ToList()); }
    public void Standard() { Look.Set(Key, null); Sync(); Edited(); }

    public bool Editing
    {
        get { return tray != null; }
        set
        {
            if (value == Editing) return;
            if (!value) { TrayWindow old = tray; tray = null; above.Children.Clear(); old.Close(); return; }
            tray = new TrayWindow(this);
            tray.Closed += delegate { Editing = false; };
            tray.Show(); Handles();
        }
    }

    // Lies over each widget while editing: drag it to move, drag the corner to resize, the cross removes it.
    public void Handles()
    {
        above.Children.Clear();
        foreach (Spot one in spots)
        {
            Spot s = one;
            var face = new Grid { Width = Cells.Width(s.W), Height = Cells.Height(s.H), Cursor = Cursors.SizeAll, Background = Ui.White(1) };
            face.Children.Add(Ui.Round(new Border { BorderBrush = Ui.White(150), BorderThickness = new Thickness(2), Background = Ui.White(14), IsHitTestVisible = false }, 32));
            Border cross = Knob("", "Remove " + Widgets.Find(s.Kind).Name), corner = Knob("", "Resize " + Widgets.Find(s.Kind).Name);
            cross.HorizontalAlignment = HorizontalAlignment.Left; cross.VerticalAlignment = VerticalAlignment.Top; cross.Margin = new Thickness(-8, -8, 0, 0);
            corner.HorizontalAlignment = HorizontalAlignment.Right; corner.VerticalAlignment = VerticalAlignment.Bottom; corner.Margin = new Thickness(0, 0, -8, -8); corner.Cursor = Cursors.SizeNWSE;
            cross.MouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e) { e.Handled = true; Remove(s.Kind); };
            face.Children.Add(cross); face.Children.Add(corner);
            SetLeft(face, s.X * (Cells.Wide + Cells.Gap)); SetTop(face, s.Y * (Cells.High + Cells.Gap));
            Drag(face, face, s, false); Drag(corner, face, s, true);
            above.Children.Add(face);
        }
    }

    static Border Knob(string glyph, string name)
    {
        TextBlock sign = Ui.Glyph(glyph, 14);
        sign.Foreground = Ui.Dark;
        var b = new Border { Width = 40, Height = 40, CornerRadius = new CornerRadius(20), Background = Brushes.White, Cursor = Cursors.Hand, Child = sign, ToolTip = name };
        System.Windows.Automation.AutomationProperties.SetName(b, name);
        return b;
    }

    void Drag(FrameworkElement grip, Grid face, Spot s, bool resize)
    {
        Point from = new Point();
        Spot target = null;
        List<Spot> result = null;
        Border ghost = null;
        bool held = false;
        grip.MouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e)
        {
            e.Handled = true; held = true; from = e.GetPosition(this); target = null;
            SetZIndex(face, 5);
            ghost = Ui.Round(new Border { BorderThickness = new Thickness(4), IsHitTestVisible = false }, 32);
            above.Children.Insert(0, ghost);
            grip.CaptureMouse();
        };
        grip.MouseMove += delegate(object o, MouseEventArgs e)
        {
            if (!held) return;
            Vector by = e.GetPosition(this) - from;
            WidgetKind k = Widgets.Find(s.Kind);
            Spot now = Cells.Target(s, resize, by.X, by.Y, k.MinW, k.MinH, cols, rows);
            if (resize)
            {
                face.Width = Math.Max(Cells.Width(k.MinW), Cells.Width(s.W) + by.X); face.Height = Math.Max(Cells.Height(k.MinH), Cells.Height(s.H) + by.Y);
            }
            else
            {
                SetLeft(face, s.X * (Cells.Wide + Cells.Gap) + by.X); SetTop(face, s.Y * (Cells.High + Cells.Gap) + by.Y);
            }
            if (target != null && target.X == now.X && target.Y == now.Y && target.W == now.W && target.H == now.H) return;
            target = now;
            result = Cells.Place(spots, s, now, cols, rows);
            ghost.BorderBrush = result != null ? (Brush)Ui.Accent : Brushes.IndianRed;
            ghost.Width = Cells.Width(now.W); ghost.Height = Cells.Height(now.H);
            SetLeft(ghost, now.X * (Cells.Wide + Cells.Gap)); SetTop(ghost, now.Y * (Cells.High + Cells.Gap));
        };
        grip.MouseLeftButtonUp += delegate(object o, MouseButtonEventArgs e)
        {
            if (!held) return;
            e.Handled = true; held = false;
            grip.ReleaseMouseCapture();
            if (target != null && result != null) Save(result);
            Handles();
        };
        grip.LostMouseCapture += delegate { if (held) { held = false; Handles(); } };
    }
}

// The small window beside a board while it is edited: what can be added, and the way out.
class TrayWindow : Window
{
    readonly Board board;
    readonly WrapPanel kinds = new WrapPanel();
    readonly TextBlock hint = Ui.Text("", 14, Ui.Soft);
    const string Hint = "Drag a widget to move it. Drag its corner to resize it.";

    public TrayWindow(Board owner)
    {
        board = owner;
        Title = "Edit widgets";
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; Topmost = true;
        Width = 560; SizeToContent = SizeToContent.Height; UseLayoutRounding = true; Fonts.Wear(this); Foreground = Ui.Fore;
        WindowStartupLocation = WindowStartupLocation.Manual;
        var top = new DockPanel { Margin = new Thickness(4, 0, 0, 4), Background = Brushes.Transparent, Cursor = Cursors.SizeAll };
        Border done = Chip("", "Done", true, delegate { Close(); });
        done.Margin = new Thickness(0);
        DockPanel.SetDock(done, Dock.Right);
        TextBlock title = Ui.Bold("Widgets", 24);
        title.VerticalAlignment = VerticalAlignment.Center;
        top.Children.Add(done); top.Children.Add(title);
        top.MouseLeftButtonDown += delegate { DragMove(); };
        hint.TextWrapping = TextWrapping.Wrap; hint.Margin = new Thickness(4, 0, 4, 14);
        var all = new StackPanel();
        all.Children.Add(top); all.Children.Add(hint); all.Children.Add(kinds);
        Content = Ui.Round(new Border { Padding = new Thickness(24), BorderThickness = new Thickness(1), BorderBrush = Ui.Fill(40), Background = Ui.Panel, Child = all }, 28);
        board.Edited += List;
        Closed += delegate { board.Edited -= List; };
        KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Escape) Close(); };
        Loaded += delegate
        {
            // In the middle of the screen the board is on.
            Point at = board.PointToScreen(new Point(board.ActualWidth / 2, board.ActualHeight / 2));
            double dpi = PresentationSource.FromVisual(this).CompositionTarget.TransformToDevice.M11;
            Left = at.X / dpi - ActualWidth / 2; Top = at.Y / dpi - ActualHeight / 2;
        };
        List();
    }

    public static Border Chip(string glyph, string text, bool strong, Action run)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (glyph != "") { TextBlock sign = Ui.Glyph(glyph, 16); sign.Margin = new Thickness(0, 0, 10, 0); row.Children.Add(sign); }
        row.Children.Add(new TextBlock { Text = text, FontSize = 16, FontWeight = FontWeights.SemiBold });
        var b = new Border { Height = 44, Padding = new Thickness(16, 0, 18, 0), Margin = new Thickness(4), CornerRadius = new CornerRadius(22), Background = strong ? (Brush)Ui.Fore : Ui.Fill(26), Cursor = Cursors.Hand, Child = row };
        if (strong) System.Windows.Documents.TextElement.SetForeground(b, Ui.Ink);
        b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; };
        return HomeWindow.Click(b, text, run);
    }

    void List()
    {
        hint.Text = Hint;
        kinds.Children.Clear();
        foreach (WidgetKind one in Widgets.All)
        {
            WidgetKind k = one;
            if (!k.Fits(board.Home) || board.Has(k.Id)) continue;
            kinds.Children.Add(Chip(k.Glyph, k.Name, false, delegate { if (!board.Add(k.Id)) hint.Text = "There is no room for " + k.Name + ". Remove one or make one smaller."; }));
        }
        kinds.Children.Add(Chip("", "Back to the standard", false, board.Standard));
    }
}
