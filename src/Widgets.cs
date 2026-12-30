using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Map = System.Collections.Generic.Dictionary<string, object>;
using Path = System.IO.Path;

class WidgetKind
{
    public string Id, Name, Glyph;
    public int W, H, MinW, MinH;            // in cells: the usual size and the smallest
    public Func<HomeWindow, bool> Fits = h => true;   // false for what makes no sense on this PC
    public Func<Widget> Make;
}

// One part of a board. It does nothing until it is put on one.
abstract class Widget
{
    protected HomeWindow Home;
    public bool Middle;                     // stands in the middle of its screen, from left to right
    protected bool Panel;                   // in one of the small windows from the bar
    public Spot Spot;
    public Border Frame;
    protected double Wide, High;            // the room inside the frame
    readonly List<Action> leaving = new List<Action>();

    public virtual int Every { get { return 0; } }   // seconds between updates, 0 for none
    public virtual void Tick() { }
    public virtual void Recolour() { }
    protected virtual bool Bare { get { return false; } }   // stands on the wallpaper, without a card
    protected virtual double Padding { get { return 26; } }
    protected abstract UIElement Build();

    public void Enter(Board board, Spot spot)
    {
        Home = board.Home; Spot = spot; Middle = spot.Centred(board.Cols); Panel = board.Surface.StartsWith("panel");
        double w = Cells.Width(spot.W), h = Cells.Height(spot.H), pad = Bare ? 0 : Padding;
        Wide = w - 2 * pad; High = h - 2 * pad;
        Frame = new Border { Width = w, Height = h, Padding = new Thickness(pad) };
        if (!Bare)
        {
            Frame.Background = Ui.Card; Frame.BorderBrush = Ui.Edge; Frame.BorderThickness = new Thickness(1); Frame.Padding = new Thickness(Math.Max(0, pad - 1));
            Ui.Round(Frame, 32);
            System.Windows.Documents.TextElement.SetForeground(Frame, Ui.Fore);
        }
        System.Windows.Automation.AutomationProperties.SetName(Frame, Widgets.Find(spot.Kind).Name);
        Frame.Child = Build();
        Recolour();
    }
    protected void OnLeave(Action a) { leaving.Add(a); }
    public void Leave() { foreach (Action a in leaving) a(); leaving.Clear(); }

    protected static StackPanel Row(params UIElement[] parts)
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (UIElement e in parts) p.Children.Add(e);
        return p;
    }
    protected static StackPanel Column(params UIElement[] parts)
    {
        var p = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        foreach (UIElement e in parts) p.Children.Add(e);
        return p;
    }
    protected static Border Button(string glyph, string name, double size, Action run) { return HomeWindow.Click(HomeWindow.RoundButton(new TextBlock { Text = glyph }, size), name, run); }
    // A round button that is filled while what it stands for is on.
    protected static void Lit(Border b, bool on)
    {
        b.Background = on ? (Brush)Ui.Accent : Ui.Fill(26);
        ((TextBlock)b.Child).Foreground = on ? Ui.OnAccent : Ui.Fore;
    }
    // What a widget shows while it has nothing: its sign, its name and what helps. In the middle, so that a large one is not a blank
    // sheet, and the same in all of them. Where it is too low for that the sign stands beside the words.
    protected FrameworkElement Nothing(string help, double edge = 0, string name = null)
    {
        WidgetKind kind = Widgets.Find(Spot.Kind);
        double wide = Math.Max(0, Wide - 2 * edge);
        bool under = High > 220;
        TextBlock sign = Ui.Glyph(kind.Glyph, under ? 34 : 24), what = Ui.Bold(name ?? kind.Name, under ? 21 : 17), then = Ui.Text(help, under ? 17 : 15, Ui.Soft);
        double side = under ? 84 : 54;
        Border disc = Ui.Round(new Border { Width = side, Height = side, Background = Ui.Fill(22), Child = sign, VerticalAlignment = VerticalAlignment.Center }, side * 0.3);
        foreach (TextBlock line in new[] { what, then }) { line.TextWrapping = TextWrapping.Wrap; line.TextAlignment = under ? TextAlignment.Center : TextAlignment.Left; }
        FrameworkElement all;
        if (under) { what.Margin = new Thickness(0, 18, 0, 4); all = Column(disc, what, then); all.MaxWidth = Math.Min(380, wide); }
        else if (wide < 200) { what.TextAlignment = then.TextAlignment = TextAlignment.Center; all = Column(what, then); all.MaxWidth = wide; }
        else { StackPanel words = Column(what, then); words.Margin = new Thickness(18, 0, 0, 0); words.MaxWidth = Math.Min(380, wide - side - 18); all = Row(disc, words); }
        all.HorizontalAlignment = HorizontalAlignment.Center; all.VerticalAlignment = VerticalAlignment.Center;
        return all;
    }
    protected static TextBlock Heading(string text) { TextBlock t = Ui.Bold(text, 17); t.Foreground = Ui.Soft; t.Margin = new Thickness(0, 0, 0, 10); return t; }
    protected static T At<T>(T e, double left, double top, double right, double bottom) where T : FrameworkElement { e.Margin = new Thickness(left, top, right, bottom); return e; }
}

static class Widgets
{
    static WidgetKind Kind(string id, string name, string glyph, int w, int h, int minW, int minH, Func<Widget> make, Func<HomeWindow, bool> fits)
    {
        var k = new WidgetKind { Id = id, Name = name, Glyph = glyph, W = w, H = h, MinW = minW, MinH = minH, Make = make };
        if (fits != null) k.Fits = fits;
        return k;
    }

    public static readonly WidgetKind[] All =
    {
        Kind("clock", "Clock", "", 6, 2, 3, 1, () => new ClockWidget(), null),
        Kind("dial", "Clock with hands", "", 2, 2, 2, 2, () => new HandsWidget(), null),
        Kind("calendar", "Calendar", "", 3, 2, 3, 2, () => new CalendarWidget(), null),
        Kind("weather", "Weather", "", 3, 2, 2, 1, () => new WeatherWidget(), null),
        Kind("music", "Music", "", 6, 2, 3, 1, () => new MusicWidget(), null),
        Kind("open", "Open programs", "\uE7C4", 4, 2, 3, 2, () => new OpenWidget(), null),
        Kind("mixer", "Volume of programs", "\uE995", 4, 2, 3, 1, () => new MixerWidget(), null),
        Kind("lights", "Lights", "", 6, 2, 4, 1, () => new LightsWidget(), h => h.Lights.Installed),
        Kind("notices", "Notifications", "", 6, 2, 4, 1, () => new NoticesWidget(), null),
        Kind("games", "Recent games", "", 6, 2, 2, 1, () => new GamesWidget(), null),
        Kind("apps", "Apps", "", 4, 1, 2, 1, () => new AppsWidget(), null),
        Kind("cpu", "Processor", "", 4, 1, 2, 1, () => new LoadWidget(0), null),
        Kind("gpu", "Graphics card", "", 4, 1, 2, 1, () => new LoadWidget(1), h => Load.HasGpu),
        Kind("memory", "Memory", "", 4, 1, 2, 1, () => new LoadWidget(2), null),
        Kind("storage", "Storage", "", 3, 1, 2, 1, () => new StorageWidget(), null),
        Kind("network", "Network speed", "", 3, 1, 2, 1, () => new NetworkWidget(), null),
        Kind("battery", "Batteries", "", 3, 1, 2, 1, () => new BatteryWidget(), h => Batteries.Any || h.Pad.Battery >= 0),
        Kind("notes", "Notes", "", 4, 2, 2, 1, () => new NotesWidget(), null),
        Kind("timer", "Timer", "", 3, 1, 3, 1, () => new TimerWidget(), null),
        Kind("photos", "Photos", "", 4, 2, 2, 1, () => new PhotosWidget(), null),
        Kind("ps5", "Monitor switch", "\uE7F4", 3, 1, 2, 1, () => new Ps5Widget(), h => h.HasPs5),
        Kind("switches", "Quick settings", "\uE9E9", 4, 2, 2, 1, () => new SwitchesWidget(), null),
        Kind("quick", "Shortcuts", "", 3, 1, 2, 1, () => new QuickWidget(), null)
    };
    public static WidgetKind Find(string id) { return All.FirstOrDefault(k => k.Id == id); }

    // kind:WxH, and @X,Y for one that has a fixed place
    static IEnumerable<Spot> Make(string text) { return text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(t => (t.Split(':')[0] + ' ' + t.Split(':')[1].Replace('x', ' ')).Split(' ', '@', ',')).Select(p => new Spot { Kind = p[0], W = int.Parse(p[1]), H = int.Parse(p[2]), X = p.Length > 3 ? int.Parse(p[3]) : -1, Y = p.Length > 3 ? int.Parse(p[4]) : -1 }); }

