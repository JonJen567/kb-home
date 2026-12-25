using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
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

    public static string Value(string text, string key)
    {
        Match m = Regex.Match(text, "\"" + key + "\"\\s+\"(.*?)\"", RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value : "";
    }

    // The "steamapps" folders, one on each drive that Steam uses.
    public static List<string> Libraries()
    {
        string list = Path.Combine(Folder(), @"steamapps\libraryfolders.vdf");
        try { return File.Exists(list) ? LibrariesIn(File.ReadAllText(list)).Where(Directory.Exists).ToList() : new List<string>(); }
        catch (IOException) { return new List<string>(); }   // Steam is writing it
        catch (UnauthorizedAccessException) { return new List<string>(); }   // or it may not be read
    }

    // A folder with characters Windows does not allow comes from a damaged file. The others still count.
    public static IEnumerable<string> LibrariesIn(string text)
    {
        return Regex.Matches(text, "\"path\"\\s+\"(.*?)\"").Cast<Match>().Select(m => m.Groups[1].Value.Replace(@"\\", @"\")).Where(p => p.IndexOfAny(Path.GetInvalidPathChars()) < 0).Select(p => Path.Combine(p, "steamapps"));
    }

    // Steam writes seconds since 1970. Null for a time that cannot be.
    public static DateTime? Time(string seconds)
    {
        long s;
        return long.TryParse(seconds, out s) && s > 0 && s < 253402300800 - 86400 ? new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(s).ToLocalTime() : (DateTime?)null;
    }

    // Installed games, most recently played first.
    public static List<Item> Games()
    {
        var found = new List<Item>();
        Dictionary<string, int> minutes = Minutes(Folder());
        foreach (string apps in Libraries())
        {
            string[] files;
            try { files = Directory.GetFiles(apps, "appmanifest_*.acf"); } catch (Exception) { continue; }   // a drive that is away, or no rights
            foreach (string file in files)
            {
                try
                {
                    string t = File.ReadAllText(file, Encoding.UTF8), id = Value(t, "appid"), name = Value(t, "name");
                    int state;
                    int.TryParse(Value(t, "StateFlags"), out state);
                    // 4 = installed. The two ids are Steam's shared runtime files and Wallpaper Engine.
                    if (id == "" || !id.All(char.IsDigit) || (state & 4) == 0 || id == "228980" || id == "431960") continue;
                    var item = new Item { Label = name.StartsWith("appid_") ? "" : name, Folder = @"\common\" + Value(t, "installdir") + @"\", Timed = true };
                    item.Played = Time(Value(t, "LastPlayed")) ?? item.Played;
                    minutes.TryGetValue(id, out item.Minutes);
                    Dress(item, id);
                    item.Run = delegate { Ui.Start("steam://rungameid/" + id); };
                    found.Add(item);
                }
                catch (IOException) { }   // Steam is writing this file
                catch (UnauthorizedAccessException) { }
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
            catch (UnauthorizedAccessException) { }
        }
        return all;
    }

    // Gives a game the pictures Steam keeps of it.
    public static void Dress(Item game, string id)
    {
        string steam = Folder();
        game.CoverFile = CoverFile(steam, id);
        if (game.CoverFile != null) game.Later = () => Pictures.Load(game.CoverFile, 260);
        game.Cover = game.CoverFile != null || game.Cover;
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

// Whatever Windows says is playing: Spotify, a browser, and so on.
class Music
{
    GlobalSystemMediaTransportControlsSessionManager manager;
    public string Title = "", Artist = "";
    public bool Playing;
    public ImageSource Art;
    public event Action Changed = delegate { };
    string artFor;

    public const double Asking = 600;   // seconds, where Windows may ask the person first

    // The compiler that ships with Windows cannot await these Windows calls directly.
    // Windows sometimes never answers, as when the service behind it was restarted. Whoever waits gets an error then, and can ask again.
    public static Task<T> Wait<T>(IAsyncOperation<T> operation, double seconds = 20)
    {
        var done = new TaskCompletionSource<T>();
        var limit = new CancellationTokenSource(TimeSpan.FromSeconds(seconds));
        limit.Token.Register(delegate { done.TrySetException(new TimeoutException("Windows did not answer")); });
        operation.Completed = delegate(IAsyncOperation<T> op, AsyncStatus status)
        {
            // An error in here would be lost inside Windows, and whoever waits would wait for ever.
            try
            {
                if (status == AsyncStatus.Completed) done.TrySetResult(op.GetResults());
                else if (status == AsyncStatus.Error) done.TrySetException(op.ErrorCode);
                else done.TrySetCanceled();
            }
            catch (Exception e) { done.TrySetException(e); }
            limit.Dispose();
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

    public async Task Refresh() { try { await Read(); } catch (Exception) { manager = null; throw; } }   // asked for anew the next time

    async Task Reach() { if (manager == null) manager = await Wait(GlobalSystemMediaTransportControlsSessionManager.RequestAsync()); }

    async Task Read()
    {
        await Reach();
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
        await Reach();   // let go of after an error
        var session = manager.GetCurrentSession();
        if (session == null) return;
        if (what < 0) await Wait(session.TrySkipPreviousAsync());
        else if (what > 0) await Wait(session.TrySkipNextAsync());
        else await Wait(session.TryTogglePlayPauseAsync());
        await Task.Delay(400);
        await Refresh();
    }
}
