using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Windows.Foundation;
using Windows.Media.Control;
using Windows.Storage.Streams;

static class Steam
{
    public static string Folder()
    {
        string path = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
        return (path ?? @"C:\Program Files (x86)\Steam").Replace('/', '\\');
    }

    static string Value(string text, string key)
    {
        Match m = Regex.Match(text, "\"" + key + "\"\\s+\"(.*?)\"", RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value : "";
    }

    // Installed games, most recently played first.
    public static List<Item> Games()
    {
        string steam = Folder(), list = Path.Combine(steam, @"steamapps\libraryfolders.vdf");
        var found = new List<Item>();
        Dictionary<string, int> minutes = Minutes(steam);
        if (!File.Exists(list)) return new List<Item>();
        foreach (Match lib in Regex.Matches(File.ReadAllText(list), "\"path\"\\s+\"(.*?)\""))
        {
            string apps = Path.Combine(lib.Groups[1].Value.Replace(@"\\", @"\"), "steamapps");
            if (!Directory.Exists(apps)) continue;
            foreach (string file in Directory.GetFiles(apps, "appmanifest_*.acf"))
            {
                try
                {
                    string t = File.ReadAllText(file, Encoding.UTF8), id = Value(t, "appid"), name = Value(t, "name");
                    int state; long played;
                    int.TryParse(Value(t, "StateFlags"), out state); long.TryParse(Value(t, "LastPlayed"), out played);
                    // 4 = installed. The two ids are Steam's shared runtime files and Wallpaper Engine.
                    if (id == "" || (state & 4) == 0 || id == "228980" || id == "431960") continue;
                    var item = new Item { Label = name.StartsWith("appid_") ? "" : name, Folder = @"\common\" + Value(t, "installdir") + @"\" };
                    if (played > 0) item.Played = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(played).ToLocalTime();
                    minutes.TryGetValue(id, out item.Minutes);
                    Dress(item, id);
                    item.Run = delegate { Process.Start(new ProcessStartInfo("steam://rungameid/" + id) { UseShellExecute = true }); };
                    found.Add(item);
                }
                catch (IOException) { }   // Steam is writing this file
            }
        }
        Played.Update(found);
        return found.OrderByDescending(f => f.Played).ToList();
    }

    // How long each game has been played, in minutes.
    static Dictionary<string, int> Minutes(string steam)
    {
        var all = new Dictionary<string, int>();
        string users = Path.Combine(steam, "userdata");
        if (!Directory.Exists(users)) return all;
        foreach (string user in Directory.GetDirectories(users))
        {
            string file = Path.Combine(user, @"config\localconfig.vdf");
            try
            {
                if (File.Exists(file)) foreach (Match m in Regex.Matches(File.ReadAllText(file), "\"(\\d+)\"\\s*\\{[^{}]*?\"Playtime\"\\s+\"(\\d+)\""))
                {
                    int known, now;
                    all.TryGetValue(m.Groups[1].Value, out known);
                    if (int.TryParse(m.Groups[2].Value, out now) && now > known) all[m.Groups[1].Value] = now;
                }
            }
            catch (IOException) { }   // Steam is writing it: the hours are left out this time
        }
        return all;
    }

    // Gives a game the pictures Steam keeps of it.
    public static void Dress(Item game, string id)
    {
        string steam = Folder();
        game.CoverFile = CoverFile(steam, id);
        game.Image = Pictures.Load(game.CoverFile, 260) ?? game.Image; game.Cover = game.CoverFile != null || game.Cover;
        if (Find(steam, id, "library_hero.jpg") != null) game.Art = () => Find(steam, id, "library_hero.jpg");
        game.Logo = () => Find(steam, id, "logo.png");
    }

    // The middle of the cover, as an icon.
    public static ImageSource Square(string id)
    {
        BitmapSource cover = Pictures.Load(CoverFile(Folder(), id), 260);
        if (cover == null) return null;
        int side = Math.Min(cover.PixelWidth, cover.PixelHeight);
        return new CroppedBitmap(cover, new System.Windows.Int32Rect((cover.PixelWidth - side) / 2, (cover.PixelHeight - side) / 2, side, side));
    }

    static string Find(string steam, string id, string name)
    {
        string dir = Path.Combine(steam, @"appcache\librarycache", id);
        return Directory.Exists(dir) ? Directory.GetFiles(dir, name, SearchOption.AllDirectories).FirstOrDefault() : null;
    }

    static string CoverFile(string steam, string id) { return Find(steam, id, "library_600x900.jpg") ?? Find(steam, id, "library_capsule.jpg"); }
}

// Switches between the wallpapers in the Wallpaper Engine folder named "Console".
static class Wallpapers
{
    static readonly string engine = Path.Combine(Steam.Folder(), @"steamapps\common\wallpaper_engine");
    static readonly string workshop = Path.Combine(Steam.Folder(), @"steamapps\workshop\content\431960");
    static readonly string[] White = { "#ffd9a8", "#ffc078", "#fff1dc" };   // for a grey wallpaper
    static string last;
    public static readonly bool Installed = File.Exists(Path.Combine(engine, "wallpaper32.exe"));

    static Dictionary<string, object> Read(string file)
    {
        return (Dictionary<string, object>)new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(File.ReadAllText(file, Encoding.UTF8));
    }

    static Dictionary<string, object> Settings()
    {
        foreach (object user in Read(Path.Combine(engine, "config.json")).Values)
        {
            var u = user as Dictionary<string, object>;
            if (u != null && u.ContainsKey("general")) return (Dictionary<string, object>)u["general"];
        }
        throw new Exception("Wallpaper Engine has no settings yet");
    }

    public static void OpenEngine() { Process.Start(Path.Combine(engine, "wallpaper32.exe"), "-showwindow"); }

    // The title of the wallpaper on the main screen.
    public static string Title()
    {
        string id = last ?? Showing(Settings());
        if (id == null) return "";
        var info = Read(Path.Combine(workshop, id, "project.json"));
        return info.ContainsKey("title") ? (string)info["title"] : id;
    }

    // Shows the next (1) or previous (-1) wallpaper and returns its title.
    public static string Change(int step)
    {
        var general = Settings();
        var ids = Choices(general).Where(i => File.Exists(Path.Combine(workshop, i, "project.json"))).ToList();
        if (ids.Count == 0) throw new Exception("there are no wallpapers to choose from in Wallpaper Engine");
        last = ids[(Math.Max(0, ids.IndexOf(last ?? Showing(general))) + step + ids.Count) % ids.Count];
        string project = Path.Combine(workshop, last, "project.json");
        Process.Start(Path.Combine(engine, "wallpaper32.exe"), "-control openWallpaper -file \"" + project + "\" -monitor 0");
        return Title();
    }

    // The Workshop ids in the folder named "Console", or every downloaded wallpaper when there is no such folder.
    static IEnumerable<string> Choices(Dictionary<string, object> general)
    {
        object browser, folders;
        if (general.TryGetValue("browser", out browser) && ((Dictionary<string, object>)browser).TryGetValue("folders", out folders))
            foreach (Dictionary<string, object> folder in (object[])folders)
                if ((string)folder["title"] == "Console") return ((Dictionary<string, object>)folder["items"]).Keys;
        return Directory.Exists(workshop) ? Directory.GetDirectories(workshop).Select(Path.GetFileName) : new string[0];
    }

    // The Workshop id of the wallpaper on the main screen.
    static string Showing(Dictionary<string, object> general)
    {
        var selected = (Dictionary<string, object>)((Dictionary<string, object>)general["wallpaperconfig"])["selectedwallpapers"];
        if (!selected.ContainsKey("Monitor0")) return null;
        Match m = Regex.Match((string)((Dictionary<string, object>)selected["Monitor0"])["file"], @"/431960/(\d+)/");
        return m.Success ? m.Groups[1].Value : null;
    }

    public static string[] Colors()
    {
        string id = last ?? Showing(Settings());
        var info = id == null ? null : Read(Path.Combine(workshop, id, "project.json"));
        if (info == null || !info.ContainsKey("preview")) return White;
        var picture = new BitmapImage();
        picture.BeginInit(); picture.CacheOption = BitmapCacheOption.OnLoad;
        picture.UriSource = new Uri(Path.Combine(workshop, id, (string)info["preview"])); picture.EndInit();
        return Lights.ColorsOf(picture) ?? White;
    }
}

// Whatever Windows says is playing: Spotify, a browser, and so on.
class Music
{
    GlobalSystemMediaTransportControlsSessionManager manager;
    public string Title = "", Artist = "";
    public bool Playing;
    public ImageSource Art;
    public event Action Changed = delegate { };
    string artFor;

    // The compiler that ships with Windows cannot await these Windows calls directly.
    public static Task<T> Wait<T>(IAsyncOperation<T> operation)
    {
        var done = new TaskCompletionSource<T>();
        operation.Completed = delegate(IAsyncOperation<T> op, AsyncStatus status)
        {
            if (status == AsyncStatus.Completed) done.TrySetResult(op.GetResults());
            else if (status == AsyncStatus.Error) done.TrySetException(op.ErrorCode);
            else done.TrySetCanceled();
        };
        return done.Task;
    }

    string told;
    ImageSource toldArt;
    void Tell()
    {
        // Only when something is new: everyone who listens draws again.
        string now = Title + "|" + Artist + "|" + Playing;
        if (now == told && Art == toldArt) return;
        told = now; toldArt = Art;
        Changed();
    }

    public async Task Refresh()
    {
        if (manager == null) manager = await Wait(GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
        var session = manager.GetCurrentSession();
        if (session == null) { Title = Artist = ""; Art = null; artFor = null; Playing = false; Tell(); return; }
        var info = await Wait(session.TryGetMediaPropertiesAsync());
        Title = info.Title ?? ""; Artist = info.Artist ?? "";
        Playing = session.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
        string key = Title + "|" + Artist;
        // Players often send the picture a moment after the title, so keep asking until there is one.
        if (key != artFor || Art == null) { artFor = key; Art = info.Thumbnail == null ? null : await Picture(info.Thumbnail); }
        Tell();
    }

    static async Task<ImageSource> Picture(IRandomAccessStreamReference reference)
    {
        try
        {
            using (var stream = await Wait(reference.OpenReadAsync()))
            using (var reader = new DataReader(stream.GetInputStreamAt(0)))
            {
                await Wait(reader.LoadAsync((uint)stream.Size));
                var bytes = new byte[stream.Size];
                reader.ReadBytes(bytes);
                var b = new BitmapImage();
                b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.DecodePixelWidth = 320; b.StreamSource = new MemoryStream(bytes); b.EndInit();
                b.Freeze();
                return b;
            }
        }
        catch (Exception) { return null; }   // no usable picture: the panel shows a note symbol
    }

    public async Task Send(int what)   // -1 previous, 0 play or pause, 1 next
    {
        var session = manager == null ? null : manager.GetCurrentSession();
        if (session == null) return;
        if (what < 0) await Wait(session.TrySkipPreviousAsync());
        else if (what > 0) await Wait(session.TrySkipNextAsync());
        else await Wait(session.TryTogglePlayPauseAsync());
        await Task.Delay(400);
        await Refresh();
    }
}