    // What the other screens show with each ready-made layout, except the standard one. The first screen and those after it
    // differ. They are made for twelve cells across and five down, and fill a larger screen too.
    static string Screen(string layout, bool first, string lights)
    {
        switch (layout)
        {
            case "Dashboard": return first ? "weather:3x2 calendar:3x2 music:6x2 notices:6x2 " + lights + ":6x2 cpu:3x1 gpu:3x1 memory:3x1 network:3x1 storage:3x1"
                : "games:6x2 photos:6x2 dial:3x2 notes:6x2 apps:3x2 timer:4x1 storage:4x1 quick:4x1";
            case "Gallery": return first ? "games:12x3 music:6x2 clock:6x2" : "photos:12x5";
            case "Launcher": return first ? "clock:6x2 music:6x2 games:12x2 apps:8x1 quick:4x1" : "weather:4x2 calendar:3x2 notes:5x2 notices:6x2 photos:6x2 network:6x1 storage:6x1";
            case "Cinema": return first ? "games:12x4 clock:6x1 music:6x1" : "photos:12x4 weather:6x1 timer:6x1";
            case "Couch": return first ? "clock:7x2 weather:5x2 games:12x3" : "music:12x2 photos:12x3";
            case "Dock": return first ? "clock:6x2 weather:3x2 calendar:3x2 games:6x3 music:6x2 quick:3x1 timer:3x1" : "dial:4x3 photos:8x3 notes:6x2 apps:6x2";
            case "Cockpit": return first ? "cpu:4x1 gpu:4x1 memory:4x1 dial:3x2 music:6x2 network:3x1 storage:3x1 " + lights + ":6x2 notices:6x2" : "games:12x2 weather:4x2 calendar:4x2 notes:4x2 timer:6x1 quick:6x1";
            case "Focus": return first ? "calendar:4x2 notes:8x2 timer:4x1 weather:4x1 music:4x1 notices:12x2" : "games:12x3 clock:7x2 dial:5x2";
            case "Lounge": return first ? "music:12x2 games:8x3 dial:4x3" : "photos:12x5";
            case "Mirrored": return first ? "notices:5x3 clock:7x2 music:7x1 weather:3x2 calendar:3x2 " + (lights == "lights" ? "lights" : "games") + ":6x2" : "photos:7x3 notes:5x3 games:12x2";
            case "Corners": return first ? "clock:5x2@0,0 weather:3x2@9,0 music:5x2@0,3 calendar:3x2@9,3" : "dial:2x2@0,0 photos:4x2@8,0 timer:3x1@0,4 storage:4x1@8,4";
            case "Column": return first ? "notes:8x3 calendar:4x3 notices:8x2 weather:4x2" : "photos:8x5 clock:4x2 dial:4x3";
            case "Magazine": return first ? "games:4x5 weather:4x2 calendar:4x2 notes:4x3 notices:4x3" : "clock:4x2 photos:8x5 quick:4x3";
            case "Morning": return first ? "notices:6x3 notes:6x3 music:6x2 calendar:3x2 dial:3x2" : "photos:12x3 clock:6x2 weather:6x2";
            case "Arcade": return first ? "games:12x4 cpu:3x1 gpu:3x1 memory:3x1 network:3x1" : "music:12x2 photos:8x3 dial:4x3";
            case "Vinyl": return first ? "music:12x3 photos:6x2 clock:6x2" : "photos:8x5 weather:4x2 dial:4x3";
            default: return "";   // Zen: the wallpaper and nothing on it
        }
    }
    static string Strip(string set)
    {
        return set == "Cockpit" ? "dial:2x2 cpu:5x1 gpu:5x1 memory:5x1 network:5x1" : set == "Focus" ? "calendar:3x2 notes:5x2 weather:4x1 timer:4x1" : set == "Vinyl" ? "music:12x2" : "music:6x2 games:6x2";
    }

    // The time in the middle, and what plays under it.
    static string Minimal(bool first, int cols, int rows)
    {
        int wide = cols % 2 == 0 ? 6 : 5, small = cols % 2 == 0 ? 4 : 5;
        if (cols < 6 || rows < 3) return "clock:3x1";
        return first ? "clock:" + wide + "x2@" + (cols - wide) / 2 + "," + (rows - 3) / 2 + " music:" + small + "x1@" + (cols - small) / 2 + "," + (rows - 1)
            : "dial:" + small + "x" + Math.Min(3, rows) + "@" + (cols - small) / 2 + "," + (rows - Math.Min(3, rows)) / 2;
    }

    // What each surface starts with. Widgets that do not suit the PC are left out, and others take their place.
    public static List<Spot> Usual(string board, HomeWindow home, string screens, string strip, int cols, int rows)
    {
        bool side = board.StartsWith("side"), first = board == "side";
        string lights = home == null || home.Lights.Installed ? "lights" : "notes", text = null;
        if (board == "home") return Page(home, screens, strip, cols, rows);
        if (board == PanelWindow.Notices) text = "notices:4x" + Math.Max(1, Math.Min(3, rows - 2)) + " calendar:4x2";
        if (board == PanelWindow.Quick) text = "switches:4x2 mixer:4x" + (rows > 5 ? 2 : 1) + " music:4x1" + (lights == "lights" ? " lights:4x1" : "");
        if (side && screens == "Minimal") text = Minimal(first, cols, rows);
        else if (side && screens != "Console") return Stretch(Screen(screens, first, lights), home, cols, rows, 5);
        else if (board == "strip" && strip != "Standard") return Stretch(Strip(strip), home, cols, rows, 2);
        return Cells.Pack((text != null ? Make(text) : Standard(board, home, cols, rows)).Where(s => home == null || Find(s.Kind).Fits(home)), cols, rows);
    }

    // The widgets of the layouts made for the whole page, on twelve cells across and three down.
    static string Whole(string set)
    {
        switch (set)
        {
            case "Corners": return "clock:4x1@0,0 weather:3x1@9,0 music:4x1@0,2 quick:3x1@9,2";
            case "Column": return "weather:4x1@8,0 calendar:4x2@8,1";
            case "Magazine": return "games:7x3@0,0 clock:5x1@7,0 weather:5x1@7,1 notes:5x1@7,2";
            case "Morning": return "weather:5x2@0,0 notices:5x1@0,2 calendar:3x3@5,0 notes:4x3@8,0";
            default: return null;
        }
    }

    // Any other set on the whole home page starts as it looked before: the large clock where it stood, or else the strip in its lowest rows.
    static List<Spot> Page(HomeWindow home, string screens, string strip, int cols, int rows)
    {
        if (Whole(strip) != null) return Stretch(Whole(strip), home, cols, rows, 3);
        var all = new List<Spot>();
        bool clock = Look.Text("clock") == "Centre";
        if (clock) all.AddRange(Cells.Pack(Make(cols < 6 || rows < 2 ? "clock:3x1" : "clock:6x2@" + (cols - 6) / 2 + "," + (rows > 3 ? 1 : 0)), cols, rows));
        if (clock && Look.List(Board.KeyOf("strip", screens, strip)) == null) return all;
        int high = Math.Min(2, rows);
        foreach (Spot s in Board.Of(home, "strip", screens, strip, cols, high))
        {
            s.Y += rows - high;
            if (all.All(x => x.Kind != s.Kind) && (Cells.Free(all, s, cols, rows) || Cells.Settle(all, s, cols, rows))) all.Add(s);
        }
        return all;
    }

    // Laid out on twelve cells and then drawn out to the width and height there is, so that no edge stays empty.
    static List<Spot> Stretch(string text, HomeWindow home, int cols, int rows, int high)
    {
        var wanted = Make(text).Where(s => home == null || Find(s.Kind).Fits(home));
        if (cols < 12 || rows < high) return Cells.Pack(wanted, cols, rows);
        List<Spot> all = Cells.Pack(wanted, 12, high);
        Func<int, int, int, int> to = (v, from, size) => (int)Math.Round(v * size / (double)from, MidpointRounding.AwayFromZero);
        foreach (Spot s in all)
        {
            int right = to(s.X + s.W, 12, cols), low = to(s.Y + s.H, high, rows);
            s.X = to(s.X, 12, cols); s.Y = to(s.Y, high, rows); s.W = right - s.X; s.H = low - s.Y;
        }
        return all;
    }

    static IEnumerable<Spot> Standard(string board, HomeWindow home, int cols, int rows)
    {
        string load = Load.HasGpu ? " cpu:4x1 gpu:4x1 memory:4x1" : " cpu:4x1 memory:4x1 storage:4x1";
        if (board == "side") return Make("clock:6x2" + (home != null && home.HasPs5 ? " ps5:3x1@9,0 notices:6x1@6,1" : " notices:6x2") + " music:6x2" + (home == null || home.Lights.Installed ? " lights:6x2" : " calendar:3x2 " + (Load.HasGpu ? "storage" : "timer") + ":3x1 network:3x1") + load + " weather:4x2 notes:4x2 games:4x2");
        if (board.StartsWith("side")) return Make("weather:4x2 calendar:3x2 notes:5x2 games:6x2 photos:6x2 storage:4x1 network:4x1 timer:4x1");
        if (board == "strip") return Make(rows > 2 ? "music:6x2 weather:4x2 calendar:3x2 games:3x2 cpu:3x1 gpu:3x1 memory:3x1 storage:3x1 network:4x1" : "music:6x2 weather:3x2 calendar:3x2 games:4x2");
        // A wide screen has 16 columns and others often 12. Both come out without holes.
        return Make(cols > 13 ? "music:6x2 weather:4x2 calendar:3x2 dial:3x2 notes:4x2 games:5x2 photos:4x2 quick:3x2 cpu:3x1 gpu:3x1 memory:3x1 storage:3x1 network:4x1 timer:3x1"
            : "music:6x2 weather:3x2 calendar:3x2 games:5x2 notes:4x2 quick:3x2 cpu:3x1 gpu:3x1 memory:3x1 storage:3x1");
    }
}

// ---- Time ----

class ClockWidget : Widget
{
    readonly TextBlock clock = new TextBlock { FontWeight = FontWeights.SemiBold }, date = new TextBlock { Opacity = 0.8 }, power = new TextBlock { Opacity = 0.8, VerticalAlignment = VerticalAlignment.Center };
    StackPanel battery;
    protected override bool Bare { get { return true; } }
    public override int Every { get { return 1; } }

    protected override UIElement Build()
    {
        Fonts.Head(clock);
        bool tall = Spot.H > 1;
        double size = Math.Min(tall ? 124 : 78, Wide / 4.6);
        clock.FontSize = size; date.FontSize = Math.Max(17, size * 0.21); power.FontSize = date.FontSize;
        date.Margin = new Thickness(size * 0.06, -size * 0.11, 0, 0);
        battery = Row(At(Ui.Glyph("", 28), 0, 0, 14, 0), power);
        battery.Margin = new Thickness(size * 0.06, 22, 0, 0);
        var all = new StackPanel { IsHitTestVisible = false, Margin = new Thickness(0, tall ? -17 : 0, 0, 0), VerticalAlignment = tall ? VerticalAlignment.Top : VerticalAlignment.Center };
        all.Children.Add(clock); all.Children.Add(date);
        if (tall) all.Children.Add(battery);
        if (Middle) foreach (FrameworkElement line in all.Children) { line.HorizontalAlignment = HorizontalAlignment.Center; line.Margin = new Thickness(0, line.Margin.Top, 0, 0); }
        return all;
    }

