using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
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
    public ImageSource Image;
    public bool Cover;
    public Color Tint = Color.FromRgb(120, 130, 150);
    public Action Run;
    // For a game:
    public Func<string> Art, Logo;   // the files with a wide picture and with its title
    public string CoverFile, Folder, Program;
    public DateTime Played;
    public int Minutes;              // played in total
}

// A row of tiles from the left, where the selected one is bigger. Moves along when it is wider than the screen.
class Strip : Canvas
{
    readonly double small, gap;
    double big, bigHeight;
    double side;                      // for a row that is shorter than the screen: 0 from the left, 0.5 in the middle, 1 from the right
    readonly List<Border> tiles = new List<Border>();
    public const double Inset = 88;   // the page's left and right edge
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

    public void Resize(double width, double tile, double tileHeight, double from)
    {
        if (width == Width && tile == big && from == side) return;
        Width = width; big = tile; bigHeight = Height = tileHeight; side = from;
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
        Items = items; Children.Clear(); tiles.Clear();
        for (int i = 0; i < items.Count; i++)
        {
            int index = i;
            bool picture = items[i].Cover && items[i].Image != null;
            double round = picture ? 18 : 30;
            var face = Ui.Round(new Border { Child = Face(items[i]) }, round);
            if (picture) face.Background = Ui.Picture(items[i].Image);
            else { face.Background = Ui.Tile(items[i].Tint); face.BorderBrush = Ui.Edge; face.BorderThickness = new Thickness(1.5); }
            var tile = Ui.Round(new Border
            {
                Width = big, Height = bigHeight, BorderThickness = new Thickness(4), Padding = new Thickness(Ring - 4),
                Background = Brushes.Transparent, Cursor = Cursors.Hand, RenderTransform = new ScaleTransform(1, 1), Child = face
            }, round + Ring);
            System.Windows.Automation.AutomationProperties.SetName(tile, items[i].Label);
            // In a scrolling row, hovering would move the tiles under the pointer, so there only a click selects.
            tile.MouseEnter += delegate { Hovered(); if (!Scrolls) Select(index, true); };
            tile.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; Hovered(); Select(index, true); Opened(Items[index]); };
            tiles.Add(tile); Children.Add(tile);
        }
        if (items.Count > 0) Select(Math.Min(Selected, items.Count - 1), false);
    }

    FrameworkElement Face(Item item)
    {
        if (item.Cover && item.Image != null) return null;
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
            Ui.To(tiles[i], Canvas.LeftProperty, x, animate);
            Ui.To(tiles[i], Canvas.TopProperty, bigHeight * (1 - scale), animate);
            Ui.To(tiles[i].RenderTransform, ScaleTransform.ScaleXProperty, scale, animate);
            Ui.To(tiles[i].RenderTransform, ScaleTransform.ScaleYProperty, scale, animate);
            tiles[i].BorderBrush = Ui.White((byte)(on ? (active ? 255 : 80) : 0));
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
    enum Zone { Row, Bar, Cards }   // which part the keys and the controller move in
    const double PageWidth = 118;
    readonly TextBlock[] pages = new TextBlock[3];
    readonly Border said = new Border();   // what the home screen reports, for a few seconds
    readonly Grid views = new Grid { Height = 48 };
    readonly Border tabs;
    readonly StackPanel time = new StackPanel(), middleTime = new StackPanel();
    readonly Border[] frames = new Border[2];
    readonly Board strip, board;
    readonly TranslateTransform pageMark = new TranslateTransform();
    readonly Border openButton, cover = new Border { Width = 56, Height = 56, Margin = new Thickness(0, 0, 10, 0) };
    readonly TextBlock hello = new TextBlock(), about = new TextBlock(), appName = new TextBlock();
    readonly Image logo = new Image();
    readonly Grid title = new Grid();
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
        for (int i = 0; i < 2; i++)
        {
            Image picture = art[i];
            var fade = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            fade.GradientStops.Add(new GradientStop(Colors.Black, 0.5)); fade.GradientStops.Add(new GradientStop(Colors.Transparent, 1)); fade.Freeze();
            picture.Stretch = Stretch.UniformToFill; picture.HorizontalAlignment = HorizontalAlignment.Center; picture.Opacity = 0;
            RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
            picture.RenderTransformOrigin = new Point(0.5, 0.4); picture.RenderTransform = new ScaleTransform(1, 1);
            frames[i] = new Border { VerticalAlignment = VerticalAlignment.Top, ClipToBounds = true, OpacityMask = fade, Child = picture };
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

        views.Children.Add(Ui.Round(new Border { Width = PageWidth, HorizontalAlignment = HorizontalAlignment.Left, Background = Ui.Fore, RenderTransform = pageMark }, 24));
        for (int i = 0; i < 3; i++)
        {
            View target = (View)i;
            pages[i] = new TextBlock { Text = target.ToString(), FontSize = 20, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var touch = new Border { Width = PageWidth, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(PageWidth * i, 0, 0, 0), Background = Brushes.Transparent, Cursor = Cursors.Hand, Child = pages[i] };
            System.Windows.Automation.AutomationProperties.SetName(touch, target.ToString());
            touch.MouseLeftButtonUp += delegate { Sounds.Play("open"); Show(target); };
            views.Children.Add(touch);
        }
        root.Children.Add(tabs = Ui.Round(new Border
        {
            Child = views, Padding = new Thickness(5), Background = Ui.Card, BorderBrush = Ui.Edge, BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(Strip.Inset, 56, 0, 0)
        }, 30));

        // What is selected, with the row of tiles under it
        heading.FontSize = 76; heading.FontWeight = FontWeights.SemiBold; heading.HorizontalAlignment = HorizontalAlignment.Left;
        heading.TextTrimming = TextTrimming.CharacterEllipsis; heading.Margin = new Thickness(-3, 0, 0, 0); heading.VerticalAlignment = VerticalAlignment.Bottom;
        logo.MaxWidth = 620; logo.MaxHeight = 170; logo.HorizontalAlignment = HorizontalAlignment.Left; logo.VerticalAlignment = VerticalAlignment.Bottom;
        RenderOptions.SetBitmapScalingMode(logo, BitmapScalingMode.HighQuality);
        title.Margin = new Thickness(Strip.Inset, 0, Strip.Inset, 26);
        title.Children.Add(heading); title.Children.Add(logo);
        openText.FontSize = 20; openText.FontWeight = FontWeights.SemiBold; openText.VerticalAlignment = VerticalAlignment.Center;
        var inside = new StackPanel { Orientation = Orientation.Horizontal };
        inside.Children.Add(new TextBlock { Text = "\uF5B0", FontFamily = Ui.Icons, FontSize = 17, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 12, 0) });
        inside.Children.Add(openText);
        openButton = new Border { Height = 58, Padding = new Thickness(28, 0, 32, 0), Background = Brushes.White, Cursor = Cursors.Hand, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(Strip.Inset, 0, 24, 0), Child = inside };
        Ui.Round(openButton, 29); Ui.Round(cover, 12);
        System.Windows.Documents.TextElement.SetForeground(openButton, Ui.Dark);
        openButton.MouseEnter += delegate { openButton.Background = Ui.White(215); };
        openButton.MouseLeave += delegate { openButton.Background = Brushes.White; };
        openButton.MouseLeftButtonUp += delegate { Row.Open(); };
        openText.Text = "Play";
        about.FontSize = 20; about.Foreground = Ui.White(225); about.VerticalAlignment = VerticalAlignment.Center;
        play.Margin = new Thickness(0, 0, 0, 34);
        play.Children.Add(openButton); play.Children.Add(about);
        hello.FontSize = 54; hello.FontWeight = FontWeights.SemiBold; hello.Margin = new Thickness(Strip.Inset - 2, 0, Strip.Inset, 16);
        appName.FontSize = 26; appName.FontWeight = FontWeights.SemiBold; appName.Height = 38; appName.Margin = new Thickness(Strip.Inset, 26, Strip.Inset, 4);

        apps = new Strip(width, 208, 208, 0.78, 18);
        games = new Strip(width, 236, 346, 0.8, 16);
        apps.Picked = games.Picked = Picked;
        shelf = new Shelf();
        strip = new Board(this, "strip"); board = new Board(this, "page");
        apps.Opened = OpenApp;
        games.Opened = shelf.Opened = OpenGame;
        apps.Hovered = games.Hovered = delegate { Go(Zone.Row); };
        shelf.Hovered = delegate { Go(Zone.Cards); };
        foreach (UIElement part in new UIElement[] { hello, shelf, strip, appName, apps, title, play, games }) stage.Children.Add(part);
        root.Children.Add(stage);
        root.Children.Add(board);

        bar.HorizontalAlignment = HorizontalAlignment.Center;
        barLabel.FontSize = 17; barLabel.FontWeight = FontWeights.SemiBold; barLabel.Height = 24; barLabel.HorizontalAlignment = HorizontalAlignment.Center; barLabel.Margin = new Thickness(0, 0, 0, 10);
        barArea.HorizontalAlignment = HorizontalAlignment.Center; barArea.VerticalAlignment = VerticalAlignment.Bottom; barArea.Margin = new Thickness(0, 0, 0, 62);
        barArea.Children.Add(barLabel);
        barArea.Children.Add(Ui.Round(new Border { Child = bar, Padding = new Thickness(6, 8, 6, 8), Background = Ui.Card, BorderBrush = Ui.Edge, BorderThickness = new Thickness(1) }, 39));
        root.Children.Add(barArea);

        BuildMusic(root);

        message.FontSize = 18;
        said.Child = message; said.Padding = new Thickness(22, 11, 22, 12); said.BorderThickness = new Thickness(1); said.BorderBrush = Ui.Edge; said.Background = Ui.Panel; said.Visibility = Visibility.Collapsed; said.IsHitTestVisible = false;
        said.HorizontalAlignment = HorizontalAlignment.Center; said.VerticalAlignment = VerticalAlignment.Top;
        System.Windows.Documents.TextElement.SetForeground(said, Ui.Fore);
        root.Children.Add(Ui.Round(said, 23));

        Frame = new Grid { ClipToBounds = true };
        Frame.Children.Add(root);
        Content = Frame;

        menu = new MenuWindow(this);
        appMenu = new AppsWindow(this);
        bottomBar = new BarWindow(this);
        var click = new ContextMenu();
        AddItem(click, "Open menu", delegate { menu.Open("Home screen"); });
        AddItem(click, "Change the look", delegate { menu.Open("Look"); });
        AddItem(click, "Open desktop folder", delegate { Process.Start(new ProcessStartInfo(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)) { UseShellExecute = true }); });
        click.Items.Add(new Separator());
        AddItem(click, "Close home screen", delegate { UserQuit = true; Close(); });
        ContextMenu = click;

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

    void SyncAll() { foreach (SideWindow s in Sides) s.Board.Sync(); strip.Sync(); board.Sync(); }

    // The page with widgets shows by itself when there is no other screen to have them on.
    public bool HasWidgetPage { get { string how = Look.Text("widgetsPage"); return how == "Shown" || how == "" && !Sides.Any() && !Ui.Still; } }
    View Last { get { return HasWidgetPage ? View.Widgets : View.Games; } }

    void Arrange()
    {
        // Everything gets a little smaller on a low screen, and larger when that is wanted and fits.
        Fit = Math.Min(Look.Size, Area.Height / 1010);
        double width = fullWidth = Area.Width / Fit, height = fullHeight = Area.Height / Fit;
        Root.LayoutTransform = Fit == 1 ? Transform.Identity : new ScaleTransform(Fit, Fit);
        Cover();
        artHeight = height * 0.78;
        for (int i = 0; i < 2; i++) frames[i].Height = i == artShown && softArt ? fullHeight : artHeight;
        heading.MaxWidth = width - 2 * Strip.Inset;

        bool centre = Look.Text("align") == "Centre", right = Look.Text("align") == "Right", middle = Look.Text("place") == "Middle";
        string what = Look.Text("middle"), clocks = Look.Text("clock"), tiles = Look.Text("tiles");
        // A bar that is always there takes its place from the top or the bottom.
        double foot = bottomBar.Foot / Fit, head = bottomBar.Head / Fit, low = Math.Max(0, foot - 36), high = Math.Max(0, head - 36);
        double tile = tiles == "Small" ? 156 : tiles == "Large" ? 268 : 208, card = Math.Round(Math.Max(250, Math.Min(540, height - 544 - tile - low - high)));
        double from = centre ? 0.5 : right ? 1 : 0;
        apps.Resize(width, tile, tile, from);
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
        said.Margin = new Thickness(0, 62 + high, 0, 0);
        hello.HorizontalAlignment = appName.HorizontalAlignment = strip.HorizontalAlignment = edge;
        stage.VerticalAlignment = middle && view == View.Home ? VerticalAlignment.Center : VerticalAlignment.Bottom;
        stage.Margin = new Thickness(0, middle && view == View.Home ? 60 : 0, 0, middle && view == View.Home ? 0 : Look.On("buttons") || Look.On("music") || view != View.Home ? 200 + low : Math.Max(110, foot + 60));
        apps.Margin = new Thickness(0, what == "Nothing" || Look.On("names") ? 0 : 20, 0, 0);   // the name is what keeps the rows apart
        time.Visibility = clocks == "Corner" || clocks == "Centre" && view != View.Home ? Visibility.Visible : Visibility.Collapsed;
        middleTime.Visibility = clocks == "Centre" && view == View.Home ? Visibility.Visible : Visibility.Collapsed;

        if (what == "Widgets") { strip.Fill(width - 2 * Strip.Inset, Math.Max(380, card), 1); strip.Margin = new Thickness(centre || right ? 0 : Strip.Inset, 8, right ? Strip.Inset : 0, 8); }
        // With games or widgets below there is no room for the big clock, so it becomes a small one at the top.
        bool full = what == "Games" || what == "Widgets" && strip.Any;
        bigClock.FontSize = (full ? 58 : 150) * Fonts.ClockSize; bigDate.FontSize = full ? 19 : 28; bigDate.Margin = new Thickness(0, full ? -4 : -14, 0, 0);
        middleTime.Margin = new Thickness(0, full ? time.Margin.Top : height * (middle ? 0.1 : 0.2) + high, 0, 0);
        tabs.Visibility = view == View.Home && !Look.On("tabs") ? Visibility.Collapsed : Visibility.Visible;
        bool page = HasWidgetPage;
        if (page) { board.Fill(width - 2 * Strip.Inset, height - 356 - low - high, 1); board.Margin = new Thickness(Strip.Inset, 166 + high, 0, 0); }
        views.Width = PageWidth * ((int)Last + 1);
        ((UIElement)pages[2].Parent).Visibility = page ? Visibility.Visible : Visibility.Collapsed;
        FillBar();
        if (!page && view == View.Widgets) Show(View.Home); else SetView();
    }

    void FillBar()
    {
        bar.Children.Clear(); buttons.Clear();
        AddButton("All apps", "\uE71D", delegate { appMenu.Open(); });
        AddButton("Games", "\uE7FC", delegate { Show(View.Games); });
        if (HasWidgetPage) AddButton("Widgets", "\uE74C", delegate { Show(View.Widgets); });
        if (HasPs5) AddButton("PlayStation 5", "\uE7F4", delegate { PlayStation5(); });
        AddButton("Next wallpaper", "\uE771", NextWallpaper);
        AddButton("Menu", "\uE713", OpenMenu);
        AddButton("Power", "\uE7E8", delegate { menu.Open("Power"); });
        button = Math.Min(button, buttons.Count - 1);
    }

    // Widgets only work while they can be seen: not on another page, and not behind a game that fills the screen.
    void SyncBoards()
    {
        bool free = !Covered();
        strip.Running = free && view == View.Home && Look.Text("middle") == "Widgets";
        board.Running = free && view == View.Widgets;
    }

    bool Covered()
    {
        IntPtr front = Native.GetForegroundWindow();
        Native.RECT r;
        if (front == IntPtr.Zero || front == Handle || front == Desktop || front == menu.Handle || front == appMenu.Handle || !Native.GetWindowRect(front, out r)) return false;
        System.Drawing.Rectangle all = System.Windows.Forms.Screen.PrimaryScreen.Bounds;
        return r.left <= all.Left && r.top <= all.Top && r.right >= all.Right && r.bottom >= all.Bottom;
    }

    // Opens the widgets of a surface for changes: "side" (and "side2" and so on), "strip" or "page".
    public bool HasSide(int number) { return sides[number] != null; }
    // Widgets in the middle of the home page. Off brings back what stood there before.
    public bool HomeWidgets
    {
        get { return Look.Text("middle") == "Widgets"; }
        set
        {
            if (value == HomeWidgets) return;
            string before = Look.Text("middleBefore");
            if (value) Look.Set(new Dictionary<string, object> { { "middleBefore", Look.Text("middle") }, { "middle", "Widgets" } });
            else Look.Set(new Dictionary<string, object> { { "middleBefore", null }, { "middle", before == "Nothing" ? before : "Games" } });
        }
    }
    public void EditWidgets(string where)
    {
        Board one = where.StartsWith("side") ? Sides.Select(s => s.Board).FirstOrDefault(b => b.Surface == where) : where == "strip" ? strip : board;
        if (one == null) return;
        if (where == "strip") { HomeWidgets = true; Show(View.Home); }
        if (where == "page") { if (!HasWidgetPage) Look.Set("widgetsPage", "Shown"); Show(View.Widgets); }
        one.Running = true;
        // The board must have its place on the screen before the small window is put in the middle of it.
        Dispatcher.BeginInvoke(new Action(delegate { one.Editing = true; }), DispatcherPriority.Loaded);
    }
    bool Shown(string kind) { return Sides.Any(s => s.Board.Has(kind)) || strip.Running && strip.Has(kind) || board.Running && board.Has(kind); }

    Strip Row { get { return view == View.Games ? games : apps; } }
    public List<Item> RecentGames { get { return games.Items.Where(g => g.Played.Year > 2000).OrderByDescending(g => g.Played).ToList(); } }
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
        if (failed != null) Say("The update did not work, so the old version is back. " + failed);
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
    // Turned on in the menu, by those who have a PS5 on the same monitor.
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

    public async void PlayStation5()
    {
        try { await ps5.Toggle(); } catch (Exception e) { Say("PlayStation 5: " + e.Message); }
    }

    public void OpenMenu() { menu.Open(null); }
    public MenuWindow Menu { get { return menu; } }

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
        Say("Ctrl+Alt+M opens the control menu. The guide is there too, under System.");
    }
    public int GameCount { get { return games.Items.Count; } }
    public void Rearrange() { Arrange(); }
    public void ReloadApps() { Reload(); }
    public void ReloadAll() { gamesLoaded = false; Reload(); LoadGames(); }

    // The other screens, from left to right.
    List<System.Windows.Forms.Screen> Others() { return System.Windows.Forms.Screen.AllScreens.Where(s => !s.Primary).OrderBy(s => s.Bounds.Left).ThenBy(s => s.Bounds.Top).Take(sides.Length).ToList(); }
    // The grid of the second screen, for the small pictures of it.
    public int SideCols { get { SideWindow s = Sides.FirstOrDefault(x => x.Board.Cols > 0); return s == null ? 12 : s.Board.Cols; } }
    public int SideRows { get { SideWindow s = Sides.FirstOrDefault(x => x.Board.Cols > 0); return s == null ? 5 : s.Board.Rows; } }
    public int OtherScreens { get { return Others().Count; } }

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
        return b;
    }

    public static Border RoundButton(TextBlock glyph, double size)
    {
        glyph.FontFamily = Ui.Icons; glyph.FontSize = size * 0.38;
        glyph.HorizontalAlignment = HorizontalAlignment.Center; glyph.VerticalAlignment = VerticalAlignment.Center;
        return new Border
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
        buttons.Add(Tuple.Create(b, name, run));
        bar.Children.Add(b);
    }

    // Moves the white mark to another part of the page.
    void Go(Zone next)
    {
        zone = next;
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
            apps.Fill(FromFile(Path.Combine(dir, "apps.txt"), Problems));
            if (apps.Items.Count == 0 && Look.On("row")) Say("No apps yet. Add some in the menu, under Apps.");
        }
        catch (Exception e) { Say("Could not read apps.txt: " + e.Message); }
    }

    void LoadGames()
    {
        if (gamesLoaded) return;
        gamesLoaded = true;
        var all = new List<Item>();
        try
        {
            string extra = Path.Combine(dir, "games.txt");
            if (File.Exists(extra)) all.AddRange(FromFile(extra, Problems));
            foreach (Item game in all) Pictures.Find(game, game.Program);
            Played.Update(all);
            all.AddRange(Steam.Games());
            List<Item> others = Shops.Games();
            Played.Update(others);
            all.AddRange(others);
            // The same game can be in the list by hand and in a shop.
            var names = new HashSet<string>();
            all = all.Where(g => names.Add(Played.Plain(g.Label))).ToList();
        }
        catch (Exception e) { Say("Could not read the game list: " + e.Message); }
        games.Fill(all);
        FillShelf();
        Present();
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
        if (changed) { strip.Editing = false; board.Editing = false; }
        view = next;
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
        board.Visibility = when(view == View.Widgets);
        title.Visibility = play.Visibility = games.Visibility = when(view == View.Games);
        // The dark edges are there for the text. A page with nothing on it shows the wallpaper as it is.
        bool empty = !Look.On("row") && Look.Text("middle") == "Nothing" && !Look.On("greeting") && !Look.On("tabs") && Look.Text("clock") == "Hidden" && !Look.On("buttons") && !Look.On("music");
        Ui.To(shade, OpacityProperty, view == View.Games ? 1 : home && empty ? 0 : 0.5, IsLoaded);
        Ui.To(Shade, OpacityProperty, home && empty ? 0 : 1, IsLoaded);
        barArea.Visibility = when(!home || Look.On("buttons"));
        if (Handle != IntPtr.Zero) SyncBoards();
    }

    // Puts the window in a given state for a test picture: home, cards, or games with a number.
    public void Preview(string what)
    {
        if (what == "home" || what == "cards" || what == "page" || what == "edit") LoadGames();
        if (what == "page" || what == "edit") { Look.Set("widgetsPage", "Shown"); Show(View.Widgets); board.Refresh(); if (what == "edit") board.Handles(); }
        if (what == "home") strip.Refresh();
        if (what == "cards") Go(Zone.Cards);
        if (what.StartsWith("games"))
        {
            Show(View.Games);
            games.Select(Math.Min(what.Length > 5 ? int.Parse(what.Substring(5)) : 9, games.Items.Count - 1), false);
        }
        if (what == "cards" || what.StartsWith("games")) Put(ReadArt(shown, view == View.Home));
        if (what == "home" && Look.On("music")) { song.Text = "Example song"; artist.Text = "Example artist"; playGlyph.Text = "\uE769"; cover.Background = Ui.Accent; musicPanel.Visibility = Visibility.Visible; }
    }

    public void Dress()
    {
        var all = (Grid)Content;
        bottomBar.Fill();
        bool top = Look.Text("barPlace") == "Top", wide = Look.Text("barShape") == "Full width";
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
        put(bottomBar, wide ? HorizontalAlignment.Stretch : side == "Left" ? HorizontalAlignment.Left : side == "Right" ? HorizontalAlignment.Right : HorizontalAlignment.Center, top ? VerticalAlignment.Top : VerticalAlignment.Bottom, new Thickness(gap, top ? head + gap : 0, gap, top ? 0 : gap));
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
            about.Text = item == null ? "" : Played.About(item);
            heading.Text = item == null ? "No games found" : item.Label;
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

    static Backdrop ReadArt(Item item, bool soft)
    {
        var found = new Backdrop { Soft = soft };
        if (item == null) return found;
        if (!soft && item.Art != null) found.Picture = Pictures.Load(item.Art(), 0);
        if (!soft && item.Logo != null) found.Logo = Pictures.Logo(item.Logo());
        if (found.Picture != null) return found;
        found.Soft = true;
        BitmapSource source = (item.Art == null ? null : Pictures.Load(item.Art(), 64)) ?? Pictures.Load(item.CoverFile, 64) ?? item.Image as BitmapSource;
        found.Picture = Pictures.Soft(source, 5, 3);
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
        var found = new Backdrop();
        if (!home || zone == Zone.Cards)
        {
            await System.Threading.Tasks.Task.Delay(140);
            if (turn != artTurn) return;
            found = await System.Threading.Tasks.Task.Run(() => ReadArt(item, home));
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

    public void Say(string text)
    {
        message.Text = text; said.Visibility = text == "" ? Visibility.Collapsed : Visibility.Visible;
        foreach (SideWindow s in Sides) s.Message.Text = text;
        clearMessage.Stop(); clearMessage.Start();
    }

    bool Launch(Item item)
    {
        if (DateTime.Now < busyUntil) return false;
        busyUntil = DateTime.Now.AddSeconds(2);   // ignores double-clicks
        try { if (!BarWindow.BringBackGame(item.Folder)) item.Run(); Sounds.Play("open"); Say("Opening " + item.Label); return true; }
        catch (Exception e) { Say("Could not open " + item.Label + ": " + e.Message); return false; }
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
        try { await lights.Show(Wallpapers.Colors()); }
        catch (Exception e) { if (!quiet) Say("Lights not changed: " + e.Message); }
    }

    // A game's cover colours, until you return to the home screen.
    async void GameLights(Item game)
    {
        string[] colors = Lights.ColorsOf(game.Image as BitmapSource);
        if (!lights.Match || !lights.Installed || colors == null) return;
        gameLights = true; away = false;
        try { await lights.Show(colors); } catch (Exception) { }   // the game matters more than the lights
    }

    public async System.Threading.Tasks.Task SetMatch(bool on)
    {
        await lights.SetMatch(on);
        if (on) await lights.Show(Wallpapers.Colors());
    }

    async void RefreshLights()
    {
        try { await lights.Refresh(); } catch (Exception) { }   // not running: the menu says so
    }

    // The home page without its row of apps: there is nothing to go through.
    bool Bare { get { return view == View.Home && zone == Zone.Row && !Look.On("row"); } }

    void MoveX(int step)
    {
        if (view == View.Widgets && zone != Zone.Bar || Bare) return;
        Sounds.Play("move");
        if (zone == Zone.Bar) { button = (button + step + buttons.Count) % buttons.Count; Go(Zone.Bar); }
        else if (zone == Zone.Cards) { shelf.Move(step); Present(); }
        else Row.Move(step);
    }

    void MoveY(int step)
    {
        bool cards = shelf.Visibility == Visibility.Visible, below = barArea.Visibility == Visibility.Visible;
        Zone next = step > 0 ? (zone == Zone.Cards ? Zone.Row : below ? Zone.Bar : zone) : zone == Zone.Bar ? Zone.Row : cards ? Zone.Cards : zone;
        if (next == zone) return;
        Sounds.Play("move");
        Go(next);
    }

    void Confirm()
    {
        if (zone == Zone.Bar) { Sounds.Play("open"); buttons[button].Item3(); }
        else if (zone == Zone.Cards) shelf.Open();
        else if (Bare) appMenu.Open();
        else if (view != View.Widgets) Row.Open();
    }

    void Back()
    {
        if (zone == Zone.Row && view == View.Home) return;
        Sounds.Play("back");
        if (zone != Zone.Row) Go(Zone.Row); else Show(View.Home);
    }

    void OnKey(object sender, KeyEventArgs e)
    {
        if (e.OriginalSource is TextBox) { if (e.Key == Key.Escape) Focus(); return; }   // someone is writing in a widget
        if (e.Key == Key.Right) MoveX(1);
        else if (e.Key == Key.Left) MoveX(-1);
        else if (e.Key == Key.Down) MoveY(1);
        else if (e.Key == Key.Up) MoveY(-1);
        else if (e.IsRepeat) return;
        else if (e.Key == Key.Enter || e.Key == Key.Space) Confirm();
        else if (e.Key == Key.Escape || e.Key == Key.Back) Back();
        else if (e.Key == Key.W) NextWallpaper();
        else if (e.Key == Key.G) Show(View.Games);
        else if (e.Key == Key.M) OpenMenu();
        else return;
        e.Handled = true;
    }

    void OnPad(PadInput p)
    {
        if (p.X != 0) MoveX(p.X);
        if (p.Y != 0) MoveY(p.Y);
        if (p.Confirm) Confirm();
        if (p.Back) Back();
        if (p.Menu) OpenMenu();
        if (p.Wallpaper) NextWallpaper();
        if (p.Play) Media(0);
        if (p.Previous) Media(-1);
        if (p.Next) Media(1);
    }

    void Tick()
    {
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
        Every(3, RefreshMusic);
        WallpaperLights(true);
        // Quick only while a controller can steer something here. During a game it just looks now and then whether that is over.
        var listen = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        Closed += delegate { listen.Stop(); };
        listen.Tick += delegate
        {
            IntPtr front = Native.GetForegroundWindow();
            bool here = front == Handle || front == Desktop || menu.IsVisible || appMenu.IsVisible || guide != null && front == guide.Handle;
            TimeSpan pace = TimeSpan.FromMilliseconds(here ? pad.Quiet ? 100 : 33 : 250);
            if (listen.Interval != pace) listen.Interval = pace;
            // Only listens while the home screen or bare desktop is in front, never during a game.
            if (menu.IsVisible && front == menu.Handle) { menu.OnPad(pad.Poll(true)); return; }
            if (guide != null && front == guide.Handle) { guide.OnPad(pad.Poll(true)); return; }
            if (appMenu.IsVisible && front == appMenu.Handle) { appMenu.OnPad(pad.Poll(true)); return; }
            bool active = front == Handle || front == Desktop;
            if (!active) away = true;
            else if (away)
            {
                away = false;
                if (gameLights) WallpaperLights(true);
                Played.Update(games.Items); FillShelf();
                RefreshLights();
            }
            OnPad(pad.Poll(active));
        };
        listen.Start();
        pad.ReadBattery();
        Every(20, pad.ReadBattery);
        notices.Refresh();
        Every(3, delegate { if (Shown("notices")) notices.Refresh(); });
        Every(1, SyncBoards);
        Every(5, RefreshLights);   // picks up changes made in the KB.Setup app
        Dispatcher.BeginInvoke(new Action(delegate { LoadGames(); appMenu.Refresh(); bottomBar.Renew(); if (File.Exists(FirstRun.GuideFile(dir))) OpenGuide(); }), DispatcherPriority.ApplicationIdle);
        WindowsKey.Start(appMenu.Toggle);
        if (!Native.RegisterHotKey(Handle, 1, 0x4003, 0x4D)) Say("Another program uses Ctrl+Alt+M, so it will not open the menu");
        System.Windows.Interop.HwndSource.FromHwnd(Handle).AddHook(HotKey);
        SyncSide();
        bottomBar.Start();
        Rest.Say = Say;
        WatchUpdates();
        Closed += delegate { bottomBar.Stop(); };
        // A monitor that changes mode or input disappears for a moment and causes several of these. Wait until it is over.
        settled.Tick += delegate { settled.Stop(); ReturnHome(); SyncSide(); };
        // Windows tells here that a taskbar or a bar came or went, among other things.
        Microsoft.Win32.SystemEvents.UserPreferenceChanged += delegate { Dispatcher.BeginInvoke(new Action(delegate { Cover(); foreach (SideWindow s in Sides) s.Cover(); })); };
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += delegate { Dispatcher.BeginInvoke(new Action(delegate { settled.Stop(); settled.Start(); })); };
    }

    // Ctrl+Alt+M opens and closes the menu from anywhere.
    IntPtr HotKey(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled)
    {
        if (msg == 0x0312) { if (menu.IsVisible) menu.Hide(); else OpenMenu(); handled = true; }
        return IntPtr.Zero;
    }

    // Windows moves this window to another screen when the main one is gone, and does not move it back.
    void ReturnHome() { bottomBar.Renew(); Cover(new Rect(0, 0, SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight)); Arrange(); }

    // Shows widgets on every other screen that is connected.
    void SyncSide()
    {
        var others = Others();
        double scale = PresentationSource.FromVisual(this).CompositionTarget.TransformToDevice.M11;
        bool changed = false;
        for (int i = 0; i < sides.Length; i++)
        {
            var screen = i < others.Count && SideShown(i) ? others[i] : null;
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
