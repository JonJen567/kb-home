using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

// Windows' own taskbar, on every screen. Hidden means invisible and not clickable; the window itself is left alone.
static class WindowsTaskbar
{
    const int Layered = 0x80000, ClickThrough = 0x20;
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetWindowLong(IntPtr h, int index);
    // The style of a window (-16) or the rest of it (-20). The highest bit stands for a popup, so it has to be cut to 32 bits and not converted.
    public static int StyleOf(IntPtr h, int index) { return Cut(GetWindowLong(h, index)); }
    public static int Cut(IntPtr style) { return unchecked((int)style.ToInt64()); }
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] public static extern IntPtr SetWindowLong(IntPtr h, int index, IntPtr value);
    [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h, int key, byte alpha, int flags);

    static IEnumerable<IntPtr> All()
    {
        IntPtr h = Native.FindWindow("Shell_TrayWnd", null);
        if (h != IntPtr.Zero) yield return h;
        for (h = IntPtr.Zero; (h = Native.FindWindowEx(IntPtr.Zero, h, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero; ) yield return h;
    }

    // Cheap to call often: it only acts on a taskbar that is not in the wanted state, such as a new one after Explorer restarts.
    // For a short look at it, peek leaves what the person had chosen for later.
    public static void Hide(bool hide, bool peek = false)
    {
        bool changed = false;
        foreach (IntPtr h in All())
        {
            int style = StyleOf(h, -20);
            if (((style & ClickThrough) != 0) == hide) continue;
            changed = true;
            SetWindowLong(h, -20, (IntPtr)(hide ? style | Layered | ClickThrough : (style | Layered) & ~ClickThrough));
            SetLayeredWindowAttributes(h, 0, (byte)(hide ? 0 : 255), 2);
        }
        string kept = Path.Combine(Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location), "taskbar");
        if (changed || !hide && !peek && File.Exists(kept)) Keep(kept, hide, peek, () => Desktop.HideTaskbar, on => Desktop.HideTaskbar = on);
    }

    // Windows' own "hide the taskbar" lets other windows use the space. What the person had chosen is kept in a file until it is put
    // back, also through a crash. A file that cannot be used must never be the reason that the taskbar stays away.
    public static void Keep(string kept, bool hide, bool peek, Func<bool> chosen, Action<bool> set)
    {
        bool back = false;
        try
        {
            if (hide && !File.Exists(kept)) File.WriteAllText(kept, chosen() ? "hides" : "stays");
            back = !hide && !peek && File.Exists(kept) && File.ReadAllText(kept) == "hides";
        }
        catch (Exception) { }
        set(hide || back);
        if (!hide && !peek) try { File.Delete(kept); } catch (Exception) { }
    }
}

// Space at an edge of a screen that no maximised window lies under, as Windows gives its own taskbar. Windows takes it
// back by itself when the window it belongs to is gone.
class KeptSpace
{
    [StructLayout(LayoutKind.Sequential)]
    struct Data { public int size; public IntPtr window; public uint message, edge; public Native.RECT rect; public IntPtr state; }
    [DllImport("shell32.dll")] static extern IntPtr SHAppBarMessage(uint message, ref Data data);

    [StructLayout(LayoutKind.Sequential)]
    struct Info { public int size; public Native.RECT all, free; public int flags; }
    [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr monitor, ref Info info);

    IntPtr window;
    Native.RECT had;
    int edge;   // 0 to 3: left, top, right and bottom, as Windows counts them
    int tries;
    DateTime checkedAt;

    // Windows can forget the space while its own taskbar is being hidden, so this asks for it again when it is not kept.
    public void Check()
    {
        if (window == IntPtr.Zero || (DateTime.UtcNow - checkedAt).TotalSeconds < 2) return;
        checkedAt = DateTime.UtcNow;
        var info = new Info { size = Marshal.SizeOf(typeof(Info)) };
        if (!GetMonitorInfo(BarWindow.ScreenAt(had), ref info)) return;
        if (edge == 0 ? info.free.left >= had.right : edge == 1 ? info.free.top >= had.bottom : edge == 2 ? info.free.right <= had.left : info.free.bottom <= had.top) { tries = 0; return; }
        if (++tries > 5) return;
        IntPtr h = window;
        Free(); Set(h);
    }

    // From and to are measured from the edge, in the points of the screen.
    public void Take(IntPtr h, int at, int from, int to) { Take(h, System.Windows.Forms.Screen.PrimaryScreen.Bounds, at, from, to); }
    public void Take(IntPtr h, System.Drawing.Rectangle all, int at, int from, int to)
    {
        Native.RECT want = Part(all, at, from, to);
        if (window == h && had.top == want.top && had.bottom == want.bottom && had.left == want.left && had.right == want.right) return;
        had = want; edge = at; tries = 0;
        Set(h);
    }
    public static Native.RECT Part(System.Drawing.Rectangle all, int at, int from, int to)
    {
        return new Native.RECT
        {
            left = at == 2 ? all.Right - to : at == 0 ? all.Left + from : all.Left, right = at == 0 ? all.Left + to : at == 2 ? all.Right - from : all.Right,
            top = at == 3 ? all.Bottom - to : at == 1 ? all.Top + from : all.Top, bottom = at == 1 ? all.Top + to : at == 3 ? all.Bottom - from : all.Bottom
        };
    }
    void Set(IntPtr h)
    {
        var d = new Data { size = Marshal.SizeOf(typeof(Data)), window = h, message = 0x8000 + 77, edge = (uint)edge };
        if (window != h) { Free(); SHAppBarMessage(0, ref d); window = h; }
        d.rect = had;
        SHAppBarMessage(3, ref d);
    }
    public void Free()
    {
        if (window == IntPtr.Zero) return;
        var d = new Data { size = Marshal.SizeOf(typeof(Data)), window = window };
        SHAppBarMessage(1, ref d);
        window = IntPtr.Zero;
    }
}

// An app that is kept on the bar, whether it is open or not.
class Kept
{
    public string Label, Target, Path, Program;   // Path: what to open. Program: its file, when it is known
    public AppEntry Entry;
    public bool Folder { get { return BarFolder.Is(Path); } }
    public string Line { get { return Label + " | " + Target; } }
}

