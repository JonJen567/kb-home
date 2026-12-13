using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Path = System.IO.Path;

// Notices the Windows key when it is pressed on its own. Windows+another key is left alone, and so is Ctrl+Esc,
// which still opens the normal Start menu.
static class WindowsKey
{
    delegate IntPtr HookProc(int code, IntPtr message, IntPtr data);
    [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int kind, HookProc proc, IntPtr module, int thread);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
    [DllImport("user32.dll")] static extern void keybd_event(byte key, byte scan, int flags, IntPtr extra);

    static HookProc hook;   // kept here, or the garbage collector removes it
    static bool held, alone;
    static DateTime lastDown;
    public static volatile bool Enabled;

    // Runs on its own thread, so that typing never waits for this program.
    public static void Start(Action pressed)
    {
        Dispatcher window = Dispatcher.CurrentDispatcher;
        hook = delegate(int code, IntPtr message, IntPtr data)
        {
            if (code == 0)
            {
                int key = Marshal.ReadInt32(data), m = message.ToInt32();
                bool down = m == 0x100 || m == 0x104;
                if (key != 0x5B && key != 0x5C) { if (down) alone = false; }
                else if (down)
                {
                    // The release is never seen after Windows+L, so an old press does not count as still held.
                    if (!held || (DateTime.Now - lastDown).TotalSeconds > 1) alone = true;
                    held = true; lastDown = DateTime.Now;
                }
                else
                {
                    if (held && alone && Enabled)
                    {
                        // An unused key in between keeps Windows from opening its own Start menu.
                        keybd_event(0xE8, 0, 0, IntPtr.Zero); keybd_event(0xE8, 0, 2, IntPtr.Zero);
                        window.BeginInvoke(pressed);
                    }
                    held = false;
                }
            }
            return CallNextHookEx(IntPtr.Zero, code, message, data);
        };
        var thread = new Thread(delegate() { SetWindowsHookEx(13, hook, GetModuleHandle(null), 0); Dispatcher.Run(); });
        thread.IsBackground = true; thread.Priority = ThreadPriority.Highest;
        thread.Start();
    }
}

// The app menu: search and every app, in the look of the home screen. Opens with the Windows key.
class AppsWindow : Window
{
    class Tile { public string Name, Path; public Action Run; public Border Box; }

    readonly HomeWindow home;
    readonly TextBox search = new TextBox { FontSize = 22, Foreground = Ui.Fore, CaretBrush = Ui.Fore, Background = Brushes.Transparent, BorderThickness = new Thickness(0), VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock empty = new TextBlock { Text = "Search apps", FontSize = 22, Opacity = 0.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(3, 0, 0, 0), IsHitTestVisible = false };
    readonly TextBlock hint = new TextBlock { FontSize = 15, Opacity = 0.65, Margin = new Thickness(4, 16, 0, 0) };
    readonly WrapPanel area = new WrapPanel();
    readonly ScrollViewer scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false };
    readonly List<Tile> windows;
    List<Tile> favourites = new List<Tile>(), all = new List<Tile>(), shown = new List<Tile>();
    Tile chosen;
    string listed = "";
    DateTime read;
    bool reading, late;   // late: a new list is ready, and shown the next time
    public IntPtr Handle;
    const string Hint = "Type to search    Arrows to choose    Enter to open    Esc to close";

    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern void keybd_event(byte key, byte scan, int flags, IntPtr extra);