    public override void Tick()
    {
        clock.Text = Look.Time(DateTime.Now); date.Text = Look.Date(DateTime.Now);
        Gamepad pad = Home.Pad;
        battery.Visibility = pad.Battery < 0 ? Visibility.Collapsed : Visibility.Visible;
        power.Text = pad.Battery + " %" + (pad.Charging ? pad.Battery == 100 ? "  Full" : "  Charging" : pad.Battery <= 15 ? "  Charge soon" : "");
    }
}

class HandsWidget : Widget
{
    class Face : FrameworkElement
    {
        protected override void OnRender(DrawingContext dc)
        {
            double r = Math.Min(Width, Height) / 2;
            var c = new Point(Width / 2, Height / 2);
            for (int i = 0; i < 60; i++)
            {
                bool hour = i % 5 == 0;
                double a = i * Math.PI / 30;
                var way = new Vector(Math.Sin(a), -Math.Cos(a));
                dc.DrawLine(new Pen(hour ? (Brush)Ui.Fore : Ui.Fill(80), hour ? 4 : 2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, c + way * (r - 3), c + way * (r - (hour ? 15 : 9)));
            }
            DateTime now = DateTime.Now;
            Hand(dc, c, (now.Hour % 12 + now.Minute / 60.0) / 12, r * 0.52, 9, Ui.Fore);
            Hand(dc, c, now.Minute / 60.0, r * 0.76, 6, Ui.Fore);
            dc.DrawEllipse(Ui.Accent, null, c, 8, 8);
        }
        static void Hand(DrawingContext dc, Point c, double turn, double length, double thick, Brush b)
        {
            double a = turn * 2 * Math.PI;
            dc.DrawLine(new Pen(b, thick) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, c, new Point(c.X + Math.Sin(a) * length, c.Y - Math.Cos(a) * length));
        }
    }
    Face face;
    int minute = -1;
    public override int Every { get { return 1; } }
    protected override UIElement Build() { double side = Math.Min(Wide, High); face = new Face { Width = side, Height = side }; return face; }
    public override void Tick() { if (DateTime.Now.Minute == minute) return; minute = DateTime.Now.Minute; face.InvalidateVisual(); }
    public override void Recolour() { face.InvalidateVisual(); }
}

class CalendarWidget : Widget
{
    readonly Grid days = new Grid();
    readonly TextBlock month = Ui.Bold("", 19);
    DateTime shown, today;
    int step;
    protected override double Padding { get { return 24; } }
    public override int Every { get { return 30; } }

    protected override UIElement Build()
    {
        for (int i = 0; i < 7; i++) days.ColumnDefinitions.Add(new ColumnDefinition());
        for (int i = 0; i < 7; i++) days.RowDefinitions.Add(new RowDefinition());
        var top = new DockPanel { Margin = new Thickness(6, 0, 0, 6) };
        Border next = Small("", "Next month", 1), before = Small("", "Previous month", -1);
        DockPanel.SetDock(next, Dock.Right); DockPanel.SetDock(before, Dock.Right);
        month.VerticalAlignment = VerticalAlignment.Center;
        top.Children.Add(next); top.Children.Add(before); top.Children.Add(month);
        var all = new DockPanel();
        DockPanel.SetDock(top, Dock.Top);
        all.Children.Add(top); all.Children.Add(days);
        return all;
    }
    Border Small(string glyph, string name, int by) { Border b = Button(glyph, name, 34, delegate { step += by; shown = DateTime.MinValue; Tick(); }); b.Background = Ui.Fill(1); b.Margin = new Thickness(0); return b; }

    // The first day of a month and how many it has, by the calendar Windows is set to, as for the clock: in Saudi Arabia and
    // Iran the months are others than ours. Steps past the end of a calendar stay in the month of today.
    public static DateTime First(DateTime day, int step, System.Globalization.Calendar by, out int days)
    {
        DateTime first = by.AddDays(day, 1 - by.GetDayOfMonth(day));
        try { if (step != 0) { first = by.AddMonths(first, step); first = by.AddDays(first, 1 - by.GetDayOfMonth(first)); } } catch (ArgumentException) { }
        days = by.GetDaysInMonth(by.GetYear(first), by.GetMonth(first), by.GetEra(first));
        return first;
    }

    public override void Tick()
    {
        if (today != DateTime.Today) step = 0;
        int many;
        DateTime now = DateTime.Today, first = First(now, step, CultureInfo.CurrentCulture.Calendar, out many);
        if (shown == first && today == now) return;
        shown = first; today = now;
        string name = first.ToString("MMMM yyyy");
        month.Text = char.ToUpper(name[0]) + name.Substring(1);
        days.Children.Clear();
        DateTimeFormatInfo format = CultureInfo.CurrentCulture.DateTimeFormat;
        int start = (int)format.FirstDayOfWeek, lead = ((int)first.DayOfWeek - start + 7) % 7;
        double size = Math.Min(19, High / 15);
        for (int i = 0; i < 7; i++) Put(format.ShortestDayNames[(start + i) % 7], 0, i, Math.Max(12, size - 2), Ui.Soft, false);
        for (int d = 0; d < many; d++) Put((d + 1).ToString(), 1 + (lead + d) / 7, (lead + d) % 7, size, Ui.Fore, first.AddDays(d) == now);
    }

    void Put(string text, int row, int column, double size, Brush colour, bool marked)
    {
        var t = new TextBlock { Text = text, FontSize = size, Foreground = marked ? Ui.OnAccent : colour, FontWeight = marked ? FontWeights.SemiBold : FontWeights.Normal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        double side = Math.Min(High / 8.6, 40);
        var cell = new Border { Width = side, Height = side, CornerRadius = new CornerRadius(side / 2), Background = marked ? Ui.Accent : null, Child = t };
        Grid.SetRow(cell, row); Grid.SetColumn(cell, column);
        days.Children.Add(cell);
    }
}

class TimerWidget : Widget
{
    static DateTime end;                    // shared, so it goes on while its board is hidden
    static TimeSpan left = TimeSpan.FromMinutes(10);
    static bool going;
    static DispatcherTimer bell;
    static TimeSpan whole = left;           // how long it was when it began

    // The room's lights can show how much is left: they get dimmer, and blink once at the end. It is seen with a headset on.
    public static Action<int, int> ToLights = delegate { };   // the seconds that are left, and of how many. 0 takes it back
    public static void Share(bool on) { ToLights(on && going ? Math.Max(1, (int)Math.Ceiling(Left.TotalSeconds)) : 0, (int)Math.Ceiling(whole.TotalSeconds)); }

    readonly TextBlock time = Ui.Bold("", 46);
    Border start;
    public override int Every { get { return 1; } }

    protected override UIElement Build()
    {
        start = Button("", "Start or pause the timer", 54, Toggle);
        time.VerticalAlignment = VerticalAlignment.Center; Fonts.Head(time);
        System.Windows.Documents.Typography.SetNumeralAlignment(time, FontNumeralAlignment.Tabular);   // so that it does not shake while it counts
        var line = new DockPanel { VerticalAlignment = VerticalAlignment.Center, LastChildFill = false };
        var keys = Row(Button("", "Less time", 44, delegate { Add(-5); }), Button("", "More time", 44, delegate { Add(5); }), start);
        foreach (Border b in keys.Children) b.Margin = new Thickness(5, 0, 0, 0);
        DockPanel.SetDock(keys, Dock.Right);
        line.Children.Add(time); line.Children.Add(keys);
        return line;
    }

