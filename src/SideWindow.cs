using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

// A see-through window that covers one screen and stays behind every other window.
class DesktopWindow : Window
{
    protected IntPtr Handle, Desktop;
    Grid root;
    protected Grid Root { get { return root; } }
    protected Grid Frame;        // around the root, when that is drawn smaller to fit a low screen
    protected double Fit = 1;
    protected readonly Rectangle Shade = new Rectangle { IsHitTestVisible = false };
    readonly Rectangle veil = new Rectangle { Fill = new SolidColorBrush(Color.FromArgb(165, 0, 0, 0)), IsHitTestVisible = false, Visibility = Visibility.Collapsed };   // over other programs, while lifted
    protected readonly Rectangle Wash = new Rectangle { Fill = Ui.Wash, IsHitTestVisible = false };   // the theme's colour over the wallpaper

    protected DesktopWindow(Rect area)
    {
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; ShowActivated = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Cover(area);
        Background = Brushes.Transparent;   // the wallpaper shows through
        UseLayoutRounding = true;   // whole pixels, so pictures and lines stay sharp
        Fonts.Wear(this);
        Foreground = Brushes.White;
        // A click beside a text field ends the writing.
        PreviewMouseDown += delegate { var field = Keyboard.FocusedElement as TextBox; if (field != null && !field.IsMouseOver) Focus(); };
    }

    // The root element, with a shade so text stays readable on any wallpaper.
    protected Grid MakeRoot()
    {
        root = new Grid { Width = Area.Width, Height = Area.Height, Background = Brushes.Transparent };
        var shade = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        shade.GradientStops.Add(new GradientStop(Color.FromArgb(120, 0, 0, 0), 0));
        shade.GradientStops.Add(new GradientStop(Color.FromArgb(70, 0, 0, 0), 0.35));
        shade.GradientStops.Add(new GradientStop(Color.FromArgb(185, 0, 0, 0), 1));
        Shade.Fill = shade;
        root.Children.Add(Shade);
        root.Children.Add(veil);
        if (Lifted) veil.Visibility = Visibility.Visible;
        root.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { if (Lifted && (e.OriginalSource == root || e.OriginalSource is Rectangle && root.Children.Contains((Rectangle)e.OriginalSource))) Lower(); };   // on nothing, or the light behind it all
        return root;
    }

    protected Rect Area;   // the part of the desktop this window is for

    // Puts the window over this part of the desktop.
    public void Cover(Rect area)
    {
        Area = area;
        Rect at = Short(area);
        if (Left != at.Left) Left = at.Left;
        if (Top != at.Top) Top = at.Top;
        if (Width != at.Width) Width = at.Width;
        if (Height != at.Height) Height = at.Height;
        if (root == null) return;
        root.Width = area.Width / Fit; root.Height = area.Height / Fit;
        if (Frame != null) { Frame.Width = area.Width; Frame.Height = area.Height; }
    }

    // Again, for when a taskbar or a bar came or went.
    public void Cover() { Cover(Area); }

    static Rect Short(Rect area)
    {
        double point = SystemParameters.PrimaryScreenWidth / System.Windows.Forms.Screen.PrimaryScreen.Bounds.Width;
        foreach (System.Windows.Forms.Screen s in System.Windows.Forms.Screen.AllScreens)
        {
            System.Drawing.Rectangle all = s.Bounds, free = s.WorkingArea;
            if (Math.Abs(all.X * point - area.X) > 1 || Math.Abs(all.Y * point - area.Y) > 1 || Math.Abs(all.Width * point - area.Width) > 1 || Math.Abs(all.Height * point - area.Height) > 1) continue;
            return Short(area, new Thickness(free.Left - all.Left, free.Top - all.Top, all.Right - free.Right, all.Bottom - free.Bottom), point);
        }
        return area;
    }

