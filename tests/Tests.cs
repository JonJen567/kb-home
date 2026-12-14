using System;
using System.Windows;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

// Checks of the parts that can be checked without a screen, a controller or the shops' own programs.
// Run with test.cmd
static class Tests
{
    static int failed, passed;
    static void Is(object got, object wanted, string what)
    {
        if (Equals(got, wanted)) { passed++; return; }
        failed++; Console.WriteLine("FAILED " + what + ": got " + (got ?? "null") + ", wanted " + (wanted ?? "null"));
    }
    static Spot S(string kind, int x, int y, int w, int h) { return new Spot { Kind = kind, X = x, Y = y, W = w, H = h }; }
    static string At(Spot s) { return s.X + "," + s.Y + " " + s.W + "x" + s.H; }
    static bool Apart(List<Spot> all, int cols, int rows) { return all.All(s => s.X >= 0 && s.Y >= 0 && s.X + s.W <= cols && s.Y + s.H <= rows && all.All(o => o == s || !o.Hits(s))); }

    static void Boards()
    {
        int cols, rows; double scale;
        Cells.Measure(1760, 980, 1, out cols, out rows, out scale);
        Is(cols + "x" + rows, "12x5", "cells on a Full HD second screen");
        Cells.Measure(1240, 700, 0.8, out cols, out rows, out scale);
        Is(cols >= 8 && rows >= 3, true, "cells on a small laptop");
        foreach (int c in new[] { 4, 6, 8, 10, 12, 14, 16, 20 })
            for (int r = 1; r < 8; r++)
            {
                var all = Cells.Pack(Widgets.All.Select(k => S(k.Id, -1, -1, k.W, k.H)), c, r);
                Is(Apart(all, c, r), true, "packing on " + c + "x" + r);
            }
        var list = new List<Spot> { S("a", 0, 0, 6, 2), S("b", 6, 0, 6, 2), S("c", 0, 2, 4, 1) };
        Spot to = Cells.Target(list[0], false, 6 * 149, 0, 3, 1, 12, 5);
        Is(At(to), "6,0 6x2", "dragging to the right");
        var next = Cells.Place(list, list[0], to, 12, 5);
        Is(next != null && Apart(next, 12, 5) && next.Count == 3, true, "the one in the way moves aside");
        Is(At(next.First(s => s.Kind == "b")), "0,0 6x2", "to the place that became free");
        Is(At(Cells.Target(list[2], true, -900, 900, 2, 1, 12, 5)), "0,2 2x3", "resizing stops at the smallest and at the edge");
        Is(At(Cells.Target(list[1], false, 9999, -9999, 3, 1, 12, 5)), "6,0 6x2", "dragging outside stays inside");
        var full = new List<Spot> { S("a", 0, 0, 2, 1), S("b", 2, 0, 2, 1) };
        Is(Cells.Place(full, full[0], S("a", 0, 0, 4, 1), 4, 1), null, "no room for the one in the way");
        Is(full[1].X, 2, "and nothing has moved");
    }

    static void Pads()
    {
        var b = new byte[64];
        Func<int, int, int, int, int> dualSense = (x, y, hat, more) => { b[0] = 1; b[1] = (byte)x; b[2] = (byte)y; b[8] = (byte)(hat | more); return Gamepad.Parse(b, 0, 64, false); };
        Is(dualSense(128, 128, 8, 0), 0, "DualSense at rest");
        Is(dualSense(128, 128, 8, 0x20), 32, "DualSense cross");
        Is(dualSense(0, 128, 8, 0), 1, "DualSense stick to the left");
        Is(dualSense(128, 128, 4, 0), 8, "DualSense arrow down");
        var d = new byte[64];
        d[0] = 1; d[1] = d[2] = 128; d[5] = 8 | 0x40;
        Is(Gamepad.Parse(d, 0, 64, true), 64, "DualShock 4 circle by cable");
        var f = new byte[78];
        f[0] = 0x11; f[3] = f[4] = 128; f[7] = 8; f[8] = 0x20;
        Is(Gamepad.Parse(f, 0, 78, true), 8192, "DualShock 4 options over Bluetooth");
        Is(Gamepad.FromXbox(0x1000, 0, 0), 32, "Xbox A is cross");
        Is(Gamepad.FromXbox(0, -30000, 0), 1, "Xbox stick to the left");
        Is(Gamepad.FromXbox(0, 0, 30000), 4, "Xbox stick up");
        Is(Gamepad.FromXbox(0x10, 0, 0), 8192, "Xbox menu button");
    }

