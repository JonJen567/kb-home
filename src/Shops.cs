using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Media.Imaging;
using System.Xml;
using Microsoft.Win32;
using Map = System.Collections.Generic.Dictionary<string, object>;

// Installed games from other shops than Steam: Epic, GOG, EA, Ubisoft, Battle.net, Riot and Xbox.
// Everything is read from what those shops have left on this PC. Nothing is asked for on the internet.
static class Shops
{
    class Entry { public string Key, Name, Publisher, Folder, Icon, Remove; }

    static List<Entry> Programs()
    {
        var list = new List<Entry>();
        const string path = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
        foreach (var where in new[] { Tuple.Create(RegistryHive.LocalMachine, RegistryView.Registry64), Tuple.Create(RegistryHive.LocalMachine, RegistryView.Registry32), Tuple.Create(RegistryHive.CurrentUser, RegistryView.Registry64) })
            using (RegistryKey root = RegistryKey.OpenBaseKey(where.Item1, where.Item2))
            using (RegistryKey all = root.OpenSubKey(path))
            {
                if (all == null) continue;
                foreach (string name in all.GetSubKeyNames())
                    try
                    {
                        using (RegistryKey one = all.OpenSubKey(name))
                        {
                            if (one == null) continue;
                            Func<string, string> text = key => (one.GetValue(key) as string ?? "").Trim();
                            if (text("DisplayName") == "") continue;
                            list.Add(new Entry { Key = name, Name = text("DisplayName"), Publisher = text("Publisher"), Folder = text("InstallLocation").Trim('"').Replace('/', '\\'), Icon = IconOf(text("DisplayIcon")), Remove = text("UninstallString") });
                        }
                    }
                    catch (Exception) { }   // one program that may not be read must not take the others away
            }
        return list;
    }

    // "C:\Game\game.exe",0 becomes the file.
    public static string IconOf(string text) { return Regex.Replace(text, @",-?\d+$", "").Trim('"', ' ').Replace('/', '\\'); }

    static Item Make(string name, string folder, string icon, string open, string arguments)
    {
        var item = new Item { Label = Regex.Replace(name, "[™®©]", "").Trim(), Folder = string.IsNullOrEmpty(folder) ? null : folder.Replace('/', '\\').TrimEnd('\\') + @"\" };
        if (!string.IsNullOrEmpty(icon) && File.Exists(icon)) item.Program = icon;
        item.Run = delegate
        {
            var start = new ProcessStartInfo(open) { UseShellExecute = true };
            if (arguments != null) start.Arguments = arguments;
            if (File.Exists(open)) start.WorkingDirectory = Path.GetDirectoryName(open);
            Process.Start(start);
        };
        return item;
    }

    public static List<Item> Games()
    {
        var found = new List<Item>();
        List<Entry> programs = Programs();
        // One shop whose files look different than expected must not hide the games of the others.
        foreach (Func<List<Entry>, IEnumerable<Item>> shop in new Func<List<Entry>, IEnumerable<Item>>[] { Epic, Gog, Ea, Ubisoft, BattleNet, Riot, Xbox })
            try { found.AddRange(shop(programs)); } catch (Exception) { }
        foreach (Item game in found) Picture(game);
        return found;
    }

    static void Picture(Item game)
    {
        Pictures.Find(game, game.Program);
        if (game.CoverFile != null || game.Image != null || game.Program == null) return;
        var entry = new AppEntry { IconFile = game.Program };
        try { entry.LoadIcon(); } catch (Exception) { }   // the tile then shows the name
        game.Image = entry.Icon; game.Tint = entry.Tint;
    }

    // ---- Epic Games ----

    static IEnumerable<Item> Epic(List<Entry> programs)
    {
        string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Epic\EpicGamesLauncher\Data\Manifests");
        if (!Directory.Exists(folder)) yield break;
        foreach (string file in Directory.GetFiles(folder, "*.item"))
        {
            Item game = null;
            try { game = EpicGame(File.ReadAllText(file, Encoding.UTF8)); } catch (Exception) { }   // Epic is writing it
            if (game != null) yield return game;
        }
    }

    // Null for the engine, add-ons and games that are still being downloaded.
    public static Item EpicGame(string manifest)
    {
        var m = (Map)new JavaScriptSerializer().DeserializeObject(manifest);
        Func<string, string> text = key => { object v; return m.TryGetValue(key, out v) ? v as string ?? "" : ""; };
        object kinds, unfinished;
        if (!m.TryGetValue("AppCategories", out kinds) || !((object[])kinds).Contains("games")) return null;
        if (text("MainGameAppName") != "" && text("MainGameAppName") != text("AppName")) return null;
        if (m.TryGetValue("bIsIncompleteInstall", out unfinished) && unfinished is bool && (bool)unfinished) return null;
        string id = Uri.EscapeDataString(text("CatalogNamespace") + ":" + text("CatalogItemId") + ":" + text("AppName"));
        return Make(text("DisplayName"), text("InstallLocation"), Path.Combine(text("InstallLocation"), text("LaunchExecutable").Replace('/', '\\')), "com.epicgames.launcher://apps/" + id + "?action=launch&silent=true", null);
    }

    // ---- GOG ----

    static IEnumerable<Item> Gog(List<Entry> programs)
    {
        using (RegistryKey root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32))
        using (RegistryKey all = root.OpenSubKey(@"SOFTWARE\GOG.com\Games"))
        {
            if (all == null) yield break;
            foreach (string name in all.GetSubKeyNames())
                using (RegistryKey one = all.OpenSubKey(name))
                {
                    string exe = one.GetValue("exe") as string, title = one.GetValue("gameName") as string;
                    if (!string.IsNullOrEmpty(one.GetValue("dependsOn") as string) || string.IsNullOrEmpty(title) || exe == null || !File.Exists(exe)) continue;   // an add-on, or removed
                    yield return Make(title, one.GetValue("path") as string, exe, exe, one.GetValue("launchParam") as string);
                }
        }
    }

