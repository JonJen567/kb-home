using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Map = System.Collections.Generic.Dictionary<string, object>;
using Path = System.IO.Path;

class Theme
{
    public string Name;
    public Color Top, Bottom;   // a panel's colour from above to below
    public Color High, Low;     // what lies over the wallpaper on every screen, dark enough for white text
    public bool Light;
    public Color? Own;          // the accent that belongs to it, unless someone chose another
}

// How everything looks and where it stands. Only what differs from the standard is kept, in look.json.
static class Look
{
    static readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
    static string folder;
    static Map own = new Map();
    public static event Action Changed = delegate { };

    public static readonly Map Standard = new Map
    {
        { "theme", "Midnight" }, { "accent", "Automatic" }, { "cards", "Glass" }, { "corners", "Round" }, { "size", "Normal" }, { "clockStyle", "As in Windows" }, { "degrees", "As in Windows" }, { "tint", "Light" },
        { "greeting", true }, { "middle", "Games" }, { "place", "Bottom" }, { "align", "Left" }, { "tiles", "Medium" }, { "names", true }, { "allNames", true }, { "buttons", true }, { "music", true }, { "clock", "Corner" },
        { "sounds", "Off" }, { "volume", "Quiet" }, { "tabs", true }, { "strip", "Standard" }, { "screens", "Console" }, { "widgetsPage", "" }, { "night", "Off" }, { "nightFrom", "20" }, { "together", false }, { "sleepLights", false },
        { "font", Fonts.Usual }, { "clockFont", Fonts.Same }, { "clockSize", "Normal" }, { "bold", false }, { "layoutFonts", true }, { "row", true },
        // The bar, and the line at the top that goes with it
        { "barShow", "With the app menu" }, { "barPlace", "Bottom" }, { "barShape", "Floating" }, { "barSide", "Centre" }, { "barSize", "Normal" }, { "barFill", "Solid" }, { "barGroup", false }, { "barNames", false }, { "barDots", true }, { "barMark", "Dot" }, { "barGrow", false },
        { "barScroll", true }, { "barMiddle", true }, { "barHome", true }, { "barApps", true }, { "barMenu", true }, { "barQuick", true }, { "barTray", true }, { "barClock", true }, { "barDate", true }, { "barPanels", "KB.Home" }, { "barOthers", false }, { "topLine", false },
        // The app menu
        { "menuSize", "Normal" }, { "menuPlace", "Centre" }, { "menuView", "Tiles" }, { "menuIcons", "Normal" }, { "menuRecent", false }, { "menuHome", true }, { "menuFolders", true }, { "menuAll", true }, { "menuFiles", true }, { "menuWeb", "Google" },
        // The lights of KB.Setup
        { "timerLights", false }
    };

    static Theme Make(string name, string top, string bottom, bool light, string high, string low, string own = null)
    {
        return new Theme { Name = name, Top = Parse(top), Bottom = Parse(bottom), Light = light, High = Parse(high), Low = Parse(low), Own = own == null ? (Color?)null : Parse(own) };
    }
    public static Color Parse(string hex) { return (Color)ColorConverter.ConvertFromString(hex); }

    public static readonly Theme[] Themes =
    {
        Make("Midnight", "#191c25", "#0b0d12", false, "#00000000", "#00000000"), Make("Black", "#000000", "#000000", false, "#d8000000", "#f0000000"),
        Make("Graphite", "#2c2c2e", "#1c1c1e", false, "#b03a3a3e", "#c8141416"), Make("Ocean", "#0f2b46", "#07141f", false, "#b0084472", "#c8041424"),
        Make("Forest", "#16302a", "#091511", false, "#b0175040", "#c8051711"), Make("Plum", "#2e1b42", "#130b1d", false, "#b04a2470", "#c8150922"),
        Make("Ember", "#3a1c17", "#170a09", false, "#b0682a1e", "#c81c0906"),
        Make("Synthwave", "#3c1457", "#140a35", false, "#b07a1f6e", "#c8150833", "#ff5fc4"),
        Make("Neon", "#08303a", "#080c1e", false, "#b00a5566", "#c8060a1c", "#19e6ff"),
        Make("Aurora", "#10403f", "#1a1342", false, "#b0146052", "#c8150f38", "#5cf2b8"),
        Make("Sunset", "#54213a", "#231030", false, "#b08a3a3c", "#c81d0b2b", "#ffa45c"),
        Make("Galaxy", "#251f58", "#080620", false, "#b03d2f8c", "#c8060418", "#a99cff"),
        Make("Matrix", "#08200f", "#020804", false, "#b00c4a20", "#c8010602", "#3dff7a"),
        Make("Crimson", "#450f1b", "#16050a", false, "#b0861f31", "#c8180409", "#ff6b7a"),
        Make("Royal", "#172455", "#080c22", false, "#b0263c8c", "#c8060a1e", "#f3c75a"),
        Make("Arctic", "#2d3a4e", "#1b2230", false, "#b03f5b7c", "#c8141b28", "#8fd0ea"),
        Make("Coffee", "#3a2a20", "#19110c", false, "#b06b4a34", "#c8170e08", "#e6b98a"),
        Make("Onyx", "#26282d", "#111215", false, "#b0303a4c", "#c80c0f16", "#5c9dff"),
        Make("Lagoon", "#0d3b40", "#071c22", false, "#b00b5a5e", "#c8041a20", "#ff9a7b"),
        Make("Dusk", "#2f3557", "#2b1a2e", false, "#b04a4f80", "#c82a1526", "#ffc2b0"),
        Make("Storm", "#2b333b", "#14191e", false, "#b03b4750", "#c810151a", "#ffdf57"),
        Make("Venom", "#241338", "#0c0716", false, "#b03a1a5e", "#c80a0514", "#b4ff45"),
        Make("Pearl", "#f6f8fb", "#e6eaf1", true, "#b0506a8c", "#c81d2a40", "#2f74e0"),
        Make("Frost", "#fafafc", "#eceef3", true, "#b04a5f80", "#c81a2335"),
        Make("Sand", "#faf4ea", "#efe5d6", true, "#b06b563a", "#c8271d12"),
        Make("Sakura", "#fff2f6", "#fadfe8", true, "#b09a4a68", "#c83a1526", "#b82c62"),
        Make("Mint", "#f0fbf5", "#daf0e5", true, "#b03d7560", "#c812291f", "#0f7a52"),
        Make("Lavender", "#f7f3ff", "#e6dcfa", true, "#b06a55a0", "#c8221838", "#6a45c9"),
        Make("Peach", "#fff6f0", "#fde3d5", true, "#b0925a43", "#c8331a10", "#b0401a"),
        Make("Paper", "#fbfaf7", "#ecebe5", true, "#b055524a", "#c81f1e1a", "#a31f2d")
    };
    public static readonly string[] Accents = { "Automatic", "Room lights", "White", "Orange", "Yellow", "Green", "Cyan", "Blue", "Purple", "Pink", "Red" };
    static readonly string[] accentColors = { null, null, "#ffffff", "#ff9f0a", "#ffd60a", "#30d158", "#64d2ff", "#4098ff", "#bf7bff", "#ff5c8a", "#ff5a50" };

