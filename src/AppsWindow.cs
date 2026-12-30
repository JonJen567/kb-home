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
                    if (!held || (DateTime.UtcNow - lastDown).TotalSeconds > 1) alone = true;
                    held = true; lastDown = DateTime.UtcNow;
                }
                else
                {
                    if (held && alone && Enabled)
                    {
                        Native.UnusedKey();   // in between, it keeps Windows from opening its own Start menu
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
    class Tile { public Brush Rest; public string Name, Path; public Action Run, Open; public Border Box; public string App, File, Setting; }   // Setting: the section of the settings it is from. App: its name in the Start menu. File: where a file or folder that was found lies. Open: opens it, also where a press only shows it

    readonly HomeWindow home;
    readonly TextBox search = new TextBox { FontSize = 22, Foreground = Ui.Fore, CaretBrush = Ui.Fore, Background = Brushes.Transparent, BorderThickness = new Thickness(0), VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock empty = new TextBlock { FontSize = 22, Opacity = 0.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(3, 0, 0, 0), IsHitTestVisible = false };
    readonly TextBlock hint = new TextBlock { FontSize = 15, Opacity = 0.65, Margin = new Thickness(4, 16, 0, 0) };
    readonly WrapPanel area = new WrapPanel();
    readonly ScrollViewer scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false };
    List<Tile> windows = new List<Tile>();
    readonly Border frame;
    readonly System.Windows.Controls.Primitives.Popup choices = new System.Windows.Controls.Primitives.Popup { AllowsTransparency = true, StaysOpen = false, Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint };
    readonly StackPanel options = new StackPanel();
    string dress = "";
    double inner = 972;   // how wide the list is
    List<Tile> favourites = new List<Tile>(), all = new List<Tile>(), shown = new List<Tile>();
    Tile chosen;
    string listed = "";
    DateTime read;
    bool reading, late;   // late: a new list is ready, and shown the next time
    List<FileSearch.Hit> files = new List<FileSearch.Hit>();   // those that show now
    readonly List<UIElement> fileParts = new List<UIElement>();
    List<Tile> further = new List<Tile>();   // the last ones in a search: File Explorer and the web
    string wanted = "";   // what files are looked for by now. Empty when none are
    bool asking, askingWider, moved, off, closed;   // moved: someone chose another tile than the first. off: without the index of Windows
    System.Drawing.Point mouse;   // where it lay on the screen
    public IntPtr Handle;
    const string Hint = "Type to search    Arrows to choose    Enter to open    Esc to close", FileHint = "Enter to open    Ctrl+Enter to show where it is    Esc to close",
        RunHint = "Enter to show where it is, and open it from there    Esc to close", OffHint = "Windows' search does not answer, so only your own folders were searched";

    public AppsWindow(HomeWindow owner)
    {
        home = owner;
        Title = "KB.Home apps";
        Ui.Own(this); Width = 1040; Height = 760;

        var glyph = new TextBlock { Text = "\uE721", FontFamily = Ui.Icons, FontSize = 20, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
        var field = new Grid();
        field.Children.Add(empty); field.Children.Add(search);
        var line = new DockPanel();
        DockPanel.SetDock(glyph, Dock.Left);
        line.Children.Add(glyph); line.Children.Add(field);
        var box = new Border { Height = 60, Padding = new Thickness(24, 0, 24, 0), Background = Ui.Groove, BorderBrush = Ui.Edge, BorderThickness = new Thickness(1), Cursor = Cursors.IBeam, Child = line };
        Ui.Round(box, 30);
        box.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; search.Focus(); };
        Border power = HomeWindow.Click(HomeWindow.RoundButton(new TextBlock { Text = "\uE7E8" }, 60), "Power", delegate { home.Menu.Open("Power"); });
        power.Margin = new Thickness(14, 0, 0, 0);

        var top = new DockPanel { Margin = new Thickness(0, 0, 0, 18) };
        DockPanel.SetDock(power, Dock.Right);
        top.Children.Add(power); top.Children.Add(box);
        var body = new DockPanel();
        DockPanel.SetDock(top, Dock.Top); DockPanel.SetDock(hint, Dock.Bottom);
        scroll.Content = area; Ui.Fade(scroll);
        body.Children.Add(top); body.Children.Add(hint); body.Children.Add(scroll);
        Content = frame = Ui.Round(new Border { Padding = new Thickness(32), BorderThickness = new Thickness(1), BorderBrush = Ui.Fill(40), Background = Ui.Panel, Child = body }, 36);
        // When it fills the screen, a click beside the apps closes it.
        frame.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { if (Full && !e.Handled) Hide(); };
        choices.Child = Ui.Round(new Border { Padding = new Thickness(6), BorderThickness = new Thickness(1), BorderBrush = Ui.Fill(40), Background = Ui.Panel, Child = options }, 16);
        System.Windows.Documents.TextElement.SetForeground(choices.Child, Ui.Fore); Fonts.Wear((FrameworkElement)choices.Child);
        search.TextChanged += delegate { Filter(); };
        PreviewKeyDown += OnKey;
        Ui.KeepOpen(this, Leave);
        Deactivated += delegate { Hide(); };
        // The list is read again after the menu has closed: that starts other programs, and tiles must not move while someone looks at them.
        IsVisibleChanged += delegate
        {
            if (IsVisible || Ui.Still) return;
            closed = true; wanted = ""; FileSearch.Forget();   // looking ends here, and nothing of it is kept
            Dispatcher.BeginInvoke(new Action(Refresh), DispatcherPriority.ApplicationIdle);
        };
        WindowsKey.Enabled = OnWindowsKey;
    }

    // Folders and parts of Windows: name, sign, other words to find it by, what to open, and where Windows has its own name
    // for it. The first twelve always show, the rest when searched for.
    static readonly string[][] Windows =
    {
        new[] { "File Explorer", "\uEC50", "folders files", "explorer.exe", "@shell32.dll,-22067" },
        new[] { "Downloads", "\uE896", "", "shell:Downloads", "" },
        new[] { "Documents", "\uE8A5", "", "shell:Personal", "" },
        new[] { "Pictures", "\uE8B9", "photos", "shell:My Pictures", "" },
        new[] { "This PC", "\uE977", "disk drives", "shell:MyComputerFolder", "" },
        new[] { "Recycle Bin", "\uE74D", "deleted trash", "shell:RecycleBinFolder", "" },
        new[] { "Settings", "\uE713", "", "ms-settings:", "" },
        new[] { "Display", "\uE7F4", "screen monitor Hz resolution", "ms-settings:display", "" },
        new[] { "Sound", "\uE767", "audio speakers microphone", "ms-settings:sound", "@mmsys.cpl,-300" },
        new[] { "Bluetooth", "\uE702", "devices", "ms-settings:bluetooth", "" },
        new[] { "Network", "\uE774", "wifi internet", "ms-settings:network-status", "@netcenter.dll,-1" },
        new[] { "Task Manager", "\uE9D9", "processes", "taskmgr.exe", "@Taskmgr.exe,-32420" },
        new[] { "Desktop folder", "\uE7C4", "", "shell:Desktop", "" },
        new[] { "Videos", "\uE714", "", "shell:My Video", "" },
        new[] { "Music folder", "\uE8D6", "", "shell:My Music", "" },
        new[] { "Installed apps", "\uE71D", "uninstall remove programs", "ms-settings:appsfeatures", "shell:::{7B81BE6A-CE2B-4676-A29E-EB907A5126C5}" },
        new[] { "Windows Update", "\uE895", "", "ms-settings:windowsupdate", "" },
        new[] { "Searching Windows", "\uE773", "index find files", "ms-settings:cortana-windowssearch", "" },
        new[] { "Control Panel", "\uE90F", "", "control.exe", "@shell32.dll,-4161" }
    };
    static string[] local = new string[0];   // what Windows calls them on this PC
    static void ReadLocal() { if (local.Length == 0) local = Windows.Select(w => LocalNames.Of(w[4] != "" ? w[4] : w[3].StartsWith("shell:") ? w[3] : "")).ToArray(); }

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

    // Everything but showing it. A test picture stops here: a window that came up would take the keyboard from whoever uses the PC.
    public void Ready()
    {
        if (late) { late = false; Fill(); }
        Shape();
        Favourites();
        empty.Text = Look.On("menuFiles") ? "Search apps and files" : "Search apps";
        System.Windows.Automation.AutomationProperties.SetName(search, empty.Text);
        closed = false; search.Text = ""; Filter();
        hint.Text = Hint;
    }

    public void Open()
    {
        Ready();
        Ui.Appear(this); home.Bar.Raise(); Activate();
        Native.ToFront(Handle);
        search.Focus(); Keyboard.Focus(search);
        if (all.Count == 0) Refresh();
    }

    // What was written on the home screen goes into the search, also what comes while the menu is on its way.
    public void Write(string text)
    {
        if (!IsVisible) Open();
        search.Text += text; search.CaretIndex = search.Text.Length;
    }

    // ---- As large, in the place and with the kind of list that were chosen ----

    static bool Full { get { return Look.Text("menuSize") == "Full screen"; } }
    static bool Lines { get { return Look.Text("menuView") == "List"; } }
    static bool Cards { get { return Look.Text("menuView") == "Cards"; } }
    static double IconSize { get { string s = Look.Text("menuIcons"); return Cards ? s == "Small" ? 32 : s == "Large" ? 56 : 40 : s == "Small" ? (Lines ? 24 : 40) : s == "Large" ? (Lines ? 44 : 76) : Lines ? 32 : 52; } }

    void Shape()
    {
        string size = Look.Text("menuSize");
        bool side = size == "Side", small = size == "Compact" || size == "Small" || side;
        double wide = SystemParameters.PrimaryScreenWidth, high = SystemParameters.PrimaryScreenHeight, edge = small ? 24 : 32;
        BarWindow bar = home.Bar;
        if (Full)
        {
            double k = Look.Size;
            frame.LayoutTransform = k == 1 ? Transform.Identity : new ScaleTransform(k, k);
            Width = wide; Height = high; Left = Top = 0;
            inner = Math.Floor(Math.Min(Math.Max(1300, wide / k * 0.7), wide / k - 2 * Math.Max(60, Math.Max(bar.ClearLeft, bar.ClearRight) / k + 24)));
            double beside = (wide / k - inner) / 2, below = bar.Above ? 40 : bar.Clear / k + 12;
            frame.Padding = new Thickness(beside, (bar.Above ? bar.Clear : bar.ClearTop) / k + 36, beside, below);
            frame.CornerRadius = new CornerRadius(0); frame.BorderThickness = new Thickness(0);
        }
        else
        {
            // At the side it goes from the top of the screen to the bar.
            double w = side ? 480 : small ? 620 : size == "Wide" ? 1400 : 1040;
            double h = side ? (high - (bar.Above ? bar.Clear + 12 : bar.Clear + bar.ClearTop)) / Look.Size : size == "Small" ? 400 : size == "Wide" ? 520 : small ? 660 : 760;
            if (bar.Beside) w = Math.Min(w, (wide - bar.ClearLeft - bar.ClearRight) / Look.Size);
            frame.Padding = new Thickness(edge); frame.CornerRadius = new CornerRadius(36 * Look.Corner); frame.BorderThickness = new Thickness(1);
            Ui.Fit(this, w, h);
            inner = w - 2 * edge - 2;
            string place = Look.Text("menuPlace");
            Left = place == "Left" ? bar.ClearLeft : place == "Right" ? wide - Width - bar.ClearRight : (wide - Width) / 2;
            if (bar.Beside) Left = Math.Max(bar.ClearLeft, Math.Min(wide - Width - bar.ClearRight, Left));
            Top = Math.Max(0, bar.Above ? bar.Clear : high - Height - bar.Clear);   // just beside the bar
            // Beside an upright bar it stands as high as the bar does.
            if (bar.Beside && !side) { string at = Look.Text("barSide"); Top = at == "Left" ? bar.ClearTop : at == "Right" ? Top : Math.Max(bar.ClearTop, (high - Height) / 2); }
        }
        string now = inner + Look.Text("menuView") + Look.Text("menuIcons") + local.Length;
        if (now == dress) return;
        dress = now; listed = "";
        windows = Windows.Select((w, i) => MakeTile(w[0], w[2] + " " + (i < local.Length ? local[i] : ""), null, delegate { Ui.Start(w[3]); }, w[1])).ToList();
        if (AppEntry.StartMenuApps().Count > 0) Fill();
    }

    // Reads the Start menu and draws missing icons, both in separate copies of this program.
    public async void Refresh()
    {
        if (reading || (DateTime.UtcNow - read).TotalMinutes < 2) return;
        reading = true;
        try
        {
            await Task.Run(delegate
            {
                ReadLocal();
                AppEntry.ReadStartMenu();
                using (Process icons = Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, "--icons") { UseShellExecute = false })) icons.WaitForExit(60000);
            });
            if (!IsVisible || all.Count == 0) Fill(); else late = true;
            if (!AppEntry.Silent) home.FirstLists();
        }
        catch (Exception e) { hint.Text = "Could not read the list of apps: " + e.Message; }
        read = DateTime.UtcNow; reading = false;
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
            Tile one = MakeTile(a.Key, a.Value, Picture(AppEntry.IconFileOf(a.Value)), entry.Launch);
            one.App = a.Key;
            return one;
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
            var sign = new TextBlock { Text = glyph ?? name.Substring(0, 1).ToUpper(), FontSize = Math.Round(size * 0.46), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            if (glyph != null) sign.FontFamily = Ui.Icons;
            return new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size * 0.27), Background = Ui.Fill(30), Child = sign };
        }
        var picture = new Image { Source = icon, Width = size, Height = size };
        RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
        return picture;
    }

    // With "where" it is a line of its own kind, in every view: the names of files and settings are long, and the same name can lie in two places.
    Tile MakeTile(string name, string path, ImageSource icon, Action run, string glyph = null, string where = null, bool file = false)
    {
        double size = where != null ? 32 : IconSize;
        bool cards = Cards && where == null, lines = Lines || cards || where != null;
        // As many beside each other as fit, drawn out so that no strip stays empty.
        int across = cards ? Math.Max(1, (int)Math.Round(inner / 300)) : lines ? Math.Max(1, (int)Math.Round(inner / 480)) : Math.Max(3, (int)Math.Round(inner / (size + 110)));
        FrameworkElement face = Face(name, icon, glyph, size);
        var text = new TextBlock { Text = name, FontSize = 15, TextAlignment = lines ? TextAlignment.Left : TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = lines ? new Thickness(14, 0, 0, 0) : new Thickness(0, 12, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        FrameworkElement all;
        if (lines)
        {
            var row = new DockPanel();
            DockPanel.SetDock(face, Dock.Left);
            row.Children.Add(face);
            if (where == null) row.Children.Add(text);
            else
            {
                // The ending is a part of its own, as it tells what a file is: only what stands before it gives way when there is no room.
                string end = file ? FileKind.Tail(name) : "";
                text.Text = name.Substring(0, name.Length - end.Length);
                var last = new TextBlock { Text = end, FontSize = 15, VerticalAlignment = VerticalAlignment.Center };
                var whole = new DockPanel { HorizontalAlignment = HorizontalAlignment.Left };
                DockPanel.SetDock(last, Dock.Right);
                whole.Children.Add(last); whole.Children.Add(text);
                var both = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                both.Children.Add(whole);
                both.Children.Add(new TextBlock { Text = where, FontSize = 13, Foreground = Ui.Soft, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(14, 1, 0, 0) });
                row.Children.Add(both);
            }
            all = row;
        }
        else
        {
            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            stack.Children.Add(face); stack.Children.Add(text);
            all = stack;
        }
        var tile = new Tile { Name = name, Path = path, Run = run };
        double gap = cards ? 5 : lines ? 1 : 3;
        Brush rest = cards ? Ui.Fill(14) : Ui.Fill(1);   // a card shows before the mouse is there
        tile.Box = new PressBox { Width = Math.Floor(inner / across) - 2 * gap, Height = where != null ? 56 : cards ? size + 30 : lines ? size + 16 : size + 72, Margin = new Thickness(gap), Padding = new Thickness(cards ? 14 : lines ? 10 : 8, 0, 8, 0), BorderThickness = new Thickness(2), BorderBrush = Brushes.Transparent, Background = rest, Cursor = Cursors.Hand, Child = all };
        tile.Rest = rest;
        Ui.Round(tile.Box, cards ? 18 : lines ? 12 : 20);
        tile.Box.ToolTip = name;
        System.Windows.Automation.AutomationProperties.SetName(tile.Box, string.IsNullOrEmpty(where) ? name : name + ", " + where);
        // Windows also tells of a mouse that lies still when something new comes under it. That chooses nothing, or Enter would open
        // another one than the first.
        tile.Box.MouseMove += delegate
        {
            System.Drawing.Point at = System.Windows.Forms.Cursor.Position;
            if (at == mouse) return;
            mouse = at;
            if (chosen != tile) { moved = true; Choose(tile, false); }
        };
        tile.Box.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; Launch(tile); };
        Ui.Press(tile.Box);
        tile.Box.MouseRightButtonUp += delegate { Offer(tile); };
        return tile;
    }

    // ---- Search ----

    // 0 is the best match, -1 is none. Every word typed must be found.
    public static int Score(string name, string path, string query)
    {
        CompareInfo text = CultureInfo.CurrentCulture.CompareInfo;
        if (path.Contains("://")) path = "";   // steam://rungameid/ is nothing that anyone searches for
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
        area.Children.Clear(); fileParts.Clear();
        shown = new List<Tile>();
        moved = false; wanted = ""; mouse = System.Windows.Forms.Cursor.Position;
        if (query == "")
        {
            List<Tile> recent = Look.On("menuRecent") ? Recent() : new List<Tile>();
            HashSet<string> hidden = Hidden();
            if (recent.Count > 0) { Heading("Used last"); Add(recent); }
            if (Look.On("menuHome") && favourites.Count > 0) { Heading("Home screen"); Add(favourites); }
            if (Look.On("menuFolders")) { Heading("Folders and Windows"); Add(windows.Take(12).ToList()); }
            if (Look.On("menuAll")) { Heading("All apps"); Add(all.Where(t => !hidden.Contains(t.Name) && !AppEntry.Aside(t.Name, t.Path)).ToList()); }
            if (shown.Count == 0) area.Children.Add(new TextBlock { Text = Look.On("menuFiles") ? "Type the name of an app, a file or a setting." : "Type the name of an app, a folder or a setting.", Width = inner - 20, FontSize = 17, Foreground = Ui.Soft, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(10, 8, 10, 0) });
        }
        else
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string sum = Sum.Of(query), web = Look.Text("menuWeb");
            bool look = !closed && Look.On("menuFiles") && sum == null && query.Length >= FileSearch.Letters;
            if (sum != null) Add(new List<Tile> { MakeTile("= " + sum, "", null, delegate { Clipboard.SetText(sum); home.Tell("Copied " + sum); }, "\uE8EF") });
            Add(favourites.Concat(windows).Concat(all).Where(t => names.Add(t.Name)).Select(t => Tuple.Create(Score(t.Name, t.Path, query), t))
                .Where(t => t.Item1 >= 0).OrderBy(t => AppEntry.Aside(t.Item2.Name, t.Item2.Path)).ThenBy(t => t.Item1).ThenBy(t => t.Item2.Name.Length).Select(t => t.Item2).ToList());
            if (query.Length > 1) Settings(home.Menu.Find(query).Where(f => f.Item1 != "Apps" || !names.Contains(f.Item2)));
            further = new List<Tile> { MakeTile(Look.On("menuFiles") ? "Search in Explorer" : "Search files", "", null, delegate { Ui.Start("search-ms:query=" + Uri.EscapeDataString(query)); }, "\uE8B7") };
            if (web != "Off" && sum == null) further.Add(MakeTile("Search with " + web, "", null, delegate { Ui.Start(WebSearch(web, query)); }, "\uE774"));
            Add(further);
            // Those that still fit stay until the answer is here, so that nothing blinks while someone types.
            files = look ? files.Where(f => FileSearch.Fit(FileSearch.Shown(f), query) >= 0).ToList() : new List<FileSearch.Hit>();
            if (look) { wanted = query; ShowFiles(); }
        }
        if (wanted == "") files = new List<FileSearch.Hit>();
        scroll.ScrollToTop();
        Choose(shown.FirstOrDefault(), false);
        if (wanted != "") LookForFiles();
    }

    // What fits in KB.Home's own settings: its name, and under it the section it is in.
    void Settings(IEnumerable<Tuple<string, string>> found)
    {
        List<Tile> rows = found.Select(delegate(Tuple<string, string> f)
        {
            Tile one = MakeTile(f.Item2, "", null, delegate { home.Menu.Open(f.Item1, f.Item2); }, "\uE713", f.Item1);
            one.Setting = f.Item1;
            return one;
        }).ToList();
        if (rows.Count == 0) return;
        Heading("Settings"); Add(rows);
        area.Children.Add(Break());
    }
    FrameworkElement Break() { return new Border { Width = inner - 12, Height = 14 }; }   // what follows begins on a line of its own

    // ---- Files and folders by name. They come a moment after the rest, above what is always last. ----

    async void LookForFiles()
    {
        if (FileSearch.AtOnce) { Take(FileSearch.Source(wanted, false)); return; }
        if (asking) return;   // when it is done with what was typed before, it goes on with this
        asking = true;
        try
        {
            for (string done = ""; wanted != done && wanted != ""; )
            {
                string query = done = wanted;
                FileSearch.Answer got = await Task.Run(() => FileSearch.Source(query, false));
                if (wanted != query) continue;
                Take(got);
                if (!got.Off && files.Count < FileSearch.Most && query.Length > 2) LookWider();
            }
        }
        finally { asking = false; }
    }

    // Few were found, so the middle of words is looked through too. That can take seconds, so it waits until the typing stops,
    // and what is typed meanwhile does not wait for it.
    async void LookWider()
    {
        if (askingWider) return;
        askingWider = true;
        try
        {
            for (string done = ""; wanted != done && wanted.Length > 2; )
            {
                string query = done = wanted;
                await Task.Delay(250);
                if (wanted != query || files.Count >= FileSearch.Most) continue;
                FileSearch.Answer got = await Task.Run(() => FileSearch.Source(query, true));
                if (wanted != query) continue;
                // They come below those that are there, so that Enter never opens another one than the eye was on.
                got.Hits.RemoveAll(h => files.Any(f => f.Path.Equals(h.Path, StringComparison.OrdinalIgnoreCase)));
                got.Hits.InsertRange(0, files);
                Take(got);
            }
        }
        finally { askingWider = false; }
    }

    void Take(FileSearch.Answer got)
    {
        // A shortcut on the desktop to an app that is shown already says nothing new.
        var apps = new HashSet<string>(shown.Where(t => t.File == null && t.Setting == null).Select(t => t.Name), StringComparer.OrdinalIgnoreCase);
        List<FileSearch.Hit> now = got.Hits.Where(h => !FileSearch.Link(h) || !apps.Contains(FileSearch.Shown(h))).Take(FileSearch.Most).ToList();
        off = got.Off;
        bool same = now.Select(h => h.Path).SequenceEqual(files.Select(h => h.Path));
        files = now;
        if (!same || fileParts.Count == 0) ShowFiles();
        Tell();
    }

    // The line at the bottom goes along with what is chosen, unless it has something else to tell.
    void Tell()
    {
        if (hint.Text != Hint && hint.Text != FileHint && hint.Text != RunHint && hint.Text != OffHint) return;
        hint.Text = chosen != null && chosen.File != null ? (chosen.Run == chosen.Open ? FileHint : RunHint) : off && wanted != "" ? OffHint : Hint;
    }

    void ShowFiles()
    {
        string kept = chosen != null ? chosen.File : null;
        bool first = !moved && (chosen == null || kept != null || further.Contains(chosen));   // no app fits, so the first file is the best there is
        mouse = System.Windows.Forms.Cursor.Position;
        foreach (UIElement part in fileParts) area.Children.Remove(part);
        fileParts.Clear();
        shown.RemoveAll(t => t.File != null);
        if (files.Count > 0)
        {
            List<Tile> rows = files.Select(FileTile).ToList();
            int at = area.Children.IndexOf(further[0].Box);
            fileParts.Add(Headline("Files", at == 0));
            fileParts.AddRange(rows.Select(t => t.Box));
            fileParts.Add(Break());
            foreach (UIElement part in fileParts) area.Children.Insert(at++, part);
            shown.InsertRange(shown.IndexOf(further[0]), rows);
        }
        if (first) Choose(shown.FirstOrDefault(), false);
        else if (kept != null) Choose(shown.FirstOrDefault(t => t.File == kept) ?? shown.FirstOrDefault(), false);
    }

    Tile FileTile(FileSearch.Hit hit)
    {
        string path = hit.Path, where = hit.Where ?? "";
        bool folder = hit.Folder, opens = FileSearch.Opens(hit);
        Action open = delegate { if (folder) Ui.OpenFolder(path); else Ui.Start(path); };
        Tile one = MakeTile(FileSearch.Shown(hit), "", null, opens ? open : delegate { Ui.ShowInFolder(path); }, FileSearch.Glyph(hit), opens ? where : where == "" ? "A press shows where it is" : "A press shows it in " + where, true);
        one.File = path; one.Open = open; one.Box.ToolTip = FileKind.Shown(path);
        return one;
    }

    void ShowWhere(Tile tile)
    {
        try { Ui.ShowInFolder(tile.File); Sounds.Play("open"); Hide(); } catch (Exception e) { hint.Text = "Could not open its folder: " + e.Message; }
    }

    public static string WebSearch(string with, string query) { return (with == "Bing" ? "https://www.bing.com/search?q=" : with == "DuckDuckGo" ? "https://duckduckgo.com/?q=" : "https://www.google.com/search?q=") + Uri.EscapeDataString(query); }

    // ---- Apps used last, and those someone does not want to see ----

    static string[] Names(string key) { return Look.Private(key).Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries); }
    List<Tile> Recent()
    {
        // Copies, because a tile can only stand in one place.
        return Names("recentApps").Select(n => all.FirstOrDefault(t => t.Name == n)).Where(t => t != null).Take(Lines || Cards ? 6 : 8)
            .Select(t => { Tile one = MakeTile(t.Name, t.Path, Picture(AppEntry.IconFileOf(t.Path)), t.Run); one.App = t.App; return one; }).ToList();
    }
    // Target: "app:" and the name in the Start menu. Only remembered while that part of the menu is shown.
    public void Used(string target)
    {
        if (Ui.Still || !Look.On("menuRecent") || !target.StartsWith("app:")) return;
        string name = target.Substring(4);
        Look.SetPrivate("recentApps", string.Join("\n", new[] { name }.Concat(Names("recentApps").Where(n => n != name)).Take(12)));
    }
    public void Forget() { Look.SetPrivate("recentApps", ""); }
    public static HashSet<string> Hidden() { return new HashSet<string>(Names("hiddenApps")); }
    public static void HideApp(string name, bool hide)
    {
        HashSet<string> now = Hidden();
        if (hide) now.Add(name); else now.Remove(name);
        Look.SetPrivate("hiddenApps", string.Join("\n", now));
    }

    void Offer(Tile tile)
    {
        if (tile.App == null && tile.File == null) return;
        string app = tile.App;
        options.Children.Clear();
        Action<string, string, Action> add = (glyph, name, run) => options.Children.Add(BarWindow.Choice(glyph, name, delegate { choices.IsOpen = false; run(); }));
        if (tile.File != null)
        {
            options.Children.Add(BarWindow.Words(FileKind.Shown(tile.Name, 34), 0.65));
            add("\uE8A7", "Open", delegate { Launch(tile, tile.Open); });
            add("\uE838", "Show where it is", delegate { ShowWhere(tile); });
            choices.IsOpen = true;
            return;
        }
        var row = new AppList(Path.Combine(home.Folder, "apps.txt"));
        AppList bar = home.Bar.KeptList;
        bool hidden = Hidden().Contains(app);
        options.Children.Add(BarWindow.Words(app, 0.65));
        add("\uE80F", row.Has(app) ? "Take off the home screen" : "Put on the home screen", delegate { row.Toggle(app); home.ReloadApps(); Favourites(); Filter(); });
        add(bar.Has(app) ? "\uE77A" : "\uE718", bar.Has(app) ? "Take off the bar" : "Keep on the bar", delegate { bar.Toggle(app); });
        add(hidden ? "\uE7B3" : "\uED1A", hidden ? "Show in this menu again" : "Hide from this menu", delegate { HideApp(app, !hidden); Filter(); if (!hidden) hint.Text = app + " is hidden. Search still finds it."; });
        choices.IsOpen = true;
    }

    void Heading(string text) { area.Children.Add(Headline(text, area.Children.Count == 0)); }
    TextBlock Headline(string text, bool first) { return new TextBlock { Text = text, Width = inner - 12, FontSize = 17, FontWeight = FontWeights.SemiBold, Foreground = Ui.Soft, Margin = new Thickness(10, first ? 0 : 18, 0, 8) }; }

    void Add(List<Tile> tiles)
    {
        foreach (Tile t in tiles) area.Children.Add(t.Box);
        shown.AddRange(tiles);
    }

    public void Type(string text) { search.Text = text; }   // for a test picture

    // ---- Choosing ----

    void Choose(Tile tile, bool follow)
    {
        if (chosen != null) { chosen.Box.BorderBrush = Brushes.Transparent; chosen.Box.Background = chosen.Rest; }
        chosen = tile;
        Tell();
        if (tile == null) return;
        tile.Box.BorderBrush = Ui.Fill(230); tile.Box.Background = Ui.Fill(34);
        if (follow) { if (tile.Box.TranslatePoint(new Point(0, 0), area).Y < 60) scroll.ScrollToTop(); else Ui.Seen(tile.Box); }
    }

    void Move(int x, int y)
    {
        int at = shown.IndexOf(chosen);
        if (at < 0) return;
        Sounds.Play("move"); moved = true;
        if (x != 0) { Choose(shown[Math.Max(0, Math.Min(shown.Count - 1, at + x))], true); return; }
        // Up and down go by position, because headings break the grid.
        Func<Tile, Point> place = t => t.Box.TranslatePoint(new Point(0, 0), area);
        Point from = place(chosen);
        var rest = shown.Select(t => Tuple.Create(t, place(t))).Where(t => (t.Item2.Y - from.Y) * y > 1).ToList();
        if (rest.Count == 0) return;
        double near = rest.Min(t => Math.Abs(t.Item2.Y - from.Y));
        Choose(rest.Where(t => Math.Abs(t.Item2.Y - from.Y) < near + 1).OrderBy(t => Math.Abs(t.Item2.X - from.X)).First().Item1, true);
    }

    void Launch(Tile tile, Action how = null)
    {
        if (tile == null) return;
        try { (how ?? tile.Run)(); if (tile.App != null) Used("app:" + tile.App); Sounds.Play("open"); Hide(); } catch (Exception e) { hint.Text = "Could not open " + tile.Name + ": " + e.Message; }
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
        else if (e.Key == Key.Enter) { if (!e.IsRepeat) { if (Keyboard.Modifiers == ModifierKeys.Control && chosen != null && chosen.File != null) ShowWhere(chosen); else Launch(chosen); } }
        else if (e.Key == Key.Escape) { if (choices.IsOpen) choices.IsOpen = false; else Leave(); }
        else e.Handled = false;
    }

    public void OnPad(PadInput p)
    {
        if (p.X != 0 || p.Y != 0) Move(p.X, p.Y);
        if (p.Confirm) Launch(chosen);
        if (p.Back || p.Menu) Leave();
    }
}