    // ---- EA ----

    static IEnumerable<Item> Ea(List<Entry> programs)
    {
        foreach (Entry p in programs)
        {
            if (p.Publisher.IndexOf("Electronic Arts", StringComparison.OrdinalIgnoreCase) < 0 || p.Folder == "" || p.Folder.IndexOf(@"\steamapps\", StringComparison.OrdinalIgnoreCase) >= 0) continue;
            string about = Path.Combine(p.Folder, @"__Installer\installerdata.xml");
            if (!File.Exists(about)) continue;   // the EA app itself
            string exe = null;
            try { exe = EaProgram(File.ReadAllText(about), p.Folder); } catch (Exception) { }
            if (exe == null && p.Icon.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) exe = p.Icon;
            if (exe != null && File.Exists(exe)) yield return Make(p.Name, p.Folder, exe, exe, null);
        }
    }

    // The game's program from EA's own description. Paths there look like [HKEY_...\Install Dir]game.exe
    public static string EaProgram(string xml, string folder)
    {
        var doc = new XmlDocument { XmlResolver = null };
        doc.LoadXml(xml);
        string best = null;
        foreach (XmlNode launcher in doc.GetElementsByTagName("launcher"))
        {
            XmlNode path = launcher.SelectSingleNode("filePath"), trial = launcher.SelectSingleNode("trial");
            if (path == null || trial != null && trial.InnerText.Trim() == "1") continue;
            string file = Regex.Replace(path.InnerText.Trim(), @"^\[.*?\]", "").TrimStart('\\');
            if (best == null && file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) best = Files.Inside(folder, file);
        }
        return best;
    }

    // ---- Ubisoft ----

    static IEnumerable<Item> Ubisoft(List<Entry> programs)
    {
        foreach (Entry p in programs)
        {
            Match m = Regex.Match(p.Key, @"^Uplay Install (\d+)$");
            if (m.Success && Directory.Exists(p.Folder)) yield return Make(p.Name, p.Folder, p.Icon, "uplay://launch/" + m.Groups[1].Value + "/0", null);
        }
    }

    // ---- Battle.net ----

    static IEnumerable<Item> BattleNet(List<Entry> programs)
    {
        foreach (Entry p in programs)
        {
            if (p.Remove.IndexOf("Blizzard Uninstaller", StringComparison.OrdinalIgnoreCase) < 0 || p.Remove.IndexOf("--uid=battle.net", StringComparison.OrdinalIgnoreCase) >= 0 || !Directory.Exists(p.Folder)) continue;
            // The launcher beside the game signs in first. The game's own program often refuses to start alone.
            string launcher = Directory.GetFiles(p.Folder, "*Launcher.exe").FirstOrDefault() ?? p.Icon;
            if (File.Exists(launcher)) yield return Make(p.Name, p.Folder, File.Exists(p.Icon) ? p.Icon : launcher, launcher, null);
        }
    }

    // ---- Riot ----

    static IEnumerable<Item> Riot(List<Entry> programs)
    {
        foreach (Entry p in programs)
        {
            string[] start = RiotStart(p.Key, p.Remove);
            if (start != null && File.Exists(start[0]) && Directory.Exists(p.Folder)) yield return Make(p.Name, p.Folder, p.Icon, start[0], start[1]);
        }
    }

    // The line that removes a game becomes the line that starts it. Null for the Riot Client itself.
    public static string[] RiotStart(string key, string remove)
    {
        if (!key.StartsWith("Riot Game ") || key.StartsWith("Riot Game Riot_Client")) return null;
        Match m = Regex.Match(remove, "^\"(.+?)\" --uninstall-product=(\\S+) --uninstall-patchline=(\\S+)");
        return m.Success ? new[] { m.Groups[1].Value, "--launch-product=" + m.Groups[2].Value + " --launch-patchline=" + m.Groups[3].Value } : null;
    }

    // ---- Xbox and Microsoft Store ----

    // Each drive with games has a file that names the folder they are in.
    // The games' folder on a drive, from the small file Windows keeps at its top, or null. Anyone can write such a file there.
    public static string XboxFolder(string marker)
    {
        if (!File.Exists(marker) || new FileInfo(marker).Length > 4096) return null;
        byte[] file = File.ReadAllBytes(marker);
        if (file.Length <= 8 || Encoding.ASCII.GetString(file, 0, 4) != "RGBX") return null;
        return Files.Inside(Path.GetDirectoryName(marker), Encoding.Unicode.GetString(file, 8, file.Length - 8 & ~1).TrimEnd('\0'));
    }

    static IEnumerable<Item> Xbox(List<Entry> programs)
    {
        List<KeyValuePair<string, string>> apps = AppEntry.StartMenuApps();
        foreach (DriveInfo drive in DriveInfo.GetDrives())
        {
            if (drive.DriveType != DriveType.Fixed || !drive.IsReady) continue;
            string root = XboxFolder(drive.Name + ".GamingRoot");
            if (root == null || !Directory.Exists(root)) continue;
            foreach (string folder in Directory.GetDirectories(root))
            {
                string content = Path.Combine(folder, "Content"), about = Path.Combine(content, "MicrosoftGame.config");
                if (!File.Exists(about)) continue;
                string id = null, logo = null;
                try
                {
                    var doc = new XmlDocument { XmlResolver = null };
                    doc.Load(about);
                    id = ((XmlElement)doc.GetElementsByTagName("Identity")[0]).GetAttribute("Name");
                    var looks = doc.GetElementsByTagName("ShellVisuals").Count > 0 ? (XmlElement)doc.GetElementsByTagName("ShellVisuals")[0] : null;
                    if (looks != null) logo = looks.GetAttribute("Square480x480Logo");
                }
                catch (Exception) { }   // no rights to read it, or another kind of game
                if (string.IsNullOrEmpty(id)) continue;
                var app = apps.FirstOrDefault(a => a.Value.StartsWith(@"shell:AppsFolder\" + id + "_", StringComparison.OrdinalIgnoreCase));
                if (app.Value == null) continue;
                Item game = Make(app.Key, folder, null, app.Value, null);
                game.Program = app.Value;   // Windows has an icon for it
                BitmapSource picture = Pictures.Load(Files.Inside(content, logo), 260);
                if (picture != null) game.Image = picture;
                yield return game;
            }
        }
    }
}

// What the app row and the game list start with on a PC where KB.Home is new.
static class FirstRun
{
    static readonly string[] Stores = { "Steam", "Epic Games Launcher", "Xbox", "Battle.net", "EA", "Ubisoft Connect", "GOG GALAXY", "Riot Client", "Rockstar Games Launcher", "itch", "Playnite" };
    static readonly string[] Calls = { "Discord", "TeamSpeak", "TeamSpeak 3 Client", "Microsoft Teams", "WhatsApp", "Telegram Desktop", "Signal" };
    static readonly string[] Music = { "Spotify", "Apple Music", "TIDAL", "Deezer", "Amazon Music", "Qobuz", "YouTube Music", "MusicBee", "foobar2000" };
    static readonly string[] Browsers = { "Google Chrome", "Firefox", "Brave", "Opera GX Browser", "Vivaldi", "LibreWolf", "Zen", "Arc", "Opera Browser", "Microsoft Edge" };
    static readonly Dictionary<string, string> Short = new Dictionary<string, string> { { "Epic Games Launcher", "Epic Games" }, { "Google Chrome", "Chrome" }, { "Microsoft Edge", "Edge" }, { "Opera GX Browser", "Opera GX" }, { "Opera Browser", "Opera" }, { "GOG GALAXY", "GOG" }, { "Rockstar Games Launcher", "Rockstar" },
        { "TeamSpeak 3 Client", "TeamSpeak" }, { "Microsoft Teams", "Teams" }, { "Telegram Desktop", "Telegram" } };
    static readonly string[] OtherGames = { "Roblox Player", "Minecraft Launcher", "Minecraft", "osu!", "Genshin Impact", "Zenless Zone Zero", "World of Tanks", "War Thunder" };

    public static List<string> Apps(ICollection<string> names)
    {
        // Browsers other than Edge were chosen by someone, so Edge only shows when it is the only one.
        List<string> browser = Browsers.Where(names.Contains).Take(2).ToList();
        if (browser.Count == 2 && browser[1] == "Microsoft Edge") browser.RemoveAt(1);
        var lines = new List<string>
        {
            "# One app per line:  Label | what to open | icon file (optional)",
            "# \"app:Name\" opens an app by its Start menu name. Anything else is opened as a link or file path."
        };
        IEnumerable<string> chosen = Stores.Where(names.Contains).Take(5).Concat(browser).Concat(Calls.Where(names.Contains).Take(2)).Concat(Music.Where(names.Contains).Take(2)).Concat(new[] { "KB.Setup" }.Where(names.Contains));
        foreach (string name in chosen) lines.Add(Label(name) + " | app:" + name);
        if (lines.Count == 2) lines.Add("Files | explorer.exe | explorer.exe");
        return lines;
    }

    public static string Label(string name) { return Short.ContainsKey(name) ? Short[name] : name; }

    // Lies there until the welcome guide is finished, so that it comes back when the PC was turned off halfway.
    public static string GuideFile(string folder) { return Path.Combine(folder, "guide"); }

    public static void Write(string folder)
    {
        string apps = Path.Combine(folder, "apps.txt"), games = Path.Combine(folder, "games.txt");
        if (File.Exists(apps) && File.Exists(games)) return;
        if (!File.Exists(apps)) File.WriteAllText(GuideFile(folder), "");
        var names = new HashSet<string>(AppEntry.StartMenuNames(), StringComparer.OrdinalIgnoreCase);
        if (names.Count == 0 && AppEntry.Silent) throw new Exception("the Start menu does not answer. It is tried again later.");
        if (!File.Exists(apps)) File.WriteAllLines(apps, Apps(names), new UTF8Encoding(false));
        if (File.Exists(games)) return;
        var lines = new List<string>
        {
            "# Games that KB.Home does not find by itself. Those from Steam, Epic, GOG, EA, Ubisoft, Battle.net, Riot and Xbox are found.",
            "# Same format as apps.txt:  Label | what to open | icon file (optional)"
        };
        foreach (string name in OtherGames.Where(names.Contains)) lines.Add(name.Replace(" Player", "").Replace(" Launcher", "") + " | app:" + name);
        File.WriteAllLines(games, lines, new UTF8Encoding(false));
    }
}