    static TimeSpan Left { get { return going ? end - DateTime.UtcNow : left; } }
    public void Add(int minutes)
    {
        TimeSpan now = TimeSpan.FromMinutes(Math.Max(1, Math.Min(600, (minutes > 0 ? Math.Floor(Left.TotalMinutes / 5 + 0.01) : Math.Ceiling(Left.TotalMinutes / 5 - 0.01)) * 5 + minutes)));
        left = now; end = DateTime.UtcNow + now; Tick();
        whole = going && whole > now ? whole : now;
        if (going) Ring();
        if (going) Told();
    }
    public void Toggle()
    {
        if (going) { left = Left; going = false; if (bell != null) bell.Stop(); } else { end = DateTime.UtcNow + left; going = true; Ring(); }
        Tick(); Told();
    }
    static void Told() { if (Look.On("timerLights")) Share(true); }
    void Ring()
    {
        HomeWindow home = Home;
        if (bell != null) bell.Stop();
        bell = new DispatcherTimer { Interval = Left > TimeSpan.Zero ? Left : TimeSpan.Zero };
        bell.Tick += delegate { bell.Stop(); going = false; whole = left = TimeSpan.FromMinutes(10); Sounds.Play("bell"); home.Tell("The time is up", 10); };
        bell.Start();
    }
    public override void Tick()
    {
        TimeSpan now = Left < TimeSpan.Zero ? TimeSpan.Zero : Left;
        time.Text = now.TotalHours >= 1 ? now.ToString(@"h\:mm\:ss") : now.ToString(@"m\:ss");
        ((TextBlock)start.Child).Text = going ? "" : "";
        Lit(start, going);
    }
}

// ---- Weather, from open-meteo.com: free, and without an account. Only the place someone has typed is sent. ----

class WeatherWidget : Widget
{
    class Sign : FrameworkElement
    {
        public int Code; public bool Night;
        protected override void OnRender(DrawingContext dc)
        {
            double u = Width / 48;
            dc.PushTransform(new ScaleTransform(u, u));
            var sun = Ui.Solid(Color.FromRgb(255, 204, 0)); var blue = Ui.Solid(Color.FromRgb(100, 180, 255));
            Brush cloud = Ui.Fill(215);
            bool clear = Code <= 1, half = Code == 2, fog = Code == 45 || Code == 48, storm = Code >= 95, snow = Code >= 71 && Code <= 77 || Code == 85 || Code == 86, rain = !snow && !storm && Code >= 51;
            if (clear || half)
            {
                Point c = clear ? new Point(24, 24) : new Point(31, 17);
                double r = clear ? 10 : 8;
                if (Night)
                {
                    var moon = Geometry.Combine(new EllipseGeometry(c, r + 2, r + 2), new EllipseGeometry(new Point(c.X + r * 0.7, c.Y - r * 0.5), r + 1, r + 1), GeometryCombineMode.Exclude, null);
                    dc.DrawGeometry(Ui.Solid(Color.FromRgb(214, 222, 255)), null, moon);
                }
                else
                {
                    dc.DrawEllipse(sun, null, c, r, r);
                    var ray = new Pen(sun, 2.6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                    for (int i = 0; i < 8; i++) { var way = new Vector(Math.Cos(i * Math.PI / 4), Math.Sin(i * Math.PI / 4)); dc.DrawLine(ray, c + way * (r + 4), c + way * (r + 7.5)); }
                }
            }
            if (!clear)
            {
                double y = rain || snow || storm || fog ? -5 : 2;
                var g = new GeometryGroup { FillRule = FillRule.Nonzero };
                g.Children.Add(new EllipseGeometry(new Point(16, 27 + y), 8, 8)); g.Children.Add(new EllipseGeometry(new Point(26, 22 + y), 10.5, 10.5)); g.Children.Add(new EllipseGeometry(new Point(35, 28 + y), 7, 7));
                g.Children.Add(new RectangleGeometry(new Rect(16, 25 + y, 19, 10)));
                dc.DrawGeometry(cloud, null, g);
            }
            var drop = new Pen(blue, 2.8) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            if (rain) for (int i = 0; i < 3; i++) dc.DrawLine(drop, new Point(17 + i * 9, 35), new Point(14.5 + i * 9, 42));
            if (snow) for (int i = 0; i < 3; i++) dc.DrawEllipse(blue, null, new Point(16 + i * 9, i == 1 ? 42 : 37), 2.2, 2.2);
            if (fog) for (int i = 0; i < 2; i++) dc.DrawLine(new Pen(cloud, 2.6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, new Point(11, 36 + i * 5), new Point(38, 36 + i * 5));
            if (storm) dc.DrawGeometry(sun, null, Geometry.Parse("M26,31 L19,40 L24,40 L21,47 L31,37 L26,37 L29,31 Z"));
            dc.Pop();
        }
    }

    static readonly JavaScriptSerializer json = new JavaScriptSerializer();
    static Map last;                        // shared by all boards
    static string lastFor;
    static DateTime asked;
    static bool asking;
    Grid face;
    TextBlock problem;
    public override int Every { get { return 60; } }
    protected override double Padding { get { return 24; } }

    protected override UIElement Build() { return face = new Grid(); }

    static string Name(int code)
    {
        return code == 0 ? "Clear" : code == 1 ? "Mostly clear" : code == 2 ? "Partly cloudy" : code == 3 ? "Cloudy" : code == 45 || code == 48 ? "Fog" : code <= 57 ? "Drizzle" : code == 66 || code == 67 ? "Freezing rain" : code <= 65 ? "Rain"
            : code <= 77 ? "Snow" : code <= 82 ? "Showers" : code <= 86 ? "Snow showers" : "Thunder";
    }

    // place: "name|latitude|longitude", as saved
    public override void Tick()
    {
        string place = Look.Private("weather");
        if (place == "") { Ask(); return; }
        string wanted = place + (Warm ? "|F" : "|C");
        if (last != null && lastFor == wanted) Show();
        if (!asking && (lastFor != wanted || (DateTime.UtcNow - asked).TotalMinutes > 20)) Read(place);
        else if (last == null && face.Children.Count == 0) Wait();
    }
    void Wait() { face.Children.Clear(); face.Children.Add(problem = Ui.Text("Asking for the weather", 16, Ui.Soft)); }

    static async Task<Map> Get(string url)
    {
        ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;   // TLS 1.2, which this .NET does not use by itself
        using (var web = new WebClient { Encoding = Encoding.UTF8 }) return (Map)json.DeserializeObject(await Web.Within(web, web.DownloadStringTaskAsync(url)));
    }

    // The place is kept with the look, which may come from someone else: it cannot add anything to the question.
    public static string Address(string place, bool warm)
    {
        string[] p = place.Split('|');
        return "https://api.open-meteo.com/v1/forecast?latitude=" + Uri.EscapeDataString(p[1]) + "&longitude=" + Uri.EscapeDataString(p[2]) + "&current=temperature_2m,weather_code,is_day&hourly=temperature_2m,weather_code,is_day&forecast_hours=24&daily=weather_code,temperature_2m_max,temperature_2m_min&timezone=auto&forecast_days=6" + (warm ? "&temperature_unit=fahrenheit" : "");
    }
    public static Func<string, Task<Map>> From = Get;   // the tests answer here themselves

    static bool Warm { get { string unit = Look.Text("degrees"); return unit == "Fahrenheit" || unit != "Celsius" && !RegionInfo.CurrentRegion.IsMetric; } }

    async void Read(string place)
    {
        asking = true; asked = DateTime.UtcNow;
        bool warm = Warm;
        try
        {
            Map got = await From(Address(place, warm));
            if (place == Look.Private("weather")) { last = got; lastFor = place + (warm ? "|F" : "|C"); Show(); }
        }
        catch (Exception) { if (last == null && !Asked) { Wait(); problem.Text = "No weather now. Trying again later."; } asked = DateTime.UtcNow.AddMinutes(-17); }   // three minutes
        asking = false;
        if (place != Look.Private("weather")) Tick();   // another place was chosen meanwhile, and that was the answer for the old one
    }

    // One hour of the forecast, in the time of the place itself.
    public struct Hour { public DateTime At; public int Code; public bool Night; public object Heat; }
    static List<Hour> Hours(Map all)
    {
        var list = new List<Hour>();
        object part;
        if (!all.TryGetValue("hourly", out part) || !(part is Map)) return list;
        var h = (Map)part;
        object[] times = (object[])h["time"], codes = (object[])h["weather_code"], days = (object[])h["is_day"], heats = (object[])h["temperature_2m"];
        for (int i = 0; i < times.Length; i++)
            if (codes[i] != null && heats[i] != null) list.Add(new Hour { At = DateTime.Parse((string)times[i], CultureInfo.InvariantCulture), Code = Convert.ToInt32(codes[i]), Night = Convert.ToInt32(days[i] ?? 1) == 0, Heat = heats[i] });
        return list;
    }

    // What changes in the next twelve hours: when rain or snow begins, or when it is over. Empty when nothing does.
    public static string Soon(int code, DateTime now, IEnumerable<Hour> hours)
    {
        bool wet = code >= 51;
        foreach (Hour h in hours)
            if (h.At > now && h.At <= now.AddHours(12) && h.Code >= 51 != wet) return (wet ? "Dry" : Name(h.Code)) + " from " + Look.Time(h.At);
        return "";
    }

    static string Degrees(object v) { return Math.Round(Convert.ToDouble(v, CultureInfo.InvariantCulture)) + "°"; }

    string askedOver;   // the place there was when the field came
    // Someone is typing a place: an answer that arrives now must not take the field away.
    bool Asked { get { return face.Children.Count > 0 && face.Children[0] is StackPanel && "ask".Equals(((StackPanel)face.Children[0]).Tag); } }

    void Show()
    {
        if (Asked && askedOver == Look.Private("weather")) return;   // when a place was chosen in another weather widget, the field has done its work
        try
        {
            var now = (Map)last["current"]; var days = (Map)last["daily"];
            int code = Convert.ToInt32(now["weather_code"]);
            bool night = Convert.ToInt32(now["is_day"]) == 0, tall = Spot.H > 1, wide = Spot.W > 2;
            object[] codes = (object[])days["weather_code"], highs = (object[])days["temperature_2m_max"], lows = (object[])days["temperature_2m_min"], dates = (object[])days["time"];
            face.Children.Clear();
            double size = tall ? 60 : 46;
            var sign = new Sign { Width = tall ? 84 : 64, Height = tall ? 84 : 64, Code = code, Night = night };
            List<Hour> hours = Hours(last);
            object clock;
            DateTime at = now.TryGetValue("time", out clock) ? DateTime.Parse((string)clock, CultureInfo.InvariantCulture) : DateTime.Now;
            string soon = Soon(code, at, hours);
            TextBlock heat = Ui.Bold(Degrees(now["temperature_2m"]), size), about = Ui.Text(Name(code), 17, null), where = Ui.Text(lastFor.Split('|')[0], 15, Ui.Soft), next = Ui.Text(soon, 15, null);
            // In a low one there is room for two lines, and what is coming says more than where it is.
            var words = soon == "" ? wide || !tall ? Column(about, where) : Column() : !tall ? Column(about, next) : wide ? Column(about, next, where) : Column();
            words.Margin = new Thickness(18, 0, 0, 0); words.MaxWidth = Math.Max(0, Wide - sign.Width - 150);
            var top = Row(sign, At(heat, 12, 0, 0, 0), words);
            heat.VerticalAlignment = VerticalAlignment.Center;
            top.VerticalAlignment = tall ? VerticalAlignment.Top : VerticalAlignment.Center;
            top.Background = Brushes.Transparent; top.Cursor = Cursors.Hand;
            HomeWindowTip(top);
            top.MouseLeftButtonUp += delegate { Ask(); };
            face.Children.Add(top);
            if (!tall) return;
            int count = Math.Min(codes.Length - 1, Math.Max(2, (int)(Wide / 92)));
            // Every second hour, as the weather seldom turns twice in between.
            List<Hour> coming = hours.Where(h => h.At > at).Where((h, i) => i % 2 == 0).Take(count).ToList();
            bool both = Spot.H > 2 && coming.Count > 0, byHour = !both && coming.Count > 0 && Look.Private("weatherRow") == "hours";
            Func<UniformGrid> line = () => new UniformGrid { Rows = 1, Columns = count, Background = Brushes.Transparent };
            Action<UniformGrid, FrameworkElement[]> put = (into, parts) =>
            {
                foreach (FrameworkElement e in parts) e.HorizontalAlignment = HorizontalAlignment.Center;
                parts[1].Margin = new Thickness(0, 4, 0, 4);
                into.Children.Add(Column(parts));
            };
            UniformGrid next24 = line(), nextDays = line();
            foreach (Hour h in coming) put(next24, new FrameworkElement[] { Ui.Text(Look.Time(h.At), 15, Ui.Soft), new Sign { Width = 44, Height = 44, Code = h.Code, Night = h.Night }, Ui.Bold(Degrees(h.Heat), 18) });
            for (int i = 1; i <= count; i++)
            {
                DateTime day = DateTime.Parse((string)dates[i], CultureInfo.InvariantCulture);
                put(nextDays, new FrameworkElement[] { Ui.Text(day.ToString("ddd"), 15, Ui.Soft), new Sign { Width = 44, Height = 44, Code = Convert.ToInt32(codes[i]) }, Ui.Bold(Degrees(highs[i]), 18), Ui.Text(Degrees(lows[i]), 15, Ui.Soft) });
            }
            if (both) { face.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Children = { At(next24, 0, 0, 0, 16), nextDays } }); return; }
            // With room for one row, a press changes between the hours and the days.
            var turn = new PressBox { VerticalAlignment = VerticalAlignment.Bottom, Background = Brushes.Transparent, Child = byHour ? next24 : nextDays };
            if (coming.Count > 0)
            {
                turn.Cursor = Cursors.Hand;
                HomeWindow.Click(turn, byHour ? "Show the next days" : "Show the next hours", delegate { Look.SetPrivate("weatherRow", byHour ? "days" : "hours"); Show(); });
            }
            face.Children.Add(turn);
        }
        catch (Exception) { Wait(); problem.Text = "No weather now. Trying again later."; }   // an answer of another kind than expected
    }
    static void HomeWindowTip(FrameworkElement e) { e.ToolTip = "Weather from open-meteo.com. Click to choose another place."; }

