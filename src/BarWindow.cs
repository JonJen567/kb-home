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
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] public static extern IntPtr GetWindowLong(IntPtr h, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] public static extern IntPtr SetWindowLong(IntPtr h, int index, IntPtr value);
    [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h, int key, byte alpha, int flags);

    static IEnumerable<IntPtr> All()
    {
        IntPtr h = Native.FindWindow("Shell_TrayWnd", null);
        if (h != IntPtr.Zero) yield return h;
        for (h = IntPtr.Zero; (h = Native.FindWindowEx(IntPtr.Zero, h, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero; ) yield return h;
    }

    // Cheap to call often: it only acts on a taskbar that is not in the wanted state, such as a new one after Explorer restarts.
    public static void Hide(bool hide)
    {
        bool changed = false;
        foreach (IntPtr h in All())
        {
            int style = (int)GetWindowLong(h, -20);
            if (((style & ClickThrough) != 0) == hide) continue;
            changed = true;
            SetWindowLong(h, -20, (IntPtr)(hide ? style | Layered | ClickThrough : (style | Layered) & ~ClickThrough));
            SetLayeredWindowAttributes(h, 0, (byte)(hide ? 0 : 255), 2);
        }
        if (changed) Desktop.HideTaskbar = hide;   // lets other windows use the space
    }
}

// Space at an edge of the main screen that no maximised window lies under, as Windows gives its own taskbar. Windows takes it
// back by itself when the window it belongs to is gone.
class KeptSpace
{
    [StructLayout(LayoutKind.Sequential)]
    struct Data { public int size; public IntPtr window; public uint message, edge; public Native.RECT rect; public IntPtr state; }
    [DllImport("shell32.dll")] static extern IntPtr SHAppBarMessage(uint message, ref Data data);

    [DllImport("user32.dll")] static extern bool SystemParametersInfo(int what, int size, out Native.RECT rect, int flags);

    IntPtr window;
    Native.RECT had;
    bool atTop;
    int tries;
    DateTime checkedAt;

    // Windows can forget the space while its own taskbar is being hidden, so this asks for it again when it is not kept.
    public void Check()
    {
        Native.RECT free;
        if (window == IntPtr.Zero || (DateTime.UtcNow - checkedAt).TotalSeconds < 2) return;
        checkedAt = DateTime.UtcNow;
        if (!SystemParametersInfo(0x30, 0, out free, 0)) return;
        if (atTop ? free.top >= had.bottom : free.bottom <= had.top) { tries = 0; return; }
        if (++tries > 5) return;
        IntPtr h = window;
        Free(); Set(h);
    }

    // From and to are measured from the edge, in the points of the screen.
    public void Take(IntPtr h, bool top, int from, int to)
    {
        System.Drawing.Rectangle all = System.Windows.Forms.Screen.PrimaryScreen.Bounds;
        var want = new Native.RECT { left = all.Left, right = all.Right, top = top ? all.Top + from : all.Bottom - to, bottom = top ? all.Top + to : all.Bottom - from };
        if (window == h && had.top == want.top && had.bottom == want.bottom && had.left == want.left && had.right == want.right) return;
        had = want; atTop = top; tries = 0;
        Set(h);
    }
    void Set(IntPtr h)
    {
        var d = new Data { size = Marshal.SizeOf(typeof(Data)), window = h, message = 0x8000 + 77, edge = atTop ? 1u : 3u };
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
    public string Line { get { return Label + " | " + Target; } }
}

// The bar, in the look of the home screen. It comes up together with the app menu, is always there, or waits at the edge.
class BarWindow : Window
{
    readonly HomeWindow home;
    readonly StackPanel windows = new StackPanel { Orientation = Orientation.Horizontal };
    readonly TextBlock clock = new TextBlock { FontSize = 17, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Right }, date = new TextBlock { FontSize = 12, Opacity = 0.7, TextAlignment = TextAlignment.Right };
    readonly Border face = new Border { BorderBrush = Ui.Fill(40), Background = Ui.Bar };
    readonly Grid room = new Grid();   // a little larger than the bar, for icons that grow
    readonly KeptSpace space = new KeptSpace();
    TopLine line;
    // Often only while something can happen. Otherwise Windows tells when another window comes to the front.
    static readonly TimeSpan Quick = TimeSpan.FromMilliseconds(50), Watchful = TimeSpan.FromMilliseconds(100), Slow = TimeSpan.FromSeconds(1);
    readonly DispatcherTimer timer = new DispatcherTimer { Interval = Slow }, quiet = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.2) };
    delegate void FrontChanged(IntPtr hook, uint what, IntPtr h, int part, int child, uint thread, uint time);
    [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint from, uint to, IntPtr module, FrontChanged run, int process, int thread, int flags);
    [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
    FrontChanged front;   // kept here, or the garbage collector removes it
    IntPtr watch;
    bool? enabled;
    readonly Dictionary<string, ImageSource> icons = new Dictionary<string, ImageSource>();
    readonly Dictionary<IntPtr, bool> startWindows = new Dictionary<IntPtr, bool>();
    string shown = "";
    IntPtr handle, lastFront;
    DateTime lastWanted, lastList, peekUntil, lastOver;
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
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern void keybd_event(byte key, byte scan, int flags, IntPtr extra);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attribute, out int value, int size);
    [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h, int message, IntPtr w, IntPtr l, int flags, int wait, out IntPtr result);
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(int access, bool inherit, int id);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder name, ref int size);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetApplicationUserModelId(IntPtr process, ref int size, StringBuilder id);

    public BarWindow(HomeWindow owner)
    {
        home = owner;
        Title = "KB.Home bar";
        Flat(this);
        room.Children.Add(face);
        Content = room;
        choices.Child = Sheet(options);
        note.Child = Sheet(noteText);
        IsVisibleChanged += delegate { if (!IsVisible) choices.IsOpen = note.IsOpen = false; };
        SizeChanged += delegate { Place(); };
        timer.Tick += delegate { Tick(); };
        quiet.Tick += delegate { quiet.Stop(); note.IsOpen = false; };
        face.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e) { if (!e.Handled) OfferBar(); };
        MouseWheel += delegate(object s, MouseWheelEventArgs e) { if (Look.On("barScroll")) Louder(e.Delta > 0 ? 1 : -1); };
        windows.MouseMove += delegate { Grow(true); };
        windows.MouseLeave += delegate { Grow(false); };
        Build();
    }

    // A window without a frame that lies over the others and is in no list of windows.
    public static void Flat(Window w)
    {
        w.WindowStyle = WindowStyle.None; w.AllowsTransparency = true; w.Background = Brushes.Transparent; w.ResizeMode = ResizeMode.NoResize;
        w.ShowInTaskbar = false; w.ShowActivated = false; w.Topmost = true;
        w.WindowStartupLocation = WindowStartupLocation.Manual; w.UseLayoutRounding = true;
        Fonts.Wear(w); w.Foreground = Ui.Fore;
        w.SourceInitialized += delegate
        {
            IntPtr h = new WindowInteropHelper(w).Handle;
            WindowsTaskbar.SetWindowLong(h, -20, (IntPtr)((int)WindowsTaskbar.GetWindowLong(h, -20) | 0x08000000 | 0x80));   // a click does not take the keyboard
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

    static string When { get { return Look.Text("barShow"); } }
    static bool Always { get { return When == "Always"; } }
    static bool OnTop { get { return Look.Text("barPlace") == "Top"; } }
    static bool Wide { get { return Look.Text("barShape") == "Full width"; } }
    static double Large { get { string s = Look.Text("barSize"); return Look.Size * (s == "Small" ? 0.8 : s == "Large" ? 1.25 : 1); } }
    static double Gap { get { return Wide ? 0 : 4; } }
    static double Thick { get { return (Wide ? 53 : 58) * Large; } }
    bool HasLine { get { return Enabled && Look.On("topLine"); } }
    double LineHigh { get { return HasLine ? Math.Round(TopLine.High * Look.Size) : 0; } }

    // How far from its edge something has to stay to be clear of the bar, for the app menu.
    public bool Above { get { return Enabled && OnTop; } }
    public double Clear { get { return (Above ? LineHigh : 0) + (Enabled ? Thick + Gap + 12 : 74); } }
    public double ClearTop { get { return Above ? Clear : LineHigh + 12; } }
    // What the bar takes from the screen all the time.
    public double Foot { get { return Enabled && Always && !OnTop ? Thick + 2 * Gap : 0; } }
    public double Head { get { return LineHigh + (Enabled && Always && OnTop ? Thick + 2 * Gap : 0); } }

    // Puts the parts together the way they are chosen.
    void Build()
    {
        foreach (UIElement part in new UIElement[] { windows, clock, date }) { var old = VisualTreeHelper.GetParent(part) as Panel ?? LogicalTreeHelper.GetParent(part) as Panel; if (old != null) old.Children.Remove(part); }
        var first = new StackPanel { Orientation = Orientation.Horizontal }; var last = new StackPanel { Orientation = Orientation.Horizontal };
        if (Look.On("barHome")) first.Children.Add(Glyph("", "Home screen", delegate { Keys(0x44); }));   // Windows+D
        if (Look.On("barApps")) first.Children.Add(Glyph("", "All apps", delegate { home.AppMenu.Toggle(); }));
        if (Look.On("barMenu")) last.Children.Add(Glyph("", "Menu", home.OpenMenu));
        if (Look.On("barQuick")) last.Children.Add(Glyph("", "Network, sound and Bluetooth", delegate { Keys(0x41); }));   // Windows+A
        if (Look.On("barTray")) last.Children.Add(Glyph("", "Windows taskbar, for hidden icons", Peek));
        var time = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        if (Look.On("barClock")) time.Children.Add(clock);
        if (Look.On("barDate")) time.Children.Add(date);
        if (time.Children.Count > 0) last.Children.Add(Tile(time, "Notifications and calendar", double.NaN, delegate { Keys(0x4E); }));   // Windows+N

        string side = Look.Text("barSide");
        if (Wide)
        {
            // Like a taskbar: the apps where they were wanted, and the rest at the right end.
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = side == "Left" ? HorizontalAlignment.Left : side == "Right" ? HorizontalAlignment.Right : HorizontalAlignment.Center };
            row.Children.Add(first); row.Children.Add(windows);
            last.HorizontalAlignment = side == "Right" ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            var all = new Grid(); all.Children.Add(row); all.Children.Add(last);
            face.Child = all;
        }
        else
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(first);
            if (first.Children.Count > 0) row.Children.Add(Line());
            row.Children.Add(windows);
            if (last.Children.Count > 0) { row.Children.Add(Line()); row.Children.Add(last); }
            face.Child = row;
        }
        face.Padding = new Thickness(Wide ? 10 : 8, Wide ? 4 : 6, Wide ? 10 : 8, Wide ? 4 : 6);
        face.BorderThickness = Wide ? new Thickness(0, OnTop ? 0 : 1, 0, OnTop ? 1 : 0) : new Thickness(1);
        face.CornerRadius = new CornerRadius(Wide ? 0 : 24 * Look.Corner);
        double more = Look.On("barGrow") ? 8 : 0;
        face.Margin = new Thickness(0, OnTop ? 0 : more, 0, OnTop ? more : 0);
        face.SetValue(System.Windows.Documents.TextElement.ForegroundProperty, Ui.Fore);
        room.LayoutTransform = Large == 1 ? Transform.Identity : new ScaleTransform(Large, Large);
        SizeToContent = Wide ? SizeToContent.Height : SizeToContent.WidthAndHeight;
        if (Wide) Width = SystemParameters.PrimaryScreenWidth;
        choices.Placement = note.Placement = OnTop ? System.Windows.Controls.Primitives.PlacementMode.Bottom : System.Windows.Controls.Primitives.PlacementMode.Top;
        choices.VerticalOffset = note.VerticalOffset = OnTop ? 10 : -10;
        shown = ""; kept = null;
    }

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
        front = delegate { lastList = DateTime.MinValue; Tick(); };
        watch = SetWinEventHook(3, 3, IntPtr.Zero, front, 0, 0, 0);
        timer.Start();
        Hold(); Tick();
    }

    public void Stop() { timer.Stop(); UnhookWinEvent(watch); space.Free(); if (line != null) line.End(); WindowsTaskbar.Hide(false); Close(); }

    // Keeps the place of the bar free, and shows or takes away the line at the top.
    void Hold()
    {
        if (handle == IntPtr.Zero) return;
        double k = PresentationSource.FromVisual(this) == null ? 1 : PresentationSource.FromVisual(this).CompositionTarget.TransformToDevice.M11;
        if (HasLine && line == null) line = new TopLine(home, this);
        else if (!HasLine && line != null) { line.End(); line = null; }
        if (line != null) line.Place(k);
        if (Enabled && Always) space.Take(handle, OnTop, (int)Math.Round((OnTop ? LineHigh : 0) * k), (int)Math.Round(((OnTop ? LineHigh : 0) + Thick + 2 * Gap) * k)); else space.Free();
    }

    void Place()
    {
        string side = Look.Text("barSide");
        double wide = SystemParameters.PrimaryScreenWidth;
        if (Wide) Width = wide;
        Left = Wide ? 0 : side == "Left" ? Gap : side == "Right" ? wide - ActualWidth - Gap : Math.Round((wide - ActualWidth) / 2);
        Top = OnTop ? LineHigh + Gap : SystemParameters.PrimaryScreenHeight - ActualHeight - Gap;
    }

    // Together with the app menu, not a moment after it.
    public void Raise() { if (!Enabled || Ui.Still || DateTime.Now < peekUntil) return; lastWanted = DateTime.Now; Tick(); }

    void Tick()
    {
        if (handle == IntPtr.Zero) return;
        Follow();
        bool busy = choices.IsOpen || DateTime.Now < peekUntil || !Always && (IsVisible || (DateTime.Now - lastWanted).TotalSeconds < 1);
        TimeSpan pace = !Enabled ? Slow : busy ? Quick : When == "At the edge" && !filled ? Watchful : Slow;
        if (timer.Interval != pace) timer.Interval = pace;
    }

    IntPtr taskbar;   // of Windows
    bool filled;   // a game or a film has the whole screen

    void Follow()
    {
        if (!Enabled) return;
        IntPtr front = Native.GetForegroundWindow();
        DateTime now = DateTime.Now;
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
        if (tray != IntPtr.Zero && tray != taskbar) { if (taskbar != IntPtr.Zero) { space.Free(); if (line != null) line.Free(); Hold(); } taskbar = tray; }

        space.Check();
        if (line != null) line.Check();

        bool start = IsStart(front) || home.AppMenu.IsVisible;
        filled = FillsScreen(front);
        if (choices.IsOpen)
        {
            // The bar never takes the keyboard, so Windows does not tell it about clicks elsewhere.
            bool over = choices.Child.IsMouseOver;
            if (over || IsMouseOver) lastOver = now;
            if (!over && (Down(1) || Down(2)) || Down(0x1B) || (now - lastOver).TotalSeconds > 3) choices.IsOpen = false;
            else lastWanted = now;
        }
        if (start || Over(mouse) && (!filled || When == "With the app menu")) lastWanted = now;
        if (When == "At the edge" && !filled && AtEdge(mouse)) lastWanted = now;
        if (!start && front != handle && front != IntPtr.Zero && front != home.AppMenu.Handle) lastFront = front;
        bool wanted = (now - lastWanted).TotalMilliseconds < (When == "At the edge" ? 400 : 250) || Always && !filled;
        if (line != null) line.Show(!filled || start, lastFront);
        if (wanted && !choices.IsOpen && (!IsVisible || (now - lastList).TotalSeconds > 0.9)) { lastList = now; Fill(); }
        if (wanted && !IsVisible) { Ui.Appear(this); Place(); }
        else if (!wanted && IsVisible) Hide();
    }

    // By the place of the mouse: WPF does not notice when it leaves while the bar is hidden.
    bool Over(System.Drawing.Point mouse)
    {
        Native.RECT r;
        return IsVisible && Native.GetWindowRect(handle, out r) && mouse.X >= r.left && mouse.X < r.right && mouse.Y >= r.top && mouse.Y < r.bottom;
    }

    // The mouse touches the edge where the bar waits, or is still near the bar. Not while something is being dragged.
    bool AtEdge(System.Drawing.Point mouse)
    {
        System.Drawing.Rectangle all = System.Windows.Forms.Screen.PrimaryScreen.Bounds;
        if (!all.Contains(mouse)) return false;
        int away = OnTop ? mouse.Y - all.Top : all.Bottom - 1 - mouse.Y;
        return IsVisible ? away < (LineHigh + Thick + 24) * all.Height / SystemParameters.PrimaryScreenHeight : away < 2 && !Down(1) && !Down(2);
    }

    // True for a game or a film, but not for an ordinary window that is maximised, and not for parts of Windows itself.
    bool FillsScreen(IntPtr h)
    {
        Native.RECT r;
        int id;
        if (h == IntPtr.Zero || !Native.GetWindowRect(h, out r)) return false;
        System.Drawing.Rectangle all = System.Windows.Forms.Screen.PrimaryScreen.Bounds;
        if (r.left > all.Left || r.top > all.Top || r.right < all.Right || r.bottom < all.Bottom) return false;
        if (IsZoomed(h) && ((int)WindowsTaskbar.GetWindowLong(h, -16) & 0x40000) != 0) return false;
        GetWindowThreadProcessId(h, out id);
        return id != Process.GetCurrentProcess().Id && !Shell.Contains(ClassOf(h));
    }
    static readonly string[] Shell = { "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "Windows.UI.Core.CoreWindow", "XamlExplorerHostIslandWindow", "MultitaskingViewFrame", "ForegroundStaging", "TaskSwitcherWnd" };

    // Shows Windows' taskbar until the mouse leaves it.
    public void Peek()
    {
        Hide(); lastWanted = DateTime.MinValue;
        peekUntil = DateTime.Now.AddSeconds(4);
        timer.Interval = Quick;
        WindowsTaskbar.Hide(false);
    }

    // ---- The volume, with the wheel ----

    void Louder(int step)
    {
        try
        {
            float now = Math.Max(0, Math.Min(1, (float)Math.Round(Volume.Get() + step * 0.02, 2)));
            Volume.Set(now);
            if (step > 0 && Volume.Muted) Volume.Muted = false;
            Note("Volume " + Math.Round(now * 100) + " %");
        }
        catch (Exception) { Note("No speakers found"); }
    }

    void Note(string text)
    {
        noteText.Text = text;
        note.Child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        note.PlacementTarget = face;
        note.HorizontalOffset = (face.ActualWidth * Large - note.Child.DesiredSize.Width) / 2;
        note.IsOpen = true;
        quiet.Stop(); quiet.Start();
    }

    // ---- Icons that grow under the mouse ----

    void Grow(bool over)
    {
        if (!Look.On("barGrow")) return;
        bool still = Ui.Still || !SystemParameters.ClientAreaAnimation;
        foreach (Border tile in windows.Children.OfType<Border>())
        {
            var icon = tile.Tag as FrameworkElement;
            if (icon == null) continue;
            double away = over ? Math.Abs(Mouse.GetPosition(tile).X - tile.ActualWidth / 2) : 999, to = Size(away);
            var scale = icon.RenderTransform as ScaleTransform;
            if (scale == null || scale.IsFrozen) { icon.RenderTransformOrigin = new Point(0.5, OnTop ? 0 : 1); icon.RenderTransform = scale = new ScaleTransform(1, 1); }
            foreach (DependencyProperty p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty })
                if (still) scale.SetValue(p, to); else scale.BeginAnimation(p, new System.Windows.Media.Animation.DoubleAnimation(to, TimeSpan.FromMilliseconds(90)));
        }
    }
    // Largest right under the mouse, and as it was two icons away.
    public static double Size(double away) { return away >= 100 ? 1 : 1 + 0.6 * Math.Cos(away / 100 * Math.PI / 2); }

    static string ClassOf(IntPtr h)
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
            try { using (Process p = Process.GetProcessById(id)) name = p.ProcessName; } catch (ArgumentException) { }
            yes = ClassOf(h) == "Windows.UI.Core.CoreWindow" && (name == "StartMenuExperienceHost" || name == "SearchHost");
            if (startWindows.Count > 500) startWindows.Clear();
            startWindows[h] = yes;
        }
        return yes && !Cloaked(h);
    }

    static bool Cloaked(IntPtr h) { int c; return DwmGetWindowAttribute(h, 14, out c, 4) == 0 && c != 0; }

    // ---- Open windows ----

    static bool InTaskbar(IntPtr h)
    {
        int style = (int)WindowsTaskbar.GetWindowLong(h, -20);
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
        SetForegroundWindow(best);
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
    public static int Fits(string id, string program, string windowId, string windowProgram)
    {
        if (id != "" && id.Equals(windowId, StringComparison.OrdinalIgnoreCase)) return 3;
        // A web page shown as an app runs in the browser, but is another app than the browser.
        if (program == "" || windowProgram == "" || windowId.Contains("_crx_") || windowId.Contains("!") || id.Contains("_crx_") || program.EndsWith("_proxy.exe", StringComparison.OrdinalIgnoreCase)) return 0;
        if (program.Equals(windowProgram, StringComparison.OrdinalIgnoreCase)) return 2;
        string folder = Path.GetDirectoryName(program) + "\\", inner = Path.GetDirectoryName(windowProgram) + "\\";
        bool further = inner.Length > folder.Length && inner.StartsWith(folder, StringComparison.OrdinalIgnoreCase) && inner.IndexOf("\\steamapps\\", StringComparison.OrdinalIgnoreCase) < 0;
        return further && Path.GetFileName(windowProgram).StartsWith(Path.GetFileNameWithoutExtension(program), StringComparison.OrdinalIgnoreCase) ? 1 : 0;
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

    class Open_ { public IntPtr H; public string Title, Source, Id, Program; public int Order; }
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
            var one = new Open_ { H = h, Title = title.ToString(), Source = IconSource(h, id) + OwnIcon(h, title.ToString()), Order = open.Count };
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
        clock.Text = Look.Time(DateTime.Now); date.Text = Look.ShortDate(DateTime.Now);
        if (Ui.Still) { Example(); return; }
        List<Kept> pins = Pins();
        List<Open_> open = OpenWindows(pins.Count > 0);
        bool group = Look.On("barGroup"), names = Look.On("barNames");
        var tiles = Tiles(pins.Count, open.Count, (p, w) => Belongs(pins[p], open[w].Id, open[w].Program), w => open[w].Source, group);
        // As many as there is room for beside the buttons.
        int most = Math.Max(6, (int)((SystemParameters.PrimaryScreenWidth / Large - 470) / (names ? 130 : 50)));
        if (tiles.Count > most) tiles = tiles.Take(most).ToList();

        string now = lastFront + "|" + string.Join("|", tiles.Select(t => t.Key + ":" + string.Join(",", t.Value.Select(w => open[w].H + open[w].Title + open[w].Source))));
        if (now == shown) return;
        shown = now;
        windows.Children.Clear();
        foreach (var t in tiles)
        {
            Kept pin = t.Key < 0 ? null : pins[t.Key];
            List<Open_> mine = t.Value.Select(w => open[w]).ToList();
            ImageSource icon = pin != null ? PinIcon(pin) : IconOf(mine[0].Source);
            bool on = mine.Any(w => w.H == lastFront);
            string name = mine.Count == 1 ? mine[0].Title : pin != null ? pin.Label : mine[0].Title + " and " + (mine.Count - 1) + " more";
            Border tile = AppTile(icon, name, names && mine.Count > 0 ? (pin != null ? pin.Label : mine[0].Title) : null, mine.Count, on, pins.Count > 0, delegate { Press(pin, mine); });
            tile.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; Offer(tile, pin, mine); };
            tile.MouseDown += delegate(object s, MouseButtonEventArgs e) { if (e.ChangedButton == MouseButton.Middle && Look.On("barMiddle") && mine.Count > 0) CloseWindows(new List<IntPtr> { Top_(mine).H }, name); };
            windows.Children.Add(tile);
        }
    }

    ImageSource PinIcon(Kept pin)
    {
        ImageSource ready = AppsWindow.Picture(AppEntry.IconFileOf(pin.Path));
        return ready ?? IconOf(string.IsNullOrEmpty(pin.Entry.IconFile) ? pin.Path : pin.Entry.IconFile);
    }

    // For test pictures: what is in the row of apps, and never what is open on this PC.
    void Example()
    {
        windows.Children.Clear();
        int i = 0;
        foreach (Item item in home.AppItems.Take(8))
        {
            bool open = i < 3;
            windows.Children.Add(AppTile(item.Image, item.Label, open && Look.On("barNames") ? item.Label : null, open ? 1 : 0, i++ == 1, true, delegate { }));
        }
        if (Look.On("barGrow") && windows.Children.Count > 3)
            for (i = 0; i < windows.Children.Count; i++)
            {
                var icon = (FrameworkElement)((Border)windows.Children[i]).Tag;
                icon.RenderTransformOrigin = new Point(0.5, OnTop ? 0 : 1); icon.RenderTransform = new ScaleTransform(Size(Math.Abs(i - 3) * 50), Size(Math.Abs(i - 3) * 50));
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
        if (marks && open > 0 && Look.On("barDots"))
            all.Children.Add(new Border { Width = on ? 16 : 5, Height = 3, CornerRadius = new CornerRadius(1.5), Background = on ? Ui.Accent : Ui.Fill(150), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = OnTop ? VerticalAlignment.Top : VerticalAlignment.Bottom });
        Border tile = Tile(all, name, beside == null ? 46 : double.NaN, run);
        tile.Tag = sign;
        if (beside != null) tile.Padding = new Thickness(8, 0, 12, 0);
        if (on) { tile.Background = Ui.Fill(46); tile.BorderBrush = Ui.Fill(40); }
        return tile;
    }

    static Open_ Top_(List<Open_> mine) { return mine.OrderBy(w => w.Order).First(); }

    // Opens the app, or brings its window to the front. Pressing again goes to its next window, or puts away the only one.
    void Press(Kept pin, List<Open_> mine)
    {
        if (mine.Count == 0)
        {
            try { pin.Entry.Launch(); Sounds.Play("open"); home.AppMenu.Used(pin.Target); } catch (Exception e) { Note("Could not open " + pin.Label + ": " + e.Message); return; }
            if (!Always) { lastWanted = DateTime.MinValue; Hide(); }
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
        lastOver = DateTime.Now;
        choices.IsOpen = true;
        timer.Interval = Quick;
    }

    void OfferBar()
    {
        choices.IsOpen = false;
        options.Children.Clear();
        options.Children.Add(Choice("", "Change the bar", delegate { choices.IsOpen = false; home.Menu.Open("Bar"); }));
        options.Children.Add(Choice("", "Task Manager", delegate { choices.IsOpen = false; Process.Start(new ProcessStartInfo("taskmgr.exe") { UseShellExecute = true }); }));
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
            if (at > 0) options.Children.Add(Choice("", "Move to the left", delegate { Shift(target, -1); }));
            if (at >= 0 && at < list.Entries.Count - 1) options.Children.Add(Choice("", "Move to the right", delegate { Shift(target, 1); }));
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
            best = AppEntry.StartMenuApps().Select(a => new { a.Key, Score = Fits("", Text(a.Value, LinkTarget), own, program) }).Where(a => a.Score > 0).OrderByDescending(a => a.Score).FirstOrDefault();
        if (best != null) return new[] { FirstRun.Label(best.Key), "app:" + best.Key };
        if (program == "" || program.Contains("|") || own.Contains("!")) return null;
        return new[] { Path.GetFileNameWithoutExtension(program), program, program };
    }

    // Asks like the X in the corner does, so a program can still ask about saving.
    void CloseWindows(List<IntPtr> all, string name)
    {
        bool refused = false;
        foreach (IntPtr h in all) if (!PostMessage(h, 0x10, IntPtr.Zero, IntPtr.Zero) && Marshal.GetLastWin32Error() == 5) refused = true;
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
        lastOver = DateTime.Now;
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
        var line = new Border { Height = 38, Padding = new Thickness(12, 0, 18, 0), CornerRadius = new CornerRadius(11), Background = Ui.Fill(1), Cursor = Cursors.Hand, Child = row };
        System.Windows.Automation.AutomationProperties.SetName(line, name);
        line.MouseEnter += delegate { line.Background = Ui.Fill(34); };
        line.MouseLeave += delegate { line.Background = Ui.Fill(1); };
        line.MouseLeftButtonUp += delegate { run(); };
        return line;
    }

    // The program behind a window. A store app sits in a frame that belongs to another process.
    public static string ProgramBehind(IntPtr h) { return h == IntPtr.Zero ? "" : ProgramOf(ProcessOf(h)); }
    static int ProcessOf(IntPtr h)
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
        SetForegroundWindow(h);
        if (Always) return;
        lastWanted = DateTime.MinValue;
        Hide();
    }

    // Store apps are found by their app id, all others by their program file.
    static string IconSource(IntPtr h, int id)
    {
        id = ProcessOf(h);
        string store = StoreId(id);
        return store != "" ? "shell:AppsFolder\\" + store : ProgramOf(id);
    }

    static string StoreId(int id) { return Ask(id, delegate(IntPtr p, StringBuilder text, ref int size) { return GetApplicationUserModelId(p, ref size, text) == 0; }); }
    static string ProgramOf(int id) { return Ask(id, delegate(IntPtr p, StringBuilder text, ref int size) { return QueryFullProcessImageName(p, 0, text, ref size); }); }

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
        int id;
        GetWindowThreadProcessId(h, out id);
        string program = Path.GetFileName(IconSource(h, id)).ToLowerInvariant();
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
        keybd_event(0x5B, 0, 1, IntPtr.Zero); keybd_event(key, 0, 0, IntPtr.Zero);
        keybd_event(key, 0, 2, IntPtr.Zero); keybd_event(0x5B, 0, 3, IntPtr.Zero);
    }

    static UIElement Line() { return new Border { Width = 1, Height = 26, Background = Ui.Fill(40), Margin = new Thickness(8, 0, 8, 0) }; }

    static Border Glyph(string glyph, string name, Action run)
    {
        return Tile(new TextBlock { Text = glyph, FontFamily = Ui.Icons, FontSize = 18, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }, name, 46, run);
    }

    public static ToolTip Tip(string name, bool below)
    {
        return new ToolTip
        {
            Content = name, Foreground = Ui.Fore, Background = Ui.Panel, BorderBrush = Ui.Fill(60),
            Padding = new Thickness(10, 6, 10, 6), FontSize = 14, MaxWidth = 500, Placement = below ? System.Windows.Controls.Primitives.PlacementMode.Bottom : System.Windows.Controls.Primitives.PlacementMode.Top
        };
    }

    static Border Tile(UIElement face, string name, double width, Action run)
    {
        var tile = new Border
        {
            Width = width, Height = 44, Margin = new Thickness(2, 0, 2, 0), Padding = new Thickness(double.IsNaN(width) ? 12 : 0, 0, double.IsNaN(width) ? 12 : 0, 0),
            CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(2), BorderBrush = Brushes.Transparent, Background = Ui.Fill(1), Cursor = Cursors.Hand, Child = face
        };
        tile.ToolTip = Tip(name, OnTop);
        System.Windows.Automation.AutomationProperties.SetName(tile, name);
        Brush rest = null;
        tile.MouseEnter += delegate { rest = tile.Background; tile.Background = Ui.Fill(64); };
        tile.MouseLeave += delegate { if (rest != null) tile.Background = rest; };
        tile.MouseLeftButtonUp += delegate { run(); };
        return tile;
    }
}