    // Ready-made ways to arrange all screens. Each is a set of the choices under it in the menu. What the other screens
    // show with each is in Widgets.Usual.
    static Map Parts(string screens, bool greeting, string middle, string place, string align, string tiles, bool names, bool buttons, bool music, string clock, string strip = "Standard", bool tabs = true, bool row = true)
    {
        return new Map { { "greeting", greeting }, { "middle", middle }, { "place", place }, { "align", align }, { "tiles", tiles }, { "names", names }, { "buttons", buttons }, { "music", music }, { "clock", clock }, { "tabs", tabs }, { "strip", strip }, { "screens", screens }, { "row", row } };
    }
    public static readonly Dictionary<string, Map> Layouts = new Dictionary<string, Map>
    {
        { "Console", Parts("Console", true, "Games", "Bottom", "Left", "Medium", true, true, true, "Corner") },
        { "Dashboard", Parts("Dashboard", true, "Widgets", "Bottom", "Left", "Medium", true, true, false, "Corner") },
        { "Gallery", Parts("Gallery", false, "Games", "Middle", "Left", "Small", false, true, false, "Corner") },
        { "Launcher", Parts("Launcher", true, "Nothing", "Middle", "Left", "Large", true, true, true, "Corner") },
        { "Minimal", Parts("Minimal", false, "Nothing", "Bottom", "Centre", "Small", false, false, false, "Centre") },
        { "Cinema", Parts("Cinema", false, "Games", "Middle", "Centre", "Small", false, false, false, "Hidden") },
        { "Couch", Parts("Couch", false, "Games", "Bottom", "Left", "Large", true, false, false, "Corner") },
        { "Dock", Parts("Dock", false, "Nothing", "Bottom", "Centre", "Medium", true, false, true, "Centre") },
        { "Cockpit", Parts("Cockpit", false, "Widgets", "Middle", "Centre", "Small", false, true, false, "Corner", "Cockpit") },
        { "Focus", Parts("Focus", true, "Widgets", "Middle", "Left", "Small", false, false, true, "Corner", "Focus") },
        { "Lounge", Parts("Lounge", false, "Widgets", "Bottom", "Centre", "Medium", true, false, false, "Corner", "Lounge") },
        { "Mirrored", Parts("Mirrored", true, "Games", "Bottom", "Right", "Medium", true, true, true, "Corner") },
        { "Corners", Parts("Corners", false, HomeWindow.Anywhere, "Bottom", "Centre", "Small", false, false, false, "Hidden", "Corners") },
        { "Column", Parts("Column", false, HomeWindow.Anywhere, "Bottom", "Left", "Small", true, false, false, "Corner", "Column") },
        { "Magazine", Parts("Magazine", false, HomeWindow.Anywhere, "Bottom", "Left", "Small", false, false, false, "Hidden", "Magazine") },
        { "Morning", Parts("Morning", true, HomeWindow.Anywhere, "Bottom", "Left", "Small", false, false, false, "Corner", "Morning") },
        { "Arcade", Parts("Arcade", false, "Games", "Middle", "Centre", "Large", false, true, false, "Corner") },
        { "Vinyl", Parts("Vinyl", false, "Widgets", "Middle", "Centre", "Medium", false, false, false, "Corner", "Vinyl") },
        { "Zen", Parts("Zen", false, "Nothing", "Bottom", "Centre", "Small", false, false, false, "Hidden", "Standard", false) },
        { "Clean", Parts("Clean", false, "Nothing", "Bottom", "Centre", "Small", false, false, false, "Hidden", "Standard", false, false) }
    };
    // The fonts that go with them, for the text and for the clock.
    static readonly Dictionary<string, string[]> fonts = new Dictionary<string, string[]>
    {
        { "Dashboard", new[] { "Space Grotesk", Fonts.Same } }, { "Gallery", new[] { "Outfit", Fonts.Same } }, { "Launcher", new[] { Fonts.Usual, "Sora" } }, { "Minimal", new[] { Fonts.Usual, "Outfit" } },
        { "Cinema", new[] { "Bahnschrift", Fonts.Same } }, { "Couch", new[] { "Lexend", Fonts.Same } }, { "Dock", new[] { Fonts.Usual, "Space Grotesk" } }, { "Cockpit", new[] { "Oxanium", Fonts.Same } },
        { "Focus", new[] { "Lexend", Fonts.Same } }, { "Lounge", new[] { Fonts.Usual, "Georgia" } }, { "Zen", new[] { "Outfit", Fonts.Same } },
        { "Corners", new[] { "Outfit", Fonts.Same } }, { "Column", new[] { "Lexend", Fonts.Same } }, { "Magazine", new[] { Fonts.Usual, "Georgia" } }, { "Morning", new[] { Fonts.Usual, "Outfit" } },
        { "Arcade", new[] { "Oxanium", Fonts.Same } }, { "Vinyl", new[] { "Space Grotesk", Fonts.Same } }
    };
    public static string[] FontsOf(string layout) { string[] f; return fonts.TryGetValue(layout, out f) ? f : new[] { Fonts.Usual, Fonts.Same }; }
    // Everything that choosing a layout changes. Someone who chose a font keeps it.
    public static Map Whole(string layout)
    {
        var all = new Map(Layouts[layout]);
        if (On("layoutFonts")) { string[] f = FontsOf(layout); all["font"] = f[0]; all["clockFont"] = f[1]; }
        return all;
    }