    void Ask()
    {
        if (Asked) return;
        askedOver = Look.Private("weather");
        face.Children.Clear();
        TextBox box = Fields.Text("Your town or city");
        TextBlock note = Ui.Text("Press Enter to find it. The name is sent to open-meteo.com.", 15, Ui.Soft);
        note.TextWrapping = TextWrapping.Wrap; note.Margin = new Thickness(0, 8, 0, 0);
        box.KeyDown += async delegate(object s, KeyEventArgs e)
        {
            if (e.Key != Key.Enter && e.Key != Key.Escape) return;   // a key that is handled here never becomes a letter
            e.Handled = true;
            if (e.Key == Key.Escape && Look.Private("weather") != "") { face.Children.Clear(); if (last == null) Wait(); else Show(); return; }
            string name = box.Text.Trim();
            if (e.Key != Key.Enter || name == "") return;
            note.Text = "Looking for it";
            try
            {
                Map got = await Get("https://geocoding-api.open-meteo.com/v1/search?count=1&language=en&name=" + Uri.EscapeDataString(name));
                object list;
                if (!got.TryGetValue("results", out list) || ((object[])list).Length == 0) { note.Text = "No place with that name."; return; }
                var first = (Map)((object[])list)[0];
                Look.SetPrivate("weather", (string)first["name"] + "|" + Convert.ToString(first["latitude"], CultureInfo.InvariantCulture) + "|" + Convert.ToString(first["longitude"], CultureInfo.InvariantCulture));
                last = null;
                Wait();
                Read(Look.Private("weather"));
            }
            catch (Exception) { note.Text = "No answer. Is the PC online?"; }
        };
        // The sign stands over it where there is room, and beside it in a low one that is wide enough.
        bool tall = High > 220, beside = !tall && Wide > 400;
        StackPanel all = Column(Fields.Frame(box), note);
        if (tall)
        {
            TextBlock name = Ui.Bold("Weather", 21); name.HorizontalAlignment = HorizontalAlignment.Center; name.Margin = new Thickness(0, 6, 0, 14);
            all.Children.Insert(0, name); all.Children.Insert(0, new Sign { Width = 84, Height = 84, Code = 2 });
            note.TextAlignment = TextAlignment.Center;
        }
        all.Width = Math.Min(420, beside ? Wide - 82 : Wide);
        if (beside) all = Row(new Sign { Width = 64, Height = 64, Code = 2, VerticalAlignment = VerticalAlignment.Center }, At(all, 18, 0, 0, 0));
        all.HorizontalAlignment = HorizontalAlignment.Center; all.VerticalAlignment = VerticalAlignment.Center;
        all.Tag = "ask";
        face.Children.Add(all);
    }
}

// Text fields in the look of the rest.
static class Fields
{
    public static TextBox Text(string name)
    {
        var box = new TextBox { FontSize = 18, Foreground = Ui.Fore, CaretBrush = Ui.Fore, Background = Brushes.Transparent, BorderThickness = new Thickness(0), VerticalContentAlignment = VerticalAlignment.Center, Tag = name };
        System.Windows.Automation.AutomationProperties.SetName(box, name);
        return box;
    }
    public static Border Frame(TextBox box)
    {
        var hint = new TextBlock { Text = (string)box.Tag, FontSize = box.FontSize, Foreground = Ui.Soft, VerticalAlignment = box.AcceptsReturn ? VerticalAlignment.Top : VerticalAlignment.Center, Margin = new Thickness(3, box.AcceptsReturn ? 1 : 0, 0, 0), IsHitTestVisible = false };
        Action show = delegate { hint.Visibility = box.Text == "" ? Visibility.Visible : Visibility.Collapsed; };
        box.TextChanged += delegate { show(); };
        show();
        var both = new Grid();
        both.Children.Add(hint); both.Children.Add(box);
        var frame = new Border { MinHeight = 46, Padding = new Thickness(14, 4, 14, 4), Background = Ui.Groove, BorderBrush = Ui.Edge, BorderThickness = new Thickness(1), Cursor = Cursors.IBeam, Child = both };
        frame.MouseLeftButtonDown += delegate { Window.GetWindow(box).Activate(); box.Focus(); };
        box.GotKeyboardFocus += delegate { frame.BorderBrush = Ui.Fore; };
        box.LostKeyboardFocus += delegate { frame.BorderBrush = Ui.Edge; };
        return Ui.Round(frame, 14);
    }
}

// ---- Music and lights ----

class MusicWidget : Widget
{
    readonly TextBlock song = Ui.Bold("", 34), artist = Ui.Text("", 20, null), play = new TextBlock();
    readonly TextBlock none = Ui.Glyph("", 60);
    readonly Border glow = new Border { Opacity = 0.4 }, art = new Border();
    Level volume;
    protected override double Padding { get { return 0; } }
    public override int Every { get { return 1; } }

    protected override UIElement Build()
    {
        bool tall = Spot.H > 1, small = Spot.W < 5;
        double edge = tall ? 36 : 22, side = tall ? small ? 110 : 230 : 115, words = Wide - 2 * edge - side - (tall ? 34 : 24);
        Music music = Home.Music;
        art.Width = art.Height = side; art.Child = none; none.Opacity = 0.5;
        Ui.Round(art, 22); Ui.Round(glow, 31);
        song.FontSize = tall ? small ? 24 : 34 : 22; artist.FontSize = tall && !small ? 20 : 16; artist.Opacity = 0.8;
        song.MaxWidth = artist.MaxWidth = Math.Max(60, words);
        song.HorizontalAlignment = artist.HorizontalAlignment = HorizontalAlignment.Left;
        double key = tall ? 60 : 42;
        var keys = Row(Button("", "Previous track", key, delegate { Send(-1); }), HomeWindow.Click(HomeWindow.RoundButton(play, key), "Play or pause", delegate { Send(0); }), Button("", "Next track", key, delegate { Send(1); }));
        FrameworkElement body;
        if (tall)
        {
            volume = new Level((small ? Wide - 2 * edge : words) - 42, delegate(double v) { MediaVolume.Set((float)v); });
            TextBlock sign = Ui.Glyph("", 22);
            StackPanel loud = Row(At(sign, 0, 0, 20, 0), volume);
            keys.Margin = new Thickness(-8, small ? 14 : 18, 0, 12);
            if (small) body = Column(Row(art, At(Column(song, artist), 20, 0, 0, 0)), keys, loud);
            else body = Row(art, At(Column(song, artist, keys, loud), 34, 0, 0, 0));
        }
        else
        {
            keys.Margin = new Thickness(-8, 8, 0, 0);
            body = Row(art, At(Column(song, artist, keys), 24, 0, 0, 0));
        }
        body.Margin = new Thickness(edge, 0, edge, 0); body.VerticalAlignment = VerticalAlignment.Center;
        music.Changed += Show; OnLeave(delegate { music.Changed -= Show; });
        Show();
        var layers = new Grid();
        layers.Children.Add(glow); layers.Children.Add(body);
        return layers;
    }

    async void Send(int what) { try { await Home.Music.Send(what); } catch (Exception) { } }   // the player closed

    void Show()
    {
        Music m = Home.Music;
        bool any = m.Title != "";
        song.Text = any ? m.Title : "Nothing playing"; artist.Text = any ? m.Artist : "Start something in a music app or a browser";
        play.Text = m.Playing ? "" : "";
        none.Visibility = m.Art == null ? Visibility.Visible : Visibility.Collapsed;
        art.Background = m.Art == null ? (Brush)Ui.Fill(22) : Ui.Picture(m.Art);
        BitmapSource soft = Pictures.Soft(m.Art, 6, 6);
        glow.Background = soft == null ? null : Ui.Spread(soft);
    }

    public override void Recolour() { if (volume != null) volume.Colour(); }

    public override void Tick()
    {
        if (volume == null || volume.Dragging || PlayerVolume.Busy) return;
        float media = MediaVolume.Get();
        if (Home.Lights.Installed && DateTime.Now.Second % 3 == 0) PlayerVolume.Read(MediaVolume.Playing);
        volume.Value = media;
        volume.IsEnabled = media >= 0; volume.Opacity = media >= 0 ? 1 : 0.35;   // nothing open to turn up or down
    }
}

class LightsWidget : Widget
{
    static readonly string[] Palette = { "#ff9d4d", "#ffffff", "#ff3b30", "#ff3ba7", "#a64dff", "#2f6bff", "#1fd6ff", "#2fe06a" };
    static readonly string[] Names = { "Warm", "White", "Red", "Pink", "Purple", "Blue", "Cyan", "Green" };
    readonly List<Border> dots = new List<Border>();
    readonly TextBlock note = Ui.Text("", 17, null);
    Border power, match;
    StackPanel dim, colors;
    Level brightness;
    protected override double Padding { get { return Spot.H > 1 ? 26 : 22; } }

