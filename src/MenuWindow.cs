using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;
using Path = System.IO.Path;

// One line in the menu. Left and right call Change, Enter calls Run (or Change when there is no Run).
class Option
{
    public string Name;
    public Func<string> Value = () => "";
    public Func<double> Level;
    public Action<int> Change;
    public Action Run;
    public bool Quiet;      // makes its own sound
    public bool Once;       // a held arrow counts as one press: for what asks to be pressed again
    public Func<string> Also;   // a second button in the row, with what it says; the right arrow presses it
    public bool Words;      // a text to read, over as many lines as it needs
    public bool Out;        // opens something outside KB.Home: a small arrow says so, as in the quick settings
    public string Keys;     // what the keys do on this row, where it is something else than on most
    public string Known = "";   // other words the search in the app menu finds it by
    public Func<bool> On;   // for something that is on or off: shown as a switch. With Run the arrows change something else, such as how bright it is
    // Something chosen from small pictures. The arrows go from one to the next, and Enter takes it.
    public string[] Samples;
    public Func<string, FrameworkElement> Draw;
    public Func<string> Shown;   // what decides how the pictures look; they are drawn again when it changes
    public Action<string> Pick;
    public Func<string, FontFamily> Face;   // the font each name is written in
    public Func<string, bool> Has;   // when more than one can be chosen: which of them are
    public int Across, At;       // how many beside each other, and the one the arrows are on
    public string Head;     // begins a new group with this heading; an empty one has no text
}