    // ---- Ready-made bars and app menus: each a set of the choices under it in the menu. When the bar shows, what scrolling
    // and a middle click do, and what is searched, are habits and not looks, so they stay as they are. ----

    static readonly string[] habits = { "barShow", "barScroll", "barMiddle", "barPanels", "barOthers", "menuFiles", "menuWeb" };
    static Map Part(string start, Map own)
    {
        var all = Standard.Where(p => p.Key.StartsWith(start) && !habits.Contains(p.Key) || start == "bar" && p.Key == "topLine").ToDictionary(p => p.Key, p => p.Value);
        foreach (var p in own) all[p.Key] = p.Value;
        return all;
    }
    public static readonly Dictionary<string, Map> Bars = new Dictionary<string, Map>
    {
        { "Standard", Part("bar", new Map()) },
        { "Dock", Part("bar", new Map { { "barFill", "Glass" }, { "barGroup", true }, { "barGrow", true }, { "barMenu", false }, { "barQuick", false }, { "barTray", false }, { "barClock", false }, { "barDate", false }, { "topLine", true } }) },
        { "Islands", Part("bar", new Map { { "barShape", "Islands" }, { "barFill", "Glass" }, { "barGroup", true }, { "barMark", "Frame" } }) },
        { "Taskbar", Part("bar", new Map { { "barShape", "Full width" }, { "barFill", "Glass" }, { "barGroup", true }, { "barMark", "Line" } }) },
        { "Classic", Part("bar", new Map { { "barShape", "Full width" }, { "barSide", "Left" }, { "barNames", true }, { "barMark", "Line" } }) },
        { "Top bar", Part("bar", new Map { { "barPlace", "Top" }, { "barShape", "Full width" }, { "barSize", "Small" }, { "barFill", "Glass" }, { "barGroup", true }, { "barDate", false } }) },
        { "Corner", Part("bar", new Map { { "barSide", "Left" }, { "barSize", "Small" }, { "barFill", "Tinted" }, { "barGroup", true }, { "barHome", false }, { "barQuick", false }, { "barTray", false }, { "barDate", false } }) },
        { "Bare", Part("bar", new Map { { "barFill", "Clear" }, { "barGroup", true }, { "barGrow", true }, { "barHome", false }, { "barMenu", false }, { "barQuick", false }, { "barTray", false }, { "barClock", false }, { "barDate", false } }) },
        { "Side bar", Part("bar", new Map { { "barPlace", "Left" }, { "barShape", "Full width" }, { "barFill", "Glass" }, { "barGroup", true }, { "barMark", "Line" } }) },
        { "Rail", Part("bar", new Map { { "barPlace", "Left" }, { "barShape", "Full width" }, { "barSide", "Left" }, { "barSize", "Small" }, { "barGroup", true }, { "barTray", false }, { "barDate", false } }) },
        { "Side dock", Part("bar", new Map { { "barPlace", "Right" }, { "barFill", "Glass" }, { "barGroup", true }, { "barGrow", true }, { "barMenu", false }, { "barQuick", false }, { "barTray", false }, { "barClock", false }, { "barDate", false } }) },
        { "Side islands", Part("bar", new Map { { "barPlace", "Left" }, { "barShape", "Islands" }, { "barFill", "Glass" }, { "barGroup", true }, { "barMark", "Frame" }, { "barDate", false } }) }
    };
    public static readonly Dictionary<string, Map> Menus = new Dictionary<string, Map>
    {
        { "Standard", Part("menu", new Map()) },
        { "Full screen", Part("menu", new Map { { "menuSize", "Full screen" }, { "menuIcons", "Large" } }) },
        { "Compact list", Part("menu", new Map { { "menuSize", "Compact" }, { "menuPlace", "Left" }, { "menuView", "List" }, { "menuIcons", "Small" }, { "menuRecent", true }, { "menuHome", false } }) },
        { "Side panel", Part("menu", new Map { { "menuSize", "Side" }, { "menuPlace", "Left" }, { "menuView", "List" }, { "menuFolders", false } }) },
        { "Shelf", Part("menu", new Map { { "menuSize", "Wide" }, { "menuIcons", "Large" }, { "menuFolders", false } }) },
        { "Cards", Part("menu", new Map { { "menuView", "Cards" } }) },
        { "Quick search", Part("menu", new Map { { "menuSize", "Small" }, { "menuView", "List" }, { "menuRecent", true }, { "menuHome", false }, { "menuFolders", false }, { "menuAll", false } }) },
        { "Right hand", Part("menu", new Map { { "menuSize", "Side" }, { "menuPlace", "Right" }, { "menuFolders", false } }) }
    };
    // Which of the ready-made ones is in use.
    public static string Chosen(Dictionary<string, Map> of)
    {
        foreach (var one in of) if (one.Value.All(p => Value(p.Key).Equals(p.Value))) return one.Key;
        return "My own";
    }

    // ---- Styles: a whole start, with theme, layout, bar and app menu together ----