    protected override UIElement Build()
    {
        Lights lights = Home.Lights;
        bool tall = Spot.H > 1;
        double edge = tall ? 10 : 0, inner = Wide - 2 * edge;   // a low one begins and ends where the others with one row do
        power = Button("", "Lights on or off", 60, delegate { Change(lights.SetPower(!lights.Power)); });
        match = Button("", "Match lights to wallpaper", 60, delegate { Change(Home.SetMatch(!lights.Match)); });
        var controls = Row(power);
        controls.Children.Add(match); controls.Children.Add(Button("", "Next wallpaper", 60, Home.NextWallpaper));
        controls.Children.Add(Button("", "Menu", 60, delegate { Home.OpenMenu(); }));
        note.Opacity = 0.8; note.VerticalAlignment = VerticalAlignment.Center; note.Margin = new Thickness(14, 0, 0, 0); note.MaxWidth = Math.Max(60, Wide - 76 * controls.Children.Count - 20);
        note.MouseLeftButtonUp += delegate { if (Home.Lights.Online) return; try { Lights.OpenApp(); note.Text = "Starting"; } catch (Exception e) { note.Text = e.Message; } };
        controls.Children.Add(note);
        controls.Margin = new Thickness(-8, 0, 0, 0);
        brightness = new Level(Math.Min(560, inner - 42), delegate(double v) { Change(lights.SetBrightness((int)Math.Round(Math.Max(1, v * 100)))); });
        dim = Row(At(Ui.Glyph("", 22), 0, 0, 18, 0), brightness);
        lights.Changed += Show; OnLeave(delegate { lights.Changed -= Show; });
        StackPanel all;
        if (tall)
        {
            colors = Row();
            colors.Margin = new Thickness(-7, 28, 0, 22);
            int count = Math.Min(Palette.Length, (int)((Wide + 14) / 77));
            for (int i = 0; i < count; i++)
            {
                string hex = Palette[i];
                var dot = new PressBox { Width = 56, Height = 56, CornerRadius = new CornerRadius(28), Margin = new Thickness(7, 0, 14, 0), Cursor = Cursors.Hand, Tag = hex, BorderThickness = new Thickness(4), Background = Ui.Solid(Look.Parse(hex)) };
                HomeWindow.Click(dot, Names[i], delegate { Change(lights.Pick(hex)); });
                dots.Add(dot); colors.Children.Add(dot);
            }
            all = Column(controls, colors, dim);
        }
        else all = Column(controls, At(dim, 0, 10, 0, 0));
        all.Margin = new Thickness(edge, 0, edge, 0);
        Show();
        return all;
    }

    async void Change(Task change) { try { await change; note.Text = ""; } catch (Exception e) { note.Text = e.Message; } }

    public override void Recolour() { brightness.Colour(); }

    void Show()
    {
        Lights l = Home.Lights;
        Lit(power, l.Online && l.Power); Lit(match, l.Online && l.Match);
        // Without it nothing here works, so the text is what helps.
        note.Text = !l.Online ? "Start KB.Setup" : l.Match ? "Following the wallpaper" : "";
        note.TextDecorations = l.Online ? null : TextDecorations.Underline;
        note.Cursor = l.Online ? null : Cursors.Hand;
        note.ToolTip = l.Online ? null : "The lights need KB.Setup, and it is not running";
        foreach (FrameworkElement part in new FrameworkElement[] { power, match, dim, colors }) if (part != null) { part.Opacity = l.Online ? 1 : 0.35; part.IsHitTestVisible = l.Online; }
        foreach (Border dot in dots)
            dot.BorderBrush = l.Online && !l.Match && string.Equals((string)dot.Tag, l.Color, StringComparison.OrdinalIgnoreCase) ? (Brush)Ui.Fore : Brushes.Transparent;
        if (!brightness.Dragging) brightness.Value = l.Online ? l.Brightness / 100.0 : 0;
    }
}

// ---- Notifications, games and apps ----

class NoticesWidget : Widget
{
    protected override bool Bare { get { return true; } }
    protected override UIElement Build()
    {
        // In the window from the bar all of them, from the top. Elsewhere as many as there is room for, at the bottom.
        var list = new NoticeList(Home.Notices, Panel ? int.MaxValue : (int)((High + 9) / 75), Panel) { VerticalAlignment = Panel ? VerticalAlignment.Top : VerticalAlignment.Bottom };
        OnLeave(list.Stop);
        if (!Panel) return list;
        var scroll = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false };
        Ui.Fade(scroll);
        return scroll;
    }
}

class GamesWidget : Widget
{
    readonly StackPanel row = new StackPanel { Orientation = Orientation.Horizontal };
    string shown;
    public override int Every { get { return 5; } }
    protected override double Padding { get { return 18; } }
    protected override UIElement Build() { row.HorizontalAlignment = HorizontalAlignment.Center; return row; }

    public override void Tick()
    {
        double tall = High, wide = Spot.H > 1 ? tall / 1.5 : tall;
        int count = Math.Max(1, (int)((Wide + 14) / (wide + 14)));
        List<Item> games = Home.RecentGames.Take(count).ToList();
        string now = string.Join("|", games.Select(g => g.Label));
        if (now == shown) return;
        shown = now;
        row.Children.Clear();
        if (games.Count == 0) row.Children.Add(Nothing("Games you play show up here"));
        foreach (Item one in games)
        {
            Item game = one;
            ImageSource cover = game.CoverFile == null ? null : Pictures.Load(game.CoverFile, (int)(wide * 1.5));
            var face = new PressBox { Width = wide, Height = tall, Margin = new Thickness(row.Children.Count == 0 ? 0 : 14, 0, 0, 0), Background = cover != null ? (Brush)Ui.Picture(cover) : Ui.Tile(game.Tint), Cursor = Cursors.Hand };
            if (cover == null)
            {
                // Without a cover nothing else tells which one it is.
                TextBlock name = Ui.Bold(game.Label, tall > 200 ? 18 : 14);
                name.Foreground = Brushes.White; name.TextAlignment = TextAlignment.Center; name.VerticalAlignment = VerticalAlignment.Bottom; name.Margin = new Thickness(10, 0, 10, tall > 200 ? 18 : 8);
                var both = new Grid(); both.Children.Add(name);
                if (game.Image != null) { double size = wide * (tall > 200 ? 0.55 : 0.46); both.Children.Add(new Image { Source = game.Image, Width = size, Height = size, Margin = new Thickness(0, 0, 0, tall > 200 ? 0 : 20) }); }
                face.Child = both;
            }
            row.Children.Add(HomeWindow.Click(Ui.Round(face, 18), "Play " + game.Label, delegate { Home.OpenGame(game); }));
        }
    }
}

class AppsWidget : Widget
{
    readonly WrapPanel row = new WrapPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
    string shown;
    public override int Every { get { return 5; } }
    protected override double Padding { get { return 20; } }
    protected override UIElement Build() { return row; }

    public override void Tick()
    {
        double size = Spot.H > 1 ? 92 : 84;
        int count = Math.Max(1, (int)(Wide / (size + 12))) * Math.Max(1, (int)(High / (size + 12)));
        List<Item> apps = Home.AppItems.Take(count).ToList();
        string now = string.Join("|", apps.Select(a => a.Label));
        if (now == shown) return;
        shown = now;
        row.Children.Clear();
        foreach (Item one in apps)
        {
            Item app = one;
            var face = new PressBox { Width = size, Height = size, Margin = new Thickness(6), Background = Ui.Tile(app.Tint), Cursor = Cursors.Hand };
            System.Windows.Documents.TextElement.SetForeground(face, Brushes.White);
            face.Child = app.Image != null ? (UIElement)new Image { Source = app.Image, Width = size * 0.56, Height = size * 0.56 } : new TextBlock { Text = app.Label.Substring(0, 1), FontSize = 30, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(HomeWindow.Click(Ui.Round(face, 22), app.Label, delegate { Home.OpenApp(app); }));
        }
    }
}

// Chooses what a monitor shows: the PC, or the other device that is connected to it.
class Ps5Widget : Widget
{
    readonly Border[] parts = new Border[2];
    protected override bool Bare { get { return true; } }

    protected override UIElement Build()
    {
        var both = new Grid();
        for (int i = 0; i < 2; i++)
        {
            string name = i == 0 ? "PC" : Home.Ps5.Kind;
            TextBlock text = Ui.Bold(name, 24);
            text.TextTrimming = TextTrimming.CharacterEllipsis;
            text.HorizontalAlignment = HorizontalAlignment.Center; text.VerticalAlignment = VerticalAlignment.Center;
            parts[i] = Ui.Round(new PressBox { Cursor = Cursors.Hand, Child = text }, 22);
            HomeWindow.Click(parts[i], "Monitor: " + name, i == 0 ? new Action(Home.ShowPc) : Home.SwitchMonitor);
            both.ColumnDefinitions.Add(new ColumnDefinition());
            Grid.SetColumn(parts[i], i);
            both.Children.Add(parts[i]);
        }
        Home.Ps5.Changed += Show; OnLeave(delegate { Home.Ps5.Changed -= Show; });
        Show();
        var frame = Ui.Round(new Border { Height = 78, Padding = new Thickness(6), Background = Ui.Card, BorderBrush = Ui.Edge, BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Top, Child = both }, 28);
        // The monitor's own button can change the input too, so ask it again when the mouse gets here.
        frame.MouseEnter += async delegate { try { await Home.Ps5.Refresh(); } catch (Exception) { } };
        return frame;
    }