    public AppsWindow(HomeWindow owner)
    {
        home = owner;
        Title = "KB.Home apps";
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false; Topmost = true; Width = 1040; Height = 760;
        WindowStartupLocation = WindowStartupLocation.Manual; UseLayoutRounding = true;
        Fonts.Wear(this); Foreground = Ui.Fore;

        var glyph = new TextBlock { Text = "\uE721", FontFamily = Ui.Icons, FontSize = 20, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
        var field = new Grid();
        field.Children.Add(empty); field.Children.Add(search);
        var line = new DockPanel();
        DockPanel.SetDock(glyph, Dock.Left);
        line.Children.Add(glyph); line.Children.Add(field);
        var box = new Border { Height = 60, Padding = new Thickness(24, 0, 24, 0), Background = Ui.Groove, BorderBrush = Ui.Edge, BorderThickness = new Thickness(1), Cursor = Cursors.IBeam, Child = line };
        Ui.Round(box, 30);
        box.MouseLeftButtonUp += delegate { search.Focus(); };
        System.Windows.Automation.AutomationProperties.SetName(search, "Search apps");
        Border power = HomeWindow.Click(HomeWindow.RoundButton(new TextBlock { Text = "\uE7E8" }, 60), "Power", delegate { home.Menu.Open("Power"); });
        power.Margin = new Thickness(14, 0, 0, 0);

        var top = new DockPanel { Margin = new Thickness(0, 0, 0, 18) };
        DockPanel.SetDock(power, Dock.Right);
        top.Children.Add(power); top.Children.Add(box);
        var body = new DockPanel();
        DockPanel.SetDock(top, Dock.Top); DockPanel.SetDock(hint, Dock.Bottom);
        scroll.Content = area;
        body.Children.Add(top); body.Children.Add(hint); body.Children.Add(scroll);
        Content = Ui.Round(new Border { Padding = new Thickness(32), BorderThickness = new Thickness(1), BorderBrush = Ui.Fill(40), Background = Ui.Panel, Child = body }, 36);

        windows = Windows.Select(w => MakeTile(w[0], w[2], null, delegate { Process.Start(new ProcessStartInfo(w[3]) { UseShellExecute = true }); }, w[1])).ToList();
        search.TextChanged += delegate { Filter(); };
        PreviewKeyDown += OnKey;
        Deactivated += delegate { Hide(); };
        // The list is read again after the menu has closed: that starts other programs, and tiles must not move while someone looks at them.
        IsVisibleChanged += delegate { if (!IsVisible && !Ui.Still) Dispatcher.BeginInvoke(new Action(Refresh), DispatcherPriority.ApplicationIdle); };
        WindowsKey.Enabled = OnWindowsKey;
    }

    // Folders and parts of Windows: name, sign, other words to find it by, and what to open. The first twelve always show, the rest when searched for.
    static readonly string[][] Windows =
    {
        new[] { "File Explorer", "\uEC50", "Filutforsker mapper folders", "explorer.exe" },
        new[] { "Downloads", "\uE896", "Nedlastinger", "shell:Downloads" },
        new[] { "Documents", "\uE8A5", "Dokumenter", "shell:Personal" },
        new[] { "Pictures", "\uE8B9", "Bilder", "shell:My Pictures" },
        new[] { "This PC", "\uE977", "Denne PCen disk drives", "shell:MyComputerFolder" },
        new[] { "Recycle Bin", "\uE74D", "Papirkurv", "shell:RecycleBinFolder" },
        new[] { "Settings", "\uE713", "Innstillinger", "ms-settings:" },
        new[] { "Display", "\uE7F4", "Skjerm monitor Hz resolution", "ms-settings:display" },
        new[] { "Sound", "\uE767", "Lyd audio", "ms-settings:sound" },
        new[] { "Bluetooth", "\uE702", "Enheter devices", "ms-settings:bluetooth" },
        new[] { "Network", "\uE774", "Nettverk wifi internet", "ms-settings:network-status" },
        new[] { "Task Manager", "\uE9D9", "Oppgavebehandling", "taskmgr.exe" },
        new[] { "Desktop folder", "\uE7C4", "Skrivebord", "shell:Desktop" },
        new[] { "Videos", "\uE714", "Videoer", "shell:My Video" },
        new[] { "Music folder", "\uE8D6", "Musikk", "shell:My Music" },
        new[] { "Installed apps", "\uE71D", "Installerte apper uninstall avinstaller", "ms-settings:appsfeatures" },
        new[] { "Windows Update", "\uE895", "Oppdatering", "ms-settings:windowsupdate" },
        new[] { "Control Panel", "\uE90F", "Kontrollpanel", "control.exe" }
    };

    // Kept as an empty marker file when switched off.
    string Marker { get { return Path.Combine(home.Folder, "windows-start-menu"); } }
    public bool OnWindowsKey
    {
        get { return !File.Exists(Marker); }
        set
        {
            if (value) File.Delete(Marker); else File.WriteAllText(Marker, "");
            WindowsKey.Enabled = value;
        }
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        Handle = new WindowInteropHelper(this).Handle;
    }

    public void Toggle() { if (IsVisible) Hide(); else Open(); }

    public void Open()
    {
        if (late) { late = false; Fill(); }
        Favourites();
        search.Text = ""; Filter();
        hint.Text = Hint;
        Ui.Fit(this, 1040, 760);
        Left = (SystemParameters.PrimaryScreenWidth - Width) / 2; Top = Math.Max(0, SystemParameters.PrimaryScreenHeight - Height - 74);   // just above the bar
        Ui.Appear(this); home.Bar.Raise(); Activate();
        if (Native.GetForegroundWindow() != Handle)
        {
            // Windows only lets a program come to the front right after it handled a key press.
            keybd_event(0xE8, 0, 0, IntPtr.Zero); keybd_event(0xE8, 0, 2, IntPtr.Zero);
            SetForegroundWindow(Handle);
        }
        search.Focus(); Keyboard.Focus(search);
        if (all.Count == 0) Refresh();
    }

    // Reads the Start menu and draws missing icons, both in separate copies of this program.
    public async void Refresh()
    {
        if (reading || (DateTime.Now - read).TotalMinutes < 2) return;
        reading = true;
        try
        {
            await Task.Run(delegate
            {
                AppEntry.ReadStartMenu();
                using (Process icons = Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, "--icons") { UseShellExecute = false })) icons.WaitForExit(60000);
            });
            if (!IsVisible || all.Count == 0) Fill(); else late = true;
        }
        catch (Exception e) { hint.Text = "Could not read the list of apps: " + e.Message; }
        read = DateTime.Now; reading = false;
    }

    // Makes the tiles, but only when an app was added, removed or got its icon.
    public void Fill()
    {
        var apps = AppEntry.StartMenuApps();
        string now = string.Join("|", apps.Select(a => a.Value + File.Exists(AppEntry.IconFileOf(a.Value))));
        if (now == listed) return;
        listed = now;
        all = apps.Select(delegate(KeyValuePair<string, string> a)
        {
            var entry = new AppEntry { Label = a.Key, Target = a.Value };
            return MakeTile(a.Key, a.Value, Picture(AppEntry.IconFileOf(a.Value)), entry.Launch);
        }).ToList();
        Filter();
    }

    void Favourites() { favourites = home.AppItems.Select(i => MakeTile(i.Label, "", i.Image, i.Run)).ToList(); }

    public static ImageSource Picture(string file)
    {
        if (!File.Exists(file)) return null;
        try
        {
            var b = new BitmapImage();
            b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.UriSource = new Uri(file); b.EndInit();
            b.Freeze();
            return b;
        }
        catch (Exception) { return null; }   // damaged file: the tile shows a letter
    }

    // The picture of an app, or else its first letter or a sign.
    public static FrameworkElement Face(string name, ImageSource icon, string glyph, double size)
    {
        if (icon == null)
        {
            var sign = new TextBlock { Text = glyph ?? name.Substring(0, 1).ToUpper(), FontSize = 24, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            if (glyph != null) sign.FontFamily = Ui.Icons;
            return new Border { Width = size, Height = size, CornerRadius = new CornerRadius(14), Background = Ui.Fill(30), Child = sign };
        }
        var picture = new Image { Source = icon, Width = size, Height = size };
        RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
        return picture;
    }

    Tile MakeTile(string name, string path, ImageSource icon, Action run, string glyph = null)
    {
        FrameworkElement face = Face(name, icon, glyph, 52);
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        stack.Children.Add(face);
        stack.Children.Add(new TextBlock { Text = name, FontSize = 15, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 12, 0, 0) });
        var tile = new Tile { Name = name, Path = path, Run = run };
        tile.Box = new Border { Width = 156, Height = 124, Margin = new Thickness(3), Padding = new Thickness(8, 0, 8, 0), BorderThickness = new Thickness(2), BorderBrush = Brushes.Transparent, Background = Ui.Fill(1), Cursor = Cursors.Hand, Child = stack };
        Ui.Round(tile.Box, 20);
        tile.Box.ToolTip = name;
        System.Windows.Automation.AutomationProperties.SetName(tile.Box, name);
        tile.Box.MouseMove += delegate { if (chosen != tile) Choose(tile, false); };
        tile.Box.MouseLeftButtonUp += delegate { Launch(tile); };
        return tile;
    }

    // ---- Search ----

    // 0 is the best match, -1 is none. Every word typed must be found.
    public static int Score(string name, string path, string query)
    {
        CompareInfo text = CultureInfo.CurrentCulture.CompareInfo;
        const CompareOptions loose = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;
        if (text.IsPrefix(name, query, loose)) return 0;
        int worst = 0;
        foreach (string part in query.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
        {
            int score = name.Split(' ', '-', '.', '(').Any(w => text.IsPrefix(w, part, loose)) ? 1
                : text.IndexOf(name, part, loose) >= 0 ? 2
                : part.Length > 2 && text.IndexOf(path.Substring(path.LastIndexOf('\\') + 1), part, loose) >= 0 ? 3 : -1;   // the English name, as in Microsoft.WindowsCalculator
            if (score < 0) return -1;
            worst = Math.Max(worst, score);
        }
        return worst;
    }

    void Filter()
    {
        string query = search.Text.Trim();
        empty.Visibility = search.Text == "" ? Visibility.Visible : Visibility.Collapsed;
        area.Children.Clear();
        shown = new List<Tile>();
        if (query == "")
        {
            if (favourites.Count > 0) { Heading("Home screen"); Add(favourites); }
            Heading("Folders and Windows"); Add(windows.Take(12).ToList());
            Heading("All apps"); Add(all);
        }
        else
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Add(favourites.Concat(windows).Concat(all).Where(t => names.Add(t.Name)).Select(t => Tuple.Create(Score(t.Name, t.Path, query), t))
                .Where(t => t.Item1 >= 0).OrderBy(t => t.Item1).ThenBy(t => t.Item2.Name.Length).Select(t => t.Item2).ToList());
            if (query.Length > 1) Add(home.Menu.Find(query).Select(f => MakeTile(f.Item1 + ": " + f.Item2, "", null, delegate { home.Menu.Open(f.Item1, f.Item2); }, "\uE713")).ToList());
            Add(new List<Tile> { MakeTile("Search files", "", null, delegate { Process.Start(new ProcessStartInfo("search-ms:query=" + Uri.EscapeDataString(query)) { UseShellExecute = true }); }, "\uE8B7") });
        }
        scroll.ScrollToTop();
        Choose(shown.FirstOrDefault(), false);
    }

    void Heading(string text) { area.Children.Add(new TextBlock { Text = text, Width = 960, FontSize = 17, FontWeight = FontWeights.SemiBold, Foreground = Ui.Soft, Margin = new Thickness(10, area.Children.Count == 0 ? 0 : 18, 0, 8) }); }

    void Add(List<Tile> tiles)
    {
        foreach (Tile t in tiles) area.Children.Add(t.Box);
        shown.AddRange(tiles);
    }

    public void Type(string text) { search.Text = text; }   // for a test picture

    // ---- Choosing ----

    void Choose(Tile tile, bool follow)
    {
        if (chosen != null) { chosen.Box.BorderBrush = Brushes.Transparent; chosen.Box.Background = Ui.Fill(1); }
        chosen = tile;
        if (tile == null) return;
        tile.Box.BorderBrush = Ui.Fill(230); tile.Box.Background = Ui.Fill(34);
        if (follow) { if (shown.IndexOf(tile) < 6) scroll.ScrollToTop(); else tile.Box.BringIntoView(); }
    }

    void Move(int x, int y)
    {
        int at = shown.IndexOf(chosen);
        if (at < 0) return;
        Sounds.Play("move");
        if (x != 0) { Choose(shown[Math.Max(0, Math.Min(shown.Count - 1, at + x))], true); return; }
        // Up and down go by position, because headings break the grid.
        Func<Tile, Point> place = t => t.Box.TranslatePoint(new Point(0, 0), area);
        Point from = place(chosen);
        var rest = shown.Select(t => Tuple.Create(t, place(t))).Where(t => (t.Item2.Y - from.Y) * y > 1).ToList();
        if (rest.Count == 0) return;
        double near = rest.Min(t => Math.Abs(t.Item2.Y - from.Y));
        Choose(rest.Where(t => Math.Abs(t.Item2.Y - from.Y) < near + 1).OrderBy(t => Math.Abs(t.Item2.X - from.X)).First().Item1, true);
    }

    void Launch(Tile tile)
    {
        if (tile == null) return;
        try { tile.Run(); Sounds.Play("open"); Hide(); } catch (Exception e) { hint.Text = "Could not open " + tile.Name + ": " + e.Message; }
    }

    void Leave() { Sounds.Play("back"); Hide(); }

    void OnKey(object sender, KeyEventArgs e)
    {
        e.Handled = true;
        if (e.Key == Key.Up) Move(0, -1);
        else if (e.Key == Key.Down) Move(0, 1);
        else if (e.Key == Key.Left) Move(-1, 0);
        else if (e.Key == Key.Right) Move(1, 0);
        else if (e.Key == Key.Tab) Move(Keyboard.Modifiers == ModifierKeys.Shift ? -1 : 1, 0);
        else if (e.Key == Key.Enter) { if (!e.IsRepeat) Launch(chosen); }
        else if (e.Key == Key.Escape) Leave();
        else e.Handled = false;
    }

    public void OnPad(PadInput p)
    {
        if (p.X != 0 || p.Y != 0) Move(p.X, p.Y);
        if (p.Confirm) Launch(chosen);
        if (p.Back || p.Menu) Leave();
    }
}