    static Map Dressed(string theme, string layout, Map own)
    {
        var all = Standard.Where(p => (p.Key.StartsWith("bar") || p.Key.StartsWith("menu")) && (p.Key == "barShow" || !habits.Contains(p.Key)) || p.Key == "topLine" || p.Key == "corners" || p.Key == "cards" || p.Key == "size" || p.Key == "accent" || p.Key == "tint").ToDictionary(p => p.Key, p => p.Value);
        foreach (var p in Layouts[layout]) all[p.Key] = p.Value;
        all["theme"] = theme;
        if (layout == "Clean") all["tint"] = "Off";   // the wallpaper as it is
        foreach (var p in own) all[p.Key] = p.Value;
        return all;
    }
    // A ready-made bar and app menu, when the bar shows, and how round the corners are.
    static Map With(string bar, string menu, string show, string corners = "Round")
    {
        var all = new Map(Bars[bar]);
        foreach (var p in Menus[menu]) all[p.Key] = p.Value;
        all["barShow"] = show; all["corners"] = corners;
        return all;
    }
    public static readonly Dictionary<string, Map> Styles = new Dictionary<string, Map>
    {
        { "Console", Dressed("Midnight", "Console", new Map()) },
        { "Living room", Dressed("Ocean", "Couch", new Map { { "size", "Large" }, { "menuIcons", "Large" }, { "menuFolders", false } }) },
        { "Clean desktop", Dressed("Graphite", "Clean", new Map { { "barShow", "Always" }, { "barShape", "Full width" }, { "barFill", "Glass" }, { "barGroup", true }, { "menuRecent", true }, { "menuHome", false } }) },
        { "Pearl", Dressed("Pearl", "Clean", With("Dock", "Full screen", "Always")) },
        { "Onyx", Dressed("Onyx", "Clean", With("Dock", "Full screen", "Always")) },
        { "Classic", Dressed("Frost", "Clean", new Map { { "corners", "Square" }, { "barShow", "Always" }, { "barShape", "Full width" }, { "barSide", "Left" }, { "barNames", true }, { "menuSize", "Compact" }, { "menuPlace", "Left" }, { "menuView", "List" }, { "menuIcons", "Small" }, { "menuRecent", true }, { "menuHome", false } }) },
        { "Quiet", Dressed("Black", "Clean", new Map { { "barShow", "At the edge" }, { "barSize", "Small" }, { "barGroup", true }, { "menuSize", "Compact" }, { "menuView", "List" }, { "menuRecent", true }, { "menuHome", false } }) },
        { "Arcade", Dressed("Venom", "Arcade", With("Islands", "Cards", "With the app menu")) },
        { "Magazine", Dressed("Paper", "Magazine", With("Top bar", "Shelf", "Always", "Square")) },
        { "Studio", Dressed("Dusk", "Corners", With("Islands", "Side panel", "Always")) },
        { "Workday", Dressed("Storm", "Column", With("Taskbar", "Compact list", "Always", "Soft")) },
        { "Good morning", Dressed("Peach", "Morning", With("Corner", "Cards", "At the edge")) }
    };
    public static string Style { get { return Chosen(Styles); } }
    public static Map WholeStyle(string name)
    {
        var all = new Map(Styles[name]);
        foreach (var p in Whole((string)all["screens"])) all[p.Key] = p.Value;
        return all;
    }
    public static string FontOf(string style) { return FontsOf((string)Styles[style]["screens"])[0]; }

    public static void ChooseFont(string key, string name) { Set(new Map { { key, name }, { "layoutFonts", false } }); }

    // The sets of widgets for the home page: those in one block in the middle, and those made for the whole page.
    public static readonly string[] Strips = { "Standard", "Cockpit", "Focus", "Lounge", "Vinyl" }, Pages = { "Corners", "Column", "Magazine", "Morning" };

    static string File_ { get { return Path.Combine(folder, "look.json"); } }
    static string Saved { get { return Path.Combine(folder, "looks"); } }

    public static bool Broken;   // look.json was there but could not be read
    static bool keep;            // and it has not been kept yet

    public static void Load(string dir)
    {
        folder = dir; past.Clear();
        own = Read(File_);
        for (int tries = 0; own == null && File.Exists(File_) && tries < 5; tries++) { System.Threading.Thread.Sleep(100); own = Read(File_); }   // another program may hold it for a moment
        Broken = keep = own == null && File.Exists(File_);
        own = own ?? new Map();
        // The sounds used to be on when this empty file was there.
        string before = Path.Combine(folder, "sounds-on");
        if (File.Exists(before)) { File.Delete(before); if (!own.ContainsKey("sounds")) { own["sounds"] = "Soft"; Write(); } }
        Ui.Apply();
    }

    // Null when there is none or it cannot be read: then the standard look is used.
    static Map Read(string file)
    {
        try { return File.Exists(file) ? json.DeserializeObject(Files.Text(file)) as Map : null; }
        catch (Exception) { return null; }
    }

    // What has been done to the widgets, for whoever draws them.
    public static string Boards { get { return json.Serialize(own.Where(p => p.Key.StartsWith("board.")).ToDictionary(p => p.Key, p => p.Value)); } }

    static object Value(string key)
    {
        object v, usual;
        Standard.TryGetValue(key, out usual);
        // A value of another kind than expected, from a file edited by hand, counts as not there.
        return own.TryGetValue(key, out v) && v != null && (usual == null || v.GetType() == usual.GetType()) ? v : usual;
    }
    public static string Text(string key) { return (string)Value(key); }
    public static bool On(string key) { return (bool)Value(key); }
    public static object[] List(string key) { object v; return own.TryGetValue(key, out v) ? v as object[] : null; }

    public static void Set(string key, object value) { Set(new Map { { key, value } }); }
    public static void Set(Map values)
    {
        var before = new Map(own);
        foreach (var v in values)
        {
            object usual;
            if (v.Value == null || Standard.TryGetValue(v.Key, out usual) && v.Value.Equals(usual)) own.Remove(v.Key); else own[v.Key] = v.Value;
        }
        if (before.Count != own.Count || own.Any(p => { object v; return !before.TryGetValue(p.Key, out v) || !Equals(p.Value, v); })) Remember(before);
        Write();
        Ui.Apply();
        Changed();
    }

    // ---- The way back ----