    void Show()
    {
        for (int i = 0; i < 2; i++)
        {
            bool on = Home.Ps5.OnScreen == (i == 1);
            string name = i == 0 ? "PC" : Home.Ps5.Kind;
            var text = (TextBlock)parts[i].Child;
            text.Text = name; text.FontSize = name.Length > 6 ? 18 : 24;
            System.Windows.Automation.AutomationProperties.SetName(parts[i], "Monitor: " + name);
            parts[i].Background = on ? (Brush)Ui.Fore : Ui.Fill(1);
            text.Foreground = on ? Ui.Ink : Ui.Soft;
        }
    }
}

// ---- The PC ----

class LoadWidget : Widget
{
    static readonly string[] Names = { "Processor", "Graphics", "Memory" };
    readonly int what;
    Dial dial;
    readonly TextBlock about = Ui.Text("", 19, null);
    public LoadWidget(int which) { what = which; }
    protected override double Padding { get { return 0; } }
    public override int Every { get { return 2; } }

    protected override UIElement Build()
    {
        bool tall = Spot.H > 1, narrow = Spot.W < 3;
        dial = new Dial(tall ? Math.Min(190, Wide - 60) : 104);
        about.Opacity = 0.8; about.Margin = new Thickness(0, 2, 0, 0);
        TextBlock name = Ui.Bold(Names[what], narrow && !tall ? 18 : 24);
        if (narrow) about.FontSize = 15;
        StackPanel words = Column(name, about), all;
        if (tall) { name.HorizontalAlignment = about.HorizontalAlignment = HorizontalAlignment.Center; all = Column(dial, At(words, 0, 14, 0, 0)); all.HorizontalAlignment = HorizontalAlignment.Center; }
        else { words.MaxWidth = Math.Max(40, Wide - 104 - (narrow ? 40 : 76)); all = Row(dial, At(words, narrow ? 14 : 28, 0, 0, 0)); all.VerticalAlignment = VerticalAlignment.Center; all.Margin = new Thickness(narrow ? 18 : 30, 0, 0, 0); }
        return all;
    }

    public override void Recolour() { dial.InvalidateVisual(); }

    public override void Tick()
    {
        Load now = Load.Read();
        double v = what == 0 ? now.Cpu : what == 1 ? now.Gpu : now.Memory;
        dial.Value = v / 100;
        about.Text = v < 0 ? "Measuring" : v < 10 ? "Resting" : v < 70 ? "Working" : "Working hard";
        if (what == 1 && now.GpuHeat > 0) about.Text += ", " + now.GpuHeat + " °C";
        if (what == 2 && now.TotalGb > 0) about.Text = Spot.W < 3 ? (now.TotalGb * now.Memory / 100).ToString("0.0") + " GB" : (now.TotalGb * now.Memory / 100).ToString("0.0") + " of " + now.TotalGb.ToString("0.0") + " GB";
    }
}

class StorageWidget : Widget
{
    readonly StackPanel list = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
    string shown;
    public override int Every { get { return 30; } }
    protected override UIElement Build() { return list; }
    public override void Recolour() { shown = null; if (Ui.Still || list.IsLoaded) Tick(); }

    // More than nine tenths, as on KB.Setup's page about storage.
    public static bool Tight(long free, long whole) { return whole > 0 && free < whole / 10.0; }

    // KB.Setup finds what can go. Without it, Windows' own page about storage does some of that.
    void Tidy()
    {
        try { if (Home != null && Home.Lights.Installed) Lights.OpenApp("storage"); else Ui.Start("ms-settings:storagesense"); }
        catch (Exception e) { if (Home != null) Home.Say(e.Message); }
    }

    static string Size(double bytes) { double gb = bytes / 1073741824; return gb >= 1000 ? (gb / 1024).ToString("0.0") + " TB" : Math.Round(gb) + " GB"; }

    public override void Tick()
    {
        var drives = new List<DriveInfo>();
        foreach (DriveInfo d in DriveInfo.GetDrives()) if (d.DriveType == DriveType.Fixed && d.IsReady) drives.Add(d);
        int count = Math.Max(1, (int)(High / 52));
        string now = string.Join("|", drives.Select(d => d.Name + Size(d.AvailableFreeSpace)));
        if (now == shown) return;
        shown = now;
        list.Children.Clear();
        foreach (DriveInfo d in drives.Take(count))
        {
            long left = d.AvailableFreeSpace;
            bool tight = Tight(left, d.TotalSize);
            var line = new DockPanel();
            TextBlock free = Ui.Text((tight ? "Only " : "") + Size(left) + " free", 16, tight ? Ui.Solid(Ui.Alarm) : Ui.Soft);
            DockPanel.SetDock(free, Dock.Right);
            line.Children.Add(free); line.Children.Add(Ui.Bold("Drive " + d.Name.Substring(0, 1), 17));
            var bar = new Level(Wide, null) { Height = 20, Alarm = tight };
            bar.Value = 1 - left / (double)d.TotalSize;
            var both = new StackPanel();
            both.Children.Add(line); both.Children.Add(bar);
            var one = new PressBox { Margin = new Thickness(0, list.Children.Count == 0 ? 0 : 8, 0, 0), Background = Brushes.Transparent, Cursor = Cursors.Hand, Child = both };
            list.Children.Add(HomeWindow.Click(one, "Drive " + d.Name.Substring(0, 1) + ", " + free.Text + ". Make room", Tidy));
        }
    }
}

class NetworkWidget : Widget
{
    readonly TextBlock down = Ui.Bold("", 26), up = Ui.Bold("", 26);
    List<NetworkInterface> cards;
    DateTime listed, at;
    long lastDown, lastUp;
    public override int Every { get { return 2; } }

    protected override UIElement Build()
    {
        bool narrow = Spot.W < 3;
        if (narrow) down.FontSize = up.FontSize = 20;
        Func<string, TextBlock, string, UIElement> one = (glyph, value, name) => Row(At(Ui.Glyph(glyph, narrow ? 16 : 20), 0, 0, 12, 0), Column(value, Ui.Text(name, 15, Ui.Soft)));
        var both = new Grid { VerticalAlignment = VerticalAlignment.Center };
        if (narrow) return Column(one("", down, "Down"), one("", up, "Up"));
        both.ColumnDefinitions.Add(new ColumnDefinition()); both.ColumnDefinitions.Add(new ColumnDefinition());
        UIElement b = one("", up, "Up");
        Grid.SetColumn(b, 1);
        both.Children.Add(one("", down, "Down")); both.Children.Add(b);
        return both;
    }

    public static string Speed(double bytesPerSecond)
    {
        double bits = bytesPerSecond * 8;
        return bits < 1e5 ? "0 Mb/s" : bits < 1e7 ? (bits / 1e6).ToString("0.0") + " Mb/s" : bits < 1e9 ? Math.Round(bits / 1e6) + " Mb/s" : (bits / 1e9).ToString("0.0") + " Gb/s";
    }

    public override void Tick()
    {
        try
        {
            if (cards == null || (DateTime.UtcNow - listed).TotalMinutes > 1)
            {
                // Only real ones: a VPN or a virtual switch would count everything twice.
                cards = NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && (n.NetworkInterfaceType == NetworkInterfaceType.Ethernet || n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 || n.NetworkInterfaceType == NetworkInterfaceType.Wwanpp || n.NetworkInterfaceType == NetworkInterfaceType.Wwanpp2) && n.GetIPProperties().GatewayAddresses.Count > 0).ToList();
                listed = DateTime.UtcNow; at = DateTime.MinValue;
            }
            long d = 0, u = 0;
            foreach (NetworkInterface n in cards) { IPv4InterfaceStatistics s = n.GetIPv4Statistics(); d += s.BytesReceived; u += s.BytesSent; }
            double seconds = (DateTime.UtcNow - at).TotalSeconds;
            if (at != DateTime.MinValue && d >= lastDown && u >= lastUp && seconds > 0.2) { down.Text = Speed((d - lastDown) / seconds); up.Text = Speed((u - lastUp) / seconds); }
            else if (down.Text == "") down.Text = up.Text = "0 Mb/s";
            lastDown = d; lastUp = u; at = DateTime.UtcNow;
            if (cards.Count == 0) down.Text = up.Text = "Offline";
        }
        catch (NetworkInformationException) { cards = null; }   // the network is changing
    }
}

static class Batteries
{
    static System.Windows.Forms.PowerStatus Now { get { return System.Windows.Forms.SystemInformation.PowerStatus; } }
    public static bool Any { get { var s = Now.BatteryChargeStatus; return (s & System.Windows.Forms.BatteryChargeStatus.NoSystemBattery) == 0 && s != System.Windows.Forms.BatteryChargeStatus.Unknown; } }
    public static int Level { get { return (int)Math.Round(Math.Min(1, Now.BatteryLifePercent) * 100); } }
    public static bool Charging { get { return Now.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Online; } }
}

class BatteryWidget : Widget
{
    readonly StackPanel list = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
    public override int Every { get { return 10; } }
    protected override UIElement Build() { return list; }

    public override void Tick()
    {
        list.Children.Clear();
        if (Batteries.Any) Add("This PC", Batteries.Level, Batteries.Charging);
        if (Home.Pad.Battery >= 0) Add("Controller", Home.Pad.Battery, Home.Pad.Charging);
        if (list.Children.Count == 0) list.Children.Add(Nothing("No controller connected"));
    }
    void Add(string name, int percent, bool charging)
    {
        var line = new DockPanel { Margin = new Thickness(0, list.Children.Count == 0 ? 0 : 8, 0, 0) };
        TextBlock value = Ui.Text(percent + " %" + (charging ? ", charging" : percent <= 15 ? ", charge soon" : ""), 16, Ui.Soft);
        DockPanel.SetDock(value, Dock.Right);
        line.Children.Add(value); line.Children.Add(Ui.Bold(name, 17));
        var bar = new Level(Wide, null) { Height = 20 };
        bar.Value = percent / 100.0;
        list.Children.Add(line); list.Children.Add(bar);
    }
}

// ---- Own things ----

class NotesWidget : Widget
{
    TextBox box;
    DispatcherTimer pause;