// The bar, in the look of the home screen. It comes up together with the app menu, is always there, or waits at the edge.
class BarWindow : Window
{
    readonly HomeWindow home;
    readonly StackPanel windows = new StackPanel { Orientation = Orientation.Horizontal };
    readonly TextBlock clock = ClockText(), date = DateText();
    public static TextBlock ClockText() { return new TextBlock { FontSize = 17, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Right }; }
    public static TextBlock DateText() { return new TextBlock { FontSize = 12, Opacity = 0.7, TextAlignment = TextAlignment.Right }; }
    readonly Border face = new Border { BorderBrush = Ui.Fill(40), Background = Ui.Bar };
    Border island;   // the piece with the programs
    readonly Grid room = new Grid();   // a little larger than the bar, for icons that grow
    readonly KeptSpace space = new KeptSpace();
    TopLine line;
    // Often only while something can happen. Otherwise Windows tells when another window comes to the front.
    static readonly TimeSpan Quick = TimeSpan.FromMilliseconds(50), Watchful = TimeSpan.FromMilliseconds(100), Slow = TimeSpan.FromSeconds(1);
    static readonly TimeSpan Calm = TimeSpan.FromMilliseconds(250);   // during a game, when a bar waits at the edge of another screen
    readonly DispatcherTimer timer = new DispatcherTimer { Interval = Slow }, quiet = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.2) };
    delegate void FrontChanged(IntPtr hook, uint what, IntPtr h, int part, int child, uint thread, uint time);
    [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint from, uint to, IntPtr module, FrontChanged run, int process, int thread, int flags);
    [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
    FrontChanged front;   // kept here, or the garbage collector removes it
    IntPtr watch;
    bool? enabled;
    readonly Dictionary<string, ImageSource> icons = new Dictionary<string, ImageSource>();
    readonly Dictionary<IntPtr, bool> startWindows = new Dictionary<IntPtr, bool>();
    string shown = "", shownTitles = "";
    IntPtr handle, lastFront;
    DateTime lastWanted, lastList, peekUntil, lastOver, shut;
    readonly System.Windows.Controls.Primitives.Popup choices = new System.Windows.Controls.Primitives.Popup { AllowsTransparency = true }, note = new System.Windows.Controls.Primitives.Popup { AllowsTransparency = true, IsHitTestVisible = false };
    readonly StackPanel options = new StackPanel();
    readonly TextBlock noteText = new TextBlock { FontSize = 15, Margin = new Thickness(16, 9, 16, 9) };

    delegate bool EnumProc(IntPtr h, IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc proc, IntPtr data);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out int process);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, int command);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder text, int size);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder text, int size);
    [DllImport("user32.dll", SetLastError = true)] static extern bool PostMessage(IntPtr h, int message, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h, int command);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attribute, out int value, int size);
    [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h, int message, IntPtr w, IntPtr l, int flags, int wait, out IntPtr result);
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(int access, bool inherit, int id);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder name, ref int size);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetApplicationUserModelId(IntPtr process, ref int size, StringBuilder id);

    public BarWindow(HomeWindow owner)
    {
        home = owner;
        filler = new Filler(h => FillsScreen(h, System.Windows.Forms.Screen.PrimaryScreen.Bounds), () => System.Windows.Forms.Screen.PrimaryScreen.Bounds);
        Title = "KB.Home bar";
        Flat(this);
        room.Children.Add(face);
        Content = room;
        choices.Child = Sheet(options);
        note.Child = Sheet(noteText);
        choices.Closed += delegate { shut = DateTime.UtcNow; };
        IsVisibleChanged += delegate { if (!IsVisible) choices.IsOpen = note.IsOpen = false; };
        SizeChanged += delegate { Place(); };
        timer.Tick += delegate { Errors.Catch(Tick); };
        quiet.Tick += delegate { quiet.Stop(); note.IsOpen = false; };
        face.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e) { if (!e.Handled) OfferBar(face); };
        MouseWheel += delegate(object s, MouseWheelEventArgs e) { if (Look.On("barScroll")) Louder(e.Delta > 0 ? 1 : -1); };
        windows.MouseMove += delegate { Grow(windows, true); };
        windows.MouseLeave += delegate { Grow(windows, false); };
        Build();
    }

    // A window without a frame that lies over the others and is in no list of windows.
    public static void Flat(Window w)
    {
        Ui.Own(w); w.ShowActivated = false;
        w.SourceInitialized += delegate
        {
            IntPtr h = new WindowInteropHelper(w).Handle;
            WindowsTaskbar.SetWindowLong(h, -20, (IntPtr)(WindowsTaskbar.StyleOf(h, -20) | 0x08000000 | 0x80));   // a click does not take the keyboard
        };
    }

    static Border Sheet(UIElement inside)
    {
        Border b = Ui.Round(new Border { Padding = new Thickness(6), BorderThickness = new Thickness(1), BorderBrush = Ui.Fill(40), Background = Ui.Panel, Child = inside }, 16);
        System.Windows.Documents.TextElement.SetForeground(b, Ui.Fore);
        Fonts.Wear(b);
        return b;
    }

    // ---- What has been chosen ----

    public static string When { get { return Look.Text("barShow"); } }
    public static bool Always { get { return When == "Always"; } }
    // The edge of the screen it stands at: 0 to 3 for left, top, right and bottom.
    public static int Edge { get { string p = Look.Text("barPlace"); return p == "Left" ? 0 : p == "Top" ? 1 : p == "Right" ? 2 : 3; } }
    public static bool OnTop { get { return Edge == 1; } }
    public static bool Upright { get { return Edge % 2 == 0; } }   // at the left or right, with everything under each other
    public static Orientation Along { get { return Upright ? Orientation.Vertical : Orientation.Horizontal; } }
    // Where what belongs to the bar opens: away from the edge.
    static System.Windows.Controls.Primitives.PlacementMode Inward
    {
        get { return new[] { System.Windows.Controls.Primitives.PlacementMode.Right, System.Windows.Controls.Primitives.PlacementMode.Bottom, System.Windows.Controls.Primitives.PlacementMode.Left, System.Windows.Controls.Primitives.PlacementMode.Top }[Edge]; }
    }
    // Something on one side of a part: on the side towards the edge, or on the other one.
    static Thickness Toward(double much, bool edge)
    {
        int at = edge ? Edge : (Edge + 2) % 4;
        return new Thickness(at == 0 ? much : 0, at == 1 ? much : 0, at == 2 ? much : 0, at == 3 ? much : 0);
    }
    static bool Wide { get { return Look.Text("barShape") == "Full width"; } }
    static double Large { get { string s = Look.Text("barSize"); return Within(Look.Size * (s == "Small" ? 0.8 : s == "Large" ? 1.25 : 1), Upright, SystemParameters.PrimaryScreenHeight - (Look.On("topLine") ? Math.Round(TopLine.High * Look.Size) : 0)); } }
    // With every button, the time and three programs an upright bar is about 560 high. Its size ends where the screen does.
    public static double Within(double large, bool upright, double high) { return upright ? Math.Min(large, high / 570) : large; }
    static bool Apart { get { return Look.Text("barShape") == "Islands"; } }   // the buttons, the programs and the time each on a piece of their own
    public static double Gap { get { return Wide ? 0 : 4; } }
    public static double Thick { get { return (Wide ? 53 : 58) * Large; } }
    bool HasLine { get { return Enabled && Look.On("topLine"); } }
    double LineHigh { get { return HasLine ? Math.Round(TopLine.High * Look.Size) : 0; } }

    // How far from its edge something has to stay to be clear of the bar, for the app menu.
    public bool Above { get { return Enabled && OnTop; } }
    public double Clear { get { return Enabled && Upright ? 12 : (Above ? LineHigh : 0) + (Enabled ? Thick + Gap + 12 : 74); } }
    public double ClearTop { get { return Above ? Clear : LineHigh + 12; } }
    public double ClearLeft { get { return Enabled && Edge == 0 ? Thick + Gap + 12 : 12; } }
    public double ClearRight { get { return Enabled && Edge == 2 ? Thick + Gap + 12 : 12; } }
    public bool Beside { get { return Enabled && Upright; } }
    // What the bar takes from the page. Also when it only comes to a mouse at the edge: then it would lie over the buttons that stand there.
    static bool Near { get { return When != "With the app menu"; } }
    public double Foot { get { return Enabled && Near && Edge == 3 ? Thick + 2 * Gap : 0; } }
    public double Flank { get { return Beside && Near ? Thick + 2 * Gap : 0; } }
    public double Head { get { return LineHigh + (Enabled && Near && OnTop ? Thick + 2 * Gap : 0); } }

    // Puts the parts together the way they are chosen.
    void Build()
    {
        foreach (FrameworkElement part in new FrameworkElement[] { windows, clock, date }) Ui.Free(part);
        var first = new StackPanel { Orientation = Along }; var last = new StackPanel { Orientation = Along };
        if (Look.On("barHome")) first.Children.Add(Glyph("", "Home screen", delegate { Keys(0x44); }));   // Windows+D
        if (Look.On("barApps")) first.Children.Add(Glyph("", "All apps", delegate { home.AppMenu.Toggle(); }));
        if (Look.On("barMenu")) last.Children.Add(Glyph("", "Menu", home.OpenMenu));
        if (Look.On("barQuick")) last.Children.Add(Opens(PanelWindow.Quick, run => Glyph("", "Network, sound and Bluetooth", run)));
        if (Look.On("barTray")) last.Children.Add(Glyph("", "Windows taskbar, for hidden icons", Peek));
        var time = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        if (Look.On("barClock")) time.Children.Add(Narrow(clock));
        if (Look.On("barDate")) time.Children.Add(Narrow(date));
        if (time.Children.Count > 0) last.Children.Add(Opens(PanelWindow.Notices, run => Tile(time, "Notifications and calendar", double.NaN, run)));

        face.Child = Join(first.Children.Count > 0 ? first : null, windows, last.Children.Count > 0 ? last : null);
        island = windows.Parent as Border;
        Dress(this, room, face, new Size(SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight));
        choices.Placement = note.Placement = Inward;
        choices.HorizontalOffset = note.HorizontalOffset = Edge == 0 ? 10 : Edge == 2 ? -10 : 0;
        choices.VerticalOffset = note.VerticalOffset = Edge == 1 ? 10 : Edge == 3 ? -10 : 0;
        shown = ""; kept = null;
    }

    // The buttons, the programs and what stands at the end, in the shape that is chosen. The first and the last may be null.
    public static UIElement Join(FrameworkElement first, StackPanel windows, FrameworkElement last)
    {
        var row = new StackPanel { Orientation = Along };
        windows.Orientation = Along;
        if (Wide)
        {
            // Like a taskbar: the apps where they were wanted, and the rest at the right end, or the lower one.
            string side = Look.Text("barSide");
            if (Upright) row.VerticalAlignment = side == "Left" ? VerticalAlignment.Top : side == "Right" ? VerticalAlignment.Bottom : VerticalAlignment.Center;
            else row.HorizontalAlignment = side == "Left" ? HorizontalAlignment.Left : side == "Right" ? HorizontalAlignment.Right : HorizontalAlignment.Center;
            if (first != null) row.Children.Add(first);
            row.Children.Add(windows);
            var all = new Grid(); all.Children.Add(row);
            if (last != null && side != "Left" && side != "Right") { Between(all, row, last); return all; }
            if (last != null)
            {
                if (Upright) last.VerticalAlignment = side == "Right" ? VerticalAlignment.Top : VerticalAlignment.Bottom; else last.HorizontalAlignment = side == "Right" ? HorizontalAlignment.Left : HorizontalAlignment.Right;
                all.Children.Add(last);
            }
            return all;
        }
        Func<UIElement, UIElement> on = part => Apart ? Island(part) : part;
        if (first != null) { row.Children.Add(on(first)); row.Children.Add(Apart ? Space() : Line()); }
        row.Children.Add(on(windows));
        if (last != null) { row.Children.Add(Apart ? Space() : Line()); row.Children.Add(on(last)); }
        return row;
    }

    // In the middle of the screen, until what stands at the end needs that place. Then it moves towards the beginning, as Windows does it.
    static void Between(Grid all, FrameworkElement middle, FrameworkElement last)
    {
        var star = new GridLength(1, GridUnitType.Star);
        var room = new System.Windows.Data.Binding(Upright ? "ActualHeight" : "ActualWidth") { Source = last };
        if (Upright)
        {
            var end = new RowDefinition { Height = star };
            end.SetBinding(RowDefinition.MinHeightProperty, room);
            all.RowDefinitions.Add(new RowDefinition { Height = star }); all.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); all.RowDefinitions.Add(end);
            Grid.SetRow(middle, 1); Grid.SetRow(last, 2); last.VerticalAlignment = VerticalAlignment.Bottom;
        }
        else
        {
            var end = new ColumnDefinition { Width = star };
            end.SetBinding(ColumnDefinition.MinWidthProperty, room);
            all.ColumnDefinitions.Add(new ColumnDefinition { Width = star }); all.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); all.ColumnDefinitions.Add(end);
            Grid.SetColumn(middle, 1); Grid.SetColumn(last, 2); last.HorizontalAlignment = HorizontalAlignment.Right;
        }
        all.Children.Add(last);
    }

    // How it looks, on a screen this large.
    public static void Dress(Window w, Grid room, Border face, Size screen)
    {
        double ends = Wide ? 10 : 8, sides = Wide ? 4 : 6;
        face.Background = Apart ? null : Ui.Bar;
        face.Padding = Apart ? new Thickness(0) : Upright ? new Thickness(sides, ends, sides, ends) : new Thickness(ends, sides, ends, sides);
        face.BorderThickness = Apart ? new Thickness(0) : Wide ? Toward(1, false) : new Thickness(1);
        face.CornerRadius = new CornerRadius(Wide ? 0 : 24 * Look.Corner);
        face.Margin = Toward(Look.On("barGrow") ? 8 : 0, false);
        face.SetValue(System.Windows.Documents.TextElement.ForegroundProperty, Ui.Fore);
        room.LayoutTransform = Large == 1 ? Transform.Identity : new ScaleTransform(Large, Large);
        w.SizeToContent = !Wide ? SizeToContent.WidthAndHeight : Upright ? SizeToContent.Width : SizeToContent.Height;
        if (Wide && Upright) w.Height = screen.Height; else if (Wide) w.Width = screen.Width;
    }

    static Border Island(UIElement part)
    {
        return new Border { Padding = new Thickness(6), BorderThickness = new Thickness(1), BorderBrush = Ui.Fill(40), Background = Ui.Bar, CornerRadius = new CornerRadius(22 * Look.Corner), Child = part };
    }
    static FrameworkElement Space() { return new Border { Width = 8, Height = 8 }; }   // without a background, so a click goes to what is behind

    // After something about it was changed.
    public void Renew()
    {
        Build();
        if (!Ui.Still) { Fill(); Place(); Hold(); Tick(); }
    }

    // Kept as an empty marker file when switched off.
    string Marker { get { return Path.Combine(home.Folder, "windows-taskbar"); } }
    public bool Enabled
    {
        get { return (enabled ?? (enabled = !File.Exists(Marker))).Value; }
        set
        {
            if (value) File.Delete(Marker); else File.WriteAllText(Marker, "");
            enabled = value;
            if (!value) { Hide(); WindowsTaskbar.Hide(false); }
            Hold(); Tick(); home.Rearrange();
        }
    }

    public void Start()
    {
        handle = new WindowInteropHelper(this).EnsureHandle();
        front = delegate { Dispatcher.BeginInvoke(new Action(delegate { lastList = DateTime.MinValue; Errors.Catch(Tick); })); };
        watch = SetWinEventHook(3, 3, IntPtr.Zero, front, 0, 0, 0);
        timer.Start();
        Hold(); Tick();
    }

    public void Stop() { timer.Stop(); UnhookWinEvent(watch); space.Free(); foreach (SecondBar one in others) one.End(); if (line != null) line.End(); WindowsTaskbar.Hide(false); Close(); }

    // Keeps the place of the bar free, and shows or takes away the line at the top.
    void Hold()
    {
        if (handle == IntPtr.Zero) return;
        double k = PresentationSource.FromVisual(this) == null ? 1 : PresentationSource.FromVisual(this).CompositionTarget.TransformToDevice.M11;
        if (HasLine && line == null) line = new TopLine(home, this);
        else if (!HasLine && line != null) { line.End(); line = null; }
        if (line != null) line.Place(k);
        if (Enabled && Always) space.Take(handle, Edge, (int)Math.Round((OnTop ? LineHigh : 0) * k), (int)Math.Round(((OnTop ? LineHigh : 0) + Thick + 2 * Gap) * k)); else space.Free();
        Others();
    }

    void Place() { Stand(this, new Rect(0, 0, SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight), LineHigh); }

    // At the edge of this screen that was chosen, with a line above it or none.
    public static void Stand(Window w, Rect all, double line)
    {
        string side = Look.Text("barSide");
        if (Wide && Upright) w.Height = all.Height - line; else if (Wide) w.Width = all.Width;
        // Along the edge: at the beginning, at the end or in the middle.
        Func<double, double, double> along = (room, own) => Wide ? 0 : side == "Left" ? Gap : side == "Right" ? room - own - Gap : Math.Round((room - own) / 2);
        w.Left = all.X + (Edge == 0 ? Gap : Edge == 2 ? all.Width - w.ActualWidth - Gap : along(all.Width, w.ActualWidth));
        w.Top = all.Y + (Edge == 1 ? line + Gap : Edge == 3 ? all.Height - w.ActualHeight - Gap : line + along(all.Height - line, w.ActualHeight));
    }

    // ---- The bars on the other screens ----

    readonly List<SecondBar> others = new List<SecondBar>();
    // What they take from their screen all the time.
    public double Aside { get { return Enabled && Always && Look.On("barOthers") ? Thick + 2 * Gap : 0; } }

    // One for each other screen, when that was chosen. Also after a screen came, went or was moved.
    public void Others()
    {
        if (handle == IntPtr.Zero) return;
        var places = Enabled && Look.On("barOthers") ? System.Windows.Forms.Screen.AllScreens.Where(s => !s.Primary).Select(s => s.Bounds).ToList() : new List<System.Drawing.Rectangle>();
        foreach (SecondBar gone in others.Where(o => !places.Contains(o.Place)).ToList()) { gone.End(); others.Remove(gone); }
        foreach (System.Drawing.Rectangle new_ in places.Where(p => !others.Any(o => o.Place == p))) others.Add(new SecondBar(this, new_));
        foreach (SecondBar one in others) one.Renew();
    }

    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, int how);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromRect(ref Native.RECT rect, int how);
    public static IntPtr ScreenAt(Native.RECT rect) { return MonitorFromRect(ref rect, 2); }

    // The windows on this screen. One that is minimised belongs where it was before that.
    public List<Open_> On(System.Drawing.Rectangle place)
    {
        IntPtr screen = ScreenAt(new Native.RECT { left = place.Left, top = place.Top, right = place.Right, bottom = place.Bottom });
        return OpenWindows(false).Where(w => MonitorFromWindow(w.H, 2) == screen).ToList();
    }

    // Together with the app menu, not a moment after it.
    public void Raise() { if (!Enabled || Ui.Still || DateTime.UtcNow < peekUntil) return; lastWanted = DateTime.UtcNow; Tick(); }

    void Tick()
    {
        if (handle == IntPtr.Zero) return;
        Follow();
        bool busy = choices.IsOpen || DateTime.UtcNow < peekUntil || !Always && (IsVisible || others.Any(o => o.IsVisible) || (DateTime.UtcNow - lastWanted).TotalSeconds < 1);
        TimeSpan pace = !Enabled ? Slow : busy ? Quick : When != "At the edge" ? Slow : !filled ? Watchful : others.Count > 0 ? Calm : Slow;
        if (timer.Interval != pace) timer.Interval = pace;
    }

    IntPtr taskbar;   // of Windows
    bool filled;   // a game or a film has the whole screen
    readonly Filler filler;

    void Follow()
    {
        IntPtr front = Native.GetForegroundWindow();
        if (!Enabled) { filler.Now(front); return; }   // it remembers what it has seen, see HadFrame
        DateTime now = DateTime.UtcNow;
        System.Drawing.Point mouse = System.Windows.Forms.Cursor.Position;

        if (now < peekUntil)
        {
            bool near = mouse.Y > System.Windows.Forms.Screen.FromPoint(mouse).Bounds.Bottom - 90;
            if (near || ClassOf(front).Contains("Tray") || ClassOf(front).Contains("Overflow")) peekUntil = now.AddSeconds(2);
            return;
        }
        WindowsTaskbar.Hide(true);
        // After Explorer has restarted, Windows no longer knows about the space that was kept.
        IntPtr tray = Native.FindWindow("Shell_TrayWnd", null);
        if (tray != IntPtr.Zero && tray != taskbar) { if (taskbar != IntPtr.Zero) { space.Free(); if (line != null) line.Free(); foreach (SecondBar one in others) one.Free(); Hold(); } taskbar = tray; }

        space.Check();
        if (line != null) line.Check();

        bool start = IsStart(front) || home.AppMenu.IsVisible;
        filled = filler.Now(front);
        Window under = this;   // the bar that something was chosen from
        if (choices.IsOpen)
        {
            if (choices.PlacementTarget != null) under = GetWindow(choices.PlacementTarget) ?? this;
            // The bar never takes the keyboard, so Windows does not tell it about clicks elsewhere.
            bool over = choices.Child.IsMouseOver;
            if (over || under.IsMouseOver) lastOver = now;
            if (!over && (Down(1) || Down(2)) || Down(0x1B) || (now - lastOver).TotalSeconds > 3) choices.IsOpen = false;
            else if (under == this) lastWanted = now;
        }
        if (start || Over(this, handle, mouse) && (!filled || When == "With the app menu")) lastWanted = now;
        if (When == "At the edge" && !filled && AtEdge(mouse, System.Windows.Forms.Screen.PrimaryScreen.Bounds, IsVisible, ((OnTop ? LineHigh : 0) + Thick + 24) * System.Windows.Forms.Screen.PrimaryScreen.Bounds.Height / SystemParameters.PrimaryScreenHeight, Reach(System.Windows.Forms.Screen.PrimaryScreen.Bounds))) lastWanted = now;
        if (!start && front != handle && front != IntPtr.Zero && front != home.AppMenu.Handle && front != home.PanelHandle) lastFront = front;
        bool wanted = (now - lastWanted).TotalMilliseconds < (When == "At the edge" ? 400 : 250) || Always && !filled;
        if (line != null) line.Show(!filled || start, lastFront);
        if (wanted && !choices.IsOpen && (!IsVisible || (now - lastList).TotalSeconds > 0.9)) { lastList = now; Fill(); }
        if (wanted && !IsVisible) { Ui.Appear(this); Place(); }
        else if (!wanted && IsVisible) Hide();
        foreach (SecondBar one in others) one.Follow(front, mouse, now, choices.IsOpen && under == one);
    }

    // By the place of the mouse: WPF does not notice when it leaves while the bar is hidden.
    public static bool Over(Window w, IntPtr handle, System.Drawing.Point mouse)
    {
        Native.RECT r;
        return w.IsVisible && Native.GetWindowRect(handle, out r) && mouse.X >= r.left && mouse.X < r.right && mouse.Y >= r.top && mouse.Y < r.bottom;
    }

    // The mouse touches the edge where the bar waits, or is still near the bar. Not while something is being dragged.
    public static bool AtEdge(System.Drawing.Point mouse, System.Drawing.Rectangle all, bool visible, double thick, int reach = 2)
    {
        if (!all.Contains(mouse)) return false;
        int away = Edge == 0 ? mouse.X - all.Left : Edge == 1 ? mouse.Y - all.Top : Edge == 2 ? all.Right - 1 - mouse.X : all.Bottom - 1 - mouse.Y;
        return visible ? away < thick : away < reach && !Down(1) && !Down(2);
    }
    // The mouse stops at the end of the last screen. Where another one begins it does not, so there it is enough to come near.
    public static int Reach(System.Drawing.Rectangle all)
    {
        var beyond = new System.Drawing.Point(Edge == 0 ? all.Left - 1 : Edge == 2 ? all.Right : all.Left + all.Width / 2, Edge == 1 ? all.Top - 1 : Edge == 3 ? all.Bottom : all.Top + all.Height / 2);
        return System.Windows.Forms.Screen.AllScreens.Any(s => s.Bounds.Contains(beyond)) ? 10 : 2;
    }

    // Whether a game or a film has the main screen now, also when another screen is used meanwhile.
    // And whether any window fills any screen, in front or not.
    public bool Filled(IntPtr front) { return filler.Now(front) || Filling(System.Windows.Forms.Screen.AllScreens.Select(s => s.Bounds).ToArray()) != IntPtr.Zero; }
    public static bool FillsAny(IntPtr h) { return System.Windows.Forms.Screen.AllScreens.Any(s => FillsScreen(h, s.Bounds)); }
    // Only those that are in the taskbar too: programs that record the screen lay an invisible window over all of it.
    static IntPtr Filling(System.Drawing.Rectangle[] screens)
    {
        IntPtr found = IntPtr.Zero;
        EnumWindows(delegate(IntPtr h, IntPtr d)
        {
            if (!IsIconic(h) && screens.Any(s => FillsScreen(h, s)) && InTaskbar(h)) found = h;
            return found == IntPtr.Zero;
        }, IntPtr.Zero);
        return found;
    }

    // A maximised window that covers everything. With a frame it is an ordinary one. Without, it can be a browser that shows a film,
    // or a program that draws its own frame. The latter ends where a bar or the taskbar keeps its space, and the film does not. Where
    // no space is kept they cannot be told apart, and then it counts as ordinary: a bar that comes when it is called hurts no film.
    // Except for one that had a frame while it was maximised, as a browser has before the film.
    public static bool Whole(bool maximised, bool frame, bool kept) { return !maximised || !frame && kept; }
    static readonly Dictionary<IntPtr, int> framed = new Dictionary<IntPtr, int>();   // since when, or 0 once that is sure
    // `now`: it has one at this moment, `at`. For less than a second does not count: that is a program on its way to its own frame.
    public static bool HadFrame(IntPtr h, bool now, int at)
    {
        int since;
        bool known = framed.TryGetValue(h, out since);
        if (!now) { if (known && since != 0) framed.Remove(h); return known && since == 0; }
        if (!known && framed.Count > 500) framed.Clear();   // those of closed windows too
        if (!known) framed[h] = at == 0 ? 1 : at; else if (since != 0 && at - since >= 1000) framed[h] = 0;
        return true;
    }

    // True for a game or a film, but not for an ordinary window that is maximised, and not for parts of Windows itself.
    public static bool FillsScreen(IntPtr h, System.Drawing.Rectangle all)
    {
        Native.RECT r;
        int id;
        if (h == IntPtr.Zero || !Native.GetWindowRect(h, out r)) return false;
        bool most = IsZoomed(h), frame = (WindowsTaskbar.StyleOf(h, -16) & 0x40000) != 0, had = HadFrame(h, most && frame, Environment.TickCount);   // on whichever screen it is
        if (r.left > all.Left || r.top > all.Top || r.right < all.Right || r.bottom < all.Bottom) return false;
        if (!Whole(most, frame, had || System.Windows.Forms.Screen.AllScreens.Any(s => s.Bounds == all && s.WorkingArea != all))) return false;
        GetWindowThreadProcessId(h, out id);
        return id != Process.GetCurrentProcess().Id && !Shell.Contains(ClassOf(h));
    }
    static readonly string[] Shell = { "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "Windows.UI.Core.CoreWindow", "XamlExplorerHostIslandWindow", "MultitaskingViewFrame", "ForegroundStaging", "TaskSwitcherWnd" };

    // Shows Windows' taskbar until the mouse leaves it.
    public void Peek()
    {
        Hide(); foreach (SecondBar one in others) one.Hide();
        lastWanted = DateTime.MinValue;
        peekUntil = DateTime.UtcNow.AddSeconds(4);
        timer.Interval = Quick;
        WindowsTaskbar.Hide(false, true);
    }

    // ---- The volume, with the wheel ----

    public void Louder(int step, Border at = null)
    {
        try
        {
            float now = Math.Max(0, Math.Min(1, (float)Math.Round(Volume.Get() + step * 0.02, 2)));
            Volume.Set(now);
            if (step > 0 && Volume.Muted) Volume.Muted = false;
            Note("Volume " + Math.Round(now * 100) + " %", at);
        }
        catch (Exception) { Note("No speakers found", at); }
    }

    // At this bar, or at the one on another screen.
    void Note(string text, Border at = null)
    {
        at = at ?? face;
        noteText.Text = text;
        note.Child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        note.PlacementTarget = at;
        if (Upright) note.VerticalOffset = (at.ActualHeight * Large - note.Child.DesiredSize.Height) / 2; else note.HorizontalOffset = (at.ActualWidth * Large - note.Child.DesiredSize.Width) / 2;
        note.IsOpen = true;
        quiet.Stop(); quiet.Start();
    }

    // ---- Icons that grow under the mouse ----

    public static void Grow(StackPanel windows, bool over)
    {
        if (!Look.On("barGrow")) return;
        bool still = Ui.Still || !SystemParameters.ClientAreaAnimation;
        foreach (Border tile in windows.Children.OfType<Border>())
        {
            var icon = tile.Tag as FrameworkElement;
            if (icon == null) continue;
            double away = over ? Math.Abs(Upright ? Mouse.GetPosition(tile).Y - tile.ActualHeight / 2 : Mouse.GetPosition(tile).X - tile.ActualWidth / 2) : 999, to = Size(away);
            var scale = icon.RenderTransform as ScaleTransform;
            if (scale == null || scale.IsFrozen) { icon.RenderTransformOrigin = Foothold; icon.RenderTransform = scale = new ScaleTransform(1, 1); }
            foreach (DependencyProperty p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty })
                if (still) scale.SetValue(p, to); else scale.BeginAnimation(p, new System.Windows.Media.Animation.DoubleAnimation(to, TimeSpan.FromMilliseconds(90)));
        }
    }
    // What stays where it is while an icon grows: its side towards the edge.
    static Point Foothold { get { return new[] { new Point(0, 0.5), new Point(0.5, 0), new Point(1, 0.5), new Point(0.5, 1) }[Edge]; } }
    // Largest right under the mouse, and as it was two icons away.
    public static double Size(double away) { return away >= 100 ? 1 : 1 + 0.6 * Math.Cos(away / 100 * Math.PI / 2); }

    public static string ClassOf(IntPtr h)
    {
        var text = new StringBuilder(128);
        GetClassName(h, text, 128);
        return text.ToString();
    }

    // Start and its search are drawn by two separate Windows programs.
    bool IsStart(IntPtr h)
    {
        bool yes;
        if (!startWindows.TryGetValue(h, out yes))
        {
            int id;
            GetWindowThreadProcessId(h, out id);
            string name = "";
            try { using (Process p = Process.GetProcessById(id)) name = p.ProcessName; } catch (ArgumentException) { } catch (InvalidOperationException) { }   // it has just ended
            yes = ClassOf(h) == "Windows.UI.Core.CoreWindow" && (name == "StartMenuExperienceHost" || name == "SearchHost");
            if (startWindows.Count > 500) startWindows.Clear();
            startWindows[h] = yes;
        }
        return yes && !Cloaked(h);
    }

    public static bool Cloaked(IntPtr h) { int c; return DwmGetWindowAttribute(h, 14, out c, 4) == 0 && c != 0; }

    // ---- Open windows ----

    // What the lifted widgets lie under: the lowest of Windows' taskbars and our own bar, line and menus. `desktops` are the
    // windows with the widgets themselves. Windows can have normal windows among those that stay on top, so it ends at the first
    // of them. When nothing was found by then, they go on top of everything.
    public static IntPtr Roof(ICollection<IntPtr> desktops)
    {
        IntPtr lowest = new IntPtr(-1);
        int own = System.Diagnostics.Process.GetCurrentProcess().Id;
        EnumWindows(delegate(IntPtr h, IntPtr d)   // from the top down
        {
            if (!Native.IsWindowVisible(h) || desktops.Contains(h)) return true;
            if ((WindowsTaskbar.StyleOf(h, -20) & 8) == 0) return Cloaked(h);
            if (ProcessOf(h) == own || ClassOf(h).EndsWith("TrayWnd")) lowest = h;
            return true;
        }, IntPtr.Zero);
        return lowest;
    }

    static bool InTaskbar(IntPtr h)
    {
        int style = WindowsTaskbar.StyleOf(h, -20);
        return Native.IsWindowVisible(h) && (style & 0x80) == 0 && !Cloaked(h) && (GetWindow(h, 4) == IntPtr.Zero || (style & 0x40000) != 0);
    }

    // Opening a program that is minimised often does nothing at all, so its window is brought back instead.
    // "fits" gets the app id and the program file of a window. False when there is no such window.
    static bool BringBack(Func<string, string, int> fits)
    {
        IntPtr best = IntPtr.Zero;
        int most = 0;
        EnumWindows(delegate(IntPtr h, IntPtr d)
        {
            if (!IsIconic(h) || !InTaskbar(h)) return true;
            int id = ProcessOf(h), score = fits(IdOf(h, id), ProgramOf(id));
            if (score > most) { most = score; best = h; }
            return true;
        }, IntPtr.Zero);
        if (best == IntPtr.Zero || !ShowWindowAsync(best, 9)) return false;
        Native.SetForegroundWindow(best);
        return true;
    }

    public static bool BringBackApp(string path)
    {
        const string folder = "shell:AppsFolder\\";
        bool listed = path.StartsWith(folder, StringComparison.OrdinalIgnoreCase);
        if (!listed && !path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return false;   // a link or a file
        string id = listed ? path.Substring(folder.Length) : "", program = listed ? Text(path, LinkTarget) : path;
        return BringBack((windowId, windowProgram) => Fits(id, program, windowId, windowProgram));
    }

    // A game is known by the folder it lies in, which can also be the last part of it.
    public static bool BringBackGame(string folder)
    {
        return !string.IsNullOrEmpty(folder) && BringBack((id, program) => program.IndexOf(folder, StringComparison.OrdinalIgnoreCase) >= 0 ? 1 : 0);
    }

    // 3 = the same app id, 2 = the same program, 1 = started by it from a folder further in, as Steam, Discord and Epic Games do.
    static readonly char[] Bad = Path.GetInvalidPathChars().Concat(new[] { '*', '?' }).ToArray();
    public static int Fits(string id, string program, string windowId, string windowProgram)
    {
        if (id != "" && id.Equals(windowId, StringComparison.OrdinalIgnoreCase)) return 3;
        // A web page shown as an app runs in the browser, but is another app than the browser.
        if (program == "" || windowProgram == "" || windowId.Contains("_crx_") || windowId.Contains("!") || id.Contains("_crx_") || program.EndsWith("_proxy.exe", StringComparison.OrdinalIgnoreCase)) return 0;
        if (program.Equals(windowProgram, StringComparison.OrdinalIgnoreCase)) return 2;
        // A shortcut can point at something that is no file path, with quotes or < in it. Looked at first: an error costs time on every look.
        if (program.IndexOfAny(Bad) >= 0 || windowProgram.IndexOfAny(Bad) >= 0) return 0;
        try
        {
            string folder = Path.GetDirectoryName(program) + "\\", inner = Path.GetDirectoryName(windowProgram) + "\\";
            bool further = inner.Length > folder.Length && inner.StartsWith(folder, StringComparison.OrdinalIgnoreCase) && inner.IndexOf("\\steamapps\\", StringComparison.OrdinalIgnoreCase) < 0;
            return further && Path.GetFileName(windowProgram).StartsWith(Path.GetFileNameWithoutExtension(program), StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        }
        catch (ArgumentException) { return 0; }
        catch (PathTooLongException) { return 0; }
    }

    [StructLayout(LayoutKind.Sequential)] struct Key { public Guid Set; public int Id; }
    [StructLayout(LayoutKind.Sequential)] struct Variant { public ushort Type, A, B, C; public IntPtr Value, More; }
    [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IProperties { [PreserveSig] int GetCount(out int count); [PreserveSig] int GetAt(int index, out Key key); [PreserveSig] int GetValue(ref Key key, out Variant value); }
    [DllImport("shell32.dll")] static extern int SHGetPropertyStoreForWindow(IntPtr h, [MarshalAs(UnmanagedType.LPStruct)] Guid iid, [MarshalAs(UnmanagedType.Interface)] out IProperties found);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHGetPropertyStoreFromParsingName(string path, IntPtr context, int flags, [MarshalAs(UnmanagedType.LPStruct)] Guid iid, [MarshalAs(UnmanagedType.Interface)] out IProperties found);
    [DllImport("ole32.dll")] static extern int PropVariantClear(ref Variant value);
    static readonly Key LinkTarget = new Key { Set = new Guid("B9B4B3FC-2B51-4A42-B5D8-324146AFCF25"), Id = 2 }, AppId = new Key { Set = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), Id = 5 };

    static string Text(IProperties all, Key key)
    {
        Variant value;
        try
        {
            if (all.GetValue(ref key, out value) != 0) return "";
            string text = value.Type == 31 ? Marshal.PtrToStringUni(value.Value) : "";
            PropVariantClear(ref value);
            return text ?? "";
        }
        finally { Marshal.ReleaseComObject(all); }
    }
    // What each Start menu shortcut points at. Reading them all from disk took a moment on every right-click
    // of an app that is not kept on the bar, so they are read once, at start, away from the screen.
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> targets = new System.Collections.Concurrent.ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    static string TargetOf(string path) { return targets.GetOrAdd(path, p => Text(p, LinkTarget)); }
    public static void ReadTargets()
    {
        var t = new System.Threading.Thread(() => { try { foreach (string p in AppEntry.StartMenuApps().Select(a => a.Value).ToList()) TargetOf(p); } catch (Exception) { } }) { IsBackground = true, Priority = System.Threading.ThreadPriority.BelowNormal };
        t.SetApartmentState(System.Threading.ApartmentState.STA);
        t.Start();
    }

    static string Text(string path, Key key)
    {
        IProperties all;
        return SHGetPropertyStoreFromParsingName(path, IntPtr.Zero, 0, typeof(IProperties).GUID, out all) == 0 && all != null ? Text(all, key) : "";
    }

    static string IdOf(IntPtr h, int id)
    {
        IProperties all;
        string own = SHGetPropertyStoreForWindow(h, typeof(IProperties).GUID, out all) == 0 && all != null ? Text(all, AppId) : "";
        return own != "" ? own : StoreId(id);
    }

    // ---- Apps that are kept on the bar ----

    List<Kept> kept;
    public AppList KeptList { get { return new AppList(Look.Private("barPins").Split('\n'), lines => { Look.SetPrivate("barPins", string.Join("\n", lines)); Renew(); }); } }

    List<Kept> Pins()
    {
        if (kept != null) return kept;
        kept = new List<Kept>();
        foreach (string[] p in KeptList.Entries)
        {
            if (p.Length < 2) continue;
            var one = new Kept { Label = p[0], Target = p[1], Program = "", Entry = new AppEntry { Label = p[0], Target = p[1], IconFile = p.Length > 2 ? p[2] : null } };
            one.Path = one.Entry.Where;
            if (one.Path == null) continue;   // taken off this PC, or not read yet
            if (one.Path.StartsWith(Folder_, StringComparison.OrdinalIgnoreCase)) one.Program = Text(one.Path, LinkTarget); else if (one.Path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) one.Program = one.Path;
            kept.Add(one);
        }
        return kept;
    }
    const string Folder_ = "shell:AppsFolder\\";
    static bool Belongs(Kept k, string id, string program) { return Fits(k.Path.StartsWith(Folder_, StringComparison.OrdinalIgnoreCase) ? k.Path.Substring(Folder_.Length) : "", k.Program, id, program) > 0; }

    // The tiles there are: the kept apps with the windows that belong to them, and after them the rest. -1 is an app that is not kept.
    public static List<KeyValuePair<int, List<int>>> Tiles(int pins, int count, Func<int, int, bool> belongs, Func<int, string> source, bool group)
    {
        var all = new List<KeyValuePair<int, List<int>>>();
        for (int p = 0; p < pins; p++) all.Add(new KeyValuePair<int, List<int>>(p, new List<int>()));
        var by = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
        for (int w = 0; w < count; w++)
        {
            int at = Enumerable.Range(0, pins).Cast<int?>().FirstOrDefault(p => belongs(p.Value, w)) ?? -1;
            if (at >= 0) { all[at].Value.Add(w); continue; }
            string from = source(w);
            List<int> same;
            if (group && from != "" && by.TryGetValue(from, out same)) { same.Add(w); continue; }
            var one = new List<int> { w };
            if (group && from != "") by[from] = one;
            all.Add(new KeyValuePair<int, List<int>>(-1, one));
        }
        return all;
    }

    public class Open_ { public IntPtr H; public string Title, Source, Id, Program; public int Order; }
    readonly Dictionary<IntPtr, Open_> known = new Dictionary<IntPtr, Open_>();

    List<Open_> OpenWindows(bool named)
    {
        var open = new List<Open_>();
        int own = Process.GetCurrentProcess().Id;
        EnumWindows(delegate(IntPtr h, IntPtr d)
        {
            int id;
            if (!InTaskbar(h)) return true;
            GetWindowThreadProcessId(h, out id);
            var title = new StringBuilder(200);
            GetWindowText(h, title, 200);
            if (id == own || title.Length == 0 || ClassOf(h) == "Progman") return true;
            var one = new Open_ { H = h, Title = title.ToString(), Source = IconSource(h) + OwnIcon(h, title.ToString()), Order = open.Count };
            if (named)
            {
                // Which program a window belongs to does not change, so it is asked once.
                Open_ before;
                if (!known.TryGetValue(h, out before) || before.Source != one.Source) { int inner = ProcessOf(h); one.Id = IdOf(h, inner); one.Program = ProgramOf(inner); if (known.Count > 300) known.Clear(); known[h] = one; }
                else { one.Id = before.Id; one.Program = before.Program; }
            }
            open.Add(one);
            return true;
        }, IntPtr.Zero);
        return open.OrderBy(w => w.Source, StringComparer.OrdinalIgnoreCase).ThenBy(w => w.H.ToInt64()).ToList();   // a steady order
    }

    public void Fill()
    {
        Tell(clock, date);
        if (Ui.Still) { Example(windows); return; }
        List<Kept> pins = Pins();
        int count = Draw(windows, OpenWindows(pins.Count > 0), (Upright ? SystemParameters.PrimaryScreenHeight : SystemParameters.PrimaryScreenWidth) - 270 * Large, ref shown, ref shownTitles, pins);
        if (island != null && island != face) island.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    // The time and the date. On an upright bar their parts stand under each other, as "08:57" is as wide as the whole bar.
    public static void Tell(TextBlock clock, TextBlock date)
    {
        string time = Look.Time(DateTime.Now), day = Look.ShortDate(DateTime.Now);
        clock.Text = Upright ? Stacked(time, true) : time; date.Text = Upright ? Stacked(day, false) : day;
        clock.TextAlignment = date.TextAlignment = Upright ? TextAlignment.Center : TextAlignment.Right;
    }
    // Made smaller when it does not fit across an upright bar: a Chinese date has no spaces to break at.
    public static FrameworkElement Narrow(FrameworkElement part) { return Upright ? new Viewbox { StretchDirection = StretchDirection.DownOnly, Child = part } : part; }
    public static string Stacked(string text, bool time)
    {
        if (time) text = System.Text.RegularExpressions.Regex.Replace(text, @"(\d+)[:.](\d+)", "\n$1\n$2\n"); else text = text.Replace(' ', '\n').Replace('\u00a0', '\n');
        return string.Join("\n", text.Split('\n').Select(p => p.Trim().TrimEnd('.', ',')).Where(p => p != ""));
    }

    public static int Room(double wide, double each) { return Math.Max(3, (int)((wide - 200) / each)); }
    // As many as there is room for. Those that are only kept there go first, the last one before the others, and then open ones.
    public static List<KeyValuePair<int, List<int>>> Fitting(List<KeyValuePair<int, List<int>>> tiles, int most)
    {
        for (int i = tiles.Count - 1; i >= 0 && tiles.Count > most; i--) if (tiles[i].Value.Count == 0) tiles.RemoveAt(i);
        return tiles.Count > most ? tiles.Take(most).ToList() : tiles;
    }

    // The programs of one bar. `wide` is the screen without what else is on that bar. Gives back how many there are.
    public int Draw(StackPanel windows, List<Open_> open, double wide, ref string shown, ref string shownTitles, List<Kept> keep = null)
    {
        if (open == null) { Example(windows); return 1; }
        List<Kept> pins = keep ?? new List<Kept>();
        bool group = Look.On("barGroup"), names = Look.On("barNames") && !Upright;   // a name does not fit across
        var tiles = Tiles(pins.Count, open.Count, (p, w) => Belongs(pins[p], open[w].Id, open[w].Program), w => open[w].Source, group);
        tiles = Fitting(tiles, Room(wide / Large, names ? 130 : 50));

        // A title that changes all the time, as a player's or a browser's, only changes the name shown: building the icons
        // again each second would take the pointer's place away from under it.
        string now = lastFront + "|" + names + "|" + string.Join("|", tiles.Select(t => t.Key + ":" + string.Join(",", t.Value.Select(w => open[w].H + open[w].Source))));
        Func<KeyValuePair<int, List<int>>, string> nameOf = t => t.Value.Count == 1 ? open[t.Value[0]].Title : t.Key >= 0 ? pins[t.Key].Label : open[t.Value[0]].Title + " and " + (t.Value.Count - 1) + " more";
        string titles = string.Join("|", tiles.Select(nameOf));
        if (now == shown && (!names || titles == shownTitles))
        {
            var built = windows.Children.OfType<Border>().ToList();
            if (built.Count == tiles.Count && !names)
                for (int i = 0; i < built.Count; i++) { var tip = built[i].ToolTip as ToolTip; if (tip != null) tip.Content = nameOf(tiles[i]); }
            return tiles.Count;
        }
        shown = now; shownTitles = titles;
        windows.Children.Clear();
        foreach (var t in tiles)
        {
            Kept pin = t.Key < 0 ? null : pins[t.Key];
            List<Open_> mine = t.Value.Select(w => open[w]).ToList();
            ImageSource icon = pin != null ? PinIcon(pin) : IconOf(mine[0].Source);
            bool on = mine.Any(w => w.H == lastFront);
            string name = mine.Count == 1 ? mine[0].Title : pin != null ? pin.Label : mine[0].Title + " and " + (mine.Count - 1) + " more";
            Border tile = null;
            tile = AppTile(icon, name, names && mine.Count > 0 ? (pin != null ? pin.Label : mine[0].Title) : null, mine.Count, on, pins.Count > 0, delegate { if (pin != null && pin.Folder) ShowFolder(tile, pin); else Press(pin, mine); });
            tile.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; Offer(tile, pin, mine); };
            tile.MouseDown += delegate(object s, MouseButtonEventArgs e) { if (e.ChangedButton == MouseButton.Middle && Look.On("barMiddle") && mine.Count > 0) CloseWindows(new List<IntPtr> { Top_(mine).H }, name); };
            windows.Children.Add(tile);
        }
        return tiles.Count;
    }

    ImageSource PinIcon(Kept pin)
    {
        if (pin.Folder) return IconOf(BarFolder.Away(pin.Path) ? home.Folder : pin.Path);   // one on another PC looks like any folder
        ImageSource ready = AppsWindow.Picture(AppEntry.IconFileOf(pin.Path));
        return ready ?? IconOf(string.IsNullOrEmpty(pin.Entry.IconFile) ? pin.Path : pin.Entry.IconFile);
    }

    // For test pictures: what is in the row of apps, and never what is open on this PC.
    void Example(StackPanel windows)
    {
        windows.Children.Clear();
        int i = 0;
        foreach (Item item in home.AppItems.Take(8))
        {
            bool open = i < 3;
            windows.Children.Add(AppTile(item.Image, item.Label, open && Look.On("barNames") && !Upright ? item.Label : null, open ? 1 : 0, i++ == 1, true, delegate { }));
        }
        if (Look.On("barGrow") && windows.Children.Count > 3)
            for (i = 0; i < windows.Children.Count; i++)
            {
                var icon = (FrameworkElement)((Border)windows.Children[i]).Tag;
                icon.RenderTransformOrigin = Foothold; icon.RenderTransform = new ScaleTransform(Size(Math.Abs(i - 3) * 50), Size(Math.Abs(i - 3) * 50));
            }
    }

    Border AppTile(ImageSource icon, string name, string beside, int open, bool on, bool marks, Action run)
    {
        FrameworkElement sign = icon != null ? (FrameworkElement)new Image { Source = icon, Width = 28, Height = 28 } : new TextBlock { Text = name.Substring(0, 1), FontSize = 18, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        RenderOptions.SetBitmapScalingMode(sign, BitmapScalingMode.HighQuality);
        var all = new Grid();
        if (beside == null) all.Children.Add(sign);
        else
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(sign);
            row.Children.Add(new TextBlock { Text = beside, FontSize = 14, MaxWidth = 130, Margin = new Thickness(9, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            all.Children.Add(row);
        }
        string mark = marks && open > 0 && Look.On("barDots") ? Look.Text("barMark") : "";
        if (mark == "Line" || mark == "Dot")
        {
            // At the side of the icon that is nearest to the edge.
            bool line = mark == "Line";
            double length = line ? double.NaN : on ? 16 : 5;
            var sign_ = new Border { CornerRadius = new CornerRadius(1.5), Background = on ? Ui.Accent : Ui.Fill((byte)(line ? 90 : 150)) };
            if (Upright)
            {
                sign_.Width = 3; sign_.Height = length; sign_.HorizontalAlignment = Edge == 0 ? HorizontalAlignment.Left : HorizontalAlignment.Right;
                if (line) { sign_.MinHeight = 30; sign_.Margin = new Thickness(0, 5, 0, 5); } else sign_.VerticalAlignment = VerticalAlignment.Center;
            }
            else
            {
                sign_.Height = 3; sign_.Width = length; sign_.VerticalAlignment = OnTop ? VerticalAlignment.Top : VerticalAlignment.Bottom;
                if (line) { sign_.MinWidth = 30; sign_.Margin = new Thickness(5, 0, 5, 0); } else sign_.HorizontalAlignment = HorizontalAlignment.Center;
            }
            all.Children.Add(sign_);
        }
        Border tile = Tile(all, name, beside == null ? 46 : double.NaN, run);
        tile.Tag = sign;
        if (beside != null) tile.Padding = new Thickness(8, 0, 12, 0);
        if (on) { tile.Background = Ui.Fill(46); tile.BorderBrush = mark == "Frame" ? Ui.Accent : Ui.Fill(40); }
        else if (mark == "Frame") tile.Background = Ui.Fill(26);
        return tile;
    }

    static Open_ Top_(List<Open_> mine) { return mine.OrderBy(w => w.Order).First(); }

    // Opens the app, or brings its window to the front. Pressing again goes to its next window, or puts away the only one.
    void Press(Kept pin, List<Open_> mine)
    {
        if (mine.Count == 0)
        {
            try { pin.Entry.Launch(); Sounds.Play("open"); home.AppMenu.Used(pin.Target); } catch (Exception e) { Note("Could not open " + pin.Label + ": " + e.Message); return; }
            if (!Always) PutAway();
            return;
        }
        int at = mine.FindIndex(w => w.H == lastFront);
        if (at >= 0 && mine.Count == 1 && Always && Native.GetForegroundWindow() == lastFront) { ShowWindowAsync(mine[0].H, 6); return; }
        Activate(at >= 0 ? mine[(at + 1) % mine.Count].H : Top_(mine).H);
    }

    // ---- Closing and keeping, with a right click ----

    static bool Down(int key) { return (GetAsyncKeyState(key) & 0x8000) != 0; }

    void Show(FrameworkElement at)
    {
        choices.PlacementTarget = at;
        lastOver = DateTime.UtcNow;
        choices.IsOpen = true;
        timer.Interval = Quick;
    }

    public void OfferBar(Border face)
    {
        choices.IsOpen = false;
        options.Children.Clear();
        options.Children.Add(Choice("", "Change the bar", delegate { choices.IsOpen = false; home.Menu.Open("Bar"); }));
        options.Children.Add(Choice("", "Task Manager", delegate { choices.IsOpen = false; Ui.Start("taskmgr.exe"); }));
        options.Children.Add(Choice("", "Windows taskbar, for hidden icons", delegate { choices.IsOpen = false; Peek(); }));
        Show(face);
    }

    void Offer(Border tile, Kept pin, List<Open_> mine)
    {
        choices.IsOpen = false;
        ((ToolTip)tile.ToolTip).IsOpen = false;
        options.Children.Clear();
        string name = mine.Count > 0 ? Top_(mine).Title : pin.Label;
        options.Children.Add(Words(pin != null && mine.Count != 1 ? pin.Label : name, 0.65));
        if (mine.Count > 1)
            foreach (Open_ one in mine.Take(8)) { IntPtr h = one.H; options.Children.Add(Choice("", one.Title.Length > 40 ? one.Title.Substring(0, 40) + "…" : one.Title, delegate { choices.IsOpen = false; Activate(h); })); }
        if (pin != null)
        {
            string target = pin.Target;
            AppList list = KeptList;
            int at = list.Entries.FindIndex(e => e.Length > 1 && e[1] == target);
            if (at > 0) options.Children.Add(Choice("", Upright ? "Move up" : "Move to the left", delegate { Shift(target, -1); }));
            if (at >= 0 && at < list.Entries.Count - 1) options.Children.Add(Choice("", Upright ? "Move down" : "Move to the right", delegate { Shift(target, 1); }));
            options.Children.Add(Choice("", "Take off the bar", delegate { choices.IsOpen = false; AppList l = KeptList; l.Entries.RemoveAll(e => e.Length > 1 && e[1] == target); l.Save(); }));
        }
        else
        {
            string[] entry = EntryFor(Top_(mine));
            if (entry != null) options.Children.Add(Choice("", "Keep on the bar", delegate { choices.IsOpen = false; AppList l = KeptList; l.Entries.Add(entry); l.Save(); }));
        }
        if (mine.Count > 0)
        {
            IntPtr top = Top_(mine).H;
            List<IntPtr> same = mine.Count > 1 ? mine.Select(w => w.H).ToList() : OpenWindows(false).Where(w => w.Source == mine[0].Source).Select(w => w.H).ToList();
            options.Children.Add(Choice("", same.Count > 1 ? "Close this window" : "Close", delegate { CloseWindows(new List<IntPtr> { top }, name); }));
            if (same.Count > 1) options.Children.Add(Choice("", "Close all " + same.Count + " windows", delegate { CloseWindows(same, name); }));
            int id = ProcessOf(top);
            // Explorer is also the desktop, so it is only ever asked to close a window.
            if (NameOf(id) != "explorer") options.Children.Add(Choice("", "End task (unsaved work is lost)", delegate { End(id, name); }));
        }
        Show(tile);
    }

    // What is newest in a folder that is kept here. Read in the background, as the disk may be asleep or on another PC.
    async void ShowFolder(Border tile, Kept pin)
    {
        if (choices.PlacementTarget == tile && (DateTime.UtcNow - shut).TotalMilliseconds < 400) return;   // this press has just closed it
        choices.IsOpen = false;
        ((ToolTip)tile.ToolTip).IsOpen = false;
        Action<string, bool> open = delegate(string path, bool folder)
        {
            choices.IsOpen = false;
            try { if (folder) Ui.OpenFolder(path); else Ui.Start(path); Sounds.Play("open"); } catch (Exception e) { Note("Could not open " + FileKind.Shown(Path.GetFileName(path.TrimEnd('\\'))) + ": " + e.Message); return; }
            if (!Always) PutAway();
        };
        options.Children.Clear();
        options.Children.Add(Words(pin.Label, 0.65));
        UIElement wait = Words("Looking", 0.65);
        options.Children.Add(wait);
        options.Children.Add(Choice("\uE838", "Open the folder", delegate { open(pin.Path, true); }));
        Show(tile);
        List<BarFolder.Found> all = null;
        string fault = null;
        try { all = await System.Threading.Tasks.Task.Run(() => BarFolder.Newest(pin.Path, BarFolder.Most)); } catch (Exception e) { fault = e.Message; }
        int at = options.Children.IndexOf(wait);
        if (at < 0) return;   // something else is shown there by now
        options.Children.RemoveAt(at);
        if (fault != null || all.Count == 0) { options.Children.Insert(at, Words(fault ?? "Nothing here", 0.65)); return; }
        foreach (BarFolder.Found one in all) { string path = one.Path; options.Children.Insert(at++, Choice(one.Glyph, FileKind.Shown(one.Name, 40), delegate { open(path, false); })); }
    }

    public void KeepFolder(string folder)
    {
        AppList list = KeptList;
        string[] entry = BarFolder.Entry(folder);
        if (list.Entries.Any(e => e.Length > 1 && e[1].Equals(entry[1], StringComparison.OrdinalIgnoreCase))) return;
        list.Entries.Add(entry); list.Save();
    }

    void Shift(string target, int step)
    {
        choices.IsOpen = false;
        AppList list = KeptList;
        int at = list.Entries.FindIndex(e => e.Length > 1 && e[1] == target), to = at + step;
        if (at < 0 || to < 0 || to >= list.Entries.Count) return;
        string[] one = list.Entries[at];
        list.Entries.RemoveAt(at); list.Entries.Insert(to, one); list.Save();
    }

    // How to open this app again: by its name in the Start menu, or else by its file. Null when neither is known.
    static string[] EntryFor(Open_ w)
    {
        int id = ProcessOf(w.H);
        string own = IdOf(w.H, id), program = ProgramOf(id);
        var best = AppEntry.StartMenuApps().Select(a => new { a.Key, Score = Fits(a.Value.StartsWith(Folder_, StringComparison.OrdinalIgnoreCase) ? a.Value.Substring(Folder_.Length) : "", "", own, "") }).FirstOrDefault(a => a.Score == 3);
        if (best == null)
            best = AppEntry.StartMenuApps().Select(a => new { a.Key, Score = Fits("", TargetOf(a.Value), own, program) }).Where(a => a.Score > 0).OrderByDescending(a => a.Score).FirstOrDefault();
        if (best != null) return new[] { FirstRun.Label(best.Key), "app:" + best.Key };
        if (program == "" || program.Contains("|") || own.Contains("!")) return null;
        return new[] { Path.GetFileNameWithoutExtension(program), program, program };
    }

    // ---- For the widget with the open programs ----

    public class Running { public IntPtr Window; public string Title; public ImageSource Icon; }
    public List<Running> Programs() { return OpenWindows(false).Select(w => new Running { Window = w.H, Title = w.Title, Icon = IconOf(w.Source) }).ToList(); }
    public void Bring(IntPtr window) { Activate(window); }
    // False for a program with administrator rights, which takes no orders from others.
    public static bool AskToClose(IntPtr window) { return PostMessage(window, 0x10, IntPtr.Zero, IntPtr.Zero) || Marshal.GetLastWin32Error() != 5; }

    // Asks like the X in the corner does, so a program can still ask about saving.
    void CloseWindows(List<IntPtr> all, string name)
    {
        bool refused = false;
        foreach (IntPtr h in all) refused |= !AskToClose(h);
        if (refused) Refuse(name); else choices.IsOpen = false;
        lastList = DateTime.MinValue;
    }

    void End(int id, string name)
    {
        choices.IsOpen = false;
        try { using (Process p = Process.GetProcessById(id)) p.Kill(); }
        catch (ArgumentException) { }            // already gone
        catch (InvalidOperationException) { }
        catch (System.ComponentModel.Win32Exception) { Refuse(name); }
        lastList = DateTime.MinValue;
    }

    void Refuse(string name)
    {
        options.Children.Clear();
        options.Children.Add(Words(name + " runs as administrator or is protected. Close it in its own window or in Task Manager.", 1));
        lastOver = DateTime.UtcNow;
        choices.IsOpen = true;
    }

    public static TextBlock Words(string text, double opacity)
    {
        return new TextBlock { Text = text, FontSize = 14, Opacity = opacity, MaxWidth = 300, Margin = new Thickness(12, 7, 12, 7), TextWrapping = opacity < 1 ? TextWrapping.NoWrap : TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis };
    }

    public static Border Choice(string glyph, string name, Action run)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(new TextBlock { Text = glyph, FontFamily = Ui.Icons, FontSize = 14, Width = 26, VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(new TextBlock { Text = name, FontSize = 15, VerticalAlignment = VerticalAlignment.Center });
        var line = new PressBox { Height = 38, Padding = new Thickness(12, 0, 18, 0), CornerRadius = new CornerRadius(11), Background = Ui.Fill(1), Cursor = Cursors.Hand, Child = row };
        System.Windows.Automation.AutomationProperties.SetName(line, name);
        line.MouseEnter += delegate { line.Background = Ui.Fill(34); };
        line.MouseLeave += delegate { line.Background = Ui.Fill(1); };
        line.MouseLeftButtonUp += delegate { run(); };
        return line;
    }

    // The program behind a window. A store app sits in a frame that belongs to another process.
    public static string ProgramBehind(IntPtr h) { return h == IntPtr.Zero ? "" : ProgramOf(ProcessOf(h)); }
    public static int ProcessOf(IntPtr h)
    {
        int id;
        GetWindowThreadProcessId(h, out id);
        if (ClassOf(h) != "ApplicationFrameWindow") return id;
        IntPtr inner = Native.FindWindowEx(h, IntPtr.Zero, "Windows.UI.Core.CoreWindow", null);
        if (inner != IntPtr.Zero) GetWindowThreadProcessId(inner, out id);
        return id;
    }

    static string NameOf(int id)
    {
        try { using (Process p = Process.GetProcessById(id)) return p.ProcessName.ToLowerInvariant(); } catch (ArgumentException) { return ""; }
    }

    void Activate(IntPtr h)
    {
        if (IsIconic(h)) ShowWindowAsync(h, 9);
        Native.SetForegroundWindow(h);
        if (!Always) PutAway();
    }
    // After something was chosen, on whichever screen.
    void PutAway() { lastWanted = DateTime.MinValue; Hide(); foreach (SecondBar one in others) one.Away(); }

    // Store apps are found by their app id, all others by their program file.
    static string IconSource(IntPtr h)
    {
        int id = ProcessOf(h);
        string store = StoreId(id);
        return store != "" ? "shell:AppsFolder\\" + store : ProgramOf(id);
    }

    static string StoreId(int id) { return Ask(id, delegate(IntPtr p, StringBuilder text, ref int size) { return GetApplicationUserModelId(p, ref size, text) == 0; }); }
    public static string ProgramOf(int id) { return Ask(id, delegate(IntPtr p, StringBuilder text, ref int size) { return QueryFullProcessImageName(p, 0, text, ref size); }); }

    delegate bool Question(IntPtr process, StringBuilder text, ref int size);
    static string Ask(int id, Question question)
    {
        IntPtr process = OpenProcess(0x1000, false, id);
        if (process == IntPtr.Zero) return "";
        try
        {
            int size = 512;
            var text = new StringBuilder(size);
            return question(process, text, ref size) ? text.ToString() : "";
        }
        finally { CloseHandle(process); }
    }

    // A web page shown as an app, such as KB.Setup, runs in the browser but has an icon of its own.
    static string OwnIcon(IntPtr h, string title)
    {
        if (ClassOf(h) != "Chrome_WidgetWin_1" || title.EndsWith("Edge") || title.EndsWith("Chrome")) return "";
        string program = Path.GetFileName(IconSource(h)).ToLowerInvariant();
        IntPtr icon;
        if (program != "msedge.exe" && program != "chrome.exe" || SendMessageTimeout(h, 0x7F, (IntPtr)1, IntPtr.Zero, 2, 100, out icon) == IntPtr.Zero || icon == IntPtr.Zero) return "";
        return "|" + icon;
    }

    ImageSource IconOf(string source)
    {
        ImageSource icon;
        if (source == "" || icons.TryGetValue(source, out icon)) return source == "" ? null : icons[source];
        int own = source.IndexOf('|');
        if (own >= 0)
        {
            try
            {
                icon = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon((IntPtr)long.Parse(source.Substring(own + 1)), Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                icon.Freeze();
                return icons[source] = icon;
            }
            catch (Exception) { return IconOf(source.Substring(0, own)); }   // the window has just closed
        }
        var entry = new AppEntry { IconFile = source };
        try { entry.LoadIcon(); } catch (Exception) { }   // the tile then shows a letter
        return icons[source] = entry.Icon;
    }

    // ---- Parts ----

    public static void Keys(byte key)
    {
        Native.keybd_event(0x5B, 0, 1, IntPtr.Zero); Native.keybd_event(key, 0, 0, IntPtr.Zero);
        Native.keybd_event(key, 0, 2, IntPtr.Zero); Native.keybd_event(0x5B, 0, 3, IntPtr.Zero);
    }

    static UIElement Line() { return new Border { Width = Upright ? 26 : 1, Height = Upright ? 1 : 26, Background = Ui.Fill(40), Margin = Upright ? new Thickness(0, 8, 0, 8) : new Thickness(8, 0, 8, 0) }; }

    // A button that opens one of the small windows, which then stands at that button.
    Border Opens(string panel, Func<Action, Border> make) { Border b = null; return b = make(delegate { home.OpenPanel(panel, b); }); }

    static Border Glyph(string glyph, string name, Action run)
    {
        return Tile(new TextBlock { Text = glyph, FontFamily = Ui.Icons, FontSize = 18, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }, name, 46, run);
    }

    public static ToolTip Tip(string name, System.Windows.Controls.Primitives.PlacementMode where)
    {
        return new ToolTip
        {
            Content = name, Foreground = Ui.Fore, Background = Ui.Panel, BorderBrush = Ui.Fill(60),
            Padding = new Thickness(10, 6, 10, 6), FontSize = 14, MaxWidth = 500, Placement = where
        };
    }

    static Border Tile(UIElement face, string name, double width, Action run)
    {
        var tile = new PressBox
        {
            Width = width, Height = 44, Margin = new Thickness(2, 0, 2, 0), Padding = new Thickness(double.IsNaN(width) ? 12 : 0, 0, double.IsNaN(width) ? 12 : 0, 0),
            CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(2), BorderBrush = Brushes.Transparent, Background = Ui.Fill(1), Cursor = Cursors.Hand, Child = face
        };
        if (Upright)
        {
            bool tall = double.IsNaN(width);   // as high as what is in it
            tile.Width = 44; tile.Height = tall ? double.NaN : 44; tile.Margin = new Thickness(0, 2, 0, 2); tile.Padding = new Thickness(0, tall ? 8 : 0, 0, tall ? 8 : 0);
        }
        tile.ToolTip = Tip(name, Inward);
        System.Windows.Automation.AutomationProperties.SetName(tile, name);
        Brush rest = null;
        tile.MouseEnter += delegate { rest = tile.Background; tile.Background = Ui.Fill(64); };
        tile.MouseLeave += delegate { if (rest != null) tile.Background = rest; };
        tile.MouseLeftButtonUp += delegate { run(); };
        Ui.Press(tile);
        return tile;
    }
}
