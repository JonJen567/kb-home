using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Map = System.Collections.Generic.Dictionary<string, object>;

// Talks to the KB.Setup app on this computer. It decides which lights belong to the room.
class Lights
{
    public const string App = "http://127.0.0.1:7817";
    public static string[] Effects = { "static", "breathe", "candle", "cycle", "wave", "blend", "music", "screen" };
    bool effectsRead;
    readonly string file;
    readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
    Map before;   // the look to return to when matching is switched off
    public bool Match = true, Power = true, Online;
    public string Color = "", Effect = "static";
    public int Brightness = 100, Speed = 40;
    // Keyboard, mouse and so on: id, name, on. The Hue lamps that belong to the room count as one.
    public List<Tuple<string, string, bool>> Devices = new List<Tuple<string, string, bool>>();
    List<string> lamps = new List<string>();
    public event Action Changed = delegate { }, Appeared = delegate { };

    // KB.Setup is a program of its own. Without it nothing about lights is shown, and nothing asks for it.
    static string Place(Environment.SpecialFolder where, string name) { return Path.Combine(Environment.GetFolderPath(where), name); }
    static readonly string[] Places =
    {
        Place(Environment.SpecialFolder.Programs, "KB.Setup.lnk"), Place(Environment.SpecialFolder.LocalApplicationData, @"KB.Setup\KB.Setup.exe"),
        Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, @"..\KB.Setup.exe"))
    };
    static readonly string startup = Place(Environment.SpecialFolder.Startup, "KB.Setup.lnk");
    public static bool Pretend;   // for test pictures: as on a PC without it
    static bool Find() { return !Pretend && (Places.Any(File.Exists) || File.Exists(startup)); }
    public bool Installed = Find();

    public static void OpenApp()
    {
        string program = Places.FirstOrDefault(File.Exists);
        if (program == null && File.Exists(startup))
        {
            // That shortcut starts it without a window, so only the program it points to is of use.
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            program = (string)shell.CreateShortcut(startup).TargetPath;
        }
        if (program == null || !File.Exists(program)) throw new Exception("KB.Setup was not found");
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(program) { UseShellExecute = true });
    }

    public Lights(string folder)
    {
        file = Path.Combine(folder, "lights.json");
        if (!File.Exists(file)) return;
        var saved = (Map)json.DeserializeObject(File.ReadAllText(file));
        Match = (bool)saved["match"]; before = saved["before"] as Map;
    }

    void Save() { File.WriteAllText(file, json.Serialize(new Map { { "match", Match }, { "before", before } })); }

    // Reads the room's state, or changes it when a patch is given.
    async Task<Map> Call(Map patch)
    {
        using (var web = new WebClient { Proxy = null, Encoding = Encoding.UTF8 })
        {
            string reply;
            try
            {
                if (patch == null) reply = await web.DownloadStringTaskAsync(App + "/api/state");
                else
                {
                    web.Headers["Content-Type"] = "application/json";
                    web.Headers["Origin"] = App;
                    reply = await web.UploadStringTaskAsync(App + "/api/state", json.Serialize(patch));
                }
                Online = true;
            }
            catch (WebException e)
            {
                Online = e.Response != null;
                Changed();
                throw new Exception(Online ? "KB.Setup refused the change" : "KB.Setup is not running");
            }
            var all = (Map)json.DeserializeObject(reply);
            var state = (Map)all["state"];
            Power = (bool)state["power"]; Color = (string)state["color"]; Effect = (string)state["effect"];
            object palette;
            string first = Color;
            if ((Effect == "blend" || Effect == "music") && state.TryGetValue("palette", out palette) && ((object[])palette).Length > 0) first = (string)((object[])palette)[0];
            try { Ui.SetRoom((System.Windows.Media.Color)ColorConverter.ConvertFromString(first)); } catch (FormatException) { }
            Brightness = (int)state["brightness"]; Speed = (int)state["speed"];
            var own = (Map)state["devices"];
            Devices = ((object[])all["devices"]).Cast<Map>().Select(d => Tuple.Create((string)d["id"], (string)d["name"], IsOn(own, (string)d["id"]))).ToList();
            var hue = (Map)state["hue"];
            lamps = hue.Keys.Where(id => { object v; return ((Map)hue[id]).TryGetValue("included", out v) && (bool)v; }).ToList();
            if (lamps.Count > 0) Devices.Add(Tuple.Create("hue", "Hue lamps", lamps.Any(id => IsOn(hue, id))));
            Changed();
            return state;
        }
    }

    static bool IsOn(Map lights, string id)
    {
        object light, on;
        return !lights.TryGetValue(id, out light) || !((Map)light).TryGetValue("on", out on) || (bool)on;
    }

    // Gives KB.Setup the theme and accent there are here. Everything else about how it looks stays.
    string worn;
    public async Task Wear(bool always)
    {
        if (!Installed || !Look.On("together")) return;
        string theme = Look.Theme.Name, accent = Look.Text("accent"), now = theme + "|" + accent;
        if (now == worn && !always) return;
        worn = now;
        using (var web = new WebClient { Proxy = null, Encoding = Encoding.UTF8 })
        {
            try
            {
                var all = (Map)json.DeserializeObject(await web.DownloadStringTaskAsync(App + "/api/state"));
                object had;
                Map view = all.TryGetValue("view", out had) && had is Map ? (Map)had : new Map();
                view["theme"] = theme;
                if (accent == "Automatic") view.Remove("accent"); else view["accent"] = accent == "Room lights" ? "Lights" : accent;
                web.Headers["Content-Type"] = "application/json"; web.Headers["Origin"] = App;
                await web.UploadStringTaskAsync(App + "/api/view", json.Serialize(view));
            }
            catch (WebException) { worn = null; throw new Exception("KB.Setup is not running"); }
        }
    }

    static Map One(string key, object value) { return new Map { { key, value } }; }

    public async Task Refresh()
    {
        bool now = Find();
        if (now != Installed) { Installed = now; Online = false; Appeared(); Changed(); }
        if (!Installed) return;
        await Call(null);
        if (effectsRead) return;
        effectsRead = true;
        // The app's own list, so effects added there show up here.
        using (var web = new WebClient { Proxy = null })
        {
            var list = Regex.Match(await web.DownloadStringTaskAsync(App + "/color.js"), @"const EFFECTS = \[([^\]]+)\]");
            if (list.Success) Effects = Regex.Matches(list.Groups[1].Value, "'(\\w+)'").Cast<Match>().Select(m => m.Groups[1].Value).ToArray();
        }
    }
    public Task SetPower(bool on) { return Call(One("power", on)); }
    public Task SetBrightness(int percent) { return Call(One("brightness", Math.Max(1, Math.Min(100, percent)))); }
    public Task SetSpeed(int percent) { return Call(One("speed", Math.Max(1, Math.Min(100, percent)))); }
    public Task SetEffect(string name) { return Call(One("effect", name)); }

    public Task ToggleDevice(string id)
    {
        bool on = !Devices.First(d => d.Item1 == id).Item3;
        if (id != "hue") return Call(One("devices", One(id, One("on", on))));
        var patch = new Map();
        foreach (string lamp in lamps) patch[lamp] = One("on", on);
        return Call(One("hue", patch));
    }

    // A colour chosen by hand stops the lights from following the wallpaper.
    public async Task Pick(string hex)
    {
        Match = false; before = null;
        Save();
        await Call(new Map { { "color", hex }, { "effect", "static" } });
    }

    // Recolours the room and keeps its effect, so a music effect goes on in the new colours.
    public async Task Show(string[] colors)
    {
        if (!Match || !Installed) return;
        Map now = await Call(null);
        bool palette = now.ContainsKey("palette");
        var patch = One("color", colors[0]);
        if (palette) patch["palette"] = colors;
        if (before == null)
        {
            before = One("color", now["color"]);
            if (palette) before["palette"] = now["palette"];
            // These two run through every colour, so nothing would be seen of the wallpaper's.
            if (Effect == "cycle" || Effect == "wave") { before["effect"] = Effect; patch["effect"] = palette ? "blend" : "static"; }
            Save();
        }
        await Call(patch);
    }

    // Switching off puts back what was there before.
    public async Task SetMatch(bool on)
    {
        if (!on && before != null) { await Call(before); before = null; }
        Match = on;
        Save();
        Changed();
    }

    // Three strong colours from a picture, the most common first, made vivid enough for a lamp.
    public static string[] ColorsOf(BitmapSource picture)
    {
        if (picture == null) return null;
        double shrink = Math.Min(1, 96.0 / Math.Max(picture.PixelWidth, picture.PixelHeight));
        var small = new FormatConvertedBitmap(new TransformedBitmap(picture, new ScaleTransform(shrink, shrink)), PixelFormats.Bgra32, null, 0);
        int w = small.PixelWidth, h = small.PixelHeight;
        var px = new byte[w * h * 4];
        small.CopyPixels(px, w * 4, 0);
        var raw = new double[36];
        for (int i = 0; i < px.Length; i += 4)
        {
            double b = px[i] / 255.0, g = px[i + 1] / 255.0, r = px[i + 2] / 255.0;
            double max = Math.Max(r, Math.Max(g, b)), range = max - Math.Min(r, Math.Min(g, b));
            if (px[i + 3] < 128 || range < 0.06) continue;   // transparent or grey
            double hue = max == r ? (g - b) / range + 6 : max == g ? (b - r) / range + 2 : (r - g) / range + 4;
            raw[(int)(hue * 6) % 36] += range;
        }
        double[] weight = Enumerable.Range(0, 36).Select(i => raw[(i + 35) % 36] + raw[i] + raw[(i + 1) % 36]).ToArray();
        var order = Enumerable.Range(0, 36).OrderByDescending(i => weight[i]).ToList();
        double top = weight[order[0]];
        if (top < w * h * 0.002) return null;   // a grey picture has no colour to show
        var hues = new List<int>();
        foreach (int i in order)
            if (hues.Count < 3 && weight[i] > top * 0.12 && hues.All(o => Math.Min(Math.Abs(o - i), 36 - Math.Abs(o - i)) >= 4)) hues.Add(i);
        // A picture in one colour gets its neighbours, so that moving effects still move.
        for (int step = 3; hues.Count < 3; step = -step) hues.Add((hues[0] + step + 36) % 36);
        return hues.Select(Vivid).ToArray();
    }

    static string Vivid(int hue)
    {
        double at = (hue + 0.5) / 6;
        Func<double, int> part = delegate(double offset)
        {
            double k = (offset + at) % 6;
            return (int)Math.Round(255 * (1 - 0.88 * Math.Max(0, Math.Min(1, Math.Min(k, 4 - k)))));
        };
        return string.Format("#{0:x2}{1:x2}{2:x2}", part(5), part(3), part(1));
    }
}