    protected override double Padding { get { return 20; } }
    public override int Every { get { return 2; } }
    // The same note can stand on several screens: what was written on another one is shown here too.
    public override void Tick()
    {
        string saved = Look.Private("notes");
        if (pause.IsEnabled || box.IsKeyboardFocusWithin || box.Text == saved) return;
        box.Text = saved;
        pause.Stop();
    }
    protected override UIElement Build()
    {
        box = Fields.Text("Write something to remember");
        box.AcceptsReturn = true; box.TextWrapping = TextWrapping.Wrap; box.VerticalContentAlignment = VerticalAlignment.Top; box.VerticalScrollBarVisibility = ScrollBarVisibility.Hidden;
        Ui.Fade(box, 14);   // less than one line, so that the line being written can be read
        box.Text = Look.Private("notes");
        box.PreviewMouseLeftButtonDown += (s, e) =>
        {
            Point p = e.GetPosition(box);
            int i = box.GetCharacterIndexFromPoint(p, false);
            if (!Tickable(box.Text, i) || !Around(i).Contains(p)) return;
            Swap(i); e.Handled = true;
        };
        box.PreviewMouseMove += (s, e) =>
        {
            Point p = e.GetPosition(box);
            int i = box.GetCharacterIndexFromPoint(p, false);
            box.Cursor = Tickable(box.Text, i) && Around(i).Contains(p) ? Cursors.Hand : null;
        };
        box.PreviewKeyDown += (s, e) =>
        {
            if (e.Key != Key.Enter || box.SelectionLength > 0) return;
            if (Keyboard.Modifiers == ModifierKeys.Control) { ToTick(); e.Handled = true; return; }
            if (Keyboard.Modifiers != ModifierKeys.None) return;
            // The next line gets a box too. Enter on one with nothing in it ends the list.
            int from = Start(box.Text, box.CaretIndex);
            if (!Tickable(box.Text, from) || box.CaretIndex < from + 2) return;
            if (Line(box.Text, from).Length <= 2) { box.Select(from, Line(box.Text, from).Length); box.SelectedText = ""; }
            else { box.SelectedText = "\n" + Open + " "; box.CaretIndex += box.SelectionLength; box.SelectionLength = 0; }
            e.Handled = true;
        };
        // Saved when the typing pauses.
        pause = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        // Only when something was typed here since the last time: otherwise an old text would replace a newer one.
        Action save = delegate { if (!pause.IsEnabled) return; pause.Stop(); if (box.Text != Look.Private("notes")) Look.SetPrivate("notes", box.Text); };
        pause.Tick += delegate { save(); };
        box.TextChanged += delegate { pause.Stop(); pause.Start(); };
        OnLeave(save);
        box.Tag = "";   // the hint stands in the middle instead
        Border frame = Fields.Frame(box);
        frame.Background = null; frame.BorderThickness = new Thickness(0); frame.Padding = new Thickness(4);
        TextBlock sign = Ui.Glyph("\uE73A", 18); sign.Foreground = Ui.Soft;
        var add = new PressBox { Width = 34, Height = 34, CornerRadius = new CornerRadius(10), Background = Brushes.Transparent, Cursor = Cursors.Hand, Child = sign, VerticalAlignment = VerticalAlignment.Top };
        sign.HorizontalAlignment = HorizontalAlignment.Center; sign.VerticalAlignment = VerticalAlignment.Center;
        HomeWindow.Click(add, "A line to tick off (Ctrl+Enter)", delegate { ToTick(); Window.GetWindow(box).Activate(); box.Focus(); });
        var all = new DockPanel();
        DockPanel.SetDock(add, Dock.Right);
        all.Children.Add(add); all.Children.Add(frame);
        FrameworkElement nothing = Nothing("Write something to remember", 38);
        nothing.IsHitTestVisible = false;
        Action show = delegate { nothing.Visibility = box.Text == "" && !box.IsKeyboardFocusWithin ? Visibility.Visible : Visibility.Collapsed; };
        box.TextChanged += delegate { show(); }; box.IsKeyboardFocusWithinChanged += delegate { show(); };
        show();
        var layers = new Grid();
        layers.Children.Add(all); layers.Children.Add(nothing);
        return layers;
    }

    // ---- Lines to tick off. They are signs in the text itself, so the note stays a text that can be copied anywhere. ----

    const char Open = '\u2610', Closed = '\u2611';

    static bool Tickable(string text, int i) { return i >= 0 && i < text.Length && (text[i] == Open || text[i] == Closed) && Start(text, i) == i; }
    // Where the line begins that a place in the text is on, and what stands on it.
    static int Start(string text, int i) { return i <= 0 ? 0 : text.LastIndexOf('\n', Math.Min(i, text.Length) - 1) + 1; }
    static string Line(string text, int from) { int end = text.IndexOfAny(new[] { '\r', '\n' }, from); return end < 0 ? text.Substring(from) : text.Substring(from, end - from); }

    Rect Around(int i)
    {
        Rect from = box.GetRectFromCharacterIndex(i), to = box.GetRectFromCharacterIndex(i, true);
        return from.IsEmpty || to.IsEmpty ? Rect.Empty : new Rect(from.X - 2, from.Y, Math.Max(0, to.X - from.X) + 4, from.Height);
    }

    // Through the selection, so that Ctrl+Z in the note takes it back.
    void Put(int at, int length, string text)
    {
        int caret = box.CaretIndex;
        box.Select(at, length); box.SelectedText = text;
        box.Select(Math.Max(0, Math.Min(box.Text.Length, caret >= at + length ? caret + text.Length - length : caret)), 0);
    }
    void Swap(int i) { Put(i, 1, (box.Text[i] == Open ? Closed : Open).ToString()); }

    // Gives the line a box. One that has it is ticked off, or not any more.
    void ToTick()
    {
        int from = Start(box.Text, box.CaretIndex);
        if (Tickable(box.Text, from)) Swap(from); else Put(from, 0, Open + " ");
    }
}

class PhotosWidget : Widget
{
    readonly Border face = new Border();
    static readonly Random dice = new Random();
    string[] files; string filesOf;   // the photos in the folder, and which folder that is
    protected override double Padding { get { return 0; } }
    public override int Every { get { return 60; } }
    int turn;

    protected override UIElement Build()
    {
        Ui.Round(face, 31);
        face.Background = Ui.Fill(1); face.Cursor = Cursors.Hand;
        HomeWindow.Click(face, "Next photo", delegate { if (Look.Private("photos") == "") Choose(); else { turn = 0; Tick(); } });
        var menu = new ContextMenu();
        var choose = new MenuItem { Header = "Choose a folder with photos" };
        choose.Click += delegate { Choose(); };
        menu.Items.Add(choose);
        face.ContextMenu = menu;
        return face;
    }

    void Choose()
    {
        string chosen = Files.AskFolder(Home, "The folder with your photos", Look.Private("photos"));
        if (chosen != null) { Look.SetPrivate("photos", chosen); Tick(); }
    }

    // Null when it cannot be reached.
    static string[] In(string folder)
    {
        try { return Directory.GetFiles(folder).Where(f => new[] { ".jpg", ".jpeg", ".png", ".bmp" }.Contains(Path.GetExtension(f).ToLowerInvariant())).Take(5000).ToArray(); }
        catch (Exception) { return null; }   // on a drive that is away
    }

    // Any of them. One that is damaged is passed over.
    static BitmapSource Any(string[] all, int width)
    {
        List<string> left = all.ToList();
        for (int tries = 0; tries < 20 && left.Count > 0; tries++)
        {
            int one; lock (dice) one = dice.Next(left.Count);
            BitmapSource picture = Pictures.Load(left[one], width);
            if (picture != null) return picture;
            left.RemoveAt(one);
        }
        return null;
    }

    // A new one every five minutes.
    bool looking;
    public override async void Tick()
    {
        string folder = Look.Private("photos");
        if (folder != filesOf) files = null;   // another one was chosen, here or in another widget with photos
        if (turn++ % 5 != 0 && files != null) return;
        if (folder == "")
        {
            face.Child = Nothing("Press to choose the folder they are in", 20);
            return;
        }
        if (looking) return;
        looking = true;
        // Beside the window: a drive on the network that is off takes half a minute to say so, and a large photo a moment.
        string[] all = files; BitmapSource picture = null; int width = (int)(Wide * 1.5);
        Action read = delegate { all = all ?? In(folder); if (all != null) picture = Any(all, width); };
        if (Ui.Still) read(); else await Task.Run(read);
        looking = false;
        if (folder != Look.Private("photos")) { Tick(); return; }   // another one was chosen meanwhile
        files = picture == null ? null : all; filesOf = folder;   // without one it is looked for again in a minute: the drive may come back, or photos may be put there
        face.Child = picture != null ? null : Nothing(all == null ? "The folder with your photos cannot be reached" : all.Length == 0 ? "No photos in that folder" : "The photos in that folder cannot be read", 20);
        face.Background = picture == null ? (Brush)Ui.Fill(1) : Ui.Picture(picture);
    }
}

class QuickWidget : Widget
{
    protected override double Padding { get { return 16; } }
    protected override UIElement Build()
    {
        var all = new WrapPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        var keys = new List<Border>
        {
            Button("", "All apps", 64, delegate { Home.AppMenu.Open(); }),
            Button("", "Menu", 64, delegate { Home.OpenMenu(); }),
            Button("", "Take a screenshot", 64, delegate { Open("ms-screenclip:"); }),
            Button("", "Task Manager", 64, delegate { Open("taskmgr.exe"); }),
            Button("", "Lock the PC", 64, delegate { Native.LockWorkStation(); }),
            Button("", "Power", 64, delegate { Home.Menu.Open("Power"); })
        };
        int count = Math.Max(1, (int)(Wide / 80)) * Math.Max(1, (int)(High / 80));
        if (Spot.H > 1 && Wide >= 240 && Wide < 400) all.Width = 240;   // two rows of three
        foreach (Border b in keys.Take(count)) { b.Margin = new Thickness(8); all.Children.Add(b); }
        return all;
    }
    static void Open(string what) { try { Ui.Start(what); } catch (Exception) { } }
}