// The control menu: opens on top of everything, for the whole setup. The same window is the guide that shows the first time
// KB.Home starts: there it has a few steps after each other instead of the sections.
class MenuWindow : Window
{
    readonly HomeWindow home;
    readonly StackPanel tabs = new StackPanel { Margin = new Thickness(0, 0, 28, 0) }, rows = new StackPanel();
    readonly ScrollViewer scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false };
    readonly TextBlock hint = new TextBlock { FontSize = 15, Opacity = 0.65, Margin = new Thickness(4, 18, 0, 0) };
    readonly List<Tuple<string, string, Func<List<Option>>>> sections = new List<Tuple<string, string, Func<List<Option>>>>();
    readonly List<Action> refresh = new List<Action>();
    readonly List<Border> lines = new List<Border>(), dividers = new List<Border>();
    readonly Dictionary<Option, List<Border>> cells = new Dictionary<Option, List<Border>>();
    const double Wide = 1040, High = 720;
    List<Option> options = new List<Option>();
    int section, row;
    string armed;   // what asks for a second press
    DateTime armedAt;
    // True at the second press. One right behind the first is a double click, which nobody meant as a yes.
    bool Sure(string what)
    {
        if (armed != what) { armed = what; armedAt = DateTime.UtcNow; return false; }
        if ((DateTime.UtcNow - armedAt).TotalMilliseconds < 500) return false;
        armed = null;
        return true;
    }
    public IntPtr Handle;
    string usual;   // what stands at the bottom for the marked row
    readonly bool guide;
    readonly TextBox find = Fields.Text("Find a setting");
    static readonly string[] Begins = { "Home screen", "Apps", "System" };   // a little room above these parts the list in groups
    readonly StackPanel steps = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };   // the buttons of the guide

    static readonly string[,] Colors = { { "#ff9d4d", "Warm" }, { "#ffffff", "White" }, { "#ff3b30", "Red" }, { "#ff3ba7", "Pink" }, { "#a64dff", "Purple" }, { "#2f6bff", "Blue" }, { "#1fd6ff", "Cyan" }, { "#2fe06a", "Green" } };

    public MenuWindow(HomeWindow owner, bool first = false)
    {
        home = owner; guide = first;
        Title = guide ? "Welcome to KB.Home" : "KB.Home menu";
        if (guide) hint.VerticalAlignment = VerticalAlignment.Center;
        Ui.Own(this); Topmost = !guide; Width = Wide; Height = High;

        Sections();

        var body = new DockPanel();
        var under = new Grid();
        under.Children.Add(hint); under.Children.Add(steps);
        DockPanel.SetDock(under, Dock.Bottom); DockPanel.SetDock(tabs, Dock.Left);
        scroll.Content = rows; Ui.Fade(scroll);
        body.Children.Add(under); body.Children.Add(tabs);
        if (!guide)
        {
            Border field = Ui.Round(Fields.Frame(find), 14);
            field.Margin = new Thickness(0, 0, 0, 16);
            DockPanel.SetDock(field, Dock.Top); body.Children.Add(field);
            find.TextChanged += delegate { row = 0; Rebuild(); scroll.ScrollToTop(); };
            PreviewTextInput += delegate(object s, TextCompositionEventArgs e)   // typing searches, also without pressing the field first
            {
                if (find.IsKeyboardFocused || e.Text.Trim() == "" || char.IsControl(e.Text[0])) return;
                e.Handled = true; find.Focus(); find.AppendText(e.Text); find.CaretIndex = find.Text.Length;
            };
        }
        body.Children.Add(scroll);
        Content = Ui.Round(new Border { Padding = new Thickness(32), BorderThickness = new Thickness(1), BorderBrush = Ui.Fill(40), Background = Ui.Panel, Child = body }, 36);

        PreviewKeyDown += OnKey;
        Ui.KeepOpen(this, Leave);
        if (guide)
        {
            // The pictures of the apps may still be on their way.
            var look = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            look.Tick += delegate { Update(); };
            look.Start();
            Closed += delegate { look.Stop(); };
        }
        else Deactivated += delegate { Hide(); };
        Action live = delegate { if (IsVisible) Update(); };
        Action place = delegate { if (IsVisible) Place(); };
        Action appeared = delegate { if (IsVisible) { string now = sections[section].Item1; Sections(); Select(Math.Max(0, sections.FindIndex(s => s.Item1 == now))); } };
        home.Lights.Changed += live; home.Music.Changed += live; Look.Changed += place; home.Lights.Appeared += appeared;
        Closed += delegate { home.Lights.Changed -= live; home.Music.Changed -= live; Look.Changed -= place; home.Lights.Appeared -= appeared; };   // the guide is a new window each time
    }

    // The one in use and a few more come first, so that the pictures do not hide the settings under them. The rest is one press away.
    readonly HashSet<string> whole = new HashSet<string>();
    List<Option> Few(string head, Option all, string what, int count, params string[] first)
    {
        var list = new List<Option> { Under(head, all) };
        if (whole.Contains(what)) return list;
        list.Add(new Option { Head = "", Name = "Show all " + all.Samples.Length + " " + what, Run = delegate { whole.Add(what); Select(section); } });
        all.Samples = Some(all.Samples, all.Value(), count, first);
        return list;
    }
    public static string[] Some(string[] all, string used, int count, params string[] first) { return new[] { used }.Concat(first).Where(all.Contains).Distinct().Take(count).ToArray(); }

    // Only what this PC has.
    void Sections()
    {
        sections.Clear();
        Action<string, string, Func<List<Option>>> add = (name, glyph, make) => sections.Add(Tuple.Create(name, glyph, make));
        if (guide)
        {
            add("Style", "\uE771", () => new List<Option> { Under("Choose a style. Every part can be changed later.", Styles()) });
            add("Theme", "\uE790", () => Few("Choose the colours.", Themes(), "themes", 12, "Midnight", "Black", "Ocean", "Forest", "Plum", "Sunset", "Pearl", "Sand", "Synthwave", "Coffee", "Arctic", "Sakura"));
            add("Layout", "\uE80F", () => Few("Choose what the home screen shows. The one from your style is marked.", Layouts(), "layouts", home.OtherScreens > 0 ? 6 : 9, "Console", "Dashboard", "Minimal", "Focus", "Cinema", "Dock", "Magazine", "Gallery", "Morning", "Corners"));
            add("Your apps", "\uE71D", () => new List<Option> { Look.On("row") ? Under("Choose the apps in the row.", RowApps()) : Under("Choose the apps on the bar.", BarApps()) });
            add("Ready", "\uE73E", LastSteps);
            return;
        }
        add("Look", "\uE790", LookOptions);
        add("Text", "\uE8D2", TextOptions);
        add("Wallpaper", "\uE771", WallpaperOptions);
        add("Home screen", "\uE80F", HomeOptions);
        add("Bar", "\uE75B", BarOptions);
        add("App menu", "\uE8FC", AppMenuOptions);
        add("Widgets", "\uE74C", WidgetOptions);
        add("Apps", "\uE71D", AppOptions);
        if (home.Lights.Installed) add("Lights", "\uE706", LightOptions);
        add("Sound", "\uE767", SoundOptions);
        add("Monitor switch", "\uE7F4", MonitorOptions);
        add("System", "\uE770", SystemOptions);
        add("Power", "\uE7E8", PowerOptions);
        add("Help", "\uE897", delegate { var all = HelpOptions(); foreach (Option o in all) o.Name = Unbroken(o.Name.Replace("Ctrl+Alt+M", HomeWindow.MenuKey)); return all; });
    }

    // Worked out each time: the main screen changes when its monitor shows the console.
    void Place()
    {
        Ui.Fit(this, Wide, High);
        Left = (SystemParameters.PrimaryScreenWidth - Width) / 2; Top = (SystemParameters.PrimaryScreenHeight - Height) / 2;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        Handle = new WindowInteropHelper(this).Handle;
    }

    public void Open(string name)
    {
        report = null;   // an old one would not tell how it is now
        Sections();
        Select(name == null ? section : Math.Max(0, sections.FindIndex(s => s.Item1 == name)));   // without a name where it was the last time
        Place();
        Ui.Appear(this); Activate();
        if (home.Lights.Installed) Do(home.Lights.Refresh()); if (home.HasPs5) Do(home.Ps5.Refresh());
    }

    // Shows a section.
    public void Select(int index)
    {
        int before = section;
        section = (index + sections.Count) % sections.Count; row = 0; armed = null;
        if (section != before) report = null;
        tabs.Children.Clear(); steps.Children.Clear();
        if (guide)
        {
            TextBlock welcome = Ui.Bold("Welcome", 28), count = Ui.Text("Step " + (section + 1) + " of " + sections.Count, 15, Ui.Soft);
            welcome.Margin = new Thickness(16, 0, 0, 2); count.Margin = new Thickness(16, 0, 0, 18);
            tabs.Children.Add(welcome); tabs.Children.Add(count);
            if (section > 0) steps.Children.Add(TrayWindow.Chip("", "Back", false, delegate { Turn(-1); }));
            steps.Children.Add(TrayWindow.Chip("", section == sections.Count - 1 ? "Done" : "Next", true, delegate { Turn(1); }));
        }
        find.Text = "";
        double room = Math.Min(54, Math.Floor((High - 110 - (guide ? 0 : Begins.Length * 12)) / sections.Count));   // lower when there are many
        for (int i = 0; i < sections.Count; i++)
        {
            int target = i;
            var line = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            line.Children.Add(new TextBlock { Text = sections[i].Item2, FontFamily = Ui.Icons, FontSize = 20, Width = 38, VerticalAlignment = VerticalAlignment.Center, Foreground = i == section ? Ui.Accent : Ui.Soft });
            line.Children.Add(new TextBlock { Text = sections[i].Item1, FontSize = 19, FontWeight = FontWeights.SemiBold, Foreground = i == section ? Ui.Fore : Ui.Soft, VerticalAlignment = VerticalAlignment.Center });
            var tab = new PressBox { Width = 220, Height = room - (room < 54 ? 2 : 5), Padding = new Thickness(16, 0, 8, 0), Margin = new Thickness(0, !guide && Begins.Contains(sections[i].Item1) ? 12 : 0, 0, room < 54 ? 2 : 5), Background = Ui.Fill((byte)(i == section ? 38 : 1)), Cursor = Cursors.Hand, Child = line };
            System.Windows.Automation.AutomationProperties.SetName(tab, sections[i].Item1);
            tab.MouseLeftButtonUp += delegate { Select(target); };
            tabs.Children.Add(Ui.Round(tab, 14));
        }
        hint.Text = usual = "";
        Rebuild();
        scroll.ScrollToTop();
        if (sections[section].Item1 == "Apps" && AppEntry.StartMenuOld) RenewApps();
    }

    // The list shows at once as it was last read, and is read again behind it. An app that is new since then comes up by itself.
    async void RenewApps()
    {
        int here = section;
        string before = string.Join("|", AppEntry.StartMenuNames());
        try { await Task.Run(new Action(AppEntry.ReadStartMenu)); } catch (Exception) { return; }   // the list from last time stays
        if (section != here || string.Join("|", AppEntry.StartMenuNames()) == before) return;
        string on = options[row].Name;
        Rebuild();
        row = Math.Max(0, options.FindIndex(o => o.Name == on));
        Mark();
    }

    // Without the pictures there is nothing to stand on: the list of apps is empty for the first seconds after the start.
    public static List<Option> Filled(List<Option> all) { return all.Where(o => o.Samples == null || o.Samples.Length > 0).ToList(); }

    void Rebuild()
    {
        options = find.Text.Trim() != "" ? Found(find.Text.Trim()) : Filled(sections[section].Item3());
        rows.Children.Clear(); refresh.Clear(); lines.Clear(); dividers.Clear(); cells.Clear();
        StackPanel group = null;
        for (int i = 0; i < options.Count; i++)
        {
            if (group == null || options[i].Head != null)
            {
                if (!string.IsNullOrEmpty(options[i].Head)) rows.Children.Add(new TextBlock { Text = options[i].Head, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = Ui.Soft, Margin = new Thickness(20, 0, 0, 8) });
                group = new StackPanel();
                rows.Children.Add(Ui.Round(new Border { Background = Ui.Fill(14), Margin = new Thickness(0, 0, 0, 18), Child = group }, 18));
            }
            Border line = options[i].Samples != null ? MakeGallery(options[i], i) : MakeRow(options[i], i), divider = new Border { Height = 1, Margin = new Thickness(20, 0, 0, 0), Background = Ui.Fill(26) };
            if (group.Children.Count > 0) group.Children.Add(divider);
            lines.Add(line); dividers.Add(divider);
            group.Children.Add(line);
        }
        row = Math.Min(row, options.Count - 1);
        Update(); Mark();
    }

    Border MakeRow(Option o, int index)
    {
        // The name has what the rest leaves, so a long one is cut short and never lies under a bar or a value.
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition()); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        if (o.Words) grid.Children.Add(new TextBlock { Text = o.Name, FontSize = 17, LineHeight = 25, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 12) });
        else grid.Children.Add(new TextBlock { Text = o.Name, FontSize = 19, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0), HorizontalAlignment = HorizontalAlignment.Left, TextTrimming = TextTrimming.CharacterEllipsis });
        var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        Level level = null;
        if (o.Level != null) { level = new Level(o.On == null ? 170 : 110, null); level.Margin = new Thickness(0, 0, 16, 0); right.Children.Add(level); }
        bool steps = o.Change != null && o.Also == null && (o.On == null || o.Run != null);
        if (steps) right.Children.Add(Arrow("\uE76B", index, -1));
        var value = new TextBlock { FontSize = 18, Opacity = 0.85, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Center, MaxWidth = 300, MinWidth = steps ? 70 : 0, TextTrimming = TextTrimming.CharacterEllipsis };
        right.Children.Add(value);
        if (steps) right.Children.Add(Arrow("\uE76C", index, 1));
        if (o.Out) { TextBlock away = Ui.Glyph("\uE8A7", 14); away.Opacity = 0.65; away.Margin = new Thickness(12, 0, 6, 0); away.VerticalAlignment = VerticalAlignment.Center; right.Children.Add(away); }
        var also = new TextBlock { FontSize = 16, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        if (o.Also != null)
        {
            var b = new Border { Height = 36, MinWidth = 84, Padding = new Thickness(14, 0, 14, 0), Margin = new Thickness(16, 0, 0, 0), Background = Ui.Fill(34), Child = also };
            Ui.Round(b, 14);
            b.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; row = index; Mark(); Change(1); };
            Ui.Press(b);
            right.Children.Add(b);
        }
        var knob = new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(11) };
        var track = new Border { Width = 50, Height = 30, CornerRadius = new CornerRadius(15), Padding = new Thickness(4), Margin = new Thickness(14, 0, 4, 0), Child = knob };
        if (o.On != null) right.Children.Add(track);
        Grid.SetColumn(right, 1);
        grid.Children.Add(right);
        refresh.Add(delegate
        {
            value.Text = o.Value();
            if (o.Also != null) also.Text = o.Also();
            if (level != null) { level.Colour(); level.Value = o.Level(); }
            if (o.On == null) return;
            bool on = o.On();
            track.Background = on ? Ui.Accent : Ui.Fill(50);
            knob.Background = on ? Ui.OnAccent : Ui.Soft;
            knob.HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        });
        var line = new PressBox { Height = o.Words ? double.NaN : 56, Padding = new Thickness(18, 0, 14, 0), BorderThickness = new Thickness(2), Cursor = Cursors.Hand, Child = grid };
        Ui.Round(line, 18);
        System.Windows.Automation.AutomationProperties.SetName(line, o.Name);
        line.MouseMove += delegate { if (row != index) { row = index; Mark(); } };
        line.MouseLeftButtonUp += delegate { row = index; Mark(); Press(); };
        return line;
    }

    Border MakeGallery(Option o, int index)
    {
        var all = new System.Windows.Controls.Primitives.UniformGrid { Columns = o.Across };
        var faces = new List<Border>(); var names = new List<TextBlock>();
        cells[o] = new List<Border>();
        o.At = Math.Max(0, Array.IndexOf(o.Samples, o.Value()));
        for (int i = 0; i < o.Samples.Length; i++)
        {
            int n = i;
            string what = o.Samples[i];
            var face = new Border { HorizontalAlignment = HorizontalAlignment.Center };
            var name = new TextBlock { Text = what, FontSize = guide ? 15 : 14, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 4, 0, 0) };
            var stack = new StackPanel(); stack.Children.Add(face); stack.Children.Add(name);
            var cell = new PressBox { Padding = new Thickness(4, 5, 4, 3), BorderThickness = new Thickness(2), Background = Ui.Fill(1), Cursor = Cursors.Hand, Child = stack };
            Ui.Round(cell, 14);
            System.Windows.Automation.AutomationProperties.SetName(cell, what);
            if (o.Has != null) cell.ToolTip = what;   // the names of apps can be long
            cell.MouseMove += delegate { if (row == index && o.At == n) return; row = index; o.At = n; Mark(); };
            cell.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; row = index; o.At = n; Mark(); Press(); };
            Ui.Press(cell);
            cells[o].Add(cell); faces.Add(face); names.Add(name); all.Children.Add(cell);
        }
        string drawn = null;
        refresh.Add(delegate
        {
            string now = o.Shown(), used = o.Value();
            if (now != drawn)
            {
                drawn = now;
                for (int i = 0; i < faces.Count; i++) { faces[i].Child = o.Draw(o.Samples[i]); if (o.Face != null) names[i].FontFamily = o.Face(o.Samples[i]); }
            }
            for (int i = 0; i < names.Count; i++)
            {
                bool on = o.Has != null ? o.Has(o.Samples[i]) : o.Samples[i] == used;
                names[i].Text = on ? "\u2713 " + o.Samples[i] : o.Samples[i];
                names[i].FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal;
                names[i].Foreground = on ? Ui.Accent : Ui.Fore;
            }
        });
        return new Border { Padding = new Thickness(10, 8, 10, 8), BorderThickness = new Thickness(0), Child = all };
    }

    FrameworkElement Arrow(string glyph, int index, int step)
    {
        var b = new Border { Width = 40, Height = 40, Background = Brushes.Transparent, Child = new TextBlock { Text = glyph, FontFamily = Ui.Icons, FontSize = 14, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
        b.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; row = index; Mark(); Change(step); };
        Ui.Press(b);
        return b;
    }

    void Update() { foreach (Action a in refresh) a(); }

    void Mark()
    {
        for (int i = 0; i < lines.Count; i++)
        {
            List<Border> faces;
            if (cells.TryGetValue(options[i], out faces))
            {
                for (int n = 0; n < faces.Count; n++)
                {
                    bool here = i == row && n == options[i].At;
                    faces[n].Background = Ui.Fill((byte)(here ? 30 : 1));
                    faces[n].BorderBrush = here ? (Brush)Ui.Fill(230) : Brushes.Transparent;
                    if (here) faces[n].BringIntoView();
                }
                dividers[i].Opacity = 1;
                continue;
            }
            lines[i].Background = Ui.Fill((byte)(i == row ? 30 : 1));
            lines[i].BorderBrush = i == row ? (Brush)Ui.Fill(230) : Brushes.Transparent;
            dividers[i].Opacity = i == row || i == row + 1 ? 0 : 1;
            if (i == row && i > 0) lines[i].BringIntoView();
        }
        bool pictures = options.Count > 0 && options[row].Samples != null;
        if (row == 0 && (!pictures || options[0].At < options[0].Across)) scroll.ScrollToTop();   // with the heading
        bool said = hint.Text != usual;   // something that was reported stays until the next press
        usual = guide ? "Arrows to look around    Enter to choose    " + (section == sections.Count - 1 ? "Tab to finish" : "Tab for the next step    Esc to skip") : KeysFor(options.Count > 0 ? options[row] : null);
        if (!said) hint.Text = usual;
    }

    // What the keys do on a row, and nothing that they do not do there.
    static string KeysFor(Option o)
    {
        const string gap = "    ", close = "Esc to close";
        if (o == null) return close;
        if (o.Samples != null) return "Arrows to look around" + gap + "Enter to use it" + gap + "Ctrl+Z to go back" + gap + close;
        string keys = o.Keys;
        if (keys == null && o.Also != null) keys = "Enter to use it" + gap + "Right to delete it";
        if (keys == null && !o.Words)
        {
            bool sides = o.Change != null && (o.On == null || o.Run != null);
            keys = (sides ? "Left and right to change" : "") + (sides && o.Run != null ? gap : "") + (o.On != null ? "Enter to switch on or off" : o.Run != null ? "Enter to select" : "");
        }
        return "Up and down to choose" + gap + (string.IsNullOrEmpty(keys) ? "" : keys + gap) + close;
    }

    void Move(int step)
    {
        if (options.Count == 0) return;
        Sounds.Play("move");
        Option o = options[row];
        armed = null;
        // Up and down go through the pictures first.
        if (o.Samples != null && (step < 0 ? o.At >= o.Across : o.At / o.Across < (o.Samples.Length - 1) / o.Across)) { o.At = Math.Min(o.Samples.Length - 1, o.At + step * o.Across); Mark(); Clear(); return; }
        row = (row + step + options.Count) % options.Count;
        o = options[row];
        if (o.Samples != null) o.At = step > 0 ? 0 : (o.Samples.Length - 1) / o.Across * o.Across;
        Mark(); Clear(); Update();
    }
    // Keeps the marked one away from the edge where the list fades.
    void Clear()
    {
        List<Border> faces;
        if (row > 0 || options[row].Samples != null && options[row].At >= options[row].Across) Ui.Seen(cells.TryGetValue(options[row], out faces) ? faces[options[row].At] : lines[row]);
    }

    void Change(int step, bool held = false)
    {
        if (options.Count == 0) return;
        if (held && (options[row].Once || options[row].On != null && options[row].Run == null)) return;   // a switch would go on and off
        if (options[row].Samples != null) { Option g = options[row]; Sounds.Play("move"); g.At = (g.At + step + g.Samples.Length) % g.Samples.Length; Mark(); return; }
        if (options[row].Change == null) return;
        if (!options[row].Quiet) Sounds.Play(step > 0 ? "up" : "down");
        Try(delegate { options[row].Change(step); });
    }

    void Press()
    {
        if (options.Count == 0) return;
        Option o = options[row];
        if (o.Samples != null) { Sounds.Play("open"); Try(delegate { o.Pick(o.Samples[o.At]); }); return; }
        if (!o.Quiet) Sounds.Play(o.Run != null ? "open" : "up");
        Try(delegate { if (o.Run != null) o.Run(); else if (o.Change != null) o.Change(1); });
    }

    void Turn(int step)
    {
        if (guide && section + step < 0) return;
        if (guide && section + step >= sections.Count) { Sounds.Play("open"); Finish(); return; }
        Sounds.Play("move"); Select(section + step);
    }
    void Leave() { Sounds.Play("back"); if (guide) Finish(); else Hide(); }
    void Finish() { Close(); home.GuideDone(); }

    void Try(Action run)
    {
        hint.Text = usual;
        try { run(); } catch (Exception e) { hint.Text = e.Message; }
        Update();
    }

    // Waits for an answer from another program and shows what went wrong, if anything.
    async void Do(Task work)
    {
        try { await work; hint.Text = usual; } catch (Exception e) { hint.Text = e.Message; }
        Update();
    }

    void OnKey(object sender, KeyEventArgs e)
    {
        e.Handled = true;
        if (find.IsKeyboardFocused && (find.Text != "" ? e.Key != Key.Up && e.Key != Key.Down && e.Key != Key.Enter && e.Key != Key.Tab : e.Key == Key.Back))   // these are for the words in the field
        {
            if (e.Key == Key.Escape) find.Text = ""; else e.Handled = false;
            return;
        }
        if (e.Key == Key.Up) Move(-1);
        else if (e.Key == Key.Down) Move(1);
        else if (e.Key == Key.Left) Change(-1, e.IsRepeat);
        else if (e.Key == Key.Right) Change(1, e.IsRepeat);
        else if (e.IsRepeat) return;
        else if (e.Key == Key.Z && Keyboard.Modifiers == ModifierKeys.Control) Back();
        else if (e.Key == Key.Enter || e.Key == Key.Space) Press();
        else if (e.Key == Key.Escape || e.Key == Key.Back) Leave();
        else if (e.Key == Key.Tab) Turn(Keyboard.Modifiers == ModifierKeys.Shift ? -1 : 1);
        else e.Handled = false;
    }

    public void OnPad(PadInput p)
    {
        if (p.Y != 0) Move(p.Y);
        if (p.X != 0) Change(p.X, p.Held);
        if (p.Confirm) Press();
        if (p.Previous) Turn(-1);
        if (p.Next) Turn(1);
        if (guide && p.Back) Turn(-1); else if (p.Back || p.Menu) Leave();
    }

    void Back()
    {
        bool can = Look.CanUndo;
        Sounds.Play("back");
        Try(Look.Undo);
        hint.Text = can ? "The last change is undone" : "There is nothing to undo";
    }

    public void Type(string words) { find.Text = words; }

    List<Option> Found(string query)
    {
        var list = Find(query).Select(f => new Option { Name = f.Item2, Value = () => f.Item1, Run = delegate { Open(f.Item1, f.Item2); } }).ToList();
        if (list.Count == 0) list.Add(new Option { Name = "No setting has that in its name. Try another word.", Words = true });
        return list;
    }

    // The settings whose name has what was typed, also for the search in the app menu.
    public List<Tuple<string, string>> Find(string query)
    {
        // Put together once in a while, and not for every letter.
        if (known == null || DateTime.UtcNow - listed > TimeSpan.FromSeconds(30)) { known = sections.SelectMany(s => s.Item3().Where(o => !o.Words).Select(o => Tuple.Create(s.Item1, o.Name, o.Known))).ToList(); listed = DateTime.UtcNow; }
        return known.Select(k => Tuple.Create(AppsWindow.Score(k.Item2, k.Item3, query), k)).Where(k => k.Item1 >= 0).OrderBy(k => k.Item1).Take(6).Select(k => Tuple.Create(k.Item2.Item1, k.Item2.Item2)).ToList();
    }
    List<Tuple<string, string, string>> known;
    DateTime listed;
    public void Open(string name, string option)
    {
        Open(name);
        int at = options.FindIndex(o => o.Name == option);
        if (at < 0) return;
        row = at; Mark();
    }

    static string OnOff(bool on) { return on ? "On" : "Off"; }
    static string Capital(string s) { return s == "" ? "" : char.ToUpper(s[0]) + s.Substring(1); }

    static Option Toggle(string name, Func<bool> get, Action<bool> set)
    {
        return new Option { Name = name, Value = () => OnOff(get()), On = get, Change = delegate { set(!get()); } };
    }

    List<Option> LightOptions()
    {
        Lights l = home.Lights;
        Func<string, string> live = s => l.Online ? s : "Not running";
        var list = new List<Option>
        {
            new Option { Name = "All lights", Value = () => live(OnOff(l.Power)), On = () => l.Online && l.Power, Change = delegate { Do(l.SetPower(!l.Power)); } },
            Toggle("Follow the wallpaper", () => l.Match, on => Do(home.SetMatch(on))),
            new Option { Name = "Effect", Value = () => live(Capital(l.Effect)), Change = step => Do(l.SetEffect(Lights.Effects[(Math.Max(0, Array.IndexOf(Lights.Effects, l.Effect)) + step + Lights.Effects.Length) % Lights.Effects.Length])) },
            new Option { Name = "One colour", Value = () => l.Match ? "From wallpaper" : ColorName(l.Color), Change = step => Do(l.Pick(Colors[(ColorIndex(l.Color) + step + Colors.GetLength(0)) % Colors.GetLength(0), 0])) },
            new Option { Name = "Brightness", Value = () => l.Brightness + " %", Level = () => l.Brightness / 100.0, Change = step => Do(l.SetBrightness(l.Brightness + step * 5)) },
            new Option { Name = "Effect speed", Value = () => l.Speed + " %", Level = () => l.Speed / 100.0, Change = step => Do(l.SetSpeed(l.Speed + step * 10)) }
        };
        if (l.Intensity != null) list.Add(new Option { Name = "Effect intensity", Value = () => l.Intensity + " %", Level = () => (l.Intensity ?? 0) / 100.0, Change = step => Do(l.SetIntensity((l.Intensity ?? 50) + step * 10)) });
        list.Add(Toggle("Dim while the timer runs", () => Look.On("timerLights"), on => { Look.Set("timerLights", on); TimerWidget.Share(on); }));
        string last = null;
        foreach (Lights.Light device in l.Devices)
        {
            Lights.Light first = device;
            Func<Lights.Light> now = () => l.Devices.FirstOrDefault(d => d.Kind == first.Kind && d.Single == first.Single && d.Ids[0] == first.Ids[0]) ?? first;
            string head = device.Single ? "Each lamp" : "Devices";
            list.Add(new Option
            {
                Head = head == last ? null : head, Name = device.Name, Value = () => now().On ? now().Brightness + " %" : "Off",
                Level = () => now().On ? now().Brightness / 100.0 : 0, On = () => now().On,
                Change = step => Do(l.Dim(now(), now().Brightness + step * 10)), Run = delegate { Do(l.Toggle(now())); }
            });
            last = head;
        }
        list.Add(new Option { Name = "Open KB.Setup", Head = "", Out = true, Run = delegate { Hide(); Lights.OpenApp(); } });
        return list;
    }

    static int ColorIndex(string hex)
    {
        for (int i = 0; i < Colors.GetLength(0); i++) if (string.Equals(Colors[i, 0], hex, StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }

    static string ColorName(string hex) { int i = ColorIndex(hex); return i < 0 ? "Custom" : Colors[i, 1]; }

    List<Option> WallpaperOptions()
    {
        var list = new List<Option> { new Option { Name = "Wallpaper", Value = Wallpapers.Title, Change = step => home.ChangeWallpaper(step) } };
        if (Wallpapers.Engine) list.Add(new Option { Name = "Switch between", Value = () => Wallpapers.Pictures ? "Ordinary pictures" : "Wallpaper Engine", Change = delegate { Wallpapers.Pictures = !Wallpapers.Pictures; Rebuild(); } });
        if (Wallpapers.Pictures)
        {
            list.Add(new Option { Name = "Folder", Value = Wallpapers.FolderName, Change = step => Wallpapers.NextFolder(step) });
            list.Add(new Option { Name = "Choose a picture", Value = () => "Browse", Run = ChoosePicture });
            list.Add(new Option { Name = "Size of the picture", Value = () => Wallpapers.Size, Change = step => Do(Wallpapers.Fit(Wallpapers.Step(Wallpapers.Sizes, Wallpapers.Size, step))) });
        }
        else list.Add(new Option { Name = "Folder", Value = Wallpapers.Place, Change = step => Wallpapers.From = Wallpapers.Step(Wallpapers.Places(), Wallpapers.From, step) });
        // The colour over the wallpaper is looked for here, beside the picture it covers (it was under Look until 1.4.5).
        list.Add(Choose("Colour over the wallpaper", "tint", "Off", "Light", "Strong"));
        if (home.OtherScreens > 0) list.Add(Toggle("On every screen", () => Wallpapers.EveryScreen, on => Wallpapers.EveryScreen = on));
        if (home.Lights.Installed) list.Add(Toggle("Lights follow the wallpaper", () => home.Lights.Match, on => Do(home.SetMatch(on))));
        if (Wallpapers.Engine) list.Add(new Option { Head = "", Name = "Open Wallpaper Engine", Out = true, Run = delegate { Wallpapers.OpenEngine(); } });
        return list;
    }

    // For a game that no shop knows about. Those from the shops come by themselves.
    void AddGame()
    {
        var ask = new Microsoft.Win32.OpenFileDialog { Title = "Choose the game's program or shortcut", Filter = "Programs and shortcuts|*.exe;*.lnk;*.url", DereferenceLinks = false };
        Hide();   // the menu closes when another window comes in front, and opens again afterwards
        string said = null;
        if (ask.ShowDialog(home) == true)
        {
            try
            {
                string name = OwnGames.Add(home.Folder, ask.FileName);
                said = name == null ? "That game is in the list already." : name + " is on the Games page now.";
                if (name != null) home.ReloadAll();
            }
            catch (Exception e) { said = "Could not add it: " + e.Message; }
        }
        Open("Apps");
        if (said != null) home.Say(said);
    }

    async void ChoosePicture()
    {
        var ask = new Microsoft.Win32.OpenFileDialog { Title = "Choose a picture", Filter = "Pictures|*.jpg;*.jpeg;*.jfif;*.png;*.bmp", InitialDirectory = Wallpapers.PictureFolder };
        Hide();   // the menu closes when another window comes in front, and opens again afterwards
        if (ask.ShowDialog(home) == true) await home.ShowWallpaper(() => Wallpapers.Use(ask.FileName));
        Open("Wallpaper");
    }

    public void Refresh() { if (IsVisible) Update(); }

    List<Option> SoundOptions()
    {
        Music m = home.Music;
        var list = new List<Option>
        {
            // As for a program below: the bar is how loud it is, and the switch turns the sound off and on.
            new Option { Name = "Volume", Known = "mute sound", Value = () => Volume.Muted ? "Off" : Math.Round(Volume.Get() * 100) + " %", Level = () => Volume.Muted ? 0 : Volume.Get(), On = () => !Volume.Muted,
                Change = delegate(int step) { Volume.Set((float)Math.Max(0, Math.Min(1, Volume.Get() + step * 0.05))); if (step > 0) Volume.Muted = false; }, Run = delegate { Volume.Muted = !Volume.Muted; } },
            new Option { Name = "Playing now", Value = () => m.Title == "" ? "Nothing" : m.Title, Change = step => Do(m.Send(step)), Run = delegate { Do(m.Send(0)); } },
            new Option { Name = "Play or pause", Value = () => m.Title == "" ? "" : m.Playing ? "Playing" : "Paused", Run = delegate { Do(m.Send(0)); } },
            new Option { Name = "Choose speakers and microphone", Out = true, Run = delegate { Ui.Start("ms-settings:sound"); } },
            // KB.Home's own sounds sit with the other sounds, where people look for them (they were under Look until 1.4.5).
            Under("Sounds of KB.Home", Heard(Choose("Sounds when moving and choosing", "sounds", Sounds.Sets))),
            Heard(Choose("How loud the sounds are", "volume", Sounds.Volumes))
        };
        // Read once, when the page opens. The programs come after the speakers' own volume, which is above all of them.
        int at = 4;
        foreach (Voice one in Mixer.Read())
        {
            Voice v = one;
            list.Insert(at++, new Option
            {
                Head = at == 5 ? "Programs" : null, Name = v.Name, Value = () => v.Muted ? "Off" : Math.Round(v.Level * 100) + " %", Level = () => v.Muted ? 0 : v.Level, On = () => !v.Muted,
                Change = delegate(int step) { v.Level = (float)Math.Max(0, Math.Min(1, v.Level + step * 0.05)); if (v.Level > 0) v.Muted = false; Mixer.Set(v.Id, v.Level); },
                Run = delegate { v.Muted = !v.Muted; Mixer.Mute(v.Id, v.Muted); }
            });
        }
        return list;
    }

    // The rows stand in the order things are done.
    List<Option> MonitorOptions()
    {
        PlayStation p = home.Ps5;
        Option use = Toggle("Another device uses one of my monitors", () => home.HasPs5, on => { home.HasPs5 = on; Rebuild(); });
        if (!home.HasPs5) return new List<Option> { use, new Option { Head = "What it does", Words = true, Name = "Shows a console, a laptop, a TV box or anything else that is connected to one of your monitors, and the PC again, without reaching for the monitor's own buttons." } };
        var list = new List<Option>
        {
            use,
            Under("1. The other device", new Option { Name = "It is", Value = () => p.Kind, Change = step => { p.NextKind(step); home.FillBar(); Rebuild(); } }),
            new Option { Name = "It shares", Value = () => p.MonitorName, Change = p.NextMonitor },
            Under("2. Where it is connected", new Option { Name = "Its input", Value = () => p.InputName, Change = p.NextInput }),
            new Option { Name = "Not sure? Find its input", Run = delegate { Answer(p.Find(), "Now choose " + p.Called + " with the monitor's own button, wait a little, and come back to the PC."); } },
            new Option { Name = "The input of the PC", Value = () => p.PcInputName, Change = p.NextPcInput },
            Under("3. Try it", new Option { Name = "Show it for ten seconds", Run = delegate { Answer(p.Try(), "Switching. The PC comes back by itself."); } }),
            Under("Use it", new Option { Name = "The monitor shows", Value = () => p.OnScreen ? p.Kind : "PC", Run = delegate { Hide(); home.SwitchMonitor(); } })
        };
        if (p.Wakes)
        {
            list.Add(Under("PS5", new Option { Name = "Controller battery", Value = () => home.Pad.Battery < 0 ? "Not connected" : home.Pad.Battery + " %" }));
            list.Add(new Option { Name = "Let go of the controller", Run = delegate { hint.Text = PlayStation.ReleaseController(); } });
            list.Add(new Option { Name = "Open Remote Play", Out = true, Run = delegate { p.OpenRemotePlay(); } });
        }
        list.Add(new Option { Head = "If nothing happens", Words = true, Name = "Turn on DDC/CI in the monitor's own menu: it lets the PC steer the monitor. Connect the monitor without a hub or dock. There is also a widget, Monitor switch, for the home screen." });
        return list;
    }

    // Says what to do while something takes its time, and then how it went. Also on the home screen, as the menu may be gone by then.
    async void Answer(Task<string> work, string meanwhile)
    {
        hint.Text = meanwhile;
        string said;
        try { said = await work; } catch (Exception e) { said = e.Message; }
        hint.Text = said; home.Say(said);
        Update();
    }

    // Keys like Ctrl+F stay on one line.
    static string Unbroken(string text) { return System.Text.RegularExpressions.Regex.Replace(text, @"(?<=\w)\+(?=\w)", "\u2060+\u2060"); }

    // What people ask about. The first line is the question, the others the answer, each short enough for one row or two.
    static readonly string[][] Topics =
    {
        new[] { "How do I get back to the home screen?", "Press the Home button on the bar, or minimise what is in front.", "Ctrl+Alt+M opens this menu from anywhere. On a controller it is Options or Menu. Windows+Ctrl+W lifts the home screen and widgets over what is open, and back." },
        new[] { "Which keys can I use?", "On the home screen, start typing to find an app or a file. On the games page, start typing to go to a game.", "Ctrl+G shows the games, Ctrl+W the next wallpaper and Ctrl+M this menu. On a game, Ctrl+F makes it a favourite, Ctrl+H hides it and Ctrl+R picks another one for you." },
        new[] { "My game is not in the list", "Games from Steam, Epic, EA, Ubisoft, GOG, Riot and Xbox are found by themselves. Just installed one? Choose System here, then Look for new games and apps. Any other game: choose Apps, then Add a game.", "Is it under Hidden? Change the list with the shoulder buttons, and press the button that hides once more." },
        new[] { "How do I change the widgets?", "Choose Widgets here, then the screen you want to change.", "Drag a widget to move it, drag its corner to change its size, and take it away with the cross. Back to the standard undoes it all." },
        new[] { "Where did Windows' taskbar go?", "KB.Home's own bar stands in its place. Turn that off under Bar, and Windows' taskbar is back at once." },
        new[] { "Another device on the same monitor", "Monitor switch, here in the menu, shows a console, a laptop or anything else that is connected to one of your monitors.", "Follow the three steps there. The monitor must allow it: turn on DDC/CI in the monitor's own menu. That is the setting that lets a PC steer it." },
        new[] { "I changed too much", "Ctrl+Z takes back one change at a time, here in the menu.", "Or choose a style under Look: it sets theme, layout, bar and app menu together." },
        new[] { "The lights do not follow", "Lights need KB.Setup, a free program by the same maker. With it installed, Lights stands at the top of this menu." }
    };

    List<Tuple<string, List<string>>> report;   // the text for the one who helps, while it is shown in place of the help

    List<Option> HelpOptions()
    {
        var list = new List<Option>();
        if (report != null)
        {
            string whole = Report.Whole(report);
            list.Add(new Option { Head = "For the one who helps you. KB.Home sends nothing by itself", Name = "Copy all of this", Run = delegate { Clipboard.SetText(whole); hint.Text = "Copied. Paste it where you talk together"; } });
            list.Add(new Option { Name = "Back to Help", Run = delegate { report = null; Select(section); } });
            foreach (var part in report)
                for (int i = 0; i < part.Item2.Count; i++) list.Add(new Option { Head = i == 0 ? part.Item1 : null, Name = part.Item2[i], Words = true });
            return list;
        }
        list.Add(new Option { Head = "Something is wrong", Name = "Make a text for the one who helps you", Run = delegate { report = MakeReport(); Select(section); } });
        foreach (string[] topic in Topics)
            for (int i = 1; i < topic.Length; i++) list.Add(new Option { Head = i == 1 ? topic[0] : null, Name = topic[i], Words = true });
        list.Add(new Option { Head = "", Name = "Show the welcome guide", Run = delegate { Hide(); home.OpenGuide(); } });
        return list;
    }

    List<Tuple<string, List<string>>> MakeReport()
    {
        string screens = string.Join(", ", System.Windows.Forms.Screen.AllScreens.Select(s => s.Bounds.Width + " x " + s.Bounds.Height));
        double scale = PresentationSource.FromVisual(this) == null ? 1 : PresentationSource.FromVisual(this).CompositionTarget.TransformToDevice.M11;
        return Report.Parts(Look.Everything, screens + ", at " + Math.Round(scale * 100) + " %", home.Pad.Battery, Report.Tail(System.IO.Path.Combine(home.Folder, "errors.log"), 60000),
            Report.Tail(System.IO.Path.Combine(home.Folder, "crashes.log"), 4000), Report.Hidden(home.Folder, Look.Everything));
    }

    // One of several, by the names they are saved under.
    static Option Choose(string name, string key, params string[] values)
    {
        return new Option { Name = name, Value = () => Look.Text(key), Change = step => Look.Set(key, values[(Math.Max(0, Array.IndexOf(values, Look.Text(key))) + step + values.Length) % values.Length]) };
    }
    static Option Choose(string name, string key) { return Toggle(name, () => Look.On(key), on => Look.Set(key, on)); }
    // Lets the new choice be heard at once.
    static Option Heard(Option o) { Action<int> change = o.Change; o.Change = step => { change(step); Sounds.Play("open"); }; o.Quiet = true; return o; }
    static Option Under(string head, Option o) { o.Head = head; return o; }

    List<Option> LookOptions()
    {
        Option accent = Under("Colours", Choose("Accent colour", "accent", home.Lights.Installed ? Look.Accents : Look.Accents.Where(a => a != "Room lights").ToArray()));
        var list = new List<Option>(Few("Styles: theme, layout, bar and app menu together", Styles(), "styles", 4, Look.Styles.Keys.ToArray()).Concat(Few("Theme", Themes(), "themes", 5, Look.Themes.Select(t => t.Name).ToArray())))
        {
            accent,
            Choose("Cards", "cards", "Glass", "Clear", "Solid"),
            Choose("Corners", "corners", "Round", "Soft", "Square"),
            Choose("Other theme at night", "night", new[] { "Off" }.Concat(Look.Themes.Select(t => t.Name)).ToArray()),
            new Option { Name = "The night begins", Value = () => Look.Text("nightFrom") + ":00", Change = step => Look.Set("nightFrom", ((int.Parse(Look.Text("nightFrom")) - 17 + step + 7) % 7 + 17).ToString()) }
        };
        // Without KB.Setup there is no room light to follow, and the accent is the theme's or white.
        if (!home.Lights.Installed) { Func<string> shown = accent.Value; accent.Value = () => shown() == "Room lights" ? "White" : shown(); }
        if (home.Lights.Installed) list.Add(Toggle("Same look in KB.Setup", () => Look.On("together"), on => { Look.Set("together", on); if (on) Do(home.Lights.Wear(true)); }));
        list.AddRange(Ways());
        list.Add(new Option { Head = "Saved looks", Name = "Save how it looks now", Run = delegate { string name = Look.SaveAs(); Rebuild(); hint.Text = "Saved as " + name; } });
        foreach (string one in Look.SavedNames())
        {
            string name = one;
            list.Add(new Option { Name = name, Once = true, Value = () => "Use", Also = () => armed == name ? "Press again" : "Delete", Run = delegate { Look.Use(name); Rebuild(); }, Change = delegate(int step) { if (step < 0) { armed = null; return; } if (!Sure(name)) return; Look.Forget(name); Rebuild(); } });
        }
        list.Add(new Option { Name = "Open the folder, to share or add looks", Out = true, Run = delegate { Hide(); Ui.Start(Look.SavedFolder()); } });
        list.Add(Confirmed("Back to the standard look", delegate { Look.Use(null); }, false));
        return list;
    }

    bool everyFont;
    Option FontsFor(string key, string extra, string example, double size)
    {
        List<string> names = everyFont ? Fonts.All() : Fonts.Names();
        if (extra != null) names.Insert(0, extra);
        if (!names.Contains(Look.Text(key))) names.Add(Look.Text(key));   // one from the long list, or from another PC
        Func<string, FontFamily> face = name => name == Fonts.Same ? Fonts.Text : Fonts.Family(name);
        return new Option { Name = key == "font" ? "Font" : "Font of the clock and headings", Samples = names.ToArray(), Across = 5, Value = () => Look.Text(key), Shown = () => key == "font" ? "" : Look.Text("font"), Pick = name => Look.ChooseFont(key, name),
            Draw = name => new Border { Height = 42, Child = new TextBlock { Text = example, FontFamily = face(name), FontSize = size, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center } } };
    }

    List<Option> TextOptions()
    {
        return new List<Option>
        {
            Under("Text", FontsFor("font", null, "Aa Bb", 27)),
            Under("Clock and headings", FontsFor("clockFont", Fonts.Same, "12:30", 27)),
            Under("Size", Choose("All text", "size", "Small", "Normal", "Large", "Extra large")),
            Choose("Thicker letters", "bold"),
            Under("Clock", Choose("Size of the clock", "clockSize", "Small", "Normal", "Large")),
            Choose("Hours on the clock", "clockStyle", "As in Windows", "24 hours", "12 hours"),
            Under("More fonts", Choose("Layouts bring their own font", "layoutFonts")),
            new Option { Name = everyFont ? "Show only the best ones" : "Show every font on this PC", Run = delegate { everyFont = !everyFont; row = 0; Rebuild(); scroll.ScrollToTop(); } },
            new Option { Name = "Open the folder for your own fonts", Out = true, Run = delegate { Directory.CreateDirectory(Fonts.Folder); Hide(); Ui.Start(Fonts.Folder); } },
            new Option { Name = "Look for new fonts", Run = delegate { Fonts.Forget(); Rebuild(); hint.Text = "Done"; } }
        };
    }

    // The guide has one question at a time, so its pictures get the room that is left.
    double Large(double size, double times = 1.21) { return guide ? size * times : size; }

    Option Styles()
    {
        return new Option { Name = "Ready-made style", Samples = Look.Styles.Keys.ToArray(), Across = guide ? 3 : 4, Value = () => Look.Style, Shown = () => Dress() + Look.Theme.Name, Face = name => Fonts.Family(Look.On("layoutFonts") ? Look.FontOf(name) : Look.Text("font")),
            Draw = name => Sample.OfStyle(Look.Styles[name], home, Large(152, 1.12), Large(85.5, 1.12)), Pick = delegate(string name)
            {
                Look.Set(Look.WholeStyle(name));
                // Without the row of apps they have to be found somewhere, so the bar starts with the same ones.
                if (!Look.On("row") && home.Bar.KeptList.Entries.Count == 0) { AppList bar = home.Bar.KeptList; bar.Entries.AddRange(new AppList(Path.Combine(home.Folder, "apps.txt")).Entries); bar.Save(); }
                if (!home.Bar.Enabled && Look.Text("barShow") != "With the app menu") hint.Text = "This style has a bar of its own. Switch it on under Bar.";
            } };
    }

    // Bars and app menus, chosen from small pictures.
    static Option Ready(string name, Dictionary<string, Dictionary<string, object>> sets, Func<Dictionary<string, object>, FrameworkElement> draw)
    {
        return new Option { Name = name, Samples = sets.Keys.ToArray(), Across = 4, Value = () => Look.Chosen(sets), Shown = () => Look.Theme.Name + Look.Text("corners") + Ui.Room, Draw = one => draw(sets[one]), Pick = one => Look.Set(sets[one]) };
    }

    Option Themes()
    {
        return new Option { Name = "Theme", Samples = Look.Themes.Select(t => t.Name).ToArray(), Across = guide ? 4 : 5, Value = () => Look.Text("theme"), Shown = () => Look.Text("accent") + Look.Text("corners") + Ui.Room,
            Draw = name => Sample.OfTheme(name, guide ? 164 : 118, guide ? 91.7 : 66), Pick = name => Look.Set("theme", name) };
    }

    Option RowApps()
    {
        var file = new AppList(Path.Combine(home.Folder, "apps.txt"));
        return Apps("Apps in the row", file.Has, name => { file.Toggle(name); home.ReloadApps(); });
    }
    Option BarApps() { return Apps("Apps on the bar", name => home.Bar.KeptList.Has(name), name => home.Bar.KeptList.Toggle(name)); }
    Option HiddenApps() { return Apps("Hidden apps", name => AppsWindow.Hidden().Contains(name), name => AppsWindow.HideApp(name, !AppsWindow.Hidden().Contains(name))); }

    // Every app in the Start menu, with the chosen ones first.
    static Option Apps(string title, Func<string, bool> has, Action<string> pick)
    {
        var all = AppEntry.StartMenuApps().Where(a => has(a.Key) || !AppEntry.Aside(a.Key, a.Value)).ToList();
        return new Option { Name = title, Samples = all.Select(a => a.Key).OrderBy(a => has(a) ? 0 : 1).ToArray(), Across = 6, Has = has,
            Shown = () => Look.Text("corners") + all.Count(a => File.Exists(AppEntry.IconFileOf(a.Value))),
            Pick = pick,
            Draw = name => AppsWindow.Face(name, AppsWindow.Picture(AppEntry.IconFileOf(all.First(a => a.Key == name).Value)), null, 52) };
    }

    List<Option> LastSteps()
    {
        return new List<Option>
        {
            // Text that reads well at a desk is about half of what a television needs.
            Under("The last choices", new Option { Name = "Where do you sit?", Value = () => Look.Size > 1 ? "On a sofa, with larger text" : "At a desk", Change = step => Look.Set("size", Look.Size > 1 ? "Normal" : "Extra large") }),
            Heard(Choose("Sounds when moving and choosing", "sounds", Sounds.Sets)),
            Toggle("Start with Windows", () => Desktop.Autostart, on => Desktop.Autostart = on),
            Toggle("Own bar instead of the taskbar", () => home.Bar.Enabled, on => home.Bar.Enabled = on),
            Toggle("Own app menu on the Windows key", () => home.AppMenu.OnWindowsKey, on => home.AppMenu.OnWindowsKey = on),
            Under("Good to know", new Option { Name = "The Windows key opens", Value = () => home.AppMenu.OnWindowsKey ? "All your apps" : "Windows' own Start menu" }),
            new Option { Name = HomeWindow.MenuKey + " opens", Value = () => "The control menu, with all settings" },
            new Option { Name = "Windows+Ctrl+W shows", Value = () => "The widgets over your open windows" },
            new Option { Name = "Options on a controller opens", Value = () => "The control menu too" },
            new Option { Name = "Games found on this PC", Value = () => home.GameCount.ToString() }
        };
    }

    // What every picture of a layout hangs on: the colours, and what has been done to the widgets.
    static string Dress() { return Look.Theme.Name + Look.Text("corners") + Ui.Room + Look.Boards + Look.On("layoutFonts") + Look.Text("font") + Look.Text("clockFont"); }
    // The font of the text or the clock after choosing this layout.
    static FontFamily LayoutFont(string layout, int which)
    {
        if (!Look.On("layoutFonts")) return which == 0 ? Fonts.Text : Fonts.Big;
        string[] f = Look.FontsOf(layout);
        return Fonts.Family(which == 0 || f[1] == Fonts.Same ? f[0] : f[1]);
    }

    Option Layouts()
    {
        bool more = home.OtherScreens > 0;
        return new Option { Name = "Ready-made layout", Samples = Look.Layouts.Keys.ToArray(), Across = (more ? 3 : 4) - (guide ? 1 : 0), Value = () => Look.Layout, Shown = Dress, Pick = name => Look.Set(Look.Whole(name)), Face = name => LayoutFont(name, 0),
            Draw = delegate(string name)
            {
                if (!more) return Sample.OfHome(Look.Layouts[name], home, Large(152), Large(85.5), LayoutFont(name, 1));
                var both = new StackPanel { Orientation = Orientation.Horizontal };
                Sample second = Sample.OfSide(name, home, Large(78, 1.7), Large(43.9, 1.7), LayoutFont(name, 1));
                second.Margin = new Thickness(5, 0, 0, 0); second.VerticalAlignment = VerticalAlignment.Bottom;
                both.Children.Add(Sample.OfHome(Look.Layouts[name], home, Large(112, 1.7), Large(63, 1.7), LayoutFont(name, 1))); both.Children.Add(second);
                return both;
            } };
    }

    IEnumerable<Option> Ways()
    {
        yield return Under("", new Option { Name = "Surprise me", Value = () => "Another theme and layout", Run = delegate { Look.Surprise(new Random()); } });
        yield return new Option { Name = "Undo the last change", Value = () => Look.CanUndo ? "Ctrl+Z" : "Nothing to undo", Run = Back, Quiet = true };
    }

    List<Option> HomeOptions()
    {
        string[] names = Look.Layouts.Keys.ToArray();
        Option middle = Under("Your own layout", Choose("In the middle", "middle", "Games", "Widgets", HomeWindow.Anywhere, "Nothing"));
        Action<int> change = middle.Change;
        middle.Change = step => { change(step); Rebuild(); };   // what can be chosen for the widgets depends on it
        List<Option> layouts = Few("Layout", Layouts(), "layouts", home.OtherScreens > 0 ? 6 : 8, names);
        var list = new List<Option>(layouts)
        {
            middle,
            Choose("Place", "place", "Bottom", "Middle"),
            Choose("Side", "align", "Left", "Centre", "Right"),
            Choose("Size of the apps", "tiles", "Small", "Medium", "Large"),
            Choose("Clock", "clock", "Corner", "Centre", "Hidden"),
            Choose("Greeting", "greeting"),
            Choose("App names", "names"),
            Choose("Small names under the other apps", "allNames"),
            Choose("Buttons at the bottom", "buttons"),
            Choose("Music at the bottom", "music"),
            Choose("Home and Games at the top", "tabs"),
            Toggle("Count how long I play", () => PlayTime.On, on => PlayTime.On = on),
            new Option { Name = "Show it over your open windows", Value = () => "Windows+Ctrl+W", Run = delegate { Hide(); home.Lift(true); } },
            Choose("Widgets on the main screen", "strip", Look.Text("middle") == HomeWindow.Anywhere ? Look.Strips.Concat(Look.Pages).ToArray() : Look.Strips)
        };
        list.InsertRange(layouts.Count, Ways());
        if (home.OtherScreens > 0) list.Add(Under(home.OtherScreens == 1 ? "The second screen, with any layout" : "The other screens, with any layout", new Option { Name = "Second screen", Samples = names, Across = 5, Value = () => Look.Text("screens"), Shown = Dress, Draw = name => Sample.OfSide(name, home, 118, 66), Pick = name => Look.Set("screens", name) }));
        return list;
    }

    List<Option> WidgetOptions()
    {
        Func<string, Action> edit = where => delegate { Hide(); home.EditWidgets(where); };
        var list = new List<Option>();
        var screens = home.Numbered().Keys.ToList();
        foreach (int i in screens) if (home.HasSide(i)) list.Add(new Option { Name = screens.Count == 1 ? "Edit the second screen" : "Edit screen " + (i + 2), Run = edit(SideWindow.Surface(i)) });
        list.Add(new Option { Name = "Edit the main screen", Run = edit("strip") });
        list.Add(new Option { Name = "Edit the Widgets page", Run = edit("page") });
        list[0].Head = "Add, move and resize";
        int first = list.Count;
        list.Add(Toggle("On the main screen", () => home.HomeWidgets, on => home.HomeWidgets = on));
        foreach (int i in screens)
        {
            int number = i;
            list.Add(Toggle(screens.Count == 1 ? "On the second screen" : "On screen " + (i + 2), () => home.SideShown(number), on => { home.ShowSide(number, on); Rebuild(); }));
        }
        list.Add(new Option { Name = "Widgets page", Value = () => OnOff(home.HasWidgetPage), On = () => home.HasWidgetPage, Change = delegate { Look.Set("widgetsPage", home.HasWidgetPage ? "Hidden" : "Shown"); } });
        list[first].Head = "Where they show";
        list.Add(Under("What they show", new Option { Name = "Notifications", Value = () => home.Notices.Blocked ? "Blocked in Windows" : OnOff(home.Notices.Enabled), On = () => !home.Notices.Blocked && home.Notices.Enabled, Change = delegate { if (home.Notices.Blocked) Ui.Start("ms-settings:privacy-notifications"); else home.Notices.Enabled = !home.Notices.Enabled; } }));
        list.Add(Choose("Degrees in the weather", "degrees", "As in Windows", "Celsius", "Fahrenheit"));
        return list;
    }

    List<Option> BarOptions()
    {
        BarWindow bar = home.Bar;
        Option use = Toggle("Own bar instead of the taskbar", () => bar.Enabled, on => { bar.Enabled = on; Rebuild(); });
        if (!bar.Enabled) return new List<Option> { use, new Option { Head = "What it does", Words = true, Name = "A bar in the look of KB.Home, with your programs, the time, the sound and what Windows wants to tell. It can lie at any edge, show only when you need it, and be shaped as you like. The taskbar in Windows comes back when you switch it off." } };
        var list = new List<Option>
        {
            use,
            Choose("When it shows", "barShow", "With the app menu", "Always", "At the edge"),
            Under("Ready-made bars", Ready("Ready-made bar", Look.Bars, set => Sample.OfBar(set, 152, 85.5))),
            Under("How it looks", Choose("Place", "barPlace", "Bottom", "Top", "Left", "Right")),
            Choose("Shape", "barShape", "Floating", "Islands", "Full width"),
            BarSide(),
            Choose("Size", "barSize", "Small", "Normal", "Large"),
            Choose("Background", "barFill", "Solid", "Glass", "Clear", "Tinted"),
            Choose("Line at the top, with the time", "topLine"),
            Under("Programs", Choose("One icon for each program", "barGroup")),
            BarNames(),
            Choose("Mark under open programs", "barDots"),
            Choose("Kind of mark", "barMark", "Dot", "Line", "Frame"),
            Choose("Icons grow under the mouse", "barGrow"),
            Choose("Middle click closes", "barMiddle"),
            Choose("Scroll for the volume", "barScroll"),
            new Option { Name = "Keep a folder on the bar", Value = () => "Shows its newest files", Run = KeepFolder },
            Under("Buttons", Choose("Home screen", "barHome")),
            Choose("All apps", "barApps"),
            Choose("Menu", "barMenu"),
            Choose("Network, sound and Bluetooth", "barQuick"),
            Choose("Notifications and quick settings from", "barPanels", "KB.Home", "Windows"),
            Choose("Hidden icons of Windows", "barTray"),
            Choose("Time", "barClock"),
            Choose("Date", "barDate"),
            Under("Apps that are always on the bar", BarApps())
        };
        if (System.Windows.Forms.Screen.AllScreens.Length > 1) list.Insert(2, Choose("Also on the other screens", "barOthers"));
        return list;
    }

    // The same three places, by the names they have along an upright bar.
    static Option BarSide()
    {
        Option o = Choose("Side", "barSide", "Left", "Centre", "Right");
        o.Value = () => { string s = Look.Text("barSide"); return !BarWindow.Upright ? s : s == "Left" ? "Top" : s == "Right" ? "Bottom" : "Middle"; };
        return o;
    }
    static Option BarNames()
    {
        Option o = Choose("Names beside the icons", "barNames");
        Action<int> change = o.Change;
        o.Change = step => { if (!BarWindow.Upright) change(step); };   // nothing would be seen of it there
        o.Value = () => BarWindow.Upright ? "Only at the bottom or top" : OnOff(Look.On("barNames"));
        return o;
    }

    List<Option> AppMenuOptions()
    {
        return new List<Option>
        {
            Toggle("Opens with the Windows key", () => home.AppMenu.OnWindowsKey, on => home.AppMenu.OnWindowsKey = on),
            Under("Ready-made app menus", Ready("Ready-made app menu", Look.Menus, set => Sample.OfMenu(set, 152, 85.5))),
            Under("How it looks", Choose("Size", "menuSize", "Small", "Compact", "Normal", "Wide", "Side", "Full screen")),
            Choose("Place", "menuPlace", "Left", "Centre", "Right"),
            Choose("Apps as", "menuView", "Tiles", "List", "Cards"),
            Choose("Icons", "menuIcons", "Small", "Normal", "Large"),
            Under("What it shows", new Option { Name = "Apps used last", Value = () => OnOff(Look.On("menuRecent")), On = () => Look.On("menuRecent"), Change = delegate { bool on = !Look.On("menuRecent"); Look.Set("menuRecent", on); if (!on) home.AppMenu.Forget(); } }),
            Choose("Apps on the home screen", "menuHome"),
            Choose("Folders and Windows", "menuFolders"),
            Choose("All apps", "menuAll"),
            Choose("Files when you search", "menuFiles"),
            Choose("Search the web with", "menuWeb", "Google", "Bing", "DuckDuckGo", "Off"),
            Under("Hidden apps", HiddenApps())
        };
    }

    List<Option> SystemOptions()
    {
        return new List<Option>
        {
            Toggle("Start with Windows", () => Desktop.Autostart, on => Desktop.Autostart = on),
            Toggle("Desktop icons", () => Program.IconsShown(), on => Program.ShowIcons(on)),
            new Option { Name = "Key that opens this menu", Value = () => HomeWindow.MenuKey, Change = step => home.ChangeMenuKey() },
            new Option { Head = "Games and apps", Name = "Edit the game list", Out = true, Run = delegate { Process.Start(Ui.Tool("notepad.exe"), "\"" + Path.Combine(home.Folder, "games.txt") + "\""); } },
            new Option { Name = "Look for new games and apps", Run = LookAgain },
            new Option { Head = "Copy of your settings", Name = "Save a copy", Value = () => "In your Downloads folder", Run = SaveCopy },
            new Option { Name = "Use a copy", Value = () => chosenCopy == null ? "Choose the file" : "Press again to use it", Run = UseCopy },
            new Option { Head = "", Name = "Show the welcome guide", Run = delegate { Hide(); home.OpenGuide(); } },
            VersionRow()
        };
    }

    async void LookAgain()
    {
        hint.Text = "Looking\u2026";
        try { await Task.Run(new Action(AppEntry.ReadStartMenu)); home.ReloadAll(); hint.Text = AppEntry.Silent ? "The Start menu does not answer. The games were looked for again." : "Done"; }
        catch (Exception e) { hint.Text = "Could not look: " + e.Message; }
    }

    string chosenCopy;   // a file that waits for a second press
    void SaveCopy()
    {
        try { hint.Text = "Saved as \u201c" + Copies.Save(home.Folder, Copies.Downloads(), DateTime.Now) + "\u201d. Your notes are in it, so keep it to yourself."; }
        catch (Exception e) { hint.Text = "Could not save it: " + e.Message; }
    }
    void KeepFolder()
    {
        Hide();   // the menu closes when another window comes in front, and opens again afterwards
        string folder = Files.AskFolder(home, "The folder to keep on the bar", Copies.Downloads());
        Open("Bar");
        if (folder == null) return;
        home.Bar.KeepFolder(folder);
        hint.Text = "It is on the bar. A right click there moves it or takes it off.";
    }
    void UseCopy()
    {
        string file = chosenCopy;
        chosenCopy = null;
        string said;
        if (file == null)
        {
            var ask = new Microsoft.Win32.OpenFileDialog { Title = "Choose a copy from KB.Home", Filter = "Copies|*.json", InitialDirectory = Copies.Downloads() };
            Hide();   // the menu closes when another window comes in front, and opens again afterwards
            bool chosen = ask.ShowDialog(home) == true;
            Open("System");
            if (!chosen) return;
            try { Copies.Read(ask.FileName); chosenCopy = ask.FileName; said = "It takes the place of your look, widgets, notes, apps and games list. Only use a copy you made yourself: its tiles can open anything on this PC."; } catch (Exception e) { said = e.Message; }
        }
        else
        {
            // What is here now is kept first: the wrong file would cost someone their notes.
            try { var copy = Copies.Read(file); string kept = Copies.Save(home.Folder, Copies.Downloads(), DateTime.Now); int without = Copies.Use(home.Folder, copy); home.ReloadAll(); said = "The copy is in use. What you had is in Downloads, as \u201c" + kept + "\u201d." + (without == 0 ? "" : " Left out: " + without + " that point to another PC or cannot be read."); }
            catch (Exception e) { said = "Could not use it: " + e.Message; }
        }
        Rebuild();
        hint.Text = said;
    }

    // Looks for a new version, or puts in the one that was found. A copy that cannot update only says which it is.
    Option VersionRow()
    {
        Updates u = home.Updates;
        var row = new Option { Head = "", Name = "KB.Home", Value = () => "Version " + Updates.Version };
        if (u == null || !u.Possible) return row;
        row.Name = u.New == null ? "Check for updates" : "Update to version " + u.New.Version;
        if (u.New != null && !string.IsNullOrEmpty(u.New.Notes)) row.Value = () => u.New.Notes.Length > 60 ? u.New.Notes.Substring(0, 60) + "\u2026" : u.New.Notes;
        row.Run = async delegate
        {
            hint.Text = u.New == null ? "Looking for a new version\u2026" : "Updating. KB.Home restarts when it is done.";
            try
            {
                if (u.New != null) { await u.Install(); return; }
                await u.Look();
                if (u.New == null) { hint.Text = "This is the newest version"; return; }
                Select(section);
            }
            catch (Exception e) { hint.Text = e is System.Net.WebException ? "The update server did not answer. Try again later." : e.Message; }
        };
        return row;
    }

    // Every app in the Start menu. Enter adds or removes it, left and right move its place in the row.
    List<Option> AppOptions()
    {
        var file = new AppList(Path.Combine(home.Folder, "apps.txt"));
        var list = new List<Option>();
        foreach (string[] entry in file.Entries)
        {
            string[] mine = entry;
            list.Add(new Option
            {
                Head = list.Count == 0 ? "In the row" : null, Keys = "Left and right to move it in the row    Enter to take it out",
                Name = mine[0], Value = () => "Place " + (file.Entries.IndexOf(mine) + 1),
                Change = delegate(int step)
                {
                    int at = file.Entries.IndexOf(mine), to = at + step;
                    if (to < 0 || to >= file.Entries.Count) return;
                    file.Entries.RemoveAt(at); file.Entries.Insert(to, mine); file.Save();
                    row = to; home.ReloadApps(); Rebuild();
                },
                Run = delegate { file.Entries.Remove(mine); file.Save(); home.ReloadApps(); Rebuild(); }
            });
        }
        list.Add(new Option { Head = "Games", Name = "Add a game", Value = () => "Choose its program", Run = AddGame });
        AppList games = OwnGames.Read(home.Folder);
        foreach (string[] entry in games.Entries)
        {
            string[] mine = entry;
            string key = "game " + mine[0];
            list.Add(new Option
            {
                Name = mine[0], Keys = "Enter to remove it", Value = () => armed == key ? "Press again to remove" : "Remove from the list",
                Run = delegate { if (!Sure(key)) return; games.Entries.Remove(mine); games.Save(); home.ReloadAll(); Rebuild(); }
            });
        }
        string head = "On this PC";
        foreach (string name in AppEntry.StartMenuNames())
        {
            string app = name;
            if (file.Entries.Any(e => string.Equals(e[1], "app:" + app, StringComparison.OrdinalIgnoreCase))) continue;
            list.Add(new Option { Head = head, Name = app, Keys = "Enter to add it", Value = () => "Add", Run = delegate { file.Entries.Add(new[] { app, "app:" + app }); file.Save(); home.ReloadApps(); row++; Rebuild(); } });   // the row above grew by one
            head = null;
        }
        return list;
    }

    List<Option> PowerOptions()
    {
        var list = new List<Option>
        {
            new Option { Name = "Lock", Run = delegate { Hide(); Native.LockWorkStation(); } },
            Confirmed("Sleep", delegate { Native.SetSuspendState(false, false, false); }),
            Confirmed("Restart", delegate { Shutdown("/r /t 0"); }),
            Confirmed("Shut down", delegate { Shutdown("/s /t 0"); }),
            Under("For a while", new Option { Name = "Go to sleep", Value = () => Rest.SleepText, Change = step => Rest.SleepIn(Beside(Rest.SleepSteps, Rest.Sleep, step)) }),
            new Option { Name = "Keep the PC awake", Value = () => Rest.AwakeText, Change = step => Rest.StayAwake(Beside(Rest.AwakeSteps, Rest.Awake, step)) }
        };
        if (Directory.Exists(Steam.Folder())) list.Insert(5, new Option { Name = "Sleep when Steam is done downloading", Value = () => Rest.DownloadsText, On = () => Rest.AfterDownloads, Change = delegate { Rest.AfterDownloads = !Rest.AfterDownloads; } });
        if (home.Lights.Installed) list.Insert(5, Toggle("Lights fade out before it sleeps", () => Look.On("sleepLights"), on => Look.Set("sleepLights", on)));
        return list;
    }
    static int Beside(int[] all, int now, int step) { return all[(Math.Max(0, Array.IndexOf(all, now)) + step + all.Length) % all.Length]; }

    Option Confirmed(string name, Action run, bool leave = true)
    {
        return new Option
        {
            Name = name, Value = () => armed == name ? "Press again to confirm" : "",
            Run = delegate { if (!Sure(name)) return; if (leave) Hide(); run(); }
        };
    }

    static void Shutdown(string args) { Process.Start(new ProcessStartInfo(Ui.Tool("shutdown.exe"), args) { CreateNoWindow = true, UseShellExecute = false }); }
}

// A list of apps, such as the row on the home screen. Keeps the comment lines at the top.
class AppList
{
    readonly Action<IEnumerable<string>> keep;
    readonly List<string> comments = new List<string>();
    public readonly List<string[]> Entries = new List<string[]>();

    public AppList(string file) : this(File.Exists(file) ? File.ReadAllLines(file, Encoding.UTF8) : new string[0], lines => Files.Write(file, string.Concat(lines.Select(l => l + "\r\n")))) { }
    public AppList(IEnumerable<string> lines, Action<IEnumerable<string>> save)
    {
        keep = save;
        foreach (string line in lines)
        {
            if (line.TrimStart().StartsWith("#")) comments.Add(line);
            else if (line.Contains("|")) Entries.Add(line.Split('|').Select(p => p.Trim()).ToArray());
        }
    }

    public bool Has(string app) { return Entries.Any(e => e.Length > 1 && string.Equals(e[1], "app:" + app, StringComparison.OrdinalIgnoreCase)); }
    // Puts an app from the Start menu last in the row, or takes it away.
    public void Toggle(string app)
    {
        if (Has(app)) Entries.RemoveAll(e => e.Length > 1 && string.Equals(e[1], "app:" + app, StringComparison.OrdinalIgnoreCase));
        else Entries.Add(new[] { FirstRun.Label(app), "app:" + app });
        Save();
    }

    public void Save() { keep(comments.Concat(Entries.Select(e => string.Join(" | ", e)))); }
}

// Windows settings the menu can change.
static class Desktop
{
    // The same shortcut as autostart.ps1 makes.
    static readonly string Link = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "KB.Home.lnk");

    // Settings and Task Manager leave the shortcut where it is when they switch it off. They note it here: the first byte is odd then.
    const string Notes = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder";
    public static bool SwitchedOff(object note) { var bytes = note as byte[]; return bytes != null && bytes.Length > 0 && bytes[0] % 2 == 1; }

    public static bool Autostart
    {
        get
        {
            if (!File.Exists(Link)) return false;
            using (RegistryKey notes = Registry.CurrentUser.OpenSubKey(Notes)) return notes == null || !SwitchedOff(notes.GetValue(Path.GetFileName(Link)));
        }
        set
        {
            if (!value) { File.Delete(Link); return; }
            string self = System.Reflection.Assembly.GetExecutingAssembly().Location;
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            dynamic shortcut = shell.CreateShortcut(Link);
            shortcut.TargetPath = self; shortcut.WorkingDirectory = Path.GetDirectoryName(self); shortcut.Description = "KB.Home";
            shortcut.Save();
            using (RegistryKey notes = Registry.CurrentUser.OpenSubKey(Notes, true)) if (notes != null) notes.DeleteValue(Path.GetFileName(Link), false);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct AppBar { public int size; public IntPtr window; public uint message, edge; public Native.RECT rect; public IntPtr state; }
    [DllImport("shell32.dll")] static extern IntPtr SHAppBarMessage(uint message, ref AppBar data);

    public static bool HideTaskbar
    {
        get { var d = new AppBar { size = Marshal.SizeOf(typeof(AppBar)) }; return ((int)SHAppBarMessage(4, ref d) & 1) != 0; }
        set
        {
            var d = new AppBar { size = Marshal.SizeOf(typeof(AppBar)), window = Native.FindWindow("Shell_TrayWnd", null), state = (IntPtr)(value ? 1 : 0) };
            SHAppBarMessage(10, ref d);
        }
    }
}
