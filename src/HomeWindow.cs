using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Path = System.IO.Path;

class Item
{
    public string Label = "";
    // A picture given as Later is read the first time it is asked for, and stays away when that fails.
    public ImageSource Image
    {
        get { lock (this) { if (later != null) { Func<ImageSource> read = later; later = null; image = read() ?? image; } return image; } }
        set { lock (this) { image = value; later = null; } }
    }
    public Func<ImageSource> Later { set { lock (this) later = value; } }
    ImageSource image;
    Func<ImageSource> later;
    public bool Cover;
    public Color Tint = Color.FromRgb(120, 130, 150);
    public Action Run;
    // For a game:
    public Func<string> Art, Logo;   // the files with a wide picture and with its title
    public string CoverFile, Folder, Program;
    public DateTime Played;
    public int Minutes;              // played in total
    public bool Timed;               // the shop it is from keeps that number itself
}

// A row of tiles from the left, where the selected one is bigger. Moves along when it is wider than the screen.
class Strip : Canvas
{
    readonly double small, gap;
    double big, bigHeight;
    double side;                      // for a row that is shorter than the screen: 0 from the left, 0.5 in the middle, 1 from the right
    readonly List<Border> tiles = new List<Border>();
    readonly List<TextBlock> names = new List<TextBlock>();
    public bool Named;                // a small name under each tile that is not the marked one
    public const double NameRoom = 32;
    int bare;                         // how many tiles still wait for their picture
    public static double Inset = 88;   // the page's left and right edge. More when a bar always stands there
    double inset;
    const double Ring = 8;            // the white line around the selected tile, and the space inside it
    public List<Item> Items = new List<Item>();
    public int Selected;
    public Action<Item> Picked, Opened;
    public Action Hovered;
    bool active = true;

    public Strip(double width, double tile, double tileHeight, double shrink, double space)
    {
        Width = width; big = tile; bigHeight = tileHeight; small = shrink; gap = space;
        Height = bigHeight; HorizontalAlignment = HorizontalAlignment.Left;
    }

    public void Resize(double width, double tile, double tileHeight, double from, bool named = false)
    {
        if (width == Width && tile == big && from == side && inset == Inset && named == Named) return;
        Named = named; inset = Inset; Width = width; big = tile; bigHeight = tileHeight; Height = tileHeight + (Named ? NameRoom : 0); side = from;
        Fill(Items);
    }

    double Total { get { return (Items.Count - 1) * (big * small + gap) + big; } }
    bool Scrolls { get { return Total > Width - 2 * Inset; } }
    public Item Current { get { return Items.Count == 0 ? null : Items[Selected]; } }

    public bool Active
    {
        set { if (active == value) return; active = value; if (Items.Count > 0) Select(Selected, true); }
    }

    public void Fill(List<Item> items)
    {
        Items = items; Children.Clear(); tiles.Clear(); names.Clear(); bare = items.Count;
        for (int i = 0; i < items.Count; i++)
        {
            int index = i;
            double round = items[i].Cover ? 18 : 30;
            var face = Ui.Round(new Border(), round);
            var tile = Ui.Round(new PressBox
            {
                Width = big, Height = bigHeight, BorderThickness = new Thickness(4), Padding = new Thickness(Ring - 4),
                Background = Brushes.Transparent, Cursor = Cursors.Hand, RenderTransform = new ScaleTransform(1, 1), Child = face
            }, round + Ring);
            System.Windows.Automation.AutomationProperties.SetName(tile, items[i].Label);
            // In a scrolling row, hovering would move the tiles under the pointer, so there only a click selects.
            tile.MouseEnter += delegate { Hovered(); if (!Scrolls) Select(index, true); };
            tile.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; Hovered(); Select(index, true); Opened(Items[index]); };
            tile.MouseRightButtonDown += delegate { Select(index, true); };   // the menu is about the selected one
            Ui.Press(face);
            tiles.Add(tile); Children.Add(tile);
            if (!Named) continue;
            var name = new TextBlock { Text = items[i].Label, FontSize = 15, Width = big * small, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, IsHitTestVisible = false };
            Canvas.SetTop(name, bigHeight + 4);
            names.Add(name); Children.Add(name);
        }
        if (items.Count > 0) Select(Math.Min(Selected, items.Count - 1), false);
    }

    // Gives a tile its picture. Only for one that can be seen: the pictures of a whole game list take time to read and much memory.
    void Dress(int i)
    {
        var face = (Border)tiles[i].Child;
        if (face.Background != null) return;
        bare--;
        if (Items[i].Cover && Items[i].Image != null) { face.Background = Ui.Picture(Items[i].Image); return; }
        face.Child = Face(Items[i]); face.Background = Ui.Tile(Items[i].Tint); face.BorderBrush = Ui.Edge; face.BorderThickness = new Thickness(1.5);
    }

    FrameworkElement Face(Item item)
    {
        if (item.Image != null)
        {
            var img = new Image { Source = item.Image, Width = big * 0.54, Height = big * 0.54, Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            return img;
        }
        return new TextBlock
        {
            Text = item.Label, FontSize = 26, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(12)
        };
    }

    public void Select(int index, bool animate)
    {
        Selected = index;
        double step = big * small + gap, x = Inset - Ring + (Scrolls ? 0 : side * (Width - Total - 2 * (Inset - Ring)));
        // The tile before the selected one stays in view, so that it is clear there is more to the left.
        if (Scrolls) x = Math.Max(Width - Inset - Total, Inset - Ring - Math.Max(0, index - 1) * step);
        for (int i = 0; i < tiles.Count; i++)
        {
            bool on = i == index;
            double scale = on ? 1 : small;
            if (bare > 0)
            {
                // Also what passes by on the way, and the next ones on both sides.
                double from = Canvas.GetLeft(tiles[i]);
                if (double.IsNaN(from)) from = x;
                if (Math.Min(from, x) < Width + 2 * big && Math.Max(from, x) > -3 * big) Dress(i);
            }
            Ui.To(tiles[i], Canvas.LeftProperty, x, animate);
            Ui.To(tiles[i], Canvas.TopProperty, bigHeight * (1 - scale), animate);
            Ui.To(tiles[i].RenderTransform, ScaleTransform.ScaleXProperty, scale, animate);
            Ui.To(tiles[i].RenderTransform, ScaleTransform.ScaleYProperty, scale, animate);
            tiles[i].BorderBrush = Ui.White((byte)(on ? (active ? 255 : 80) : 0));
            if (Named) { Ui.To(names[i], Canvas.LeftProperty, x, animate); names[i].Opacity = on ? 0 : 0.85; }   // the marked one has its name in large above the row
            x += big * scale + gap;
        }
        if (Picked != null) Picked(Items[index]);
    }

    public void Move(int step)
    {
        if (Items.Count > 0) Select((Selected + step + Items.Count) % Items.Count, true);
    }

    public void Open() { if (Current != null) Opened(Current); }
}

class HomeWindow : DesktopWindow
{
    enum View { Home, Games, Widgets }

