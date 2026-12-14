using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Path = System.IO.Path;

// When games were last played. Windows writes this down for every game it recognises, whatever shop it came from.
static class Played
{
    public static string Plain(string text) { return new string(text.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray()); }

    static List<Tuple<string, DateTime>> Read()
    {
        var found = new List<Tuple<string, DateTime>>();
        using (RegistryKey all = Registry.CurrentUser.OpenSubKey(@"System\GameConfigStore\Children"))
        {
            if (all == null) return found;
            foreach (string name in all.GetSubKeyNames())
                using (RegistryKey game = all.OpenSubKey(name))
                {
                    string exe = game.GetValue("MatchedExeFullPath") as string;
                    object when = game.GetValue("LastAccessed");
                    if (string.IsNullOrEmpty(exe) || !(when is long) || (long)when <= 0) continue;
                    try { found.Add(Tuple.Create(Plain(exe), DateTime.FromFileTime((long)when))); } catch (ArgumentOutOfRangeException) { }
                }
        }
        return found;
    }

    // Fills in the newest time known for each game, by the folder name or title that is part of the program's path.
    public static void Update(List<Item> games)
    {
        List<Tuple<string, DateTime>> list = Read();
        foreach (Item game in games)
        {
            string key = Plain(game.Folder ?? game.Label);
            if (key.Length < 4) continue;
            foreach (var entry in list) if (entry.Item2 > game.Played && entry.Item1.Contains(key)) game.Played = entry.Item2;
        }
    }

    // In English as the rest, with the month first where people write it so.
    public static string Day(DateTime day, bool monthFirst)
    {
        bool thisYear = day.Year == DateTime.Today.Year;
        return day.ToString(monthFirst ? (thisYear ? "MMMM d" : "MMMM d, yyyy") : thisYear ? "d MMMM" : "d MMMM yyyy", System.Globalization.CultureInfo.GetCultureInfo("en-GB"));
    }

    public static string When(Item game)
    {
        if (game.Played.Year < 2000) return "Not played yet";
        int days = (DateTime.Today - game.Played.Date).Days;
        return days <= 0 ? "Played today" : days == 1 ? "Played yesterday" : days < 7 ? "Played " + days + " days ago"
            : "Played " + Day(game.Played, System.Globalization.CultureInfo.CurrentCulture.DateTimeFormat.MonthDayPattern.StartsWith("M"));
    }

    public static string About(Item game)
    {
        int hours = game.Minutes / 60;
        string time = game.Minutes < 1 ? "" : hours < 1 ? game.Minutes + " minutes in total" : hours == 1 ? "1 hour in total" : hours + " hours in total";
        return time == "" ? When(game) : When(game) + ", " + time;
    }
}

// Pictures of games that are not in Steam, from files that are on the PC already.
static class Pictures
{
    // Steam keeps pictures of these as well, when it has ever shown them.
    static readonly Dictionary<string, string> inSteam = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    { { "Rocket League", "252950" }, { "Overwatch", "2357570" }, { "Overwatch 2", "2357570" } };