    // Wallpaper Engine stops an animated wallpaper for a program that fills the whole screen. It takes this window for one when
    // a taskbar or a bar keeps space on the screen, so the window then leaves out one point, at the edge that lies under the bar.
    public static Rect Short(Rect area, Thickness kept, double point)
    {
        if (kept.Top > 0) return new Rect(area.X, area.Y + point, area.Width, area.Height - point);
        if (kept.Bottom > 0) return new Rect(area.X, area.Y, area.Width, area.Height - point);
        if (kept.Left > 0) return new Rect(area.X + point, area.Y, area.Width - point, area.Height);
        if (kept.Right > 0) return new Rect(area.X, area.Y, area.Width - point, area.Height);
        return area;
    }

    protected void Every(double seconds, Action run)
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
        timer.Tick += delegate { Errors.Catch(run); };
        Closed += delegate { timer.Stop(); };
        timer.Start();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var helper = new WindowInteropHelper(this);
        Handle = helper.Handle;
        // Owned by the desktop, so "Show desktop" does not hide it.
        Desktop = helper.Owner = Native.FindWindow("Progman", null);
        all.Add(Handle); Closed += delegate { all.Remove(Handle); };
        HwndSource source = HwndSource.FromHwnd(Handle);
        source.AddHook(Hook);
        source.CompositionTarget.BackgroundColor = Colors.Transparent;
        var whole = new Native.RECT { left = -1, top = -1, right = -1, bottom = -1 };
        Native.DwmExtendFrameIntoClientArea(Handle, ref whole);
        int square = 1, none = unchecked((int)0xFFFFFFFE);
        Native.DwmSetWindowAttribute(Handle, 33, ref square, 4);   // square corners
        Native.DwmSetWindowAttribute(Handle, 34, ref none, 4);     // no border line
    }

    // ---- Lifted: over all other windows for a moment, to look at the widgets without putting anything away. ----

    public static bool Lifted;
    protected static Action Lower = delegate { };
    static readonly HashSet<IntPtr> all = new HashSet<IntPtr>();

    protected void Place()
    {
        veil.Visibility = Lifted ? Visibility.Visible : Visibility.Collapsed;
        Native.SetWindowPos(Handle, Lifted ? BarWindow.Roof(all) : new IntPtr(1), 0, 0, 0, 0, 0x13);   // only the order. 1: the bottom, where it also stops being "always on top"
    }

    static IntPtr Hook(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled)
    {
        if (msg == 0x0046)   // WM_WINDOWPOSCHANGING: stay behind every other window, or above them while lifted
        {
            var pos = (Native.WINDOWPOS)Marshal.PtrToStructure(l, typeof(Native.WINDOWPOS));
            pos.after = Lifted ? BarWindow.Roof(all) : new IntPtr(1); pos.flags &= ~4u;
            Marshal.StructureToPtr(pos, l, false);
        }
        if (Ui.Closing(msg, w)) handled = true;   // Alt+F4 does not take the desktop away
        return IntPtr.Zero;
    }
}

// A bar that can be dragged to set a level from 0 to 1. Without an action it only shows one, and is thinner.
class Level : Grid
{
    readonly Border fill, handle = new Border { Width = 6, Height = 16, CornerRadius = new CornerRadius(3), Background = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left };
    readonly bool thin;
    double level;
    DateTime sent;
    public bool Dragging;
    readonly Action<double> change;

    public Level(double width, Action<double> set)
    {
        thin = set == null; change = set;
        double tall = thin ? 8 : 26;
        var round = new CornerRadius(thin ? 4 : 9);
        Width = width; Height = thin ? 34 : 40; Background = Brushes.Transparent;
        Children.Add(new Border { Background = thin ? Ui.Fill(40) : Ui.Groove, BorderBrush = Ui.Edge, BorderThickness = new Thickness(thin ? 0 : 1), CornerRadius = round, Height = tall });
        fill = new Border { CornerRadius = round, Height = tall, HorizontalAlignment = HorizontalAlignment.Left };
        Children.Add(fill);
        if (!thin) Children.Add(handle);
        Colour();
        if (set == null) return;
        Cursor = Cursors.Hand;
        MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { Dragging = true; CaptureMouse(); Value = e.GetPosition(this).X / Width; };
        MouseMove += delegate(object s, MouseEventArgs e)
        {
            if (!Dragging) return;
            Value = e.GetPosition(this).X / Width;
            if ((DateTime.UtcNow - sent).TotalMilliseconds < 120) return;
            sent = DateTime.UtcNow; set(level);
        };
        MouseLeftButtonUp += delegate { if (!Dragging) return; Dragging = false; ReleaseMouseCapture(); set(level); };
        LostMouseCapture += delegate { Dragging = false; };
    }