    static readonly List<Map> past = new List<Map>();
    static void Remember(Map before) { past.Add(before); if (past.Count > 40) past.RemoveAt(0); }
    public static bool CanUndo { get { return past.Count > 0; } }
    public static void Undo()
    {
        if (past.Count == 0) return;
        Map then = past[past.Count - 1];
        past.RemoveAt(past.Count - 1);
        Return(then);
    }
    // Another look in place of this one. What the widgets hold, such as notes, stays.
    static void Return(Map next)
    {
        object mine;
        next.Remove("private");
        if (own.TryGetValue("private", out mine)) next["private"] = mine;
        own = next;
        Write();
        Ui.Apply();
        Changed();
    }

    // A theme and a layout by chance, never the ones there are now.
    public static void Surprise(Random chance)
    {
        string theme = Text("theme"), layout = Layout;
        string[] themes = Themes.Select(t => t.Name).Where(n => n != theme).ToArray(), layouts = Layouts.Keys.Where(n => n != layout && n != "Zen" && n != "Clean").ToArray(), corners = { "Round", "Round", "Soft", "Square" };
        Map next = Whole(layouts[chance.Next(layouts.Length)]);
        next["theme"] = themes[chance.Next(themes.Length)]; next["accent"] = "Automatic"; next["corners"] = corners[chance.Next(corners.Length)];
        Set(next);
    }

    public static string Layout { get { return Chosen(Layouts); } }

    public static Func<DateTime> Now = () => DateTime.Now;
    public static bool Night { get { int from; return Text("night") != "Off" && int.TryParse(Text("nightFrom"), out from) && (Now().Hour >= from || Now().Hour < 7); } }
    static bool wasNight;
    // Looked at every minute: the evening has come, or the morning.
    public static void Clock() { if (Night == wasNight) return; Ui.Apply(); Changed(); }
    public static Theme Theme { get { wasNight = Night; string name = wasNight ? Text("night") : Text("theme"); return Themes.FirstOrDefault(t => t.Name == name) ?? Themes[0]; } }
    // Null: the colour of the room's lights. Automatic is the theme's own colour, or the lights' when it has none.
    public static Color? Accent { get { if (Text("accent") == "Automatic") return Theme.Own; int i = Math.Max(0, Array.IndexOf(Accents, Text("accent"))); return accentColors[i] == null ? (Color?)null : Parse(accentColors[i]); } }
    public static double Corner { get { string c = Text("corners"); return c == "Square" ? 0.12 : c == "Soft" ? 0.55 : 1; } }
    public static double Size { get { string s = Text("size"); return s == "Small" ? 0.88 : s == "Large" ? 1.14 : s == "Extra large" ? 1.3 : 1; } }

    // ---- The time, in the way of the person's own Windows unless chosen otherwise ----

    public static string Time(DateTime t) { string how = Text("clockStyle"); return t.ToString(how == "24 hours" ? "HH:mm" : how == "12 hours" ? "h:mm tt" : "t", how == "12 hours" ? System.Globalization.CultureInfo.InvariantCulture : null); }
    public static string ShortDate(DateTime t) { return t.ToString("ddd") + " " + t.ToString(System.Globalization.CultureInfo.CurrentCulture.DateTimeFormat.MonthDayPattern.Replace("MMMM", "MMM")); }
    public static string Date(DateTime t) { return t.ToString("dddd") + " " + t.ToString("M"); }

    // ---- Looks someone has saved, or got from a friend ----

    public static List<string> SavedNames()
    {
        return Directory.Exists(Saved) ? Directory.GetFiles(Saved, "*.json").Select(Path.GetFileNameWithoutExtension).OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase).ToList() : new List<string>();
    }

    public static string SaveAs()
    {
        Directory.CreateDirectory(Saved);
        int i = 1;
        while (File.Exists(Path.Combine(Saved, "Look " + i + ".json"))) i++;
        // What the widgets hold, such as notes or a place for the weather, is personal and stays out of a look that may be given away.
        var copy = own.Where(p => p.Key != "private").ToDictionary(p => p.Key, p => p.Value);
        File.WriteAllText(Path.Combine(Saved, "Look " + i + ".json"), json.Serialize(copy), new UTF8Encoding(false));
        return "Look " + i;
    }

    public static void Use(string name)
    {
        Map next = name == null ? new Map() : Read(Path.Combine(Saved, name + ".json"));
        if (next == null) throw new Exception(name + " cannot be read");
        Remember(new Map(own));
        Return(next);
    }
    // For a copy of everything: all that is chosen here, with what the widgets hold, and the saved looks by their names.
    public static Map Everything { get { return new Map(own); } }
    public static Map Read(string name, bool saved) { return Read(Path.Combine(Saved, name + ".json")); }
    public static void PutBack(Map next) { Remember(new Map(own)); if (next.ContainsKey("private")) own["private"] = next["private"]; Return(next); }
    // False when it cannot be kept under that name. One that is there already stays as it is.
    public static bool Keep(string name, Map look)
    {
        if (name.Trim() == "" || name.Length > 100 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.EndsWith(".")) return false;
        string file = Path.Combine(SavedFolder(), name + ".json");
        if (!File.Exists(file)) File.WriteAllText(file, json.Serialize(look.Where(p => p.Key != "private").ToDictionary(p => p.Key, p => p.Value)), new UTF8Encoding(false));
        return true;
    }
    public static void Forget(string name) { File.Delete(Path.Combine(Saved, name + ".json")); }
    public static string SavedFolder() { Directory.CreateDirectory(Saved); return Saved; }

    // What a widget has been told, by widget kind: a place, a note, a folder with pictures.
    public static string Private(string key)
    {
        object all, v;
        return own.TryGetValue("private", out all) && all is Map && ((Map)all).TryGetValue(key, out v) ? v as string ?? "" : "";
    }
    public static void SetPrivate(string key, string value)
    {
        object all;
        var map = own.TryGetValue("private", out all) && all is Map ? (Map)all : new Map();
        map[key] = value;
        own["private"] = map;
        Write();
    }

    // What could not be read is kept beside the new file, as there may be notes in it.
    static void Write() { Files.Write(File_, json.Serialize(own), keep ? File_ + ".bad" : null); keep = false; }
}