    static void ShopFiles()
    {
        const string fortnite = "{\"AppCategories\":[\"public\",\"games\",\"applications\"],\"DisplayName\":\"Fortnite\",\"InstallLocation\":\"C:\\\\Epic\\\\Fortnite\",\"LaunchExecutable\":\"FortniteGame/Binaries/Win64/F.exe\",\"CatalogNamespace\":\"fn\",\"CatalogItemId\":\"123\",\"AppName\":\"Fortnite\",\"MainGameAppName\":\"Fortnite\",\"bIsIncompleteInstall\":false}";
        Item game = Shops.EpicGame(fortnite);
        Is(game == null ? null : game.Label, "Fortnite", "Epic game");
        Is(Shops.EpicGame(fortnite.Replace("\"games\"", "\"engines\"")), null, "Epic engine is no game");
        Is(Shops.EpicGame(fortnite.Replace("\"AppName\":\"Fortnite\"", "\"AppName\":\"Extra\"")), null, "Epic add-on is no game");
        Is(Shops.EpicGame(fortnite.Replace("Install\":false", "Install\":true")), null, "Epic game still downloading");
        Is(Shops.EaProgram("<game><runtime><launcher><filePath>[HKEY_LOCAL_MACHINE\\SOFTWARE\\EA\\Install Dir]trial.exe</filePath><trial>1</trial></launcher><launcher><filePath>[HKEY_LOCAL_MACHINE\\SOFTWARE\\EA\\Install Dir]bin\\game.exe</filePath><trial>0</trial></launcher></runtime></game>", "C:\\EA\\Game"), "C:\\EA\\Game\\bin\\game.exe", "EA program, not the trial");
        string[] riot = Shops.RiotStart("Riot Game valorant.live", "\"C:\\Riot Games\\Riot Client\\RiotClientServices.exe\" --uninstall-product=valorant --uninstall-patchline=live");
        Is(riot[1], "--launch-product=valorant --launch-patchline=live", "Riot game");
        Is(Shops.RiotStart("Riot Game Riot_Client.", "x"), null, "Riot Client is no game");
        Is(Shops.XboxFolder(Encoding.ASCII.GetBytes("RGBX").Concat(new byte[] { 1, 0, 0, 0 }).Concat(Encoding.Unicode.GetBytes("XboxGames\0")).ToArray()), "XboxGames", "Xbox folder");
        Is(Shops.IconOf("\"C:\\Game\\game.exe\",0"), "C:\\Game\\game.exe", "icon with a number");
    }

    static void First()
    {
        Func<string[], string> row = names => string.Join(";", FirstRun.Apps(new HashSet<string>(names)).Where(l => !l.StartsWith("#")));
        Is(row(new[] { "Steam", "Discord", "Microsoft Edge", "Google Chrome" }), "Steam | app:Steam;Chrome | app:Google Chrome;Discord | app:Discord", "apps on a new PC");
        Is(row(new[] { "Microsoft Edge" }), "Edge | app:Microsoft Edge", "only Edge");
        Is(row(new string[0]), "Files | explorer.exe | explorer.exe", "nothing found");
        Is(row(new[] { "Deezer", "Firefox", "Playnite", "Microsoft Teams", "TIDAL", "Qobuz" }), "Playnite | app:Playnite;Firefox | app:Firefox;Teams | app:Microsoft Teams;TIDAL | app:TIDAL;Deezer | app:Deezer", "other people's apps");
        Is(MediaVolume.IsPlayer("applemusic") && MediaVolume.IsPlayer("Spotify") && !MediaVolume.IsPlayer("Discord"), true, "what plays music");
        Is(Played.Day(new DateTime(2020, 3, 4), true) + ", " + Played.Day(new DateTime(2020, 3, 4), false), "March 4, 2020, 4 March 2020", "the month first or last");
    }