    // A little more or less, with the arrows.
    public void Step(double by) { if (change == null || !IsEnabled) return; Value = level + by; change(level); }

    bool alarm;
    public bool Alarm { get { return alarm; } set { alarm = value; Colour(); } }   // in red, as it is nearly full

    // Takes the room's colour.
    public void Colour()
    {
        if (alarm) { fill.Background = Ui.Solid(Ui.Alarm); return; }
        Color c = Ui.Room;
        fill.Background = thin ? (Brush)Ui.Accent : new LinearGradientBrush(Color.FromArgb(90, c.R, c.G, c.B), c, 0);
    }

    public bool Fixed { get { return change == null; } }
    protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer() { return new LevelTold(this); }

    public double Value
    {
        get { return level; }
        set
        {
            level = Math.Max(0, Math.Min(1, value));
            fill.Width = thin ? level * Width : Math.Max(18, level * Width);
            handle.Margin = new Thickness(fill.Width - 11, 0, 0, 0);
        }
    }
}

// How much of something is in use, as a ring with the number inside.
class Dial : FrameworkElement
{
    double level = -1;

    public Dial(double size)
    {
        Width = Height = size;
        Action again = InvalidateVisual;   // another font
        Loaded += delegate { Look.Changed -= again; Look.Changed += again; };
        Unloaded += delegate { Look.Changed -= again; };
    }

    public double Value { set { if (Math.Round(value * 100) == Math.Round(level * 100)) return; level = value; InvalidateVisual(); } }

    protected override void OnRender(DrawingContext dc)
    {
        double thick = 9, r = (Width - thick) / 2;
        var middle = new Point(Width / 2, Width / 2);
        dc.DrawEllipse(null, new Pen(Ui.Fill(34), thick), middle, r, r);
        if (level > 0.004)
        {
            double turn = 2 * Math.PI * Math.Min(0.9999, level);
            var line = new StreamGeometry();
            using (StreamGeometryContext g = line.Open())
            {
                g.BeginFigure(new Point(middle.X, middle.Y - r), false, false);
                g.ArcTo(new Point(middle.X + r * Math.Sin(turn), middle.Y - r * Math.Cos(turn)), new Size(r, r), 0, level > 0.5, SweepDirection.Clockwise, true, false);
            }
            dc.DrawGeometry(null, new Pen(Ui.Accent, thick) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, line);
        }
        var text = new FormattedText(level < 0 ? "\u2013" : Math.Round(level * 100) + "%", System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(Fonts.Text, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), 28 * Width / 104, Ui.Fore);
        dc.DrawText(text, new Point(middle.X - text.Width / 2, middle.Y - text.Height / 2));
    }
}

// An extra screen: a board with widgets on the wallpaper, in the light of the room. Each extra screen has its own widgets.
class SideWindow : DesktopWindow
{
    readonly Lights lights;
    readonly GradientStop roomGlow = new GradientStop(Colors.Transparent, 0), roomEdge = new GradientStop(Colors.Transparent, 1);
    readonly HomeWindow home;
    public readonly Board Board;

