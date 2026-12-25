using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Media.Imaging;
using Folder = System.Collections.Generic.KeyValuePair<string, System.Collections.Generic.List<string>>;
using Map = System.Collections.Generic.Dictionary<string, object>;

// Switches between the wallpapers of Wallpaper Engine, within one of its folders, or between ordinary pictures.
// Wallpaper Engine's folders are read each time, so a change made there counts at once.
static class Wallpapers
{
    public const string Auto = "Automatic", Playlist = "The playlist", All = "All wallpapers";
    public static readonly string[] Sizes = { "Fill", "Fit", "Stretch", "Centre", "Tile", "Across all screens" };
    static readonly int[] positions = { 4, 3, 2, 0, 1, 5 };   // what Windows calls them
    static readonly string[] White = { "#ffd9a8", "#ffc078", "#fff1dc" };   // for a grey wallpaper
    static readonly string[] kinds = { ".jpg", ".jpeg", ".jfif", ".png", ".bmp" };

    // Wallpaper Engine may be in any of Steam's libraries.
    static readonly string apps = Steam.Libraries().FirstOrDefault(l => File.Exists(Path.Combine(l, @"common\wallpaper_engine\wallpaper32.exe"))) ?? "";
    static readonly string engine = Path.Combine(apps, @"common\wallpaper_engine"), workshop = Path.Combine(apps, @"workshop\content\431960"), file = Path.Combine(engine, "config.json");
    public static readonly bool Engine = apps != "";

    // ---- What has been chosen. It belongs to this PC, so it stays out of a look that is given away. ----

    static string Chosen(string key, string usual) { string v = Look.Private("wallpaper." + key); return v == "" ? usual : v; }
    static void Choose(string key, string value) { Look.SetPrivate("wallpaper." + key, value); }