    readonly string dir;
    readonly Strip apps, games;
    readonly StackPanel bar = new StackPanel { Orientation = Orientation.Horizontal }, musicPanel = new StackPanel { Orientation = Orientation.Horizontal };
    readonly StackPanel barArea = new StackPanel();
    readonly TextBlock barLabel = new TextBlock(), clock = new TextBlock(), date = new TextBlock(), message = new TextBlock(), heading = new TextBlock(), bigClock = new TextBlock(), bigDate = new TextBlock(), openText = new TextBlock();
    enum Zone { Row, Bar, Cards, Board }   // which part the keys and the controller move in
    const double PageWidth = 118;
    readonly TextBlock[] pages = new TextBlock[3];
    readonly Border said = new Border();   // what the home screen reports, for a few seconds
    readonly Grid views = new Grid { Height = 48 };
    readonly Border tabs;
    readonly StackPanel time = new StackPanel(), middleTime = new StackPanel();
    readonly Border[] frames = new Border[2];
    readonly Board strip, board, whole;   // under the clock, on its own page, and over the whole home page
    readonly TranslateTransform pageMark = new TranslateTransform();
    readonly Border openButton, cover = new Border { Width = 56, Height = 56, Margin = new Thickness(0, 0, 10, 0) };
    readonly TextBlock hello = new TextBlock(), about = new TextBlock(), appName = new TextBlock();
    readonly Image logo = new Image();
    readonly Grid title = new Grid();
    // Lists of games, as in Playnite: the shoulder buttons go from one to the next. See Design/Game lists in the notes.
    public static readonly string[] GameLists = { "Recent", "Favourites", "A to Z", "Most played", "Hidden" };
    readonly StackPanel topRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
    readonly StackPanel listNames = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
    readonly Border listRow = new Border { HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(22, 7, 0, 0), BorderThickness = new Thickness(1) };   // on a plate, so it reads over any picture
    List<Item> allGames = new List<Item>();
    int gameList;
    readonly HashSet<string> favourites = new HashSet<string>(), hidden = new HashSet<string>();
    readonly StackPanel play = new StackPanel { Orientation = Orientation.Horizontal }, stage = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom };
    readonly Grid shade = new Grid();
    readonly Shelf shelf;
    double artHeight, fullHeight, fullWidth;
    Zone zone = Zone.Row;
    Item shown;
    readonly Image[] art = { new Image(), new Image() };   // the selected game's wide picture, two of them to fade from one to the next
    int artTurn, artShown;
    bool softArt;
    readonly TextBlock song = new TextBlock(), artist = new TextBlock(), playGlyph = new TextBlock();
    readonly GradientStop glow = new GradientStop(Colors.Transparent, 0), glowEdge = new GradientStop(Colors.Transparent, 1);
    readonly GradientStop beam = new GradientStop(Colors.Transparent, 0), beamEdge = new GradientStop(Colors.Transparent, 1);
    readonly List<Tuple<Border, string, Action>> buttons = new List<Tuple<Border, string, Action>>();
    readonly DispatcherTimer clearMessage = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) }, settled = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
    readonly Gamepad pad = new Gamepad();
    // What the controller's buttons do here, at the bottom, as consoles show it. Only after a controller was used.
    readonly StackPanel hints = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 44, 26), IsHitTestVisible = false };
    DateTime padUsed = DateTime.MinValue;
    string hintsShown = "";
    readonly Music music = new Music();
    readonly Lights lights;
    readonly MenuWindow menu;
    readonly PlayStation ps5;
    readonly BarWindow bottomBar;
    readonly AppsWindow appMenu;
    readonly Notices notices;
    View view = View.Home;
    readonly SideWindow[] sides = new SideWindow[5];   // one place for each extra screen, empty while it shows nothing
    IEnumerable<SideWindow> Sides { get { return sides.Where(s => s != null); } }
    ImageSource coverOf;
    bool gamesLoaded, musicBusy, gameLights, away;
    int button;
    DateTime busyUntil;
    public bool UserQuit;
    public readonly List<string> Problems = new List<string>();

    public HomeWindow(string folder, double width, double height) : base(new Rect(0, 0, width, height))
    {
        dir = folder;
        Look.Load(dir);
        lights = new Lights(dir);
        ps5 = new PlayStation(Say, dir);
        notices = new Notices(dir);
        Title = "KB.Home";
        Grid root = MakeRoot();
        BuildBackground(root);

        BuildClocks(root);

        root.Children.Add(tabs = MakeTabs());

        openButton = MakePlayButton();
        BuildTitle();

        apps = new Strip(width, 208, 208, 0.78, 18);
        games = new Strip(width, 236, 346, 0.8, 16);
        apps.Picked = games.Picked = Picked;
        shelf = new Shelf();
        strip = new Board(this, "strip"); board = new Board(this, "page"); whole = new Board(this, "home");
        apps.Opened = OpenApp;
        games.Opened = shelf.Opened = OpenGame;
        apps.Hovered = games.Hovered = delegate { Go(Zone.Row); };
        shelf.Hovered = delegate { Go(Zone.Cards); };
        listRow.Child = listNames; listRow.Background = Ui.Card; listRow.BorderBrush = Ui.Edge;
        Ui.Round(listRow, 22);
        foreach (UIElement part in new UIElement[] { hello, shelf, strip, appName, apps, title, play, games }) stage.Children.Add(part);
        games.ContextMenuOpening += delegate(object s, ContextMenuEventArgs e)
        {
            Item g = games.Current;
            if (g == null) { e.Handled = true; return; }
            var marks = new ContextMenu();
            AddItem(marks, IsFavourite(g) ? "No longer a favourite" : "Favourite", delegate { MarkGame(true); });
            AddItem(marks, IsHidden(g) ? "Show again" : "Hide", delegate { MarkGame(false); });
            games.ContextMenu = marks;
        };
        games.ContextMenu = new ContextMenu();
        root.Children.Add(stage);
        root.Children.Add(whole);
        root.Children.Add(board);

        BuildBar(root);

        BuildMusic(root);

        BuildMessage(root);
        root.Children.Add(hints);
        root.Children.Remove(tabs);
        topRow.Children.Add(tabs); topRow.Children.Add(listRow);
        root.Children.Add(topRow);

        Frame = new Grid { ClipToBounds = true };
        Frame.Children.Add(root);
        Content = Frame;

        menu = new MenuWindow(this);
        appMenu = new AppsWindow(this);
        bottomBar = new BarWindow(this);
        BuildRightClick();

        clearMessage.Tick += delegate { clearMessage.Stop(); message.Text = ""; said.Visibility = Visibility.Collapsed; foreach (SideWindow s in Sides) s.Message.Text = ""; };
        KeyDown += OnKey;
        MouseWheel += delegate(object s, MouseWheelEventArgs e) { if (view == View.Widgets) return; Go(Zone.Row); if (Bare) return; Sounds.Play("move"); Row.Move(e.Delta < 0 ? 1 : -1); };
        Arrange(); Tick();
        try { FirstRun.Write(dir); } catch (Exception e) { Say("Could not make the list of apps: " + e.Message); }
        Reload(); Show(View.Home);
        Look.Changed += async delegate { try { await lights.Wear(false); } catch (Exception) { } };   // not running: it gets it the next time
        Look.Changed += delegate { bottomBar.Renew(); Arrange(); Go(Zone.Row); Tick(); RefreshMusic(); foreach (SideWindow s in Sides) s.Arrange(); };
        lights.Appeared += SyncAll;
        lights.Changed += SyncRoom;
        SyncRoom();
    }

    void SyncRoom() { if (lights.Online && lights.Power && lights.Color.Length == 7) Ui.SetRoom(Look.Parse(lights.Color)); else Ui.SetRoom(Colors.White); }

    // ---- Where everything stands, for this screen and the chosen layout ----

    void SyncAll() { foreach (SideWindow s in Sides) s.Board.Sync(); strip.Sync(); whole.Sync(); board.Sync(); }

    // The page with widgets shows by itself when there is no other screen to have them on.
    public bool HasWidgetPage { get { string how = Look.Text("widgetsPage"); return how == "Shown" || how == "" && !Sides.Any() && !Ui.Still; } }
    View Last { get { return HasWidgetPage ? View.Widgets : View.Games; } }

    internal void Arrange()
    {
        // Everything gets a little smaller on a low screen, and larger when that is wanted and fits.
        Fit = Math.Min(Look.Size, Area.Height / 1010);
        double width = fullWidth = Area.Width / Fit, height = fullHeight = Area.Height / Fit;
        Root.LayoutTransform = Fit == 1 ? Transform.Identity : new ScaleTransform(Fit, Fit);
        Cover();
        artHeight = height * 0.78;
        for (int i = 0; i < 2; i++) frames[i].Height = i == artShown && softArt ? fullHeight : artHeight;
        Strip.Inset = Math.Max(88, bottomBar.Flank / Fit + 24);
        title.Margin = new Thickness(Strip.Inset, 0, Strip.Inset, 26); openButton.Margin = new Thickness(Strip.Inset, 0, 24, 0);
        hello.Margin = new Thickness(Strip.Inset - 2, 0, Strip.Inset, 16); appName.Margin = new Thickness(Strip.Inset, 26, Strip.Inset, 4);
        heading.MaxWidth = width - 2 * Strip.Inset;
        hints.Margin = new Thickness(0, 0, BarWindow.Edge == 2 ? Math.Max(44, bottomBar.Flank / Fit + 16) : 44, 26);

        string what = Look.Text("middle");
        bool centre = Look.Text("align") == "Centre", right = Look.Text("align") == "Right", middle = Look.Text("place") == "Middle" && what != Anywhere;
        string clocks = Look.Text("clock"), tiles = Look.Text("tiles");
        // A bar that is always there takes its place from the top or the bottom.
        double foot = bottomBar.Foot / Fit, head = bottomBar.Head / Fit, low = Math.Max(0, foot - 36), high = Math.Max(0, head - 36);
        double tile = tiles == "Small" ? 156 : tiles == "Large" ? 268 : 208, card = Math.Round(Math.Max(250, Math.Min(540, height - 544 - tile - low - high)));
        double from = centre ? 0.5 : right ? 1 : 0;
        apps.Resize(width, tile, tile, from, Look.On("names") && Look.On("allNames"));
        games.Resize(width, 236, 346, 0);
        if (what == "Games") { shelf.Resize(width, card, from); FillCards(); }
        HorizontalAlignment edge = centre ? HorizontalAlignment.Center : right ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        // On the right everything is mirrored: the pages and the time change places as well.
        clock.FontSize = 58 * Fonts.ClockSize;
        time.HorizontalAlignment = clock.HorizontalAlignment = date.HorizontalAlignment = right ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        time.Margin = new Thickness(right ? Strip.Inset : 0, (Fonts.ClockSize > 1 ? 30 : 46) + high, right ? 0 : Strip.Inset, 0);
        tabs.HorizontalAlignment = musicPanel.HorizontalAlignment = right ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        tabs.Margin = new Thickness(right ? 0 : Strip.Inset, 56 + high, right ? Strip.Inset : 0, 0);
        musicPanel.Margin = new Thickness(right ? 0 : Strip.Inset - 3, 0, right ? Strip.Inset - 3 : 0, foot > 0 ? foot + 42 : 78);
        barArea.Margin = new Thickness(0, 0, 0, foot > 0 ? foot + 26 : 62);
        FitMessage();
        hello.HorizontalAlignment = appName.HorizontalAlignment = strip.HorizontalAlignment = edge;
        stage.VerticalAlignment = middle && view == View.Home ? VerticalAlignment.Center : VerticalAlignment.Bottom;
        stage.Margin = new Thickness(0, middle && view == View.Home ? 60 : 0, 0, middle && view == View.Home ? 0 : Look.On("buttons") || Look.On("music") || view != View.Home ? 200 + low : Math.Max(110, foot + 60));
        apps.Margin = new Thickness(0, what == "Nothing" || Look.On("names") ? 0 : 20, 0, 0);   // the name is what keeps the rows apart
        time.Visibility = clocks == "Corner" || clocks == "Centre" && view != View.Home ? Visibility.Visible : Visibility.Collapsed;
        middleTime.Visibility = clocks == "Centre" && view == View.Home && what != Anywhere ? Visibility.Visible : Visibility.Collapsed;

        if (what == "Widgets") { strip.Fill(width - 2 * Strip.Inset, Math.Max(380, card), 1); strip.Margin = new Thickness(centre || right ? 0 : Strip.Inset, 8, right ? Strip.Inset : 0, 8); }
        if (what == Anywhere)
        {
            // From the top of the page down to what stands over the apps. The clock is one of the widgets here.
            double above = 0, free = 0, below = stage.Margin.Bottom + (Look.On("row") ? tile + 24 + (Look.On("names") ? 56 + (Look.On("allNames") ? Strip.NameRoom : 0) : 0) : 0) + (Look.On("greeting") ? 84 : 0) + 16;
            Action<double> fill = delegate(double top)
            {
                above = top + high; free = Math.Max(Cells.High, height - above - below);
                whole.Fill(width - 2 * Strip.Inset, free, 1);
                // The ready-made pages have three rows. When the third almost fits, all of it gets a little smaller instead of losing widgets.
                if (whole.Rows == 2 && free >= Cells.Height(3) * whole.Scale * 0.85) whole.Take(whole.Cols, 3, free / Cells.Height(3));
            };
            fill(clocks == "Corner" || Look.On("tabs") ? 150 : 44);
            // Someone who took the clock away from the widgets, but has one in the middle, gets the small one at the top.
            if (clocks == "Centre" && !whole.Has("clock")) { fill(150); if (view == View.Home) middleTime.Visibility = Visibility.Visible; }
            whole.Margin = new Thickness(Strip.Inset + (width - 2 * Strip.Inset - whole.Width * whole.Scale) * from, above + Math.Max(0, free - whole.Height * whole.Scale) / 2, 0, 0);
        }
        // With games or widgets below there is no room for the big clock, so it becomes a small one at the top.
        bool full = what == "Games" || what == Anywhere || what == "Widgets" && strip.Any;
        bigClock.FontSize = (full ? 58 : 150) * Fonts.ClockSize; bigDate.FontSize = full ? 19 : 28; bigDate.Margin = new Thickness(0, full ? -4 : -14, 0, 0);
        middleTime.Margin = new Thickness(0, full ? time.Margin.Top : height * (middle ? 0.1 : 0.2) + high, 0, 0);
        tabs.Visibility = view == View.Home && !Look.On("tabs") ? Visibility.Collapsed : Visibility.Visible;
        // The lists of games stand beside the pages, where there is room on any screen.
        // In one row with the pages, as high as they are; mirrored on the right.
        topRow.HorizontalAlignment = tabs.HorizontalAlignment;
        topRow.Children.Clear();
        if (right) { topRow.Children.Add(listRow); topRow.Children.Add(tabs); } else { topRow.Children.Add(tabs); topRow.Children.Add(listRow); }
        listRow.Margin = new Thickness(right ? 0 : 14, tabs.Margin.Top, right ? 14 : 0, 0);
        bool page = HasWidgetPage;
        if (page) { board.Fill(width - 2 * Strip.Inset, height - 356 - low - high, 1); board.Margin = new Thickness(Strip.Inset, 166 + high, 0, 0); }
        views.Width = PageWidth * ((int)Last + 1);
        ((UIElement)pages[2].Parent).Visibility = page ? Visibility.Visible : Visibility.Collapsed;
        FillBar();
        clear = high + (centre && clocks == "Centre" ? 148 : Look.On("tabs") ? 128 : 30);
        if (!page && view == View.Widgets) Show(View.Home); else SetView();
    }

    // On a low screen, or with a bar that takes its place, the greeting would end up under the tabs. Then it is left out.
    double clear;   // what stands at the top ends here
    internal double StageTop()
    {
        stage.Measure(new Size(fullWidth, double.PositiveInfinity));
        double free = fullHeight - stage.DesiredSize.Height;
        return stage.VerticalAlignment == VerticalAlignment.Center ? stage.Margin.Top + free / 2 : free + stage.Margin.Top;
    }
    internal int PageRows { get { return whole.Rows; } }
    internal bool HasClock { get { return time.Visibility == Visibility.Visible || middleTime.Visibility == Visibility.Visible || whole.Has("clock"); } }
    // The widgets that a ready-made layout has on a large screen and not here.
    internal string Missing()
    {
        Board b = Look.Text("middle") == "Widgets" ? strip : Look.Text("middle") == Anywhere ? whole : null;
        if (b == null) return "";
        return string.Join(" ", Board.Of(this, b.Surface, Look.Text("screens"), Look.Text("strip"), 12, b == strip ? 2 : 3).Select(s => s.Kind).Except(Board.Of(this, b.Surface, Look.Text("screens"), Look.Text("strip"), b.Cols, b.Rows).Select(s => s.Kind)));
    }
    internal bool Crowded { get { return StageTop() < clear; } }

    public void FillBar()
    {
        bar.Children.Clear(); buttons.Clear();
        AddButton("All apps", "\uE71D", delegate { appMenu.Open(); });
        AddButton("Games", "\uE7FC", delegate { Show(View.Games); });
        if (HasWidgetPage) AddButton("Widgets", "\uE74C", delegate { Show(View.Widgets); });
        if (HasPs5) AddButton(ps5.Kind, "\uE7F4", SwitchMonitor);
        AddButton("Next wallpaper", "\uE771", NextWallpaper);
        AddButton("Menu", "\uE713", OpenMenu);
        AddButton("Power", "\uE7E8", delegate { menu.Open("Power"); });
        button = Math.Min(button, buttons.Count - 1);
    }

    // Widgets only work while they can be seen: not on another page, and not behind a game that fills the screen.
    void SyncBoards()
    {
        bool free = Lifted || !Covered();
        strip.Running = free && view == View.Home && Look.Text("middle") == "Widgets";
        whole.Running = free && view == View.Home && Look.Text("middle") == Anywhere;
        board.Running = free && view == View.Widgets;
    }

    // While a game fills the screen nobody looks at what is here, so the game gets the memory: once, when it has been there for
    // twenty seconds. Measured on 2026-12-15: 135 MB in use became 7, and the first page afterwards took 27 ms instead of 15.
    // From the first few seconds on, what only this screen shows is not asked for either.
    int covered;
    bool Resting { get { return covered > 0 && !menu.IsVisible; } }
    void GiveBack()
    {
        if (!Covered()) covered = 0;
        else if (++covered == 4) Native.GiveBack();
    }

    Filler filler;
    bool Covered()
    {
        if (filler == null) filler = new Filler(Covers);
        return filler.Now(Native.GetForegroundWindow());
    }
    bool Covers(IntPtr front)
    {
        Native.RECT r;
        if (front == IntPtr.Zero || front == Handle || front == Desktop || front == menu.Handle || front == appMenu.Handle || !Native.GetWindowRect(front, out r)) return false;
        System.Drawing.Rectangle all = System.Windows.Forms.Screen.PrimaryScreen.Bounds;
        return r.left <= all.Left && r.top <= all.Top && r.right >= all.Right && r.bottom >= all.Bottom;
    }

    // Opens the widgets of a surface for changes: "side" (and "side2" and so on), "strip" or "page".
    public bool HasSide(int number) { return sides[number] != null; }
    public const string Anywhere = "Widgets anywhere";
    // Where widgets on the home page go: anywhere, except in a layout made around the strip. Someone who turned them on
    // before they could stand anywhere, and has an empty strip, gets the whole page too.
    public static string WithWidgets()
    {
        string now = Look.Text("middle");
        if (now != "Widgets") return Anywhere;
        object[] strip = Look.List(Board.KeyOf("strip", Look.Text("screens"), Look.Text("strip")));
        return Look.Text("middleBefore") == "Nothing" && strip != null && strip.Length == 0 ? Anywhere : "Widgets";
    }
    // Widgets on the home page. Off brings back what was there before.
    public bool HomeWidgets
    {
        get { return Look.Text("middle") == "Widgets" || Look.Text("middle") == Anywhere; }
        set
        {
            if (value == HomeWidgets) return;
            string before = Look.Text("middleBefore");
            if (value) Look.Set(new Dictionary<string, object> { { "middleBefore", Look.Text("middle") }, { "middle", WithWidgets() } });
            else Look.Set(new Dictionary<string, object> { { "middleBefore", null }, { "middle", before == "Nothing" ? before : "Games" } });
        }
    }
    public void EditWidgets(string where)
    {
        if (where == "strip") { HomeWidgets = true; Look.Set("middle", WithWidgets()); Show(View.Home); }
        Board one = where.StartsWith("side") ? Sides.Select(s => s.Board).FirstOrDefault(b => b.Surface == where) : where != "strip" ? board : Look.Text("middle") == Anywhere ? whole : strip;
        if (one == null) return;
        if (where == "page") { if (!HasWidgetPage) Look.Set("widgetsPage", "Shown"); Show(View.Widgets); }
        one.Running = true;
        // The board must have its place on the screen before the small window is put in the middle of it.
        Dispatcher.BeginInvoke(new Action(delegate { one.Editing = true; }), DispatcherPriority.Loaded);
    }
    // One of the small windows from the bar, or the one from Windows when that was chosen. The same button closes it again.
    PanelWindow panel;
    public IntPtr PanelHandle { get { return panel == null ? IntPtr.Zero : panel.Handle; } }
    public void OpenPanel(string surface, FrameworkElement button)
    {
        if (Look.Text("barPanels") == "Windows") { BarWindow.Keys(PanelWindow.Key(surface)); return; }
        bool same = panel != null && panel.Board.Surface == surface;
        if (panel != null) panel.Close();
        if (same) return;
        var made = new PanelWindow(this, surface, button);
        made.Closed += delegate { if (panel == made) panel = null; };
        panel = made;
        if (surface == PanelWindow.Notices) notices.Refresh();
        made.Open();
    }

    bool Shown(string kind) { return panel != null && panel.Board.Has(kind) || Sides.Any(s => s.Board.Has(kind)) || strip.Running && strip.Has(kind) || whole.Running && whole.Has(kind) || board.Running && board.Has(kind); }

    Strip Row { get { return view == View.Games ? games : apps; } }
    public List<Item> RecentGames { get { return allGames.Where(g => !IsHidden(g)).Where(g => g.Played.Year > 2000).OrderByDescending(g => g.Played).ToList(); } }
    public void OpenApp(Item i) { Launch(i); }
    public void OpenGame(Item i) { if (!Launch(i)) return; i.Played = DateTime.Now; GameLights(i); }

    // What the menu works with.
    public string Folder { get { return dir; } }
    public Lights Lights { get { return lights; } }
    public Updates Updates;

    // Looks for a new version a minute after starting and then four times a day. Being offline is nothing to complain about.
    void WatchUpdates()
    {
        Updates = new Updates(dir);
        if (!Updates.Possible) return;
        string failed = Updates.Failed(), told = null;
        if (failed != null) Say("The update failed, and the old version was restored. " + failed);
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
        timer.Tick += async delegate
        {
            timer.Interval = TimeSpan.FromHours(6);
            try { await Updates.Look(); } catch (Exception) { return; }
            if (Updates.New == null || Updates.New.Version == told) return;
            told = Updates.New.Version;
            Say("KB.Home " + told + " is ready. Open the control menu and choose System to update.");
        };
        timer.Start();
    }
    public Music Music { get { return music; } }
    public PlayStation Ps5 { get { return ps5; } }
    // Turned on in the menu, by those who have another device on the same monitor.
    public bool HasPs5
    {
        get { return ps5.Enabled; }
        set { ps5.Enabled = value; FillBar(); Go(Zone.Row); SyncAll(); }
    }
    public BarWindow Bar { get { return bottomBar; } }
    public AppsWindow AppMenu { get { return appMenu; } }
    public Notices Notices { get { return notices; } }
    public Gamepad Pad { get { return pad; } }
    public List<Item> AppItems { get { return apps.Items; } }

    // Puts the PC back on the monitor.
    public async void ShowPc()
    {
        try { await ps5.Show(false); } catch (Exception e) { Say("Monitor: " + e.Message); }
    }

    // Shows the other device, or the PC when that is shown already.
    public async void SwitchMonitor()
    {
        try { await ps5.Toggle(); } catch (Exception e) { Say("Monitor: " + e.Message); }
    }

    public void OpenMenu() { menu.Open(null); }
    public MenuWindow Menu { get { return menu; } }

    // The key for the control menu. With AltGr, which is Ctrl+Alt to Windows, M writes a sign on some keyboards, so there is another one to choose.
    public static string MenuKey { get { return Look.Private("menuKey") == "K" ? "Windows+Ctrl+K" : "Ctrl+Alt+M"; } }
    string taken;
    void TakeMenuKey()
    {
        if (Handle == IntPtr.Zero || taken == MenuKey) return;
        if (taken != null) Native.UnregisterHotKey(Handle, 1);
        taken = MenuKey; bool k = taken.EndsWith("K");
        if (!Native.RegisterHotKey(Handle, 1, k ? 0x400A : 0x4003, k ? 0x4B : 0x4D)) Say("Another program uses " + taken + ", so it will not open the menu");
    }
    public void ChangeMenuKey() { Look.SetPrivate("menuKey", Look.Private("menuKey") == "K" ? "" : "K"); TakeMenuKey(); }

    // The guide for the first start. It can be opened again from the menu.
    MenuWindow guide;
    public void OpenGuide()
    {
        if (guide == null) { guide = new MenuWindow(this, true); guide.Closed += delegate { guide = null; }; }
        guide.Open(null);
    }
    public void GuideDone()
    {
        try { File.Delete(FirstRun.GuideFile(dir)); } catch (IOException) { }   // it then shows once more
        Say(MenuKey + " opens the control menu. The guide is under System.");
    }
    public int GameCount { get { return allGames.Count; } }
    public void Rearrange() { Arrange(); foreach (SideWindow s in Sides) s.Arrange(); }
    public void ReloadApps() { Reload(); }
    public void ReloadAll() { gamesLoaded = false; Reload(); LoadGames(); }

    // The other screens, from left to right.
    List<System.Windows.Forms.Screen> Others() { return System.Windows.Forms.Screen.AllScreens.Where(s => !s.Primary).OrderBy(s => s.Bounds.Left).ThenBy(s => s.Bounds.Top).Take(sides.Length).ToList(); }
    // The grid of the second screen, for the small pictures of it.
    public int SideCols { get { SideWindow s = Sides.FirstOrDefault(x => x.Board.Cols > 0); return s == null ? 12 : s.Board.Cols; } }
    public int SideRows { get { SideWindow s = Sides.FirstOrDefault(x => x.Board.Cols > 0); return s == null ? 5 : s.Board.Rows; } }
    public int OtherScreens { get { return Others().Count; } }
    // The extra screens by their number, which stays with a screen when another one is turned off. It is kept in the file "screens".
    public SortedDictionary<int, System.Windows.Forms.Screen> Numbered()
    {
        var others = Others();
        string file = Path.Combine(dir, "screens");
        string[] kept;
        try { kept = File.Exists(file) ? File.ReadAllLines(file) : new string[0]; } catch (IOException) { kept = new string[0]; }
        string before = string.Join("\n", kept);
        kept = kept.Concat(Enumerable.Repeat("", sides.Length)).Take(sides.Length).ToArray();
        int[] numbers = PlayStation.Numbers(kept, others.Select(s => PlayStation.IdOf(s.DeviceName)).ToList());
        if (others.Count > 0 && string.Join("\n", kept) != before) try { File.WriteAllLines(file, kept); } catch (Exception) { }   // then it is worked out again the next time
        var found = new SortedDictionary<int, System.Windows.Forms.Screen>();
        for (int i = 0; i < numbers.Length; i++) found[numbers[i]] = others[i];
        return found;
    }

    // Whether an extra screen shows widgets. The choice is kept as an empty marker file.
    string SideFile(int number) { return Path.Combine(dir, number == 0 ? "side-panel-off" : "side-panel-" + (number + 1) + "-off"); }
    public bool SideShown(int number) { return !File.Exists(SideFile(number)); }
    public void ShowSide(int number, bool show) { if (show) File.Delete(SideFile(number)); else File.WriteAllText(SideFile(number), ""); SyncSide(); }

    public static void AddItem(ContextMenu menu, string text, RoutedEventHandler click)
    {
        var item = new MenuItem { Header = text };
        item.Click += click;
        menu.Items.Add(item);
    }

    // Gives a button its name, highlight and action.
    public static Border Click(Border b, string name, Action run)
    {
        System.Windows.Automation.AutomationProperties.SetName(b, name);
        b.ToolTip = name;
        b.MouseEnter += delegate { b.Opacity = 0.75; };
        b.MouseLeave += delegate { b.Opacity = 1; };
        b.MouseLeftButtonUp += delegate { run(); };
        Ui.Press(b);
        return b;
    }

    public static Border RoundButton(TextBlock glyph, double size)
    {
        glyph.FontFamily = Ui.Icons; glyph.FontSize = size * 0.38;
        glyph.HorizontalAlignment = HorizontalAlignment.Center; glyph.VerticalAlignment = VerticalAlignment.Center;
        return new PressBox
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), Margin = new Thickness(8, 0, 8, 0), Cursor = Cursors.Hand,
            Background = Ui.Fill(26), BorderThickness = new Thickness(3), BorderBrush = Brushes.Transparent, Child = glyph
        };
    }

    void AddButton(string name, string glyph, Action run)
    {
        int index = buttons.Count;
        Border b = RoundButton(new TextBlock { Text = glyph }, 60);
        b.Margin = new Thickness(5, 0, 5, 0);
        System.Windows.Automation.AutomationProperties.SetName(b, name);
        b.MouseEnter += delegate { button = index; Go(Zone.Bar); };
        b.MouseLeave += delegate { Go(Zone.Row); };
        b.MouseLeftButtonUp += delegate { Sounds.Play("open"); run(); };
        Ui.Press(b);
        buttons.Add(Tuple.Create(b, name, run));
        bar.Children.Add(b);
    }

    // Moves the white mark to another part of the page.
    // The buttons that do something where the controller is now. A list of glyph and what it does.
    public static string[][] HintsFor(bool games, bool widgets, bool bar, bool cards)
    {
        if (bar) return new[] { new[] { "\u2715", "Choose" }, new[] { "\u25CB", "Back" }, new[] { "\u2261", "Menu" } };
        if (cards) return new[] { new[] { "\u2715", "Open" }, new[] { "\u25CB", "Back" } };
        if (games) return new[] { new[] { "\u2715", "Play" }, new[] { "\u25B3", "Favourite" }, new[] { "\u25A1", "Hide" }, new[] { "\u21C6", "L1 R1 Lists" }, new[] { "R3", "Pick one" }, new[] { "\u25CB", "Back" } };
        if (widgets) return new[] { new[] { "\u2715", "Choose" }, new[] { "\u25CB", "Back" }, new[] { "\u2261", "Menu" } };
        return new[] { new[] { "\u2715", "Open" }, new[] { "\u25B3", "Wallpaper" }, new[] { "\u25A1", "Play or pause" }, new[] { "\u2261", "Menu" } };
    }

    void ShowHints()
    {
        bool shown = (DateTime.UtcNow - padUsed).TotalMinutes < 10;
        string[][] list = shown ? HintsFor(view == View.Games, OnBoard, zone == Zone.Bar, zone == Zone.Cards) : new string[0][];
        string key = string.Join("|", list.Select(h => h[1]));
        if (key == hintsShown) return;
        hintsShown = key;
        hints.Children.Clear();
        foreach (string[] h in list)
        {
            var glyph = new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(13), BorderBrush = Ui.Soft, BorderThickness = new Thickness(1.5), VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = h[0], FontSize = 13, Foreground = Ui.Fore, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
            var one = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(18, 0, 0, 0) };
            one.Children.Add(glyph);
            one.Children.Add(new TextBlock { Text = h[1], FontSize = 15, Foreground = Ui.Soft, Margin = new Thickness(8, 0, 0, 1), VerticalAlignment = VerticalAlignment.Center });
            hints.Children.Add(one);
        }
    }

    void Go(Zone next)
    {
        zone = next;
        if (reach != null && !OnBoard) reach.Clear();
        ShowHints();
        for (int i = 0; i < buttons.Count; i++)
        {
            bool here = next == Zone.Bar && i == button;
            buttons[i].Item1.Background = here ? (Brush)Ui.Fore : Ui.Fill(26);
            ((TextBlock)buttons[i].Item1.Child).Foreground = here ? Ui.Ink : Ui.Fore;
        }
        barLabel.Text = next == Zone.Bar ? buttons[button].Item2 : "";
        apps.Active = games.Active = next == Zone.Row;
        shelf.Active = next == Zone.Cards;
        Present();
    }

    // The two wallpaper pictures that fade into each other, and the shades that keep text readable on them.
    void BuildBackground(Grid root)
    {
        for (int i = 0; i < 2; i++)
        {
            Image picture = art[i];
            picture.Stretch = Stretch.UniformToFill; picture.HorizontalAlignment = HorizontalAlignment.Center; picture.Opacity = 0;
            RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
            picture.RenderTransformOrigin = new Point(0.5, 0.4); picture.RenderTransform = new ScaleTransform(1, 1);
            frames[i] = new Border { VerticalAlignment = VerticalAlignment.Top, ClipToBounds = true, Child = picture };
            root.Children.Add(frames[i]);
        }
        // Keeps the top line and the title readable on any picture.
        var dark = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        dark.GradientStops.Add(new GradientStop(Color.FromArgb(215, 5, 6, 10), 0)); dark.GradientStops.Add(new GradientStop(Color.FromArgb(120, 5, 6, 10), 0.11)); dark.GradientStops.Add(new GradientStop(Color.FromArgb(0, 5, 6, 10), 0.24));
        dark.GradientStops.Add(new GradientStop(Color.FromArgb(40, 5, 6, 10), 0.38)); dark.GradientStops.Add(new GradientStop(Color.FromArgb(200, 5, 6, 10), 0.74));
        dark.GradientStops.Add(new GradientStop(Color.FromArgb(215, 5, 6, 10), 1));
        shade.Children.Add(new Rectangle { Fill = dark });
        var corner = new RadialGradientBrush { Center = new Point(0, 0.6), GradientOrigin = new Point(0, 0.6), RadiusX = 0.5, RadiusY = 0.42 };
        corner.GradientStops.Add(new GradientStop(Color.FromArgb(190, 5, 6, 10), 0)); corner.GradientStops.Add(new GradientStop(Color.FromArgb(120, 5, 6, 10), 0.45)); corner.GradientStops.Add(new GradientStop(Color.FromArgb(0, 5, 6, 10), 1));
        shade.Children.Add(new Rectangle { Fill = corner });
        root.Children.Add(shade);
        root.Children.Add(Wash);
        var tint = new RadialGradientBrush { Center = new Point(0.5, 1.05), GradientOrigin = new Point(0.5, 1.05), RadiusX = 0.8, RadiusY = 0.6 };
        tint.GradientStops.Add(glow); tint.GradientStops.Add(glowEdge);
        root.Children.Add(new Rectangle { Fill = tint });
        var high = new RadialGradientBrush { Center = new Point(0.86, 0.1), GradientOrigin = new Point(0.86, 0.1), RadiusX = 0.6, RadiusY = 0.85 };
        high.GradientStops.Add(beam); high.GradientStops.Add(beamEdge);
        root.Children.Add(new Rectangle { Fill = high });
    }

    // The small clock at the top right and the big one in the middle.
    void BuildClocks(Grid root)
    {
        time.HorizontalAlignment = HorizontalAlignment.Right; time.VerticalAlignment = VerticalAlignment.Top; time.Margin = new Thickness(0, 46, Strip.Inset, 0);
        clock.FontSize = 58; clock.FontWeight = FontWeights.SemiBold; clock.HorizontalAlignment = HorizontalAlignment.Right;
        date.FontSize = 19; date.Foreground = Ui.White(220); date.Margin = new Thickness(0, -4, 0, 0); date.HorizontalAlignment = HorizontalAlignment.Right;
        Fonts.Head(clock, bigClock, heading, hello);
        time.Children.Add(clock); time.Children.Add(date);
        root.Children.Add(time);

        bigClock.FontSize = 150; bigClock.FontWeight = FontWeights.SemiBold; bigDate.FontSize = 28; bigDate.Foreground = Ui.White(225); bigDate.Margin = new Thickness(0, -14, 0, 0);
        bigClock.HorizontalAlignment = bigDate.HorizontalAlignment = HorizontalAlignment.Center;
        middleTime.Children.Add(bigClock); middleTime.Children.Add(bigDate);
        middleTime.VerticalAlignment = VerticalAlignment.Top; middleTime.IsHitTestVisible = false;
        root.Children.Add(middleTime);
    }

    // Home, Games and Widgets at the top, with the plate that marks the open one.
    Border MakeTabs()
    {
        views.Children.Add(Ui.Round(new Border { Width = PageWidth, HorizontalAlignment = HorizontalAlignment.Left, Background = Ui.Fore, RenderTransform = pageMark }, 24));
        for (int i = 0; i < 3; i++)
        {
            View target = (View)i;
            pages[i] = new TextBlock { Text = target.ToString(), FontSize = 20, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var touch = new PressBox { Width = PageWidth, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(PageWidth * i, 0, 0, 0), Background = Brushes.Transparent, Cursor = Cursors.Hand, Child = pages[i] };
            System.Windows.Automation.AutomationProperties.SetName(touch, target.ToString());
            touch.MouseLeftButtonUp += delegate { Sounds.Play("open"); Show(target); };
            Ui.Press(touch);
            views.Children.Add(touch);
        }
        return Ui.Round(new Border
        {
            Child = views, Padding = new Thickness(5), Background = Ui.Card, BorderBrush = Ui.Edge, BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(Strip.Inset, 56, 0, 0)
        }, 30);
    }

    // The white Play or Open button under the title.
    Border MakePlayButton()
    {
        openText.FontSize = 20; openText.FontWeight = FontWeights.SemiBold; openText.VerticalAlignment = VerticalAlignment.Center;
        var inside = new StackPanel { Orientation = Orientation.Horizontal };
        inside.Children.Add(new TextBlock { Text = "\uF5B0", FontFamily = Ui.Icons, FontSize = 17, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 12, 0) });
        inside.Children.Add(openText);
        var button = new PressBox { Height = 58, Padding = new Thickness(28, 0, 32, 0), Background = Brushes.White, Cursor = Cursors.Hand, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(Strip.Inset, 0, 24, 0), Child = inside };
        Ui.Round(button, 29); Ui.Round(cover, 12);
        System.Windows.Documents.TextElement.SetForeground(button, Ui.Dark);
        button.MouseEnter += delegate { button.Background = Ui.White(215); };
        button.MouseLeave += delegate { button.Background = Brushes.White; };
        button.MouseLeftButtonUp += delegate { Row.Open(); };
        Ui.Press(button);
        return button;
    }

    // What is selected, with the row of tiles under it: the title or logo, the button, the greeting and the app name.
    void BuildTitle()
    {
        heading.FontSize = 76; heading.FontWeight = FontWeights.SemiBold; heading.HorizontalAlignment = HorizontalAlignment.Left;
        heading.TextTrimming = TextTrimming.CharacterEllipsis; heading.Margin = new Thickness(-3, 0, 0, 0); heading.VerticalAlignment = VerticalAlignment.Bottom;
        logo.MaxWidth = 620; logo.MaxHeight = 170; logo.HorizontalAlignment = HorizontalAlignment.Left; logo.VerticalAlignment = VerticalAlignment.Bottom;
        RenderOptions.SetBitmapScalingMode(logo, BitmapScalingMode.HighQuality);
        title.Margin = new Thickness(Strip.Inset, 0, Strip.Inset, 26);
        title.Children.Add(heading); title.Children.Add(logo);
        openText.Text = "Play";
        about.FontSize = 20; about.Foreground = Ui.White(225); about.VerticalAlignment = VerticalAlignment.Center;
        play.Margin = new Thickness(0, 0, 0, 34);
        play.Children.Add(openButton); play.Children.Add(about);
        hello.FontSize = 54; hello.FontWeight = FontWeights.SemiBold; hello.Margin = new Thickness(Strip.Inset - 2, 0, Strip.Inset, 16);
        appName.FontSize = 26; appName.FontWeight = FontWeights.SemiBold; appName.Height = 38; appName.Margin = new Thickness(Strip.Inset, 26, Strip.Inset, 4);
    }

    // The row of buttons at the bottom of the home screen.
    void BuildBar(Grid root)
    {
        bar.HorizontalAlignment = HorizontalAlignment.Center;
        barLabel.FontSize = 17; barLabel.FontWeight = FontWeights.SemiBold; barLabel.Height = 24; barLabel.HorizontalAlignment = HorizontalAlignment.Center; barLabel.Margin = new Thickness(0, 0, 0, 10);
        barArea.HorizontalAlignment = HorizontalAlignment.Center; barArea.VerticalAlignment = VerticalAlignment.Bottom; barArea.Margin = new Thickness(0, 0, 0, 62);
        barArea.Children.Add(barLabel);
        barArea.Children.Add(Ui.Round(new Border { Child = bar, Padding = new Thickness(6, 8, 6, 8), Background = Ui.Card, BorderBrush = Ui.Edge, BorderThickness = new Thickness(1) }, 39));
        root.Children.Add(barArea);
    }

    // The short message at the top that Say shows.
    void BuildMessage(Grid root)
    {
        message.FontSize = 18; message.TextWrapping = TextWrapping.Wrap; message.TextAlignment = TextAlignment.Center;
        said.Child = message; said.Padding = new Thickness(22, 11, 22, 12); said.BorderThickness = new Thickness(1); said.BorderBrush = Ui.Edge; said.Background = Ui.Panel; said.Visibility = Visibility.Collapsed; said.IsHitTestVisible = false;
        said.HorizontalAlignment = HorizontalAlignment.Center; said.VerticalAlignment = VerticalAlignment.Top;
        System.Windows.Documents.TextElement.SetForeground(said, Ui.Fore);
        root.Children.Add(Ui.Round(said, 23));
        tabs.SizeChanged += delegate { FitMessage(); }; time.SizeChanged += delegate { FitMessage(); }; listRow.SizeChanged += delegate { FitMessage(); };
    }
    // Between the pages and the time, over as many lines as that takes: in the middle of the screen, or of what the lists of games leave.
    void FitMessage()
    {
        double pages = Strip.Inset + 24 + tabs.ActualWidth, other = Strip.Inset + 24 + time.ActualWidth, top = tabs.Margin.Top + 6;
        if (listRow.Visibility == Visibility.Visible) pages += 14 + listRow.ActualWidth; else pages = other = Math.Max(pages, other);
        if (fullWidth - pages - other < 300) { pages = other = Strip.Inset; top += 62; }   // no room beside them, so below
        bool right = tabs.HorizontalAlignment == HorizontalAlignment.Right;
        said.Margin = new Thickness(right ? other : pages, top, right ? pages : other, 0);
    }

    // The menu for a right-click on the home screen.
    void BuildRightClick()
    {
        var click = new ContextMenu();
        AddItem(click, "Open menu", delegate { menu.Open("Home screen"); });
        AddItem(click, "Change the look", delegate { menu.Open("Look"); });
        AddItem(click, "Open desktop folder", delegate { Ui.Start(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)); });
        click.Items.Add(new Separator());
        AddItem(click, "Close home screen", delegate { UserQuit = true; Close(); });
        ContextMenu = click;
    }

    void BuildMusic(Grid root)
    {
        var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0) };
        song.FontSize = 18; song.FontWeight = FontWeights.SemiBold; artist.FontSize = 15; artist.Foreground = Ui.White(190);
        song.MaxWidth = artist.MaxWidth = 420; song.TextTrimming = artist.TextTrimming = TextTrimming.CharacterEllipsis;
        names.Children.Add(song); names.Children.Add(artist);
        musicPanel.Children.Add(cover);
        AddMusicButton(new TextBlock { Text = "\uE892" }, -1, "Previous track");
        AddMusicButton(playGlyph, 0, "Play or pause");
        AddMusicButton(new TextBlock { Text = "\uE893" }, 1, "Next track");
        musicPanel.Children.Add(names);
        musicPanel.HorizontalAlignment = HorizontalAlignment.Left; musicPanel.VerticalAlignment = VerticalAlignment.Bottom;
        musicPanel.Margin = new Thickness(Strip.Inset - 3, 0, 0, 78); musicPanel.Visibility = Visibility.Collapsed;
        root.Children.Add(musicPanel);
    }

    void AddMusicButton(TextBlock glyph, int what, string name)
    {
        Border b = RoundButton(glyph, 44);
        b.Margin = new Thickness(3, 0, 3, 0);
        System.Windows.Automation.AutomationProperties.SetName(b, name);
        b.MouseEnter += delegate { b.BorderBrush = Ui.White(255); };
        b.MouseLeave += delegate { b.BorderBrush = Ui.White(0); };
        b.Background = Ui.White(26);
        b.MouseLeftButtonUp += delegate { Media(what); };
        Ui.Press(b);
        musicPanel.Children.Add(b);
    }

    async void RefreshMusic()
    {
        if (musicBusy) return;
        musicBusy = true;
        try { await music.Refresh(); } catch (Exception) { music.Title = ""; }   // the player closed while being read
        musicBusy = false;
        if (coverOf != music.Art || cover.Background == null) { coverOf = music.Art; cover.Background = music.Art == null ? (Brush)Ui.White(22) : Ui.Picture(music.Art); }
        song.Text = music.Title; artist.Text = music.Artist; playGlyph.Text = music.Playing ? "\uE769" : "\uE768";
        musicPanel.Visibility = music.Title == "" || !Look.On("music") ? Visibility.Collapsed : Visibility.Visible;
    }

    async void Media(int what)
    {
        try { await music.Send(what); } catch (Exception) { Say("The music player did not respond"); }
        await System.Threading.Tasks.Task.Delay(400);
        RefreshMusic();
    }

    static List<Item> FromFile(string file, List<string> problems)
    {
        var items = new List<Item>();
        foreach (AppEntry entry in AppEntry.Load(file))
        {
            AppEntry a = entry;
            if (a.Problem != null) problems.Add(a.Label + ": " + a.Problem);
            items.Add(new Item { Label = a.Label, Image = a.Icon, Tint = a.Tint, Run = a.Launch, Program = a.IconFile });
        }
        return items;
    }

    void Reload()
    {
        try
        {
            string row = Path.Combine(dir, "apps.txt");
            apps.Fill(FromFile(row, Problems));
            if (apps.Items.Count == 0 && Look.On("row") && File.Exists(row)) Say("No apps yet. Add some in the menu, under Apps.");
            if (AppEntry.StartMenuOld && Lost > 0) Newer();
        }
        catch (Exception e) { Say("Could not read apps.txt: " + e.Message); }
    }

    // An app in one of the lists may be new since the Start menu was read. That takes most of a second, so it is done beside the window.
    int Lost { get { return AppEntry.Lost(Path.Combine(dir, "apps.txt")) + AppEntry.Lost(Path.Combine(dir, "games.txt")); } }
    bool newer;
    async void Newer()
    {
        if (newer) return;
        newer = true;
        try { int before = Lost; await Task.Run(new Action(AppEntry.ReadStartMenu)); if (Lost < before) ReloadAll(); } catch (Exception) { }   // what cannot be read now stays as it was
        newer = false;
    }

    // The row and the list of games on a PC where KB.Home is new. Without an answer from the Start menu there is nothing to choose
    // from: they are then made when it does answer, as an empty list would stay empty.
    public void FirstLists()
    {
        if (File.Exists(Path.Combine(dir, "apps.txt")) && File.Exists(Path.Combine(dir, "games.txt"))) return;
        FirstRun.Write(dir);
        ReloadAll();
    }

    void LoadGames()
    {
        if (gamesLoaded) return;
        gamesLoaded = true;
        var all = new List<Item>();
        try
        {
            string extra = OwnGames.FileOf(dir);
            if (File.Exists(extra)) all.AddRange(FromFile(extra, Problems));
            foreach (Item game in all) Pictures.Find(game, game.Program);
            Played.Update(all);
            all.AddRange(Steam.Games());
            List<Item> others = Shops.Games();
            Played.Update(others);
            all.AddRange(others);
            // One that was put in the list by hand and is in Steam too has Steam's time.
            foreach (Item steam in all.Where(g => g.Timed).ToList())
                foreach (Item same in all.Where(g => !g.Timed && Played.Plain(g.Label) == Played.Plain(steam.Label)))
                {
                    same.Timed = true; same.Minutes = steam.Minutes;
                    if (steam.Played > same.Played) same.Played = steam.Played;
                }
            PlayTime.Fill(dir, all);
            // The same game can be in the list by hand and in a shop.
            var names = new HashSet<string>();
            all = all.Where(g => names.Add(Played.Plain(g.Label))).ToList();
        }
        catch (Exception e) { Say("Could not read the game list: " + e.Message); }
        allGames = all;
        ReadMarks();
        ShowList(true);   // a fresh read keeps the chosen game when it is still there
    }

    // ---- Lists, favourites and hidden games ----

    string MarksFile { get { return Path.Combine(dir, "game-marks.txt"); } }
    bool unread;   // the file is there but could not be read. Nothing is written over it then
    void ReadMarks()
    {
        unread = false;
        favourites.Clear(); hidden.Clear();
        try
        {
            if (!File.Exists(MarksFile)) return;
            foreach (string line in File.ReadAllLines(MarksFile))
            {
                string[] parts = line.Split('\t');
                if (parts.Length != 2) continue;
                if (parts[0] == "favourite") favourites.Add(parts[1]); else if (parts[0] == "hidden") hidden.Add(parts[1]);
            }
        }
        catch (Exception e) { unread = true; Say("Could not read the favourite games: " + e.Message); }
    }
    void WriteMarks()
    {
        try { Files.Write(MarksFile, string.Concat(favourites.Select(f => "favourite\t" + f + "\r\n").Concat(hidden.Select(h => "hidden\t" + h + "\r\n")))); }
        catch (Exception e) { Say("Could not save the favourite games: " + e.Message); }
    }

    // Which games a list holds, in its order.
    public static List<Item> InList(IEnumerable<Item> all, int list, Func<Item, bool> favourite, Func<Item, bool> hiddenOne)
    {
        if (list == 4) return all.Where(hiddenOne).OrderBy(g => g.Label, StringComparer.CurrentCultureIgnoreCase).ToList();
        var shown = all.Where(g => !hiddenOne(g));
        if (list == 1) return shown.Where(favourite).OrderByDescending(g => g.Played).ToList();
        if (list == 2) return shown.OrderBy(g => g.Label, StringComparer.CurrentCultureIgnoreCase).ToList();
        if (list == 3) return shown.OrderByDescending(g => g.Minutes).ThenByDescending(g => g.Played).ToList();
        return shown.OrderByDescending(g => g.Played).ToList();
    }

    bool IsFavourite(Item g) { return favourites.Contains(Played.Plain(g.Label)); }
    bool IsHidden(Item g) { return hidden.Contains(Played.Plain(g.Label)); }

    void ShowList(bool keep)
    {
        Item was = games.Current;
        List<Item> list = InList(allGames, gameList, IsFavourite, IsHidden);
        games.Fill(list);
        int at = keep && was != null ? list.IndexOf(was) : -1;
        if (at >= 0) games.Select(at, false);
        else if (!keep && list.Count > 0) games.Select(0, false);   // another list has its own order, so it starts at its first game
        listNames.Children.Clear();
        for (int i = 0; i < GameLists.Length; i++)
        {
            int which = i;
            bool on = i == gameList;
            var name = new TextBlock { Text = GameLists[i], FontSize = 17, FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal, Foreground = on ? Ui.Fore : Ui.Soft };
            var one = new PressBox { Child = name, Margin = new Thickness(0, 0, 22, 0), Padding = new Thickness(0, 0, 0, 5), Cursor = Cursors.Hand, Background = Brushes.Transparent,
                BorderBrush = on ? Ui.Fore : Brushes.Transparent, BorderThickness = new Thickness(0, 0, 0, 2) };
            one.MouseLeftButtonUp += delegate { ChooseList(which); };
            listNames.Children.Add(one);
        }
        if (list.Count > 1)
        {
            TextBlock sign = Ui.Glyph("\uE8B1", 15), words = new TextBlock { Text = "Pick for me", FontSize = 17, Foreground = Ui.Soft, Margin = new Thickness(8, 0, 0, 0) };
            sign.Foreground = Ui.Soft; sign.VerticalAlignment = VerticalAlignment.Center;
            var pick = new PressBox { Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { sign, words } }, Margin = new Thickness(0, 0, 22, 0), Padding = new Thickness(18, 0, 0, 7), Cursor = Cursors.Hand,
                Background = Brushes.Transparent, BorderBrush = Ui.Edge, BorderThickness = new Thickness(1, 0, 0, 0) };
            listNames.Children.Add(Click(pick, "Pick a game for me (Ctrl+R)", PickGame));
        }
        FillShelf();
        shown = null;
        Present();
    }

    void ChooseList(int list)
    {
        gameList = (list + GameLists.Length) % GameLists.Length;
        Sounds.Play("move");
        ShowList(false);
    }

    readonly List<string> picked = new List<string>();
    static readonly Random dice = new Random();

    // Marks one of the list. It is only started when somebody says yes to it, as with any other.
    void PickGame()
    {
        int at = Pick(games.Items.Select(g => g.Label).ToList(), games.Selected, picked, dice);
        if (at < 0) return;
        Sounds.Play("move");
        if (zone != Zone.Row) Go(Zone.Row);
        games.Select(at, true);
    }

    // Any of them, but not the one that is marked, and none again before all the others had their turn. -1 when there is no other.
    static int Pick(IList<string> names, int now, List<string> had, Random dice)
    {
        List<int> others = Enumerable.Range(0, names.Count).Where(i => i != now).ToList(), left = others.Where(i => !had.Contains(names[i])).ToList();
        if (others.Count == 0) return -1;
        if (left.Count == 0) { had.Clear(); left = others; }
        int at = left[dice.Next(left.Count)];
        had.Add(names[at]);
        return at;
    }

    void MarkGame(bool favourite)
    {
        Item g = games.Current;
        if (g == null) return;
        bool blind = unread;   // then the game may have the mark already without showing it, and what was wanted is to give it one
        if (unread) ReadMarks();   // another program may have held it for a moment
        if (unread) return;
        string key = Played.Plain(g.Label);
        HashSet<string> marks = favourite ? favourites : hidden;
        bool now = blind || !marks.Contains(key);
        if (now) marks.Add(key); else marks.Remove(key);
        WriteMarks();
        Sounds.Play("open");
        if (favourite) Say(now ? g.Label + " is a favourite." : g.Label + " is no longer a favourite.");
        else Say(now ? g.Label + " is hidden. It is in the list Hidden, where the same button shows it again." : g.Label + " is shown again.");
        ShowList(true);   // the mark stays where it is, also when its game has left the list
    }

    string EmptyList()
    {
        if (allGames.Count == 0) return "No games found";
        return gameList == 1 ? "No favourites yet" : gameList == 4 ? "No hidden games" : "No games here";
    }
    string EmptyHint()
    {
        if (allGames.Count == 0) return "Add one in the menu, under Apps.";
        return gameList == 1 ? "Press \u25B3 or Ctrl+F on a game to add it." : "";
    }

    // The games played last, newest first.
    void FillShelf() { if (Look.Text("middle") == "Games") FillCards(); SetView(); }
    string cards = "";
    void FillCards()
    {
        // Reading the pictures takes time, so only when there is something new to show.
        List<Item> recent = RecentGames;
        string now = string.Join("|", recent.Select(g => g.Label + Played.About(g)));
        if (now == cards) return;
        cards = now; shelf.Fill(recent);
    }

    void Show(View next)
    {
        if (next == View.Games) LoadGames();
        bool changed = view != next;
        if (changed) strip.Editing = whole.Editing = board.Editing = false;
        view = next;
        if (reach != null) reach.Clear();
        ShowHints();
        if (changed) Arrange(); else SetView();
        Ui.To(pageMark, TranslateTransform.XProperty, PageWidth * (int)next, IsLoaded);
        for (int i = 0; i < 3; i++) pages[i].Foreground = i == (int)next ? Ui.Ink : Ui.Soft;
        if (changed && IsLoaded) Ui.Arrive(next == View.Widgets ? (FrameworkElement)board : stage);
        Go(Zone.Row);
    }

    void SetView()
    {
        bool home = view == View.Home;
        Func<bool, Visibility> when = yes => yes ? Visibility.Visible : Visibility.Collapsed;
        apps.Visibility = when(home && Look.On("row"));
        hello.Visibility = when(home && Look.On("greeting"));
        appName.Visibility = when(home && Look.On("names") && Look.On("row"));
        shelf.Visibility = when(home && Look.Text("middle") == "Games" && shelf.Items.Count > 0);
        strip.Visibility = when(home && Look.Text("middle") == "Widgets");
        whole.Visibility = when(home && Look.Text("middle") == Anywhere);
        board.Visibility = when(view == View.Widgets);
        title.Visibility = play.Visibility = games.Visibility = listRow.Visibility = when(view == View.Games);
        FitMessage();
        // The dark edges are there for the text. A page with nothing on it shows the wallpaper as it is.
        bool empty = !Look.On("row") && Look.Text("middle") == "Nothing" && !Look.On("greeting") && !Look.On("tabs") && Look.Text("clock") == "Hidden" && !Look.On("buttons") && !Look.On("music");
        Ui.To(shade, OpacityProperty, view == View.Games ? 1 : home && empty ? 0 : 0.5, IsLoaded);
        Ui.To(Shade, OpacityProperty, home && empty ? 0 : 1, IsLoaded);
        if (hello.Visibility == Visibility.Visible && Crowded) hello.Visibility = Visibility.Collapsed;
        barArea.Visibility = when(!home || Look.On("buttons"));
        if (Handle != IntPtr.Zero) SyncBoards();
    }

    // Puts the window in a given state for a test picture: home, cards, or games with a number.
    public void Preview(string what)
    {
        if (what == "home" || what == "cards" || what == "page" || what == "edit") LoadGames();
        if (what == "page" || what == "edit") { Look.Set("widgetsPage", "Shown"); Show(View.Widgets); board.Refresh(); if (what == "edit") board.Handles(); }
        if (what == "home") { strip.Refresh(); whole.Refresh(); }
        if (what == "cards") Go(Zone.Cards);
        if (what.StartsWith("games"))
        {
            Show(View.Games);
            games.Select(Math.Min(what.Length > 5 ? int.Parse(what.Substring(5)) : 9, games.Items.Count - 1), false);
        }
        if (what == "cards" || what.StartsWith("games")) Put(ReadArt(shown, view == View.Home, fullWidth / artHeight));
        if (what == "home" && Look.On("music")) { song.Text = "Example song"; artist.Text = "Example artist"; playGlyph.Text = "\uE769"; cover.Background = Ui.Accent; musicPanel.Visibility = Visibility.Visible; }
    }

    public void Dress()
    {
        var all = (Grid)Content;
        bottomBar.Fill();
        bool wide = Look.Text("barShape") == "Full width";
        string side = Look.Text("barSide");
        double head = 0;
        Action<Window, HorizontalAlignment, VerticalAlignment, Thickness> put = (w, x, y, m) =>
        {
            var part = (FrameworkElement)w.Content;
            w.Content = null;
            part.HorizontalAlignment = x; part.VerticalAlignment = y; part.Margin = m;
            Fonts.Wear(part); System.Windows.Documents.TextElement.SetForeground(part, Ui.Fore);
            all.Children.Add(part);
        };
        if (Look.On("topLine")) { var line = new TopLine(this, bottomBar); line.Example("Photos"); head = TopLine.High; put(line, HorizontalAlignment.Stretch, VerticalAlignment.Top, new Thickness(0)); }
        double gap = wide ? 0 : 4;
        // 0 to 2: along the edge at the beginning, in the middle, at the end, and 3 all of it.
        int at = wide ? 3 : side == "Left" ? 0 : side == "Right" ? 2 : 1, edge = BarWindow.Edge;
        put(bottomBar, (HorizontalAlignment)(edge == 0 ? 0 : edge == 2 ? 2 : at), (VerticalAlignment)(edge == 1 ? 0 : edge == 3 ? 2 : at), new Thickness(gap, edge == 3 ? 0 : head + gap, gap, gap));
    }

    void Picked(Item item) { if (item == Row.Current) Present(); }

    // Shows what is selected: its name, its colour and its picture. On the home page the wallpaper stays
    // in view behind the apps, and a game's own colours come up when you go to its card.
    void Present()
    {
        bool home = view == View.Home;
        bool bare = Bare;
        Item item = bare ? null : home && zone == Zone.Cards ? shelf.Current : Row.Current;
        appName.Text = zone == Zone.Cards ? "Apps" : item == null ? "No apps yet" : item.Label;
        if (item == shown && (item != null || bare)) return;
        shown = item;
        if (!home)
        {
            openButton.Visibility = item == null ? Visibility.Hidden : Visibility.Visible;
            about.Text = item == null ? EmptyHint() : Played.About(item) + (IsFavourite(item) ? "   \u2605" : "");
            heading.Text = item == null ? EmptyList() : item.Label;
            // The title waits for the picture of it, when there may be one.
            logo.Source = null;
            heading.BeginAnimation(OpacityProperty, null);
            heading.Opacity = item != null && item.Logo != null && IsLoaded ? 0 : 1;
        }
        if (item == null)
        {
            if (!bare) return;
            foreach (GradientStop stop in new[] { glow, glowEdge, beam, beamEdge }) Fade(stop, Colors.Transparent);
            ShowArt(null);
            return;
        }
        Tint(item);
        ShowArt(item);
    }

    class Backdrop { public BitmapSource Picture, Logo; public bool Soft; }

    // Shape is the width of the place for a real picture divided by its height.
    static Backdrop ReadArt(Item item, bool soft, double shape)
    {
        var found = new Backdrop { Soft = soft };
        if (item == null) return found;
        if (!soft && item.Art != null) found.Picture = Pictures.Faded(Pictures.Load(item.Art(), 0), shape);
        if (!soft && item.Logo != null) found.Logo = Pictures.Logo(item.Logo());
        if (found.Picture != null) return found;
        found.Soft = true;
        BitmapSource source = (item.Art == null ? null : Pictures.Load(item.Art(), 64)) ?? Pictures.Load(item.CoverFile, 64) ?? item.Image as BitmapSource;
        found.Picture = Pictures.Faded(Pictures.Soft(source, 5, 3), 0);
        return found;
    }

    void Put(Backdrop found)
    {
        Image old = art[artShown];
        artShown = 1 - artShown;
        Image next = art[artShown];
        next.Source = found.Picture;
        softArt = found.Soft;
        next.Stretch = found.Soft ? Stretch.Fill : Stretch.UniformToFill;
        // A soft one covers the whole page, a real one only its upper part.
        ((Border)next.Parent).Height = found.Soft ? fullHeight : artHeight;
        double wash = found.Picture == null ? 1 : 0.35;   // a game's own picture keeps its colours
        if (IsLoaded) FadeTo(Wash, wash); else Wash.Opacity = wash;
        double strength = found.Picture == null ? 0 : found.Soft ? 0.75 : 1;
        bool named = found.Logo != null;
        logo.Source = found.Logo;
        if (!IsLoaded) { next.Opacity = strength; old.Opacity = 0; heading.Opacity = named ? 0 : 1; return; }
        FadeTo(next, strength); FadeTo(old, 0);
        FadeTo(heading, named ? 0 : 1);
        if (named) logo.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(300)));
        if (found.Soft || found.Picture == null || !SystemParameters.ClientAreaAnimation) return;
        // A real picture settles slowly into place, then stands still and costs nothing.
        var settle = new DoubleAnimation(1.05, 1, TimeSpan.FromSeconds(5)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        Timeline.SetDesiredFrameRate(settle, 60);
        next.RenderTransform.BeginAnimation(ScaleTransform.ScaleXProperty, settle);
        next.RenderTransform.BeginAnimation(ScaleTransform.ScaleYProperty, settle);
    }

    // Waits a moment first, so that walking through the row does not read every picture on the way.
    async void ShowArt(Item item)
    {
        if (!IsLoaded) return;
        int turn = ++artTurn;
        bool home = view == View.Home;
        double shape = fullWidth / artHeight;
        var found = new Backdrop();
        if (!home || zone == Zone.Cards)
        {
            await System.Threading.Tasks.Task.Delay(140);
            if (turn != artTurn) return;
            found = await System.Threading.Tasks.Task.Run(() => ReadArt(item, home, shape));
            if (turn != artTurn) return;
        }
        Put(found);
        Image old = art[1 - artShown];
        await System.Threading.Tasks.Task.Delay(600);
        if (turn == artTurn) old.Source = null;   // gives the memory back
    }

    static void FadeTo(UIElement e, double opacity) { e.BeginAnimation(OpacityProperty, new DoubleAnimation(opacity, TimeSpan.FromMilliseconds(420))); }

    void Tint(Item item)
    {
        Color c = item.Tint;
        bool plain = view == View.Home && zone != Zone.Cards;   // a game's own picture needs no colour over it
        Fade(glow, Color.FromArgb((byte)(plain ? 85 : 35), c.R, c.G, c.B));
        Fade(glowEdge, Color.FromArgb(0, c.R, c.G, c.B));
        Fade(beam, Color.FromArgb((byte)(plain ? 70 : 0), c.R, c.G, c.B));
        Fade(beamEdge, Color.FromArgb(0, c.R, c.G, c.B));
    }

    void Fade(GradientStop stop, Color color)
    {
        if (!IsLoaded) { stop.Color = color; return; }
        stop.BeginAnimation(GradientStop.ColorProperty, new ColorAnimation(color, TimeSpan.FromMilliseconds(450)));
    }

    public void Say(string text) { Say(text, 5); }
    void Say(string text, int seconds)
    {
        FitMessage();
        message.Text = text; said.Visibility = text == "" ? Visibility.Collapsed : Visibility.Visible;
        foreach (SideWindow s in Sides) s.Message.Text = text;
        clearMessage.Stop(); clearMessage.Interval = TimeSpan.FromSeconds(seconds); clearMessage.Start();
    }

    // For what someone must know while another program is in front too: there a small plate says it.
    public void Tell(string text, int seconds = 6, IntPtr near = default(IntPtr))
    {
        Say(text);
        IntPtr front = Native.GetForegroundWindow();
        if (front != Handle && front != Desktop) Plate.Show(text, seconds, near);
    }

    bool Launch(Item item)
    {
        // Ignores double-clicks, and a second press on something large that is still on its way.
        if (DateTime.UtcNow < busyUntil || opening == item.Label && DateTime.UtcNow < openingUntil) return false;
        busyUntil = DateTime.UtcNow.AddSeconds(2);
        try
        {
            if (!BarWindow.BringBackGame(item.Folder)) item.Run();
            Sounds.Play("open");
            opening = item.Label; openingUntil = DateTime.UtcNow.AddSeconds(30);
            Say("Opening " + item.Label, 30);
            return true;
        }
        catch (Exception e) { Tell("Could not open " + item.Label + ": " + e.Message); return false; }
    }
    string opening;   // what was started, until another window comes in front
    DateTime openingUntil;
    void Opened()
    {
        if (opening == null) return;
        if (message.Text == "Opening " + opening) Say("");
        opening = null;
    }

    public void NextWallpaper() { ChangeWallpaper(1); }

    public async void ChangeWallpaper(int step) { await ShowWallpaper(() => Wallpapers.Change(step)); }

    bool changing;   // one at a time
    public async System.Threading.Tasks.Task ShowWallpaper(Func<System.Threading.Tasks.Task<string>> change)
    {
        if (changing) return;
        changing = true;
        try { Say(await change()); WallpaperLights(false); }
        catch (Exception e) { Say("Could not change wallpaper: " + e.Message); }
        finally { changing = false; }
        menu.Refresh();
    }

    async void WallpaperLights(bool quiet)
    {
        gameLights = false;
        if (!lights.Match || !lights.Installed) return;
        try
        {
            string[] colors = await Task.Run(() => Wallpapers.Colors());   // it reads a picture
            if (!gameLights) await lights.Show(colors);   // a game may have started meanwhile
        }
        catch (Exception e) { if (!quiet) Say("Lights not changed: " + e.Message); }
    }

    // A game's cover colours, until you return to the home screen.
    async void GameLights(Item game)
    {
        string[] colors = lights.Match && lights.Installed ? Lights.ColorsOf(game.Image as BitmapSource) : null;
        if (colors == null) return;
        gameLights = true; away = false;
        try { await lights.Show(colors); } catch (Exception) { }   // the game matters more than the lights
    }

    public async System.Threading.Tasks.Task SetMatch(bool on)
    {
        await lights.SetMatch(on);
        if (on) await lights.Show(await Task.Run(() => Wallpapers.Colors()));
    }

    bool lightsBusy;
    async void RefreshLights()
    {
        if (lightsBusy) return;
        lightsBusy = true;
        try { await lights.Refresh(); } catch (Exception) { }   // not running: the menu says so
        lightsBusy = false;
    }

    // The home page without its row of apps: there is nothing to go through.
    bool Bare { get { return view == View.Home && zone == Zone.Row && !Look.On("row"); } }

    // The widgets on the page that shows, if there are any.
    Board Reached { get { return view == View.Widgets ? board : view != View.Home ? null : Look.Text("middle") == "Widgets" ? strip : Look.Text("middle") == Anywhere ? whole : null; } }
    bool OnBoard { get { return zone == Zone.Board || view == View.Widgets && zone == Zone.Row; } }
    Reach reach;
    Board reached;

    // Moves the mark from one button on the widgets to the next. False when there is nothing that way.
    bool Walk(int x, int y)
    {
        Board on = Reached;
        if (on == null || on.Editing || on.Visibility != Visibility.Visible) return false;
        if (reach == null || reached != on) { if (reach != null) reach.Clear(); reach = new Reach(on); reached = on; }
        if (!reach.Move(x, y)) return false;
        Sounds.Play("move");
        if (view == View.Home && zone != Zone.Board) Go(Zone.Board);
        return true;
    }

    void MoveX(int step)
    {
        if (OnBoard || Bare) { Walk(step, 0); return; }
        Sounds.Play("move");
        if (zone == Zone.Bar) { button = (button + step + buttons.Count) % buttons.Count; Go(Zone.Bar); }
        else if (zone == Zone.Cards) { shelf.Move(step); Present(); }
        else Row.Move(step);
    }

    void MoveY(int step)
    {
        bool cards = shelf.Visibility == Visibility.Visible, below = barArea.Visibility == Visibility.Visible;
        bool row = view != View.Home || Look.On("row");
        if (OnBoard && Walk(0, step)) return;
        // Into the widgets on the home page: up from the row, or from either side when the row is hidden.
        if (view == View.Home && zone != Zone.Board && (step < 0 ? zone == Zone.Row || zone == Zone.Bar && !row : Bare) && Walk(0, step)) return;
        Zone next = step > 0 ? (zone == Zone.Cards || zone == Zone.Board && row ? Zone.Row : below ? Zone.Bar : zone) : zone == Zone.Bar ? Zone.Row : cards ? Zone.Cards : zone;
        if (next == zone) return;
        Sounds.Play("move");
        Go(next);
        if (view == View.Widgets && next == Zone.Row) Walk(0, step);
    }

    void Confirm()
    {
        if (zone == Zone.Bar) { Sounds.Play("open"); buttons[button].Item3(); }
        else if (zone == Zone.Cards) shelf.Open();
        else if (OnBoard) { if (reach != null && reach.Marked) { Sounds.Play("open"); reach.Press(); } else Walk(0, 1); }
        else if (Bare) appMenu.Open();
        else Row.Open();
    }

    void Back()
    {
        if (Lifted) { Lift(false); return; }
        if (zone == Zone.Row && view == View.Home) return;
        Sounds.Play("back");
        if (zone != Zone.Row) Go(Zone.Row); else Show(View.Home);
    }

    void OnKey(object sender, KeyEventArgs e)
    {
        if (e.OriginalSource is TextBox) { if (e.Key == Key.Escape) Focus(); return; }   // someone is writing in a widget
        held = e.IsRepeat;
        if (e.Key == Key.Right) MoveX(1);
        else if (e.Key == Key.Left) MoveX(-1);
        else if (e.Key == Key.Down) MoveY(1);
        else if (e.Key == Key.Up) MoveY(-1);
        else if (e.IsRepeat) return;
        else if (e.Key == Key.Space && Writing) FindGame(" ");
        else if (e.Key == Key.Back && Writing) { written = written.Substring(0, written.Length - 1); wrote = DateTime.UtcNow; }
        else if (e.Key == Key.Enter || e.Key == Key.Space) Confirm();
        else if (e.Key == Key.Escape || e.Key == Key.Back) Back();
        else if (view == View.Games && (e.Key == Key.PageUp || e.Key == Key.PageDown)) ChooseList(gameList + (e.Key == Key.PageDown ? 1 : -1));
        else if (e.KeyboardDevice.Modifiers != ModifierKeys.Control || !WithCtrl(e.Key)) return;
        e.Handled = true;
    }

    // Letters by themselves look for something, so what they did before is on Ctrl.
    bool WithCtrl(Key key)
    {
        if (key == Key.W) NextWallpaper();
        else if (key == Key.G) Show(View.Games);
        else if (key == Key.M) OpenMenu();
        else if (view == View.Games && zone == Zone.Row && (key == Key.F || key == Key.H)) MarkGame(key == Key.F);
        else if (view == View.Games && key == Key.R) PickGame();
        else return false;
        return true;
    }

    // ---- Just start typing: the app menu searches for it, and on the games page the mark goes to the game ----

    bool held;               // the last key was held down, perhaps since a game that just closed
    string written = "";
    DateTime wrote;
    bool Writing { get { return view == View.Games && written != "" && (DateTime.UtcNow - wrote).TotalSeconds < 1.2; } }

    protected override void OnTextInput(TextCompositionEventArgs e)
    {
        base.OnTextInput(e);
        if (e.Handled || held || e.OriginalSource is TextBox || Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin)) return;
        e.Handled = Typed(e.Text);
    }

    bool Typed(string text)
    {
        if (string.IsNullOrWhiteSpace(text) || char.IsControl(text[0])) return false;
        if (view == View.Games) FindGame(text); else appMenu.Write(text);
        return true;
    }

    void FindGame(string text)
    {
        written = Writing ? written + text : text;
        wrote = DateTime.UtcNow;
        int at = Meant(games.Items.Select(g => g.Label).ToList(), written, games.Selected);
        if (at < 0) { if (games.Items.Count > 0) Say("No game here begins with \u201C" + written.Trim() + "\u201D"); return; }
        if (zone != Zone.Row) Go(Zone.Row);
        if (at == games.Selected) return;
        Sounds.Play("move");
        games.Select(at, true);
    }

    // Which name was meant: one that begins with what is written, or else has a word that does. -1 for none.
    // One letter goes on to the next name each time, and more letters stay on a name that still fits.
    static int Meant(IList<string> names, string written, int now)
    {
        string w = written.Trim();
        if (!w.Any(char.IsLetterOrDigit)) return -1;
        CompareInfo by = CultureInfo.InvariantCulture.CompareInfo;
        const CompareOptions Loosely = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace | CompareOptions.IgnoreSymbols;
        Func<string, int, int> look = delegate(string what, int from)
        {
            foreach (bool words in new[] { false, true })
                for (int i = 0; i < names.Count; i++)
                {
                    int at = (from + i) % names.Count;
                    string name = names[at] ?? "";
                    for (int c = 0; c < name.Length; c++)
                        if (char.IsLetterOrDigit(name[c]) && (c == 0 || words && !char.IsLetterOrDigit(name[c - 1])) && by.IsPrefix(name.Substring(c), what, Loosely)) return at;
                }
            return -1;
        };
        int found = look(w, Math.Max(0, now + (w.Length == 1 ? 1 : 0)));
        return found < 0 && w.All(c => c == w[0]) ? look(w.Substring(0, 1), Math.Max(0, now + 1)) : found;
    }

    void OnPad(PadInput p)
    {
        if (p.X != 0 || p.Y != 0 || p.Confirm || p.Back || p.Menu || p.Wallpaper || p.Play || p.Previous || p.Next || p.Pick) { padUsed = DateTime.UtcNow; ShowHints(); }
        if (p.X != 0) MoveX(p.X);
        if (p.Y != 0) MoveY(p.Y);
        if (p.Confirm) Confirm();
        if (p.Back) Back();
        if (p.Menu) OpenMenu();
        if (view == View.Games)
        {
            // On the games page these buttons work on the games, as the hints row says.
            if (p.Previous || p.Next) ChooseList(gameList + (p.Next ? 1 : -1));
            if (zone == Zone.Row && (p.Wallpaper || p.Play)) MarkGame(p.Wallpaper);
            if (p.Pick) PickGame();
            return;
        }
        if (p.Wallpaper) NextWallpaper();
        if (p.Play) Media(0);
        if (p.Previous) Media(-1);
        if (p.Next) Media(1);
    }

    void Tick()
    {
        ShowHints(); // they go after ten minutes without the controller
        string t = Look.Time(DateTime.Now);
        if (clock.Text == t) return;
        clock.Text = bigClock.Text = t;
        int hour = DateTime.Now.Hour;
        hello.Text = hour >= 5 && hour < 12 ? "Good morning" : hour >= 12 && hour < 18 ? "Good afternoon" : "Good evening";
        date.Text = bigDate.Text = Look.Date(DateTime.Now);
        Look.Clock();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        pad.Attach(System.Windows.Interop.HwndSource.FromHwnd(Handle));
        Every(1, Tick);
        RefreshMusic();
        Every(3, delegate { if (!Resting || Shown("music")) RefreshMusic(); });
        Every(5, GiveBack);
        Every(60, delegate { PlayTime.Count(dir, BarWindow.ProgramOf(BarWindow.ProcessOf(Native.GetForegroundWindow())), allGames, DateTime.Now); });
        Closed += delegate { PlayTime.Save(DateTime.Now); };
        WallpaperLights(true);
        // Quick only while a controller can steer something here. During a game it just looks now and then whether that is over.
        var listen = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        Closed += delegate { listen.Stop(); };
        Action heard = delegate
        {
            IntPtr front = Native.GetForegroundWindow();
            if (Lifted) Watch(front);
            bool here = front == Handle || front == Desktop || menu.IsVisible || appMenu.IsVisible || guide != null && front == guide.Handle;
            TimeSpan pace = TimeSpan.FromMilliseconds(here ? pad.Quiet ? 100 : 33 : 250);
            if (listen.Interval != pace) listen.Interval = pace;
            // Only listens while the home screen or bare desktop is in front, never during a game.
            if (menu.IsVisible && front == menu.Handle) { menu.OnPad(pad.Poll(true)); return; }
            if (guide != null && front == guide.Handle) { guide.OnPad(pad.Poll(true)); return; }
            if (appMenu.IsVisible && front == appMenu.Handle) { appMenu.OnPad(pad.Poll(true)); return; }
            bool active = front == Handle || front == Desktop;
            if (!active) { away = true; Opened(); }
            else if (away)
            {
                away = false;
                if (gameLights) WallpaperLights(true);
                Played.Update(allGames); FillShelf();
                RefreshLights(); RefreshMusic();
            }
            OnPad(pad.Poll(active));
        };
        listen.Tick += delegate { Errors.Catch(heard); };
        listen.Start();
        pad.ReadBattery();
        Every(20, pad.ReadBattery);
        notices.Refresh();
        Every(3, delegate { if (Shown("notices")) notices.Refresh(); });
        Every(1, SyncBoards);
        Every(5, delegate { if (!Resting || Sides.Any() || Shown("lights")) RefreshLights(); });   // picks up changes made in the KB.Setup app
        Dispatcher.BeginInvoke(new Action(delegate { LoadGames(); appMenu.Refresh(); bottomBar.Renew(); if (File.Exists(FirstRun.GuideFile(dir))) OpenGuide(); }), DispatcherPriority.ApplicationIdle);
        WindowsKey.Start(appMenu.Toggle);
        TakeMenuKey(); Look.Changed += TakeMenuKey;   // a copy of the settings can bring the other one
        // Not with Ctrl+Alt: on many keyboards that and W write a letter or a sign.
        if (!Native.RegisterHotKey(Handle, 2, 0x400A, 0x57)) Say("Another program uses Windows+Ctrl+W, so it will not lift the widgets");
        Lower = delegate { Lift(false); };
        System.Windows.Interop.HwndSource.FromHwnd(Handle).AddHook(HotKey);
        SyncSide();
        bottomBar.Start();
        Rest.Dims = () => lights.Installed && Look.On("sleepLights");
        Rest.Fade = async minutes => { try { await lights.FadeOut(minutes); } catch (System.Net.WebException) { } };   // not running, or too old to know how
        TimerWidget.ToLights = async (left, whole) => { if (lights.Installed) try { await lights.Count(left, whole); } catch (System.Net.WebException) { } };
        Rest.Say = text => Tell(text, 20);   // during a film too. Without a sound: the timer is there to fall asleep with
        WatchUpdates();
        Closed += delegate { bottomBar.Stop(); };
        // A monitor that changes mode or input disappears for a moment and causes several of these. Wait until it is over.
        settled.Tick += delegate { settled.Stop(); ReturnHome(); SyncSide(); };
        // Windows tells here that a taskbar or a bar came or went, among other things.
        Microsoft.Win32.SystemEvents.UserPreferenceChanged += delegate { Dispatcher.BeginInvoke(new Action(delegate { Cover(); foreach (SideWindow s in Sides) s.Cover(); })); };
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += delegate { Dispatcher.BeginInvoke(new Action(delegate { settled.Stop(); settled.Start(); })); };
    }

    // ---- The home screen and the widgets over the open windows, until another program is chosen, Escape or a click on nothing. ----

    IntPtr before;   // the window that was in front
    bool came;       // whether one of ours has been in front since
    public void Lift(bool on, bool back = true)
    {
        if (on == Lifted) return;
        IntPtr front = Native.GetForegroundWindow();
        if (on && bottomBar.Filled(front))   // never over a game. A maximised window is not one
        {
            if (!BarWindow.FillsAny(front)) Tell("Not while a game or a film fills a screen", 3, front);   // on the screen that is being used. The game itself is left alone
            return;
        }
        Lifted = on; came = false;
        if (on) before = front;
        Place();
        foreach (SideWindow s in Sides) s.Raise();
        SyncBoards();
        if (on) Native.ToFront(Handle);
        else if (back && before != Handle && before != Desktop && Native.IsWindowVisible(before)) Native.ToFront(before);
    }
    void Watch(IntPtr front)
    {
        if (front == IntPtr.Zero) return;   // for a moment, between two windows
        if (BarWindow.ProcessOf(front) == BarWindow.ProcessOf(Handle)) came = true;
        else if (came || front != before) Lift(false, false);
    }

    // The menu's key opens and closes it from anywhere, Windows+Ctrl+W lifts the widgets.
    IntPtr HotKey(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled)
    {
        if (msg == 0x0312) { if (w.ToInt32() == 2) Lift(!Lifted); else if (menu.IsVisible) menu.Hide(); else OpenMenu(); handled = true; }
        return IntPtr.Zero;
    }

    // Windows moves this window to another screen when the main one is gone, and does not move it back.
    void ReturnHome() { bottomBar.Renew(); Cover(new Rect(0, 0, SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight)); Arrange(); }

    // Shows widgets on every other screen that is connected.
    void SyncSide()
    {
        bottomBar.Others();
        var others = Numbered();
        double scale = PresentationSource.FromVisual(this).CompositionTarget.TransformToDevice.M11;
        bool changed = false;
        for (int i = 0; i < sides.Length; i++)
        {
            System.Windows.Forms.Screen screen;
            if (!others.TryGetValue(i, out screen) || !SideShown(i)) screen = null;
            Rect area = screen == null ? Rect.Empty : new Rect(screen.Bounds.X / scale, screen.Bounds.Y / scale, screen.Bounds.Width / scale, screen.Bounds.Height / scale);
            if (sides[i] != null && screen != null) { sides[i].Move(area); continue; }
            if (sides[i] != null) { sides[i].Close(); sides[i] = null; changed = true; }
            if (screen != null) { sides[i] = new SideWindow(area, this, i); sides[i].Show(); changed = true; }
        }
        if (!changed && Sides.Any()) return;
        Arrange(); Go(Zone.Row);
        RefreshMusic();
    }

    public Board PageBoard { get { return board; } }
    public SideWindow PreviewSide(int number)
    {
        RefreshMusic(); RefreshLights();
        pad.Battery = 65;
        notices.Items = new List<Notice>
        {
            new Notice { Title = "Example person", Text = "Example message in a chat", App = "Discord", Time = DateTime.Now },
            new Notice { Title = "Download finished", App = "Steam", Time = DateTime.Now.AddMinutes(-12) },
            new Notice { Title = "A long title that does not fit on one line of the panel and has to be cut off somewhere near the end of it", Text = "And a long text, with much more to say than there is room for, so it is cut off too and shown whole when the mouse is over it", App = "Mail", Time = DateTime.Now.AddHours(-2) }
        };
        return new SideWindow(new Rect(0, 0, 1920, 1080), this, number);
    }
}