    public SideWindow(Rect area, HomeWindow owner, int number) : base(area)
    {
        home = owner; lights = home.Lights;
        Title = "KB.Home screen " + (number + 2);
        Grid root = MakeRoot();
        root.Children.Add(Wash);
        var light = new RadialGradientBrush { Center = new Point(0.1, 0), GradientOrigin = new Point(0.1, 0), RadiusX = 0.75, RadiusY = 0.9 };
        light.GradientStops.Add(roomGlow); light.GradientStops.Add(roomEdge);
        root.Children.Add(new Rectangle { Fill = light });
        Message.IsHitTestVisible = false;   // plain text must not catch clicks meant for what is behind it
        Board = new Board(home, Surface(number));
        root.Children.Add(Board);
        root.Children.Add(Message);
        Content = root;
        PlaceBoard(area);

        var click = new ContextMenu();
        HomeWindow.AddItem(click, "Edit widgets", delegate { Board.Editing = true; });
        HomeWindow.AddItem(click, "Open menu", delegate { home.OpenMenu(); });
        ContextMenu = click;

        KeyDown += delegate(object s, KeyEventArgs e) { if (Lifted && e.Key == Key.Escape && !(e.OriginalSource is TextBox)) { Lower(); e.Handled = true; } };
        lights.Changed += Answered;
        Closed += delegate { lights.Changed -= Answered; Board.Close(); };
        Shine();
    }

    public void Raise() { Place(); }

    // Where the widgets of an extra screen are kept, counted from 0.
    public static string Surface(int number) { return number == 0 ? "side" : "side" + (number + 1); }

    // A screen of 1920 x 1080 gets 12 by 5 cells at their own size. Others get as many as fit.
    void PlaceBoard(Rect area)
    {
        double wanted = Math.Max(0.8, Math.Min(area.Width / 1920, area.Height / 1080)) * Look.Size, edge = Math.Min(80, area.Width * 0.042), bar = home.Bar.Aside;
        double left = BarWindow.Edge == 0 ? Math.Max(edge, bar + 14) : edge, right = BarWindow.Edge == 2 ? Math.Max(edge, bar + 14) : edge;
        Board.Fill(area.Width - left - right, area.Height - 100, wanted);
        // A little above the middle, and clear of the bar when there is one on this screen.
        double rest = area.Height - Board.Height * Board.Scale, high = rest * 0.35;
        Board.Margin = new Thickness(left, BarWindow.Edge == 3 ? Math.Max(0, Math.Min(high, rest - bar)) : BarWindow.OnTop ? Math.Max(bar, high) : high, 0, 0);
    }
    public void Arrange() { PlaceBoard(Area); Shine(); }
    public void Move(Rect area) { bool same = area.Size == Area.Size; Cover(area); if (!same) PlaceBoard(area); }

    // What the home screen reports, also readable while the main monitor shows the console.
    public readonly TextBlock Message = new TextBlock { FontSize = 22, MaxWidth = 1000, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Right, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 22, 80, 0) };

    // KB.Setup answers every few seconds, and nearly always the same. Only something new is worth colouring everything again for: it
    // also makes the lists of windows and drives anew, and goes on during a game.
    string shone;
    string Lit { get { return Ui.Room + " " + lights.Online + " " + lights.Power; } }
    void Answered() { if (Lit != shone) Shine(); }

    void Shine()
    {
        shone = Lit;
        Color c = Ui.Room;
        bool shining = Board.Any && (Look.Accent != null || lights.Online && lights.Power);
        Shade.Opacity = Board.Any ? 1 : 0;   // it is there for what stands on the screen
        roomGlow.Color = Color.FromArgb((byte)(shining ? 70 : 0), c.R, c.G, c.B); roomEdge.Color = Color.FromArgb(0, c.R, c.G, c.B);
        Board.Recolour();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        Board.Running = true;
    }
}

// Windows' main volume, for the menu. The second screen uses MediaVolume.
static class Volume
{
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Enumerator { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IEnumerator { void EnumAudioEndpoints(); void GetDefaultAudioEndpoint(int flow, int role, out IDevice device); }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevice { void Activate([MarshalAs(UnmanagedType.LPStruct)] Guid iid, int context, IntPtr options, [MarshalAs(UnmanagedType.IUnknown)] out object result); }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IVolume
    {
        void RegisterControlChangeNotify(); void UnregisterControlChangeNotify(); void GetChannelCount(); void SetMasterVolumeLevel();
        void SetMasterVolumeLevelScalar(float level, [MarshalAs(UnmanagedType.LPStruct)] Guid context);
        void GetMasterVolumeLevel();
        void GetMasterVolumeLevelScalar(out float level);
        void SetChannelVolumeLevel(); void SetChannelVolumeLevelScalar(); void GetChannelVolumeLevel(); void GetChannelVolumeLevelScalar();
        void SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, [MarshalAs(UnmanagedType.LPStruct)] Guid context);
        void GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }

    // Looked up each time, because the speaker in use can change or be unplugged. Everything is let go of at once,
    // so nothing keeps pointing at a device that is gone.
    static void Use(Action<IVolume> action)
    {
        object all = null, result = null; IDevice device = null;
        try
        {
            all = new Enumerator();
            ((IEnumerator)all).GetDefaultAudioEndpoint(0, 1, out device);
            device.Activate(typeof(IVolume).GUID, 23, IntPtr.Zero, out result);
            action((IVolume)result);
        }
        catch (Exception) { }   // no speaker connected
        finally
        {
            if (result != null) Marshal.ReleaseComObject(result);
            if (device != null) Marshal.ReleaseComObject(device);
            if (all != null) Marshal.ReleaseComObject(all);
        }
    }

    public static float Get()
    {
        float level = 0;
        Use(v => v.GetMasterVolumeLevelScalar(out level));
        return level;
    }

    public static bool Muted
    {
        get { bool muted = false; Use(v => v.GetMute(out muted)); return muted; }
        set { Use(v => v.SetMute(value, Guid.Empty)); }
    }

    public static void Set(float level)
    {
        Use(v => v.SetMasterVolumeLevelScalar(level, Guid.Empty));
    }
}

// Processor, graphics card and memory use, in percent. -1 means unknown.
class Load
{
    public double Cpu = -1, Gpu = -1, Memory = -1;
    public uint GpuHeat;
    public double TotalGb;

    [StructLayout(LayoutKind.Sequential)]
    class MemoryStatus { public int size = 64; public int percent; public ulong a, b, c, d, e, f, g; }
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx([In, Out] MemoryStatus m);
    [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    [DllImport("nvml.dll")] static extern int nvmlInit_v2();
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr device);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetUtilizationRates(IntPtr device, out ulong rates);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetTemperature(IntPtr device, int sensor, out uint degrees);

    static long lastIdle, lastTotal;
    static Load last;
    static DateTime read;

    // A card from NVIDIA is asked through NVIDIA's own file, which takes a hundredth of the time. Any other one through Windows.
    // Measured on one card on 2026-12-15: both ways gave the same degrees, and 20.7 against 20 to 23 percent while it worked.
    public static bool HasGpu { get { Read(); return !others || Cards.Any; } }
    static IntPtr gpu;
    static bool others;
    static int silent;   // how many times in a row NVIDIA's file had no answer

    public static Load Read()
    {
        // Several widgets ask for this at the same moment.
        if (last != null && (DateTime.UtcNow - read).TotalSeconds < 1.5) return last;
        var now = last = new Load();
        read = DateTime.UtcNow;
        long idle, kernel, user;
        GetSystemTimes(out idle, out kernel, out user);   // kernel time includes idle time
        long total = kernel + user;
        if (lastTotal != 0 && total > lastTotal) now.Cpu = 100.0 * (1 - (idle - lastIdle) / (double)(total - lastTotal));
        lastIdle = idle; lastTotal = total;

        var memory = new MemoryStatus();
        if (GlobalMemoryStatusEx(memory)) { now.Memory = memory.percent; now.TotalGb = memory.a / 1073741824.0; }

        if (!others) AskNvidia(now);
        if (others) Cards.Read(out now.Gpu, out now.GpuHeat);
        return now;
    }

    static void AskNvidia(Load now)
    {
        try
        {
            if (gpu == IntPtr.Zero && (nvmlInit_v2() != 0 || nvmlDeviceGetHandleByIndex_v2(0, out gpu) != 0)) { others = true; return; }
            ulong rates;
            if (nvmlDeviceGetUtilizationRates(gpu, out rates) == 0) { now.Gpu = (uint)rates; silent = 0; }
            else if (++silent > 4) { others = true; return; }   // after an update of the driver it never answers again
            nvmlDeviceGetTemperature(gpu, 0, out now.GpuHeat);
        }
        catch (DllNotFoundException) { others = true; }
    }
}