    public static void Find(Item game, string program)
    {
        string id;
        if (inSteam.TryGetValue(game.Label, out id)) { Steam.Dress(game, id); if (game.CoverFile != null) return; }
        // Games made with Unreal Engine have their start picture in a fixed place.
        int at = (program ?? "").IndexOf(@"\Binaries\", StringComparison.OrdinalIgnoreCase);
        string splash = at < 0 ? null : program.Substring(0, at) + @"\Content\Splash\Splash.bmp";
        if (splash == null || !File.Exists(splash)) return;
        var picture = Load(splash, 260);
        if (picture == null || picture.PixelHeight < picture.PixelWidth) return;   // only an upright one suits a tile
        game.CoverFile = splash; game.Image = picture; game.Cover = true;
    }

    public static BitmapSource Load(string file, int width)
    {
        if (file == null) return null;
        try
        {
            var b = new BitmapImage();
            // Asking for more than the picture has would make it larger in memory, not sharper.
            if (width > 0) using (var f = File.OpenRead(file)) if (BitmapDecoder.Create(f, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Frames[0].PixelWidth <= width) width = 0;
            b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; if (width > 0) b.DecodePixelWidth = width; b.UriSource = new Uri(file); b.EndInit();
            b.Freeze();
            return b;
        }
        catch (Exception) { return null; }   // missing or damaged: the caller shows something else
    }

    // A game's own title picture. Null when it is too dark to read on this background.
    public static BitmapSource Logo(string file)
    {
        BitmapSource logo = Load(file, 0);
        if (logo == null) return null;
        var small = new FormatConvertedBitmap(new TransformedBitmap(logo, new ScaleTransform(64.0 / logo.PixelWidth, 32.0 / logo.PixelHeight)), PixelFormats.Pbgra32, null, 0);
        var px = new byte[small.PixelWidth * small.PixelHeight * 4];
        small.CopyPixels(px, small.PixelWidth * 4, 0);
        double dark = 0, solid = 0;
        for (int i = 0; i < px.Length; i += 4) { solid += px[i + 3]; if (0.07 * px[i] + 0.72 * px[i + 1] + 0.21 * px[i + 2] < 0.2 * px[i + 3]) dark += px[i + 3]; }
        return solid < 1 || dark / solid > 0.35 ? null : logo;
    }

    // A picture made very small and stretched again is soft, and costs nothing to draw.
    public static BitmapSource Soft(ImageSource image, int wide, int high)
    {
        var picture = image as BitmapSource;
        if (picture == null) return null;
        var tiny = new TransformedBitmap(picture, new ScaleTransform((double)wide / picture.PixelWidth, (double)high / picture.PixelHeight));
        tiny.Freeze();
        return tiny;
    }
}

// The games played last, as one wide card and some upright ones.
class Shelf : Canvas
{
    const double Ring = 8, Gap = 20, Round = 26;
    readonly List<Border> cards = new List<Border>();
    double tall;
    double side;   // 0 from the left, 0.5 in the middle, 1 from the right
    public List<Item> Items = new List<Item>();
    public int Selected;
    public Action<Item> Opened;
    public Action Hovered;
    bool active;

    public Shelf() { HorizontalAlignment = HorizontalAlignment.Left; Visibility = Visibility.Collapsed; }
    List<Item> given = new List<Item>();

    public void Resize(double width, double height, double from)
    {
        if (width == Width && height == tall && from == side) return;
        Width = width; tall = height; Height = height + 2 * Ring; side = from;
        Fill(given);
    }

    public Item Current { get { return Items.Count == 0 ? null : Items[Selected]; } }
    public bool Active { set { active = value; Mark(); } }

    public void Fill(List<Item> games)
    {
        given = games;
        Children.Clear(); cards.Clear();
        if (tall == 0) return;
        double room = Width - 2 * Strip.Inset, small = Math.Round(tall * 0.72);
        int more = Math.Max(0, Math.Min(5, Math.Min(games.Count - 1, (int)((room - tall * 1.9) / (small + Gap)))));
        double wide = Math.Min(room - more * (small + Gap), tall * 2.6), x = Strip.Inset;
        Items = games.Take(more + 1).ToList();
        x += side * (room - wide - (Items.Count - 1) * (small + Gap));
        Selected = Math.Min(Selected, Math.Max(0, Items.Count - 1));
        Visibility = Items.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        for (int i = 0; i < Items.Count; i++)
        {
            int index = i;
            double w = i == 0 ? wide : small;
            var card = Ui.Round(new Border
            {
                Width = w + 2 * Ring, Height = tall + 2 * Ring, BorderThickness = new Thickness(4), Padding = new Thickness(Ring - 4),
                Background = Brushes.Transparent, Cursor = Cursors.Hand, Child = i == 0 ? Wide(Items[i], w) : Upright(Items[i], w)
            }, Round + Ring);
            System.Windows.Automation.AutomationProperties.SetName(card, "Play " + Items[i].Label);
            card.MouseEnter += delegate { Selected = index; Hovered(); };
            card.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; Selected = index; Opened(Items[index]); };
            SetLeft(card, x - Ring); SetTop(card, 0);
            cards.Add(card); Children.Add(card);
            x += w + Gap;
        }
        Mark();
    }

    void Mark() { for (int i = 0; i < cards.Count; i++) cards[i].BorderBrush = Ui.White((byte)(active && i == Selected ? 255 : 0)); }

    public void Move(int step) { Selected = Math.Max(0, Math.Min(Items.Count - 1, Selected + step)); Mark(); }
    public void Open() { if (Current != null) Opened(Current); }

    static Border Layer(Brush fill) { return Ui.Round(new Border { Background = fill }, Round); }

    static Brush Shade(byte bottom, double from)
    {
        var b = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        b.GradientStops.Add(new GradientStop(Color.FromArgb(0, 5, 6, 10), from)); b.GradientStops.Add(new GradientStop(Color.FromArgb(bottom, 5, 6, 10), 1));
        b.Freeze();
        return b;
    }

    static TextBlock Line(string text, double size, Brush colour)
    {
        return new TextBlock { Text = text, FontSize = size, Foreground = colour, TextTrimming = TextTrimming.CharacterEllipsis };
    }

    FrameworkElement Wide(Item game, double w)
    {
        int sharp = (int)(w * 1.3);   // no larger than it is shown: a whole one takes 20 MB
        BitmapSource art = Pictures.Load(game.Art == null ? null : game.Art(), sharp), cover = art == null ? Pictures.Load(game.CoverFile, sharp) : null;
        var face = new Grid();
        if (art != null) face.Children.Add(Layer(Ui.Picture(art)));
        else if (cover != null)
        {
            // The part of an upright cover with the title, which is above the middle.
            double part = Math.Min(1, cover.PixelWidth * (tall / w) / cover.PixelHeight);
            ImageBrush b = Ui.Picture(cover);
            b.Viewbox = new Rect(0, (1 - part) * 0.3, 1, part);
            face.Children.Add(Layer(b));
        }
        else face.Children.Add(Layer(Ui.Tile(game.Tint)));
        face.Children.Add(Layer(Shade(235, 0.3)));
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(34, 0, 34, 28), MaxWidth = w - 68 };
        BitmapSource logo = cover != null ? null : Pictures.Logo(game.Logo == null ? null : game.Logo());
        if (logo != null)
        {
            var picture = new Image { Source = logo, MaxHeight = tall * 0.26, MaxWidth = w * 0.42, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 14) };
            RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
            words.Children.Add(picture);
        }
        else if (cover == null)   // a cover has the title in it
        {
            if (art == null && game.Image != null)
                words.Children.Add(new Image { Source = game.Image, Height = tall * 0.3, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 14) });
            TextBlock title = Line(game.Label, 40, Brushes.White);
            title.FontWeight = FontWeights.SemiBold;
            words.Children.Add(title);
        }
        words.Children.Add(Line(Played.About(game), 19, Ui.White(225)));
        face.Children.Add(words);
        return face;
    }

    FrameworkElement Upright(Item game, double w)
    {
        BitmapSource cover = Pictures.Load(game.CoverFile, 0);
        var face = new Grid();
        face.Children.Add(Layer(cover != null ? (Brush)Ui.Picture(cover) : Ui.Tile(game.Tint)));
        if (cover == null && game.Image != null)
        {
            var icon = new Image { Source = game.Image, Width = w * 0.5, Height = w * 0.5 };
            RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);
            face.Children.Add(icon);
        }
        face.Children.Add(Layer(Shade(225, 0.62)));
        TextBlock when = Line(Played.When(game).Substring(7), 17, Ui.White(225));
        when.Text = char.ToUpper(when.Text[0]) + when.Text.Substring(1);
        when.FontWeight = FontWeights.SemiBold; when.VerticalAlignment = VerticalAlignment.Bottom; when.Margin = new Thickness(20, 0, 20, 18);
        face.Children.Add(when);
        return face;
    }
}