    public static bool Pictures { get { return !Engine || Chosen("kind", "") == "Pictures"; } set { Choose("kind", value ? "Pictures" : ""); } }
    public static bool EveryScreen { get { return Chosen("screens", Engine ? "Main" : "All") == "All"; } set { Choose("screens", value ? "All" : "Main"); } }
    public static string From { get { return Chosen("folder", Auto); } set { Choose("folder", value); } }
    public static string Size { get { return Chosen("size", Sizes[0]); } set { Choose("size", value); } }
    static readonly string windows = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"Web\Wallpaper");
    public static string PictureFolder { get { return Chosen("pictures", windows); } }

    // ---- Wallpaper Engine ----

    static Map settings; static DateTime read;

    static Map Read(string path, int most = int.MaxValue) { return (Map)new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(Files.Text(path, most)); }
    // What a wallpaper says about itself. A stranger wrote that, so it may not be of any size.
    static Map About(string id) { return Read(Path.Combine(workshop, id, "project.json"), 8000000); }

    static Map Settings()
    {
        DateTime written = File.GetLastWriteTimeUtc(file);
        if (settings != null && written == read) return settings;
        try
        {
            Map all = Read(file);
            object mine;
            if (!all.TryGetValue(Environment.UserName, out mine) || !(mine is Map) || !((Map)mine).ContainsKey("general")) mine = all.Values.FirstOrDefault(u => u is Map && ((Map)u).ContainsKey("general"));
            if (mine == null) throw new Exception("Wallpaper Engine has no settings yet");
            settings = (Map)((Map)mine)["general"]; read = written;
        }
        catch (Exception) { if (settings == null) throw; }   // it is just being written: what was there a moment ago will do
        return settings;
    }

    static object Inside(Map map, params string[] path)
    {
        object v = map;
        foreach (string key in path) if (!(v is Map) || !((Map)v).TryGetValue(key, out v)) return null;
        return v;
    }

    // Every folder with the Workshop ids in it. One inside another is called "Outer / Inner", and its wallpapers count for both.
    public static List<Folder> FoldersOf(object[] list, string before = "")
    {
        var all = new List<Folder>();
        foreach (Map f in (list ?? new object[0]).OfType<Map>())
        {
            string name = before + (Inside(f, "title") as string ?? "Folder");
            var items = Inside(f, "items") as Map;
            var ids = items == null ? new List<string>() : items.Keys.ToList();
            List<Folder> inner = FoldersOf(Inside(f, "subfolders") as object[], name + " / ");
            all.Add(new Folder(name, ids.Union(inner.SelectMany(i => i.Value)).ToList()));
            all.AddRange(inner);
        }
        return all;
    }

    // The folder the wallpaper is in. When it is in more than one: the one used last, or else the smallest.
    public static string Home(List<Folder> folders, string showing, string before)
    {
        var fit = folders.Where(f => showing != null && f.Value.Contains(showing)).OrderBy(f => f.Value.Count).Select(f => f.Key).ToList();
        return fit.Contains(before) ? before : fit.FirstOrDefault();
    }

    // The next (1) or previous (-1) one. The first or last when the one that shows is not among them.
    public static string Step(IList<string> all, string now, int step)
    {
        int at = all.ToList().FindIndex(a => string.Equals(a, now, StringComparison.OrdinalIgnoreCase));
        return all[at < 0 ? step > 0 ? 0 : all.Count - 1 : (at + step + all.Count) % all.Count];
    }

    static string Id(object path) { Match m = Regex.Match((path as string ?? "").Replace('\\', '/'), @"/431960/(\d+)/"); return m.Success ? m.Groups[1].Value : null; }
    static object Main(params string[] path) { return Inside(Settings(), new[] { "wallpaperconfig", "selectedwallpapers", "Monitor0" }.Concat(path).ToArray()); }

    static string asked; static DateTime when;   // what was asked for, until Wallpaper Engine has written it down
    static string Showing() { return asked != null && File.GetLastWriteTimeUtc(file) < when && DateTime.UtcNow - when < TimeSpan.FromSeconds(30) ? asked : Id(Main("file")); }

    static bool Running { get { return Engine && (Process.GetProcessesByName("wallpaper64").Length > 0 || Process.GetProcessesByName("wallpaper32").Length > 0); } }
    // Wallpaper Engine lies over the picture of Windows.
    static bool Covers { get { try { return Running && Main() != null; } catch (Exception) { return false; } } }

    static bool Here(string id) { return File.Exists(Path.Combine(workshop, id, "project.json")); }
    static List<Folder> Folders() { return FoldersOf(Inside(Settings(), "browser", "folders") as object[]); }
    static List<string> Listed() { return ((Main("playlist", "items") as object[]) ?? new object[0]).Select(Id).Where(i => i != null).Distinct().ToList(); }
    static string lately;

    static List<string> Choices() { string name; return Choices(out name); }
    static List<string> Choices(out string from)
    {
        from = From;
        List<Folder> folders = Folders();
        if (from == Auto) from = lately = Home(folders, Showing(), lately) ?? lately;
        string name = from;
        List<string> ids = name == Playlist ? Listed() : folders.Where(f => f.Key == name).Select(f => f.Value).FirstOrDefault();
        ids = (ids ?? new List<string>()).Where(Here).ToList();
        if (ids.Count > 0) return ids;
        from = All;   // or the folder is empty, or gone
        return Directory.Exists(workshop) ? Directory.GetDirectories(workshop).Select(Path.GetFileName).Where(Here).ToList() : ids;
    }

    // What there is to choose from now.
    public static string[] Places()
    {
        try { return new[] { Auto }.Concat(Listed().Count > 1 ? new[] { Playlist } : new string[0]).Concat(Folders().Select(f => f.Key)).Concat(new[] { All }).Distinct().ToArray(); }
        catch (Exception) { return new[] { Auto, All }; }
    }

    // The choice as the menu shows it, with the folder that Automatic has found.
    public static string Place()
    {
        try
        {
            string name;
            int count = Choices(out name).Count;
            return (From == Auto ? Auto + ": " : "") + name + " (" + count + ")";
        }
        catch (Exception) { return From; }
    }

    // Started in the usual way and not by the command itself, so that it first loads what was on each screen.
    static void Wake()
    {
        if (Running) return;
        string newer = Path.Combine(engine, "wallpaper64.exe");
        Process.Start(File.Exists(newer) ? newer : Path.Combine(engine, "wallpaper32.exe")).Dispose();
        for (int i = 0; i < 40 && !Running; i++) System.Threading.Thread.Sleep(250);
        System.Threading.Thread.Sleep(4000);
    }

    static int Screens { get { return EveryScreen ? System.Windows.Forms.Screen.AllScreens.Length : 1; } }
    static void Tell(string what, int screen) { Process.Start(Path.Combine(engine, "wallpaper32.exe"), "-control " + what + " -monitor " + screen).Dispose(); }
    public static void OpenEngine() { Process.Start(Path.Combine(engine, "wallpaper32.exe"), "-showwindow"); }

    // ---- Ordinary pictures ----

    public static List<string> PicturesIn(string folder)
    {
        // Windows keeps its own in folders by theme. Someone's own folder is only that folder.
        try { return Directory.GetFiles(folder, "*", string.Equals(folder, windows, StringComparison.OrdinalIgnoreCase) ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly).Where(f => kinds.Contains(Path.GetExtension(f).ToLowerInvariant())).OrderBy(f => f, StringComparer.CurrentCultureIgnoreCase).ToList(); }
        catch (Exception) { return new List<string>(); }   // away, or not allowed to look
    }

    static string[] PictureFolders()
    {
        string mine = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), own = Chosen("own", "");
        return new[] { windows, mine, own }.Where(f => f != "" && (f == windows || PicturesIn(f).Count > 0)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }
    public static void NextFolder(int step) { Choose("pictures", Step(PictureFolders(), PictureFolder, step)); }
    public static string FolderName()
    {
        string f = PictureFolder, name = Path.GetFileName(f.TrimEnd('\\'));
        return (f == windows ? "Windows' own" : name == "" ? f : name) + " (" + PicturesIn(f).Count + ")";
    }

    static string MainScreen(Native.IDesktopWallpaper wp)
    {
        for (uint i = 0; i < wp.GetMonitorDevicePathCount(); i++)
        {
            Native.RECT r;
            string id = wp.GetMonitorDevicePathAt(i);
            if (wp.GetMonitorRECT(id, out r) == 0 && r.left == 0 && r.top == 0 && r.right > 0) return id;
        }
        return null;
    }
    static string Picture()
    {
        var wp = (Native.IDesktopWallpaper)new Native.DesktopWallpaper();
        return wp.GetWallpaper(MainScreen(wp));
    }
    static string NameOf(string picture)
    {
        if (string.IsNullOrEmpty(picture)) return "";
        // Windows' own are called img0 and so on.
        int at = picture.StartsWith(windows, StringComparison.OrdinalIgnoreCase) ? PicturesIn(windows).FindIndex(p => string.Equals(p, picture, StringComparison.OrdinalIgnoreCase)) : -1;
        return at >= 0 ? "Windows picture " + (at + 1) : Path.GetFileNameWithoutExtension(picture);
    }

    static void Put(string picture)
    {
        var wp = (Native.IDesktopWallpaper)new Native.DesktopWallpaper();
        wp.SetWallpaper(EveryScreen ? null : MainScreen(wp), picture);
        wp.SetPosition(positions[Math.Max(0, Array.IndexOf(Sizes, Size))]);
        if (Covers) for (int i = 0; i < Screens; i++) Tell("closeWallpaper", i);   // else it would stay behind Wallpaper Engine
    }
    // How a picture fits the screen, seen at once.
    public static Task Fit(string size) { Size = size; return Task.Run(delegate { ((Native.IDesktopWallpaper)new Native.DesktopWallpaper()).SetPosition(positions[Math.Max(0, Array.IndexOf(Sizes, size))]); }); }

    // ---- For the home screen ----

    static string Name(string id) { object title; return About(id).TryGetValue("title", out title) && title is string ? (string)title : id; }

    // What is on the main screen now.
    public static string Title()
    {
        try { string id = Covers ? Showing() : null; return id != null ? Name(id) : Covers ? "" : NameOf(Picture()); }
        catch (Exception) { return ""; }
    }

    // Shows the next (1) or previous (-1) wallpaper and returns its title.
    public static Task<string> Change(int step)
    {
        if (Pictures)
            return Task.Run(delegate
            {
                List<string> all = PicturesIn(PictureFolder);
                if (all.Count == 0) throw new Exception("there are no pictures in " + PictureFolder);
                // The first time away from Wallpaper Engine shows the picture that was behind it.
                string now = Picture(), next = Covers && all.Contains(now, StringComparer.OrdinalIgnoreCase) ? now : Step(all, now, step);
                Put(next);
                return NameOf(next);
            });
        return Task.Run(delegate
        {
            List<string> ids = Choices();
            if (ids.Count == 0) throw new Exception("there are no wallpapers to choose from in Wallpaper Engine");
            string id = Step(ids, Showing(), step), project = Path.Combine(workshop, id, "project.json");
            Wake();
            asked = id; when = DateTime.UtcNow;
            for (int i = 0; i < Screens; i++) Tell("openWallpaper -file \"" + project + "\"", i);
            return Name(id);
        });
    }

    // One picture that someone pointed at. From then on its folder is the one to switch in.
    public static Task<string> Use(string picture)
    {
        string folder = Path.GetDirectoryName(picture);
        Choose("own", folder); Choose("pictures", folder); Pictures = true;
        return Task.Run(delegate { Put(picture); return NameOf(picture); });
    }

    // A file that a wallpaper names in its own description. A stranger wrote that, so only a file right beside it counts: for a
    // path on another PC, Windows would go there and try to sign in with this person's account.
    public static string Beside(string folder, string name) { return string.IsNullOrEmpty(name) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ? null : Path.Combine(folder, name); }

    public static string[] Colors()
    {
        string source, id = Covers ? Showing() : null;
        if (id != null) { object preview = Inside(About(id), "preview"); source = Beside(Path.Combine(workshop, id), preview as string); }
        else source = Picture();
        if (string.IsNullOrEmpty(source) || !File.Exists(source)) return White;
        var picture = new BitmapImage();
        picture.BeginInit(); picture.CacheOption = BitmapCacheOption.OnLoad; picture.DecodePixelWidth = 200;
        picture.UriSource = new Uri(source); picture.EndInit();
        return Lights.ColorsOf(picture) ?? White;
    }
}