    static void Looks()
    {
        string dir = Path.Combine(Path.GetTempPath(), "kb-home-test-" + Guid.NewGuid());
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "look.json"), "{\"theme\":5,\"accent\":\"Nonsense\"}");
            Look.Load(dir);
            Is(Look.Theme.Name, "Midnight", "a wrong kind of value counts as none");
            Is(Look.Layout, "Console", "the standard layout");
            foreach (var l in Look.Layouts) { Look.Set(l.Value); Is(Look.Layout, l.Key, "layout " + l.Key); }
            Look.Set("names", true); Is(Look.Layout, "My own", "a changed layout");
            Look.SetPrivate("notes", "secret"); Look.Set("theme", "Ocean");
            string name = Look.SaveAs();
            Is(File.ReadAllText(Path.Combine(dir, "looks", name + ".json")).Contains("secret"), false, "a saved look has no notes in it");
            Look.Set("theme", "Frost"); Look.Use(name);
            Is(Look.Theme.Name + Look.Private("notes"), "Oceansecret", "using a saved look keeps the notes");
            Look.Use(null);
            Is(Look.Theme.Name + Look.Layout + Look.Private("notes"), "MidnightConsolesecret", "back to the standard keeps the notes");
            Is(Look.Accent == null, true, "an ordinary theme follows the lights");
            Look.Set("theme", "Synthwave"); Is(Look.Accent == Look.Theme.Own && Look.Accent != null, true, "a theme with its own accent");
            Look.Set("accent", "Room lights"); Is(Look.Accent == null, true, "the lights chosen over the theme's own");
            Is(Look.Themes.Select(t => t.Name).Distinct().Count(), Look.Themes.Length, "every theme has its own name");
            // The way back
            Look.Load(dir); Is(Look.CanUndo, false, "nothing to undo at the start");
            Look.Use(null); Look.Set("theme", "Neon"); Look.Set("theme", "Neon"); Look.Set(Look.Layouts["Cockpit"]); Look.SetPrivate("notes", "newer");
            Look.Undo(); Is(Look.Theme.Name + Look.Layout + Look.Private("notes"), "NeonConsolenewer", "undo takes back the layout and leaves the notes");
            Look.Undo(); Is(Look.Theme.Name, "Midnight", "choosing the same twice is one step");
            Look.Set("theme", "Ocean"); Look.Surprise(new Random(1)); Is(Look.Theme.Name != "Ocean" && Look.Layout != "Console" && Look.Layout != "My own", true, "a surprise is something else");
            Look.Undo(); Is(Look.Theme.Name + Look.Layout, "OceanConsole", "a surprise is undone in one step");
            for (int i = 0; i < 100; i++) Look.Set("size", i % 2 == 0 ? "Large" : "Small");
            int steps = 0; while (Look.CanUndo) { Look.Undo(); steps++; }
            Is(steps, 40, "the way back has an end");
            // The night
            Look.Use(null); Look.Set("theme", "Frost"); Look.Set("night", "Galaxy");
            foreach (var h in new[] { Tuple.Create(19, "Frost"), Tuple.Create(20, "Galaxy"), Tuple.Create(23, "Galaxy"), Tuple.Create(3, "Galaxy"), Tuple.Create(7, "Frost") })
            {
                Look.Now = () => new DateTime(2026, 1, 1, h.Item1, 0, 0); int told = 0; Action count = delegate { told++; };
                Look.Changed += count; Look.Clock(); Look.Clock(); Look.Changed -= count;
                Is(Look.Theme.Name, h.Item2, "the theme at " + h.Item1); Is(told <= 1, true, "told once");
            }
            Look.Now = () => DateTime.Now; Look.Use(null);
            File.WriteAllText(Path.Combine(dir, "look.json"), "{ broken");
            Look.Load(dir); Is(Look.Theme.Name, "Midnight", "a broken file gives the standard");
            foreach (Theme t in Look.Themes)
                foreach (string accent in Look.Accents)
                {
                    Look.Set(new Dictionary<string, object> { { "theme", t.Name }, { "accent", accent } });
                    Is(Contrast(Ui.Fore.Color, t.Top) >= 7 && Contrast(Ui.Fore.Color, t.Bottom) >= 7, true, "text can be read on " + t.Name);
                    Is(Contrast(Ui.Soft.Color, t.Top) >= 4.5, true, "soft text can be read on " + t.Name);
                    Is(Contrast(System.Windows.Media.Colors.White, Solid(t.High)) >= 4.5 && Contrast(System.Windows.Media.Colors.White, Solid(t.Low)) >= 4.5, true, "white text can be read on the background of " + t.Name);
                    Is(Contrast(Ui.OnAccent.Color, Ui.Accent.Color) >= 4.5, true, "text on " + accent + " with " + t.Name);
                }
        }
        finally { Directory.Delete(dir, true); }
    }
    // Every layout on screens of many sizes: nothing lies over anything else or outside, and nothing is lost on an ordinary one.
    static void Layouts()
    {
        string dir = Path.Combine(Path.GetTempPath(), "kb-home-test-" + Guid.NewGuid());
        Directory.CreateDirectory(dir);
        try
        {
            Look.Load(dir);
            foreach (var l in Look.Layouts)
                foreach (string surface in new[] { "side", "side2", "strip" })
                    foreach (int cols in new[] { 3, 7, 12, 13, 14, 16, 23 })
                        for (int rows = 1; rows < 9; rows++)
                        {
                            string what = l.Key + " " + surface + " " + cols + "x" + rows;
                            List<Spot> all = Board.Of(null, surface, (string)l.Value["screens"], (string)l.Value["strip"], cols, rows);
                            Is(all.All(s => Cells.Free(all, s, cols, rows) && Widgets.Find(s.Kind) != null), true, what + " fits");
                            Is(all.Select(s => s.Kind).Distinct().Count(), all.Count, what + " has nothing twice");
                            if (cols >= 12 && rows >= 5 && surface != "strip" && l.Key != "Zen" && l.Key != "Clean" && l.Key != "Minimal" && l.Key != "Console")
                                Is(all.Sum(s => s.W * s.H), cols * rows, what + " fills the screen");
                        }
            Is(Look.Layouts.Values.Select(v => string.Join("|", v.Values)).Distinct().Count(), Look.Layouts.Count, "no two layouts are the same");
        }
        finally { Directory.Delete(dir, true); }
    }

    // A sound that begins or ends in the middle of a wave clicks, and one that is too strong crackles.
    static void Heard()
    {
        foreach (string set in Sounds.Sets.Skip(1))
            foreach (string name in Sounds.Names)
                for (int variant = 0; variant < (name == "move" ? 3 : 1); variant++)
                {
                    double[] s = Sounds.Make(set, name, variant);
                    double peak = s.Max(v => Math.Abs(v)), seconds = s.Length / 2.0 / Sounds.Rate;
                    string what = set + " " + name;
                    Is(peak > 0.04 && peak < 0.75, true, what + " is neither silent nor too strong: " + peak);
                    Is(Math.Abs(s[0]) < 0.001 && Math.Abs(s[s.Length - 1]) < 0.001 && Math.Abs(s[s.Length - 2]) < 0.001, true, what + " begins and ends in silence");
                    Is(Enumerable.Range(0, s.Length - 2).Max(i => Math.Abs(s[i + 2] - s[i])) < 0.16, true, what + " has no jump in it");
                    Is(Math.Abs(s.Average()) < 0.002, true, what + " lies around nought");
                    Is(seconds < (name == "bell" ? 5 : name == "open" || name == "back" ? 1.6 : 0.7), true, what + " is short: " + seconds);
                }
        Is(Sounds.Loudness("Quiet") < Sounds.Loudness("Normal") && Sounds.Loudness("Normal") < Sounds.Loudness("Loud"), true, "louder is louder");
    }
    static System.Windows.Media.Color Solid(System.Windows.Media.Color c) { return System.Windows.Media.Color.FromRgb(c.R, c.G, c.B); }

    // A board as it is used: every change of the look lays it out again.
    static void Widgetry()
    {
        string dir = Path.Combine(Path.GetTempPath(), "kb-home-test-" + Guid.NewGuid());
        Directory.CreateDirectory(dir);
        Action again = null;
        try
        {
            Look.Load(dir); Ui.Still = true;
            Look.Set("board.side3", new object[0]);
            var b = new Board(null, "side3");
            b.Fill(1760, 980, 1);
            again = delegate { b.Fill(1760, 980, 1); };
            Look.Changed += again;
            Func<int> shown = () => ((System.Windows.Controls.Canvas)b.Children[0]).Children.Count;
            Is(shown(), 0, "an emptied board stays empty");
            Is(b.Add("calendar") && b.Add("timer"), true, "adding two widgets");
            Is(shown(), 2, "two widgets shown");
            b.Remove("calendar"); Is(shown(), 1, "one removed");
            b.Remove("timer"); Is(shown() + " " + b.Has("timer"), "0 False", "the last one removed");
            b.Add("dial"); Is(shown() + " " + b.Has("timer") + b.Has("calendar"), "1 FalseFalse", "removed ones do not come back with the next");
            Is(Look.List("board.side") == null && Look.List("board.side3").Length == 1, true, "each screen has its own widgets");
            Look.Set(new Dictionary<string, object> { { "screens", "Minimal" }, { "board.side3@Minimal", new object[0] } });
            Is(shown(), 0, "another layout has widgets of its own");
            b.Add("notes"); b.Add("timer"); Is(shown(), 2, "which can be changed");
            Look.Set("screens", "Console"); Is(shown() + " " + b.Has("dial"), "1 True", "going back brings back what stood there");
            Look.Set("screens", "Minimal"); Is(b.Has("notes") && b.Has("timer") && !b.Has("dial"), true, "and the other one is remembered too");
            Look.Set("screens", "Console");
            b.Remove("dial"); b.Close(); b.Fill(1760, 980, 1); Is(shown(), 0, "still empty after it was closed");
        }
        finally { if (again != null) Look.Changed -= again; Directory.Delete(dir, true); }
    }
    static double Part(byte v) { double c = v / 255.0; return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4); }
    static double Bright(System.Windows.Media.Color c) { return 0.2126 * Part(c.R) + 0.7152 * Part(c.G) + 0.0722 * Part(c.B); }
    static double Contrast(System.Windows.Media.Color a, System.Windows.Media.Color b) { double x = Bright(a), y = Bright(b); return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05); }

    static void FontChoice()
    {
        string dir = Path.Combine(Path.GetTempPath(), "kb-home-test-" + Guid.NewGuid());
        Directory.CreateDirectory(dir);
        try
        {
            Look.Load(dir);
            foreach (string layout in Look.Layouts.Keys)
            {
                Look.Set(Look.Whole(layout));
                Is(Look.Layout, layout, layout + " is found again with its font");
                Is(Look.Text("font") + Look.Text("clockFont"), string.Concat(Look.FontsOf(layout)), layout + " brings its font");
            }
            Look.ChooseFont("font", "Georgia"); Look.Set(Look.Whole("Cockpit"));
            Is(Look.Text("font"), "Georgia", "a font someone chose stays with another layout");
            Is(Look.Layout, "Cockpit", "and the layout is still called by its name");
            Is(Fonts.Family("No such font").Source.Contains("Segoe UI"), true, "a font that is not there gives the usual one");
            Is(Fonts.Family("a#b,c").Source.Contains("#"), false, "a strange name from a shared look is not used");
            Is(Fonts.Names()[0], Fonts.Usual, "the usual one comes first");
        }
        finally { Directory.Delete(dir, true); }
    }

    // Choosing apps in the welcome guide.
    static void RowOfApps()
    {
        string file = Path.Combine(Path.GetTempPath(), "kb-home-test-" + Guid.NewGuid() + ".txt");
        try
        {
            File.WriteAllLines(file, new[] { "# About", "Files | explorer.exe | explorer.exe", "Steam | app:Steam" });
            var row = new AppList(file);
            Is(row.Has("steam"), true, "in the row"); Is(row.Has("Files"), false, "not from the Start menu");
            row.Toggle("Google Chrome"); row.Toggle("Steam");
            Is(string.Join(";", File.ReadAllLines(file)), "# About;Files | explorer.exe | explorer.exe;Chrome | app:Google Chrome", "one added, one taken away");
            Is(new AppList(file).Has("Google Chrome"), true, "read again");
        }
        finally { File.Delete(file); }
    }

    // Which wallpapers the buttons go through.
    static void WallpaperFolders()
    {
        const string list = "[{\"title\":\"Nature\",\"items\":{\"1\":1,\"2\":1,\"3\":1},\"subfolders\":[{\"title\":\"Night\",\"items\":{\"4\":1},\"subfolders\":[]}]},{\"title\":\"Winter\",\"items\":{\"2\":1,\"3\":1}},{\"title\":\"Empty\"}]";
        var all = Wallpapers.FoldersOf((object[])new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(list));
        Is(string.Join("|", all.Select(f => f.Key + ":" + string.Join(",", f.Value))), "Nature:1,2,3,4|Nature / Night:4|Winter:2,3|Empty:", "the folders of Wallpaper Engine");
        Is(Wallpapers.FoldersOf(null).Count, 0, "no folders at all");
        Is(Wallpapers.Home(all, "1", null), "Nature", "the only folder it is in");
        Is(Wallpapers.Home(all, "2", null), "Winter", "the smallest of two");
        Is(Wallpapers.Home(all, "2", "Nature"), "Nature", "the one used last");
        Is(Wallpapers.Home(all, "1", "Winter"), "Nature", "another folder was opened");
        Is(Wallpapers.Home(all, "9", "Winter"), null, "in no folder"); Is(Wallpapers.Home(all, null, "Winter"), null, "nothing shows");
        var three = new[] { "a", "b", "c" };
        Is(Wallpapers.Step(three, "B", 1) + Wallpapers.Step(three, "c", 1) + Wallpapers.Step(three, "a", -1) + Wallpapers.Step(three, "x", 1) + Wallpapers.Step(three, null, -1), "cac" + "ac", "next and previous");
        string dir = Path.Combine(Path.GetTempPath(), "kb-home-test-" + Guid.NewGuid());
        Directory.CreateDirectory(Path.Combine(dir, "inner"));
        try
        {
            foreach (string f in new[] { "b.JPG", "a.png", "notes.txt", @"inner\c.jpg" }) File.WriteAllText(Path.Combine(dir, f), "");
            Is(string.Join(",", Wallpapers.PicturesIn(dir).Select(Path.GetFileName)), "a.png,b.JPG", "only the pictures in that folder");
            Is(Wallpapers.PicturesIn(Path.Combine(dir, "gone")).Count, 0, "a folder that is away");
        }
        finally { Directory.Delete(dir, true); }
    }

    // Which window belongs to a program that is clicked on the home screen.
    static void Minimised()
    {
        const string pf = @"C:\Program Files\", me = @"C:\Users\me\AppData\Local\";
        Is(BarWindow.Fits("Notes_x!Notes", "", "Notes_x!Notes", pf + @"WindowsApps\notes.exe"), 3, "store app");
        Is(BarWindow.Fits("", pf + @"Firefox\firefox.exe", "", pf + @"firefox\Firefox.exe"), 2, "same program");
        Is(BarWindow.Fits("x", pf + @"Steam\steam.exe", "", pf + @"Steam\bin\cef\steamwebhelper.exe"), 1, "Steam");
        Is(BarWindow.Fits("x", me + @"Discord\Discord.exe", "", me + @"Discord\app-1.0\Discord.exe"), 1, "Discord");
        Is(BarWindow.Fits("x", me + @"Launcher\EpicGamesLauncher.exe", "", me + @"Launcher\Portal\Binaries\Win64\EpicGamesLauncher.exe"), 1, "Epic Games");
        Is(BarWindow.Fits("x", pf + @"Steam\steam.exe", "", pf + @"Steam\steamapps\common\SteamWorld\steamworld.exe"), 0, "a game is not Steam");
        Is(BarWindow.Fits("x", pf + @"Battle.net\Battle.net.exe", "", pf + @"Battle.net\Overwatch\Overwatch.exe"), 0, "a game is not Battle.net");
        Is(BarWindow.Fits("x", pf + @"Office\WINWORD.EXE", "", pf + @"Office\EXCEL.EXE"), 0, "Excel is not Word");
        Is(BarWindow.Fits("Chrome", pf + @"Chrome\chrome.exe", "Chrome._crx_abc", pf + @"Chrome\chrome.exe"), 0, "a web app is not Chrome");
        Is(BarWindow.Fits("Chrome._crx_abc", pf + @"Chrome\chrome_proxy.exe", "Chrome", pf + @"Chrome\chrome.exe"), 0, "Chrome is not a web app");
        Is(BarWindow.Fits("", "", "", ""), 0, "nothing known");
    }

    // A style is a whole start. It is found again by its name, can be taken back at once, and changes nothing that is personal.
    static void StylesAndBar()
    {
        string dir = Path.Combine(Path.GetTempPath(), "kb-home-test-" + Guid.NewGuid());
        Directory.CreateDirectory(dir);
        try
        {
            Look.Load(dir);
            Is(Look.Style, "Console", "the standard is the first style");
            foreach (string name in Look.Styles.Keys)
            {
                Look.Set(Look.WholeStyle(name));
                Is(Look.Style, name, "style " + name); Is(Look.Styles[name].Keys.OrderBy(k => k).SequenceEqual(Look.Styles["Console"].Keys.OrderBy(k => k)), true, name + " says something about everything");
                Is(Look.Themes.Any(t => t.Name == Look.Text("theme")), true, name + " has a theme there is");
            }
            Look.Use(null); Look.Set("theme", "Ocean"); Look.SetPrivate("barPins", "A | app:A"); Look.Set(Look.WholeStyle("Pearl"));
            Is(Look.Text("barShow") + Look.Private("barPins"), "AlwaysA | app:A", "the apps on the bar stay");
            Look.Undo(); Is(Look.Text("theme") + Look.Text("barShow") + Look.On("topLine"), "OceanWith the app menuFalse", "a style is taken back in one step");
            Look.Set("barSize", "Large"); Is(Look.Style, "My own", "a changed style");
        }
        finally { Directory.Delete(dir, true); }

        Func<int, int, string[], bool, string> tiles = (pins, count, from, group) => string.Join(" ", BarWindow.Tiles(pins, count, (p, w) => from[w] == "p" + p, w => from[w], group).Select(t => t.Key + ":" + string.Join(",", t.Value)));
        Is(tiles(0, 3, new[] { "a", "a", "b" }, false), "-1:0 -1:1 -1:2", "each window by itself");
        Is(tiles(0, 3, new[] { "a", "b", "a" }, true), "-1:0,2 -1:1", "one icon for each program");
        Is(tiles(2, 4, new[] { "a", "p1", "p1", "a" }, false), "0: 1:1,2 -1:0 -1:3", "kept apps come first and gather their windows");
        Is(tiles(1, 2, new[] { "", "" }, true), "0: -1:0 -1:1", "unknown programs are not mixed");
        Is(BarWindow.Size(0) > 1.59 && BarWindow.Size(50) < 1.5 && BarWindow.Size(50) > 1.3 && BarWindow.Size(100) == 1 && BarWindow.Size(999) == 1, true, "icons grow near the mouse");
    }

    static void Helpers()
    {
        var was = System.Threading.Thread.CurrentThread.CurrentCulture;
        System.Threading.Thread.CurrentThread.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
        try
        {
            foreach (var s in new[] { "2+2=4", "2 + 3 * 4=14", "(2+3)*4=20", "0,1+0,2=0.3", "0.1+0.2=0.3", "10/4=2.5", "2^10=1,024", "200*15%=30", "-5+3=-2", "2*-3=-6", "-2^2=-4", "1200*12=14,400", "7\u00d78=56", "1/0=", "2+=", "2+2)=", "hello=", "7zip=", "2026=", "-5=", "1.2.3+1=", "()+1=", "\u0665+1=" })
            {
                int at = s.LastIndexOf('=');
                Is(Sum.Of(s.Substring(0, at)) ?? "", s.Substring(at + 1), "sum " + s);
            }
            Is(Sum.Of("5*3="), "15", "with an equals sign");
            Is(Sum.Of(new string('(', 150) + "1" + new string(')', 49) + "+"), null, "unclosed brackets");
        }
        finally { System.Threading.Thread.CurrentThread.CurrentCulture = was; }
        Is(AppsWindow.WebSearch("DuckDuckGo", "a b&c"), "https://duckduckgo.com/?q=a%20b%26c", "searching the web");
        Is(LocalNames.Of("shell:Downloads") != "" && LocalNames.Of("@shell32.dll,-22067") != "", true, "Windows' own names");
        Is(LocalNames.Of("") + LocalNames.Of("shell:NoSuchFolder") + LocalNames.Of("@nofile.dll,-1"), "", "names that are not there");
        // The home screen is one point smaller where a bar keeps space, so the wallpaper goes on moving
        var screen = new Rect(0, 0, 2560, 1440);
        Is(DesktopWindow.Short(screen, new Thickness(0), 1), screen, "the whole screen when nothing keeps space");
        Is(DesktopWindow.Short(screen, new Thickness(0, 32, 0, 0), 1), new Rect(0, 1, 2560, 1439), "under a line at the top");
        Is(DesktopWindow.Short(new Rect(2560, 444, 1920, 1080), new Thickness(0, 0, 0, 48), 1), new Rect(2560, 444, 1920, 1079), "under a taskbar");
        Is(DesktopWindow.Short(screen, new Thickness(0, 32, 0, 48), 0.5), new Rect(0, 0.5, 2560, 1439.5), "only at one edge");
        Is(DesktopWindow.Short(screen, new Thickness(60, 0, 0, 0), 1), new Rect(1, 0, 2559, 1440), "under a taskbar at the side");
        // Sleeping after a while
        DateTime now = new DateTime(2026, 1, 1); int slept = 0; string said = "";
        Action off = Rest.Off; Func<DateTime> clock = Rest.Now; Action<string> say = Rest.Say;
        Rest.Now = () => now; Rest.Off = delegate { slept++; }; Rest.Say = t => said += "!";
        Rest.SleepIn(30); Rest.StayAwake(60); Is(Rest.SleepText + ", " + Rest.AwakeText, "In 30 min, 1 h more", "the time that is left");
        now = now.AddMinutes(29.5); Rest.Look(); Rest.Look(); Is(slept + said, "0!", "told once, a minute before");
        now = now.AddMinutes(1); Rest.Look(); Rest.Look(); Is(slept + Rest.SleepText + Rest.AwakeText, "1OffOff", "sleeps once, and is done with it");
        Rest.SleepIn(15); now = now.AddHours(9); Rest.Look(); Is(slept + Rest.SleepText, "1Off", "not again right after the PC was woken");
        Rest.StayAwake(60); now = now.AddMinutes(61); Rest.Look(); Is(Rest.AwakeText, "Off", "awake for an hour");
        Rest.StayAwake(-1); now = now.AddDays(3); Rest.Look(); Is(Rest.AwakeText, "Until switched off", "awake until it is switched off"); Rest.StayAwake(0);
        Rest.Off = off; Rest.Now = clock; Rest.Say = say;
    }

    static void News()
    {
        // Signed once with a key that was thrown away.
        byte[] key = Convert.FromBase64String(File.ReadAllText("tests\\test-update.key").Trim()), file = File.ReadAllBytes("tests\\test-update.json");
        Is(Updates.Read(file, key).Version, "9.8.7", "signed update");
        Func<byte[], byte[], bool> refused = (f, k) => { try { Updates.Read(f, k); return false; } catch (Exception) { return true; } };
        Is(refused(System.Text.Encoding.UTF8.GetBytes(System.Text.Encoding.UTF8.GetString(file).Replace("9.8.7", "9.8.8")), key), true, "changed update is refused");
        Is(refused(file, File.ReadAllBytes("update-key.public")), true, "update from someone else is refused");
        Is(refused(new byte[] { 60 }, key), true, "web page instead of an update is refused");
        Is(Updates.Newer("2.10.0", "2.9.3") && !Updates.Newer("2.0.0", "2.0.0") && !Updates.Newer("2.0", "1.0.0"), true, "version order");
        var abc = new Updates.Offer { Size = 3, Sha256 = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad" };
        Is(Updates.Whole(new byte[] { 97, 98, 99 }, abc) && !Updates.Whole(new byte[] { 97, 98, 100 }, abc), true, "damaged download is noticed");
    }

    [STAThread]
    static int Main()
    {
        Ui.Still = true;
        Boards(); Pads(); ShopFiles(); First(); Looks(); Layouts(); Heard(); Widgetry(); News(); Minimised(); RowOfApps(); FontChoice(); WallpaperFolders(); StylesAndBar(); Helpers();
        Is(NetworkWidget.Speed(12500000), "100 Mb/s", "network speed");
        Console.WriteLine(passed + " passed, " + failed + " failed");
        return failed;
    }
}
