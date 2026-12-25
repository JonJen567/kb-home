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
    public static string App = "http://127.0.0.1:7817";   // the tests put their own here
    public static string[] Effects = { "static", "breathe", "candle", "cycle", "wave", "blend", "music", "screen" };
    bool effectsRead;
    readonly string file;
    readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
    Map before;   // the look to return to when matching is switched off
    public bool Match = true, Power = true, Online;
    public string Color = "", Effect = "static";
    public int Brightness = 100, Speed = 40;
    public int? Intensity;   // null while KB.Setup has none, as before 1.3.0
    // Keyboard, mouse and so on, and the Hue lamps that belong to the room: together as one light, and each by itself when there are more.
    public class Light { public string Name; public bool On; public int Brightness; public string Kind; public string[] Ids; public bool Single; public string[] Lit; }   // Lit: of several, the ones that are on
    public List<Light> Devices = new List<Light>();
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

    // On one of its pages, when that is asked for. Older versions do not know that word and open as usual.
    public static void OpenApp(string page = null)
    {
        string program = Places.FirstOrDefault(File.Exists), link = program ?? startup;
        if ((program == null || page != null) && link.EndsWith(".lnk") && File.Exists(link))
        {
            // The one for the start of Windows opens no window, and a shortcut takes no words along, so only the program it points to is of use.
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            program = (string)shell.CreateShortcut(link).TargetPath;
        }
        if (program == null || !File.Exists(program)) throw new Exception("KB.Setup was not found");
        Ui.Start(program, page == null ? "" : "--page=" + page);
    }

    public Lights(string folder)
    {
        file = Path.Combine(folder, "lights.json");
        Load();
    }

    bool unread;   // the file is there, but could not be read. Then it is tried again before anything is done that it decides
    void Load(int again = 5)
    {
        unread = false; Match = true;
        if (!File.Exists(file)) return;
        string text = Files.Own(file, again);
        if (text == null) { unread = true; Match = false; return; }
        try
        {
            var saved = (Map)json.DeserializeObject(text);
            before = saved["before"] as Map; Match = (bool)saved["match"];
        }
        catch (Exception) { before = null; Match = false; }   // damaged, as after a power cut
    }

    void Save() { if (!unread) Files.Write(file, json.Serialize(new Map { { "match", Match }, { "before", before } })); }

    // What KB.Setup says there, or what it says to something sent there. An error when no answer comes in time.
    async Task<string> Talk(string where, Map what = null)
    {
        using (var web = new WebClient { Proxy = null, Encoding = Encoding.UTF8 })
        {
            if (what == null) return await Web.Within(web, web.DownloadStringTaskAsync(App + where));
            web.Headers["Content-Type"] = "application/json"; web.Headers["Origin"] = App;
            return await Web.Within(web, web.UploadStringTaskAsync(App + where, json.Serialize(what)));
        }
    }

    // Reads the room's state, or changes it when a patch is given.
    async Task<Map> Call(Map patch)
    {
        string reply;
        try { reply = await Talk("/api/state", patch); Online = true; }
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
        object v;
        Intensity = state.TryGetValue("intensity", out v) && v is int ? (int)v : (int?)null;
        var lamps = all.TryGetValue("hue", out v) && v is Map && ((Map)v).TryGetValue("lights", out v) ? v as object[] : null;
        Devices = Read(((object[])all["devices"]).Cast<Map>(), own, (lamps ?? new object[0]).OfType<Map>(), (Map)state["hue"], Brightness);
        Changed();
        return state;
    }

    // The lights with what each of them has chosen for itself. One without a brightness of its own has the room's.
    public static List<Light> Read(IEnumerable<Map> devices, Map own, IEnumerable<Map> lamps, Map hue, int room)
    {
        Func<Map, string, int> bright = (lights, id) => { object light, b; return lights.TryGetValue(id, out light) && ((Map)light).TryGetValue("brightness", out b) && b is int ? (int)b : room; };
        var all = devices.Select(d => (string)d["id"]).Zip(devices.Select(d => (string)d["name"]), (id, name) => new Light { Name = name, On = IsOn(own, id), Brightness = bright(own, id), Kind = "devices", Ids = new[] { id } }).ToList();
        string[] used = hue.Keys.Where(id => { object v; return ((Map)hue[id]).TryGetValue("included", out v) && (bool)v; }).ToArray();
        if (used.Length == 0) return all;
        string[] lit = used.Where(id => IsOn(hue, id)).ToArray();
        all.Add(new Light { Name = "Hue lamps", On = lit.Length > 0, Brightness = (int)Math.Round((lit.Length > 0 ? lit : used).Average(id => bright(hue, id))), Kind = "hue", Ids = used, Lit = lit });
        if (used.Length > 1)
            foreach (Map lamp in lamps.Where(l => used.Contains(l["id"] as string)).OrderBy(l => l["name"] as string, StringComparer.CurrentCultureIgnoreCase))
                all.Add(new Light { Name = lamp["name"] as string ?? "Lamp", On = IsOn(hue, (string)lamp["id"]), Brightness = bright(hue, (string)lamp["id"]), Kind = "hue", Ids = new[] { (string)lamp["id"] }, Single = true });
        return all;
    }

    static bool IsOn(Map lights, string id)
    {
        object light, on;
        return !lights.TryGetValue(id, out light) || !((Map)light).TryGetValue("on", out on) || (bool)on;
    }

    // Gives KB.Setup the theme, accent, corners and text size there are here. Everything else about how it looks stays.
    public static void Dress(Map view)
    {
        string accent = Look.Text("accent"), corners = Look.Text("corners"), size = Look.Text("size");
        view["theme"] = Look.Theme.Name;
        if (accent == "Automatic") view.Remove("accent"); else view["accent"] = accent == "Room lights" ? "Lights" : accent;
        if (corners == "Round") view.Remove("corners"); else view["corners"] = corners.ToLowerInvariant();
        if (size == "Large") view["size"] = "large"; else if (size == "Extra large") view["size"] = "larger"; else view.Remove("size");   // there is no small one there
    }
    string worn;
    public async Task Wear(bool always)
    {
        if (!Installed || !Look.On("together")) return;
        string now = Look.Theme.Name + "|" + Look.Text("accent") + "|" + Look.Text("corners") + "|" + Look.Text("size");
        if (now == worn && !always) return;
        worn = now;
        try
        {
            var all = (Map)json.DeserializeObject(await Talk("/api/state"));
            object had;
            Map view = all.TryGetValue("view", out had) && had is Map ? (Map)had : new Map();
            Dress(view);
            await Talk("/api/view", view);
        }
        catch (WebException) { worn = null; throw new Exception("KB.Setup is not running"); }
    }

    static Map One(string key, object value) { return new Map { { key, value } }; }

    public async Task Refresh()
    {
        bool now = Find();
        if (now != Installed) { Installed = now; Online = false; Appeared(); Changed(); }
        if (!Installed) return;
        if (unread) Load(0);
        await Call(null);
        if (effectsRead) return;
        effectsRead = true;   // at once, so that the next look does not ask as well
        string known;
        try { known = await Talk("/color.js"); } catch (WebException e) { effectsRead = e.Response != null; throw; }   // no answer: asked again the next time
        // The app's own list, so effects added there show up here.
        var list = Regex.Match(known, @"const EFFECTS = \[([^\]]+)\]");
        if (list.Success) Effects = Regex.Matches(list.Groups[1].Value, "'(\\w+)'").Cast<Match>().Select(m => m.Groups[1].Value).ToArray();
    }
    public Task SetPower(bool on) { return Call(One("power", on)); }
    public Task SetBrightness(int percent) { return Call(One("brightness", Math.Max(1, Math.Min(100, percent)))); }
    public Task SetSpeed(int percent) { return Call(One("speed", Math.Max(1, Math.Min(100, percent)))); }
    public Task SetEffect(string name) { return Call(One("effect", name)); }

    // To dark and off within so many minutes; 0 takes it back.
    public Task FadeOut(int minutes) { return Talk("/api/fade", One("minutes", minutes)); }
    // A timer with so many seconds left, of so many when it began; 0 takes it back.
    public Task Count(int left, int whole) { return Talk("/api/timer", new Map { { "left", left }, { "whole", whole } }); }
    public Task SetIntensity(int percent) { return Call(One("intensity", Math.Max(1, Math.Min(100, percent)))); }

    static Map Each(Light light, Map change) { return Each(light.Kind, light.Ids, change); }
    static Map Each(string kind, string[] ids, Map change) { return One(kind, ids.ToDictionary(id => id, id => (object)change)); }
    public Task Toggle(Light light) { return Call(Each(light, One("on", !light.On))); }
    // The room's own brightness lets go of it, so that it follows the room again. Dimming one that is off lights it, but of several
    // only those change that are on, as long as there are any.
    public static Map Dimmed(Light light, int percent, int room)
    {
        percent = Math.Max(1, Math.Min(100, percent));
        return Each(light.Kind, light.Lit != null && light.Lit.Length > 0 ? light.Lit : light.Ids, new Map { { "on", true }, { "brightness", percent == room ? null : (object)percent } });
    }
    public Task Dim(Light light, int percent) { return Call(Dimmed(light, percent, Brightness)); }

    // A colour chosen by hand stops the lights from following the wallpaper.
    public async Task Pick(string hex)
    {
        if (unread) Load();
        Match = false; before = null;
        Save();
        await Call(new Map { { "color", hex }, { "effect", "static" } });
    }

    // Recolours the room and keeps its effect, so a music effect goes on in the new colours.
    public async Task Show(string[] colors)
    {
        if (unread) Load();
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
        if (unread) Load();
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
