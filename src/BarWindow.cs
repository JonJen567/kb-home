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

// The bar that comes up together with the Start menu, in the look of the home screen.
class BarWindow : Window
{
    readonly HomeWindow home;
    readonly StackPanel windows = new StackPanel { Orientation = Orientation.Horizontal };
    readonly TextBlock clock = new TextBlock { FontSize = 17, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Right }, date = new TextBlock { FontSize = 12, Opacity = 0.7, TextAlignment = TextAlignment.Right };
    // Often only while the bar can be seen. Otherwise Windows tells when another window comes to the front.
    static readonly TimeSpan Quick = TimeSpan.FromMilliseconds(50), Slow = TimeSpan.FromSeconds(1);
    readonly DispatcherTimer timer = new DispatcherTimer { Interval = Slow };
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
    readonly System.Windows.Controls.Primitives.Popup choices = new System.Windows.Controls.Primitives.Popup { AllowsTransparency = true, Placement = System.Windows.Controls.Primitives.PlacementMode.Top, VerticalOffset = -10 };
    readonly StackPanel options = new StackPanel();

    delegate bool EnumProc(IntPtr h, IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc proc, IntPtr data);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out int process);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, int command);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder text, int size);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder text, int size);
    [DllImport("user32.dll", SetLastError = true)] static extern bool PostMessage(IntPtr h, int message, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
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
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false; ShowActivated = false; Topmost = true; SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.Manual; UseLayoutRounding = true;
        FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI"); Foreground = Ui.Fore;

        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(Glyph("", "Home screen", delegate { Keys(0x44); }));   // Windows+D
        row.Children.Add(Line());
        row.Children.Add(windows);
        row.Children.Add(Line());
        row.Children.Add(Glyph("", "Menu", home.OpenMenu));
        row.Children.Add(Glyph("", "Network, sound and Bluetooth", delegate { Keys(0x41); }));   // Windows+A
        row.Children.Add(Glyph("", "Windows taskbar, for hidden icons", Peek));
        var time = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        time.Children.Add(clock); time.Children.Add(date);
        row.Children.Add(Tile(time, "Notifications and calendar", double.NaN, delegate { Keys(0x4E); }));   // Windows+N
        Content = Ui.Round(new Border
        {
            Padding = new Thickness(8, 6, 8, 6), BorderThickness = new Thickness(1), BorderBrush = Ui.Fill(40),
            Background = Ui.Panel, Child = row
        }, 24);
        choices.Child = Ui.Round(new Border
        {
            Padding = new Thickness(6), BorderThickness = new Thickness(1), BorderBrush = Ui.Fill(40),
            Background = Ui.Panel, Child = options
        }, 16);
        System.Windows.Documents.TextElement.SetForeground(choices.Child, Ui.Fore);
        System.Windows.Documents.TextElement.SetFontFamily(choices.Child, FontFamily);
        IsVisibleChanged += delegate { if (!IsVisible) choices.IsOpen = false; };
        SizeChanged += delegate { Place(); };
        timer.Tick += delegate { Tick(); };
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
        }
    }

    public void Start() { handle = new WindowInteropHelper(this).EnsureHandle(); front = delegate { Tick(); }; watch = SetWinEventHook(3, 3, IntPtr.Zero, front, 0, 0, 0); timer.Start(); }

    public void Stop() { timer.Stop(); UnhookWinEvent(watch); WindowsTaskbar.Hide(false); Close(); }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        IntPtr h = new WindowInteropHelper(this).Handle;
        WindowsTaskbar.SetWindowLong(h, -20, (IntPtr)((int)WindowsTaskbar.GetWindowLong(h, -20) | 0x08000000 | 0x80));   // a click does not take the keyboard
    }

    void Place()
    {
        Left = Math.Round((SystemParameters.PrimaryScreenWidth - ActualWidth) / 2);
        Top = SystemParameters.PrimaryScreenHeight - ActualHeight - 4;
    }

    // Together with the app menu, not a moment after it.
    public void Raise() { if (!Enabled || Ui.Still || DateTime.Now < peekUntil) return; lastWanted = DateTime.Now; Tick(); }

    void Tick()
    {
        Follow();
        TimeSpan pace = Enabled && (IsVisible || DateTime.Now < peekUntil || (DateTime.Now - lastWanted).TotalSeconds < 1) ? Quick : Slow;
        if (timer.Interval != pace) timer.Interval = pace;
    }

    void Follow()
    {
        if (!Enabled) return;
        IntPtr front = Native.GetForegroundWindow();
        DateTime now = DateTime.Now;
        System.Drawing.Point mouse = System.Windows.Forms.Cursor.Position;
        bool nearEdge = mouse.Y > System.Windows.Forms.Screen.FromPoint(mouse).Bounds.Bottom - 90;

        if (now < peekUntil)
        {
            if (nearEdge || ClassOf(front).Contains("Tray") || ClassOf(front).Contains("Overflow")) peekUntil = now.AddSeconds(2);
            return;
        }
        WindowsTaskbar.Hide(true);

        bool start = IsStart(front) || home.AppMenu.IsVisible;
        if (choices.IsOpen)
        {
            // The bar never takes the keyboard, so Windows does not tell it about clicks elsewhere.
            bool over = choices.Child.IsMouseOver;
            if (over || IsMouseOver) lastOver = now;
            if (!over && (Down(1) || Down(2)) || Down(0x1B) || (now - lastOver).TotalSeconds > 3) choices.IsOpen = false;
            else lastWanted = now;
        }
        if (start || IsVisible && IsMouseOver) lastWanted = now;
        if (!start && front != handle && front != IntPtr.Zero && front != home.AppMenu.Handle) lastFront = front;
        bool wanted = (now - lastWanted).TotalMilliseconds < 250;
        if (wanted && !choices.IsOpen && (!IsVisible || (now - lastList).TotalSeconds > 1)) { lastList = now; Fill(); }
        if (wanted && !IsVisible)
        {
            double k = Look.Size;
            ((FrameworkElement)Content).LayoutTransform = k == 1 ? Transform.Identity : new ScaleTransform(k, k);
            Ui.Appear(this); Place();
        }
        else if (!wanted && IsVisible) Hide();
    }

    // Shows Windows' taskbar until the mouse leaves it.
    void Peek()
    {
        Hide(); lastWanted = DateTime.MinValue;
        peekUntil = DateTime.Now.AddSeconds(4);
        timer.Interval = Quick;
        WindowsTaskbar.Hide(false);
    }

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

    public void Fill()
    {
        clock.Text = Look.Time(DateTime.Now); date.Text = Look.ShortDate(DateTime.Now);
        var open = new List<Tuple<IntPtr, string, string>>();
        int own = Process.GetCurrentProcess().Id;
        EnumWindows(delegate(IntPtr h, IntPtr d)
        {
            int id;
            if (!InTaskbar(h)) return true;
            GetWindowThreadProcessId(h, out id);
            var title = new StringBuilder(200);
            GetWindowText(h, title, 200);
            if (id == own || title.Length == 0 || ClassOf(h) == "Progman") return true;
            open.Add(Tuple.Create(h, title.ToString(), IconSource(h, id) + OwnIcon(h, title.ToString())));
            return true;
        }, IntPtr.Zero);
        open = open.OrderBy(w => w.Item3, StringComparer.OrdinalIgnoreCase).ThenBy(w => w.Item1.ToInt64()).Take(16).ToList();   // a steady order

        string now = lastFront + "|" + string.Join("|", open.Select(w => w.Item1 + w.Item2 + w.Item3));
        if (now == shown) return;
        shown = now;
        windows.Children.Clear();
        foreach (var w in open)
        {
            IntPtr target = w.Item1;
            ImageSource icon = IconOf(w.Item3);
            UIElement face = icon != null ? (UIElement)new Image { Source = icon, Width = 28, Height = 28 } : new TextBlock { Text = w.Item2.Substring(0, 1), FontSize = 18, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            RenderOptions.SetBitmapScalingMode(face, BitmapScalingMode.HighQuality);
            Border tile = Tile(face, w.Item2, 46, delegate { Activate(target); });
            string name = w.Item2;
            List<IntPtr> same = open.Where(o => o.Item3 == w.Item3).Select(o => o.Item1).ToList();
            tile.MouseRightButtonUp += delegate { Offer(tile, target, name, same); };
            if (target == lastFront) { tile.Background = Ui.Fill(46); tile.BorderBrush = Ui.Fill(40); }
            windows.Children.Add(tile);
        }
    }

    // ---- Closing, with a right click ----

    static bool Down(int key) { return (GetAsyncKeyState(key) & 0x8000) != 0; }

    void Offer(Border tile, IntPtr h, string name, List<IntPtr> same)
    {
        choices.IsOpen = false;
        var tip = (ToolTip)tile.ToolTip;
        tip.IsOpen = false;
        options.Children.Clear();
        options.Children.Add(Words(name, 0.65));
        options.Children.Add(Choice("\uE8BB", same.Count > 1 ? "Close this window" : "Close", delegate { CloseWindows(new List<IntPtr> { h }, name); }));
        if (same.Count > 1) options.Children.Add(Choice("\uE8BB", "Close all " + same.Count + " windows", delegate { CloseWindows(same, name); }));
        int id = ProcessOf(h);
        // Explorer is also the desktop, so it is only ever asked to close a window.
        if (NameOf(id) != "explorer") options.Children.Add(Choice("\uE71A", "End task (unsaved work is lost)", delegate { End(id, name); }));
        choices.PlacementTarget = tile;
        lastOver = DateTime.Now;
        choices.IsOpen = true;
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

    static TextBlock Words(string text, double opacity)
    {
        return new TextBlock { Text = text, FontSize = 14, Opacity = opacity, MaxWidth = 300, Margin = new Thickness(12, 7, 12, 7), TextWrapping = opacity < 1 ? TextWrapping.NoWrap : TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis };
    }

    static Border Choice(string glyph, string name, Action run)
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

    static void Keys(byte key)
    {
        keybd_event(0x5B, 0, 1, IntPtr.Zero); keybd_event(key, 0, 0, IntPtr.Zero);
        keybd_event(key, 0, 2, IntPtr.Zero); keybd_event(0x5B, 0, 3, IntPtr.Zero);
    }

    static UIElement Line() { return new Border { Width = 1, Height = 26, Background = Ui.Fill(40), Margin = new Thickness(8, 0, 8, 0) }; }

    static Border Glyph(string glyph, string name, Action run)
    {
        return Tile(new TextBlock { Text = glyph, FontFamily = Ui.Icons, FontSize = 18, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }, name, 46, run);
    }

    static Border Tile(UIElement face, string name, double width, Action run)
    {
        var tile = new Border
        {
            Width = width, Height = 44, Margin = new Thickness(2, 0, 2, 0), Padding = new Thickness(double.IsNaN(width) ? 12 : 0, 0, double.IsNaN(width) ? 12 : 0, 0),
            CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(2), BorderBrush = Brushes.Transparent, Background = Ui.Fill(1), Cursor = Cursors.Hand, Child = face
        };
        tile.ToolTip = new ToolTip
        {
            Content = name, Foreground = Ui.Fore, Background = Ui.Panel, BorderBrush = Ui.Fill(60),
            Padding = new Thickness(10, 6, 10, 6), FontSize = 14, MaxWidth = 500, Placement = System.Windows.Controls.Primitives.PlacementMode.Top
        };
        System.Windows.Automation.AutomationProperties.SetName(tile, name);
        Brush rest = null;
        tile.MouseEnter += delegate { rest = tile.Background; tile.Background = Ui.Fill(64); };
        tile.MouseLeave += delegate { if (rest != null) tile.Background = rest; };
        tile.MouseLeftButtonUp += delegate { run(); };
        return tile;
    }
}