static class Ui
{
    public static readonly FontFamily Icons = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
    public static bool Still;   // for test pictures: nothing moves

    // A picture that fills its frame, scaled with care.
    public static ImageBrush Picture(ImageSource image)
    {
        var brush = new ImageBrush(image) { Stretch = Stretch.UniformToFill };
        RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.HighQuality);
        return brush;
    }

    // A very small picture, spread out softly.
    public static ImageBrush Spread(ImageSource tiny)
    {
        var brush = new ImageBrush(tiny) { Stretch = Stretch.Fill };
        RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.HighQuality);
        return brush;
    }

    // Opens a program, file, folder or link the way Explorer would. Shared by every window, so they all open things alike.
    public static void Start(string target, string with = "") { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Tool(target), with) { UseShellExecute = true, WorkingDirectory = Home(target) }); }
    // One of Windows' own programs by its full path: a bare name is also looked for in other folders, where anyone may have put
    // something of that name. One that is not there, as Notepad can be, keeps its bare name.
    public static string Tool(string name)
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(name, @"^[\w.-]+\.exe$")) return name;
        foreach (string folder in new[] { Environment.SystemDirectory, Environment.GetFolderPath(Environment.SpecialFolder.Windows) })
            if (System.IO.File.Exists(System.IO.Path.Combine(folder, name))) return System.IO.Path.Combine(folder, name);
        return name;
    }
    // Through Windows' own program for it, which comes back at once. Asked directly, this program would wait for a folder on a PC that is off.
    public static void OpenFolder(string folder) { Explorer(Quoted(folder)); }
    // Opens the folder it lies in, with the file chosen.
    public static void ShowInFolder(string path) { Explorer("/select," + Quoted(path)); }
    static void Explorer(string what) { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Tool("explorer.exe"), what) { UseShellExecute = false }); }
    // A whole drive keeps its last \, which before a " would mean something else.
    public static string Quoted(string folder) { string plain = folder.TrimEnd('\\'); return plain.EndsWith(":") ? plain + "\\" : "\"" + plain + "\""; }
    // A program is started from its own folder, as many games look for their files there. Anything else has none.
    public static string Home(string target)
    {
        try { return target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && System.IO.Path.IsPathRooted(target) && System.IO.File.Exists(target) ? System.IO.Path.GetDirectoryName(target) : ""; }
        catch (ArgumentException) { return ""; }
    }

    // Something pressed shows it at once: it shrinks a little while the button is down, and acts when let go.
    // Only on things that have no other movement of their own. See Design/Motion in the notes.
    public static void Press(UIElement e)
    {
        if (e.RenderTransform != null && e.RenderTransform != Transform.Identity && !(e.RenderTransform is ScaleTransform)) return;
        var s = e.RenderTransform as ScaleTransform;
        if (s == null || s.IsFrozen) { s = new ScaleTransform(1, 1); e.RenderTransform = s; }
        e.RenderTransformOrigin = new Point(0.5, 0.5);
        Action<double> to = v =>
        {
            bool move = !Still && SystemParameters.ClientAreaAnimation;
            foreach (DependencyProperty p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty })
                if (move) s.BeginAnimation(p, new DoubleAnimation(v, TimeSpan.FromMilliseconds(100)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
                else { s.BeginAnimation(p, null); s.SetValue(p, v); }
        };
        e.PreviewMouseLeftButtonDown += delegate { to(0.97); };
        e.PreviewMouseLeftButtonUp += delegate { to(1); };
        e.MouseLeave += delegate { to(1); };
    }

    public static void To(IAnimatable target, DependencyProperty prop, double value, bool animate)
    {
        if (!animate) { target.BeginAnimation(prop, null); ((DependencyObject)target).SetValue(prop, value); return; }
        target.BeginAnimation(prop, new DoubleAnimation(value, TimeSpan.FromMilliseconds(220)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }

    // A list that goes on fades out at that edge, so that nobody takes its last row for the end.
    public static void Fade(FrameworkElement around, double wide = FadeHigh)
    {
        string now = "";
        around.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((s, e) =>
        {
            var list = e.OriginalSource as ScrollViewer;   // of a text field it is the one inside
            if (list == null || around is ScrollViewer && list != around) return;
            double high = list.ViewportHeight;
            if (high <= 0) return;
            bool above = list.VerticalOffset > 1, below = list.VerticalOffset < list.ScrollableHeight - 1;
            string next = above + "," + below + "," + high;
            if (next == now) return;
            now = next;
            if (!above && !below) { list.OpacityMask = null; return; }
            double soft = Math.Min(0.4, wide / high);
            var mask = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            mask.GradientStops.Add(new GradientStop(above ? Colors.Transparent : Colors.Black, 0)); mask.GradientStops.Add(new GradientStop(Colors.Black, soft));
            mask.GradientStops.Add(new GradientStop(Colors.Black, 1 - soft)); mask.GradientStops.Add(new GradientStop(below ? Colors.Transparent : Colors.Black, 1));
            mask.Freeze();
            list.OpacityMask = mask;
        }));
    }
    const double FadeHigh = 40;
    // Scrolls so far that it stands clear of that edge. For the arrows only: under the mouse the list would run away.
    public static void Seen(FrameworkElement e) { e.BringIntoView(new Rect(0, -FadeHigh, e.ActualWidth, e.ActualHeight + 2 * FadeHigh)); }

    // A window's content comes up from just below, so it is clear that something opened.
    public static void Arrive(FrameworkElement e)
    {
        if (Still || !SystemParameters.ClientAreaAnimation) return;
        var move = new TranslateTransform();
        e.RenderTransform = move;
        e.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140)));
        move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(16, 0, TimeSpan.FromMilliseconds(220)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }

    // Shows a menu. It stays out of sight until it is drawn and in its place: Windows would otherwise show the picture it
    // had the last time for a moment, and a window that sizes itself would be seen moving.
    public static void Appear(Window w)
    {
        var e = (FrameworkElement)w.Content;
        if (Still) { w.Show(); return; }
        IntPtr h = new System.Windows.Interop.WindowInteropHelper(w).EnsureHandle();
        bool fade = SystemParameters.ClientAreaAnimation;
        Cloak(h, true);
        e.BeginAnimation(UIElement.OpacityProperty, null); e.Opacity = fade ? 0 : 1;
        w.Show();
        int drawn = 0;
        EventHandler next = null;
        next = delegate
        {
            if (++drawn < 3) return;
            CompositionTarget.Rendering -= next;
            Cloak(h, false);
            if (fade) e.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(110)));
        };
        CompositionTarget.Rendering += next;
    }
    static void Cloak(IntPtr h, bool on) { int v = on ? 1 : 0; Native.DwmSetWindowAttribute(h, 13, ref v, 4); }

    // ---- Always the same, for what stands on a picture or the wallpaper ----

    static readonly SolidColorBrush[] whites = new SolidColorBrush[256];
    public static SolidColorBrush White(byte alpha) { return whites[alpha] ?? (whites[alpha] = Solid(Color.FromArgb(alpha, 255, 255, 255))); }
    public static SolidColorBrush Solid(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
    public static readonly Brush Dark = Solid(Color.FromRgb(11, 13, 18));

    static Brush Fade(Color top, Color bottom) { var b = new LinearGradientBrush(top, bottom, 90); b.Freeze(); return b; }
    // Behind an app's icon: the icon's own colour, dimmed.
    public static Brush Tile(Color c) { return Fade(Color.FromArgb(235, (byte)(18 + c.R * 0.42), (byte)(20 + c.G * 0.42), (byte)(27 + c.B * 0.42)), Color.FromArgb(235, (byte)(12 + c.R * 0.1), (byte)(13 + c.G * 0.1), (byte)(19 + c.B * 0.1))); }

    // ---- The theme. These brushes are shared and change colour in place, so a new theme shows everywhere at once. ----

    public static readonly LinearGradientBrush Panel = new LinearGradientBrush(Colors.Black, Colors.Black, 90), Card = new LinearGradientBrush(Colors.Black, Colors.Black, 90), Wash = new LinearGradientBrush(Colors.Transparent, Colors.Transparent, 90), Bar = new LinearGradientBrush(Colors.Black, Colors.Black, 90);
    public static readonly SolidColorBrush Fore = new SolidColorBrush(), Ink = new SolidColorBrush(), Soft = new SolidColorBrush(), Edge = new SolidColorBrush(), Groove = new SolidColorBrush(), Accent = new SolidColorBrush(Colors.White), OnAccent = new SolidColorBrush();
    static readonly SolidColorBrush[] fills = new SolidColorBrush[256];
    public static Color Room = Colors.White;   // the accent: the lights' colour or a chosen one, made easy to see on the theme
    static Color lamps = Colors.White;
    public static Color Lamps { get { return lamps; } }

    // The text's own colour, thin: for buttons, tracks and lines on a panel.
    public static SolidColorBrush Fill(byte alpha)
    {
        return fills[alpha] ?? (fills[alpha] = new SolidColorBrush(Faded(Fore.Color, alpha)));
    }
    // For what is about to go wrong, as on KB.Setup's pages. Light on dark themes and dark on light ones, so that it can be read on both.
    public static Color Alarm { get { return Light(Fore.Color) > 0.4 ? Color.FromRgb(255, 138, 128) : Color.FromRgb(179, 38, 30); } }
    static Color Faded(Color c, byte alpha) { return Color.FromArgb(alpha, c.R, c.G, c.B); }
    static Color Lift(Color c, int by, byte alpha) { return Color.FromArgb(alpha, (byte)Math.Min(255, c.R + by), (byte)Math.Min(255, c.G + by), (byte)Math.Min(255, c.B + by)); }
    static void Pour(LinearGradientBrush b, Color top, Color bottom) { b.GradientStops[0].Color = top; b.GradientStops[1].Color = bottom; }
    static double Light(Color x) { return 0.2126 * Math.Pow(x.R / 255.0, 2.2) + 0.7152 * Math.Pow(x.G / 255.0, 2.2) + 0.0722 * Math.Pow(x.B / 255.0, 2.2); }
    public const double Tint = 0.12;   // how much of the accent there is in a tinted bar
    public static Color Mix(Color a, Color b, double k) { return Color.FromRgb((byte)(a.R + (b.R - a.R) * k), (byte)(a.G + (b.G - a.G) * k), (byte)(a.B + (b.B - a.B) * k)); }

    // Windows' own switches: "Transparency effects" off makes every panel solid, and a contrast theme
    // gives its own colours to everything. Both are followed when they change, too.
    static bool listening;
    public static bool SeeThrough
    {
        get
        {
            try
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                    return !(k != null && k.GetValue("EnableTransparency") is int && (int)k.GetValue("EnableTransparency") == 0);
            }
            catch (Exception) { return true; }
        }
    }

    public static void Apply()
    {
        Fonts.Apply();
        if (!listening && Application.Current != null)
        {
            listening = true;
            Microsoft.Win32.SystemEvents.UserPreferenceChanged += delegate { var a = Application.Current; if (a != null) a.Dispatcher.BeginInvoke(new Action(Apply)); };
        }
        Theme t = Look.Theme;
        string cards = Look.Text("cards");
        bool clear = SeeThrough && !SystemParameters.HighContrast;
        byte thin = (byte)(cards == "Solid" || !clear ? 255 : cards == "Clear" ? 105 : t.Light ? 214 : 182);
        Pour(Panel, Lift(t.Top, 0, 250), Lift(t.Bottom, 0, 250));
        Pour(Card, Lift(t.Top, t.Light ? 0 : 5, thin), Lift(t.Bottom, t.Light ? 0 : 4, (byte)Math.Min(255, thin + 10)));
        string fill = Look.Text("barFill");
        byte solid = (byte)(!clear ? 255 : fill == "Glass" ? (t.Light ? 222 : 200) : fill == "Clear" ? (t.Light ? 170 : 130) : 250);
        string tint = Look.Text("tint");
        double much = tint == "Off" ? 0 : tint == "Strong" ? 0.8 : 0.34;   // light: the wallpaper stays what you see first
        Pour(Wash, Faded(t.High, (byte)(t.High.A * much)), Faded(t.Low, (byte)(t.Low.A * much)));
        Fore.Color = t.Light ? Color.FromRgb(22, 24, 30) : Colors.White;
        Ink.Color = t.Light ? Colors.White : Color.FromRgb(11, 13, 18);
        Soft.Color = t.Light ? Color.FromRgb(84, 89, 102) : Color.FromRgb(184, 191, 206);
        Edge.Color = Faded(Fore.Color, 28);
        Groove.Color = t.Light ? Color.FromArgb(30, 0, 0, 0) : Color.FromArgb(120, 0, 0, 0);
        for (int i = 0; i < 256; i++) if (fills[i] != null) fills[i].Color = Faded(Fore.Color, (byte)i);

        Color was = Look.Accent ?? lamps, c = was, goal = t.Light ? Colors.Black : Colors.White;
        for (double k = 0.1; (t.Light ? Light(c) > 0.165 : Light(c) < 0.28) && k <= 1; k += 0.05) c = Mix(was, goal, k);
        if (fill == "Tinted") Pour(Bar, Lift(Mix(t.Top, c, Tint), 0, 250), Lift(Mix(t.Bottom, c, Tint), 0, 250)); else Pour(Bar, Lift(t.Top, 0, solid), Lift(t.Bottom, 0, solid));
        Room = c; Accent.Color = c; OnAccent.Color = Light(c) > 0.18 ? Color.FromRgb(11, 13, 18) : Colors.White;
        if (SystemParameters.HighContrast)
        {
            // The contrast theme's own colours, and nothing see-through.
            Color back = SystemColors.WindowColor, text = SystemColors.WindowTextColor;
            Pour(Panel, back, back); Pour(Card, back, back); Pour(Bar, back, back); Pour(Wash, Colors.Transparent, Colors.Transparent);
            Fore.Color = text; Soft.Color = text; Edge.Color = text; Ink.Color = back;
            for (int i = 0; i < 256; i++) if (fills[i] != null) fills[i].Color = i < 100 ? back : text;
            Accent.Color = SystemColors.HighlightColor; OnAccent.Color = SystemColors.HighlightTextColor;
        }

        for (int i = rounded.Count - 1; i >= 0; i--)
        {
            var b = rounded[i].Item1.Target as Border;
            if (b == null) rounded.RemoveAt(i); else b.CornerRadius = new CornerRadius(rounded[i].Item2 * Look.Corner);
        }
    }

    public static void SetRoom(Color c) { if (c == lamps) return; lamps = c; if (Look.Accent == null) Apply(); }

    // Rounds a corner as much as the chosen look says, also when that is changed later.
    static readonly List<Tuple<WeakReference, double>> rounded = new List<Tuple<WeakReference, double>>();
    public static Border Round(Border b, double radius)
    {
        b.CornerRadius = new CornerRadius(radius * Look.Corner);
        if (rounded.Count > 400) rounded.RemoveAll(r => !r.Item1.IsAlive);
        rounded.Add(Tuple.Create(new WeakReference(b), radius));
        return b;
    }

    // Takes something out of where it stands, so that it can be put somewhere else.
    public static void Free(FrameworkElement part)
    {
        var row = part.Parent as Panel; var one = part.Parent as Decorator;
        if (row != null) row.Children.Remove(part); else if (one != null) one.Child = null;
    }

    // A window without Windows' frame, that places itself, lies on top and is not on a taskbar.
    public static void Own(Window w)
    {
        w.WindowStyle = WindowStyle.None; w.AllowsTransparency = true; w.Background = Brushes.Transparent; w.ResizeMode = ResizeMode.NoResize;
        w.ShowInTaskbar = false; w.Topmost = true; w.WindowStartupLocation = WindowStartupLocation.Manual; w.UseLayoutRounding = true;
        Fonts.Wear(w); w.Foreground = Fore;
    }

    // Alt+F4 ends a window for good. One that is only ever hidden, and shown again, does this instead.
    public static void KeepOpen(Window w, Action instead)
    {
        w.SourceInitialized += delegate
        {
            HwndSource.FromHwnd(new WindowInteropHelper(w).Handle).AddHook(delegate(IntPtr hwnd, int msg, IntPtr what, IntPtr l, ref bool handled)
            {
                if (Closing(msg, what)) { handled = true; instead(); }
                return IntPtr.Zero;
            });
        };
    }
    public static bool Closing(int msg, IntPtr what) { return msg == 0x0112 && (what.ToInt64() & 0xFFF0) == 0xF060; }   // WM_SYSCOMMAND, SC_CLOSE

    // Makes a window as large as the chosen text size asks for, but never larger than the screen.
    public static void Fit(Window w, double width, double height)
    {
        double k = Math.Min(Look.Size, Math.Min(SystemParameters.PrimaryScreenWidth / (width + 40), SystemParameters.PrimaryScreenHeight / (height + 40)));
        ((FrameworkElement)w.Content).LayoutTransform = k == 1 ? Transform.Identity : new ScaleTransform(k, k);
        w.Width = width * k; w.Height = height * k;
    }

    public static TextBlock Text(string text, double size, Brush colour)
    {
        var t = new TextBlock { Text = text, FontSize = size, TextTrimming = TextTrimming.CharacterEllipsis };
        if (colour != null) t.Foreground = colour;
        return t;
    }
    public static TextBlock Bold(string text, double size) { TextBlock t = Text(text, size, null); t.FontWeight = FontWeights.SemiBold; return t; }
    public static TextBlock Glyph(string sign, double size) { return new TextBlock { Text = sign, FontFamily = Icons, FontSize = size, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }; }
}
