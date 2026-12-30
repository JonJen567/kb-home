using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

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
        // On a board without a hole
        var tight = new List<Spot> { S("music", 0, 0, 6, 2), S("cpu", 6, 0, 3, 2), S("gpu", 9, 0, 3, 2) };
        Is(string.Join(" ", Cells.Place(tight, tight[0], S("music", 6, 0, 6, 2), 12, 2).OrderBy(s => s.X).Select(s => s.Kind + At(s))), "cpu0,0 3x2 gpu3,0 3x2 music6,0 6x2", "two small ones take the place of a large one");
        tight = new List<Spot> { S("photos", 0, 0, 8, 2), S("timer", 8, 0, 4, 1), S("notes", 8, 1, 4, 1) };
        next = Cells.Place(tight, tight[1], S("timer", 2, 0, 4, 1), 12, 2);
        Is(next != null && Apart(next, 12, 2) && At(next.First(s => s.Kind == "timer")) == "2,0 4x1" && next.Where(s => s.Kind == "photos").Sum(s => s.W * s.H) < 16, true, "a large one gets smaller for a small one");
        tight = new List<Spot> { S("calendar", 0, 0, 3, 2), S("weather", 3, 0, 4, 2) };
        next = Cells.Place(tight, tight[0], S("calendar", 4, 0, 3, 2), 7, 2);
        Is(next != null && Apart(next, 7, 2) && At(next.First(s => s.Kind == "calendar")) == "4,0 3x2", true, "or moves to what was left");
        var part = new TextBlock(); var panel = new StackPanel(); var frame = new Border();
        panel.Children.Add(part); Ui.Free(part); Is(panel.Children.Count, 0, "taken out of a row");
        frame.Child = part; Ui.Free(part); Is(frame.Child, null, "taken out of a frame");
        Ui.Free(part); panel.Children.Add(part); Is(panel.Children.Count, 1, "and put in another");
        Is(tight[0].X + tight[1].X, 3, "the board itself is only changed when it is let go");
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
        string dir = Path.Combine(Path.GetTempPath(), "kb-home-test-" + Guid.NewGuid()), marker = Path.Combine(dir, ".GamingRoot");
        Directory.CreateDirectory(dir);
        try
        {
            Is(Shops.XboxFolder(marker), null, "a drive without Xbox games");
            Func<string, string> xbox = said =>
            {
                File.WriteAllBytes(marker, Encoding.ASCII.GetBytes("RGBX").Concat(new byte[] { 1, 0, 0, 0 }).Concat(Encoding.Unicode.GetBytes(said + "\0")).ToArray());
                string got = Shops.XboxFolder(marker);
                return got != null && got.StartsWith(dir + "\\") ? got.Substring(dir.Length + 1) : got;
            };
            Is(xbox("XboxGames") + " " + xbox(@"Games\Xbox"), @"XboxGames Games\Xbox", "Xbox folder");
            foreach (string bad in new[] { "", @"\\far\share", "//far/share", @"\Windows", @"C:\Windows", "C:Windows", @"\\?\UNC\far\share", @"..\other", @"a\..\..\other", "a|b", new string('x', 3000) }) Is(xbox(bad), null, "no Xbox folder from " + (bad.Length > 99 ? "a long file" : bad));
        }
        finally { Directory.Delete(dir, true); }
        Is(Shops.EaProgram("<game><launcher><filePath>[HKEY_LOCAL_MACHINE\\SOFTWARE\\EA\\Install Dir]//far/share/game.exe</filePath></launcher></game>", "C:\\EA\\Game"), null, "no EA program on another PC");
        Is(Shops.IconOf("\"C:\\Game\\game.exe\",0"), "C:\\Game\\game.exe", "icon with a number");
    }

    static void Months()
    {
        int days;
        foreach (string lang in new[] { "nb-NO", "ar-SA", "fa-IR", "th-TH", "ja-JP", "he-IL" })
        {
            var by = new System.Globalization.CultureInfo(lang); var c = by.Calendar; int wrong = 0;
            for (DateTime day = new DateTime(2026, 12, 15); day.Year < 2031; day = day.AddDays(1))
            {
                DateTime first = CalendarWidget.First(day, 0, c, out days);
                int at = (day - first).Days;
                if (at < 0 || at >= days || c.GetDayOfMonth(day) != at + 1 || first.ToString("MMMM yyyy", by) != day.ToString("MMMM yyyy", by) || days < 28 || days > 31) wrong++;
                int next; DateTime after = CalendarWidget.First(day, 1, c, out next), before = CalendarWidget.First(day, -1, c, out next);
                if ((after - first).Days != days || (first - before).Days != next) wrong++;
            }
            Is(wrong, 0, "the months on a PC in " + lang);
        }
        Is(CalendarWidget.First(new DateTime(2026, 12, 15), 0, new System.Globalization.CultureInfo("ar-SA").Calendar, out days), new DateTime(2026, 12, 10), "Rajab 1448 begins");
        Is(CalendarWidget.First(new DateTime(2026, 12, 15), -2, new System.Globalization.GregorianCalendar(), out days) + " " + days, new DateTime(2026, 10, 1) + " 31", "two months back");
        Is(CalendarWidget.First(new DateTime(2026, 12, 15), 900000, new System.Globalization.CultureInfo("ar-SA").Calendar, out days), new DateTime(2026, 12, 10), "past the end of a calendar");
    }
    // Reading the Start menu starts a program and takes most of a second, so it must not happen each time the row is loaded.
    static void StartMenuOnce()
    {
        const System.Reflection.BindingFlags mine = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
        var apps = typeof(AppEntry).GetField("startApps", mine); var read = typeof(AppEntry).GetField("startRead", mine);
        object before = apps.GetValue(null), when = read.GetValue(null);
        var long_ago = new DateTime(2020, 1, 1);
        apps.SetValue(null, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "Paint", @"C:\none\paint.exe" }, { "Notes", @"C:\none\notes.exe" } }); read.SetValue(null, long_ago);
        Is(string.Join(",", AppEntry.StartMenuNames()), "Notes,Paint", "the names as they were read"); Is(AppEntry.StartMenuOld, true, "read long ago");
        string file = Path.Combine(Path.GetTempPath(), "kb-home-row-" + Guid.NewGuid() + ".txt");
        File.WriteAllLines(file, new[] { "# Label | app:Nobody", "", "Paint | app:paint", "A folder | C:\\Windows" });
        Is(AppEntry.Load(file).Count, 2, "apps in the row"); Is((DateTime)read.GetValue(null), long_ago, "the row is loaded without reading the Start menu");
        Is(AppEntry.Unknown("New | app:New one"), true, "an app that is not known yet"); Is(AppEntry.Unknown("Paint|app: Paint "), false, "a known one with spaces"); Is(AppEntry.Unknown("Paint"), false, "half a line");
        File.Delete(file); apps.SetValue(null, before); read.SetValue(null, when);
    }
    static void MenuRows()
    {
        var all = new List<Option> { new Option { Name = "a" }, new Option { Name = "b", Samples = new string[0] }, new Option { Name = "c", Samples = new[] { "one" } } };
        Is(string.Join(",", MenuWindow.Filled(all).Select(o => o.Name)), "a,c", "pictures to choose from, when there are none");
        // Quick settings: the last tile must stand above the last button, or a controller never comes to it.
        Is(string.Join(",", new[] { 100.0, 330, 648, 972, 1700 }.Select(w => SwitchesWidget.InRow(w, 6))), "1,2,4,6,6", "tiles in a row"); Is(SwitchesWidget.InRow(1700, 0), 1, "no tiles");
    }
    // "Something is wrong" must not tell who asks.
    static void ForTheHelper()
    {
        string[] names = { "Annas lille spill", "Kjøkken \"oppe\"", "TV", "寝室", "C:\\spill\\hemmelig", "Ola 192.168.1.20", "İstanbul", "a-b", "🙂 spill", "Stue/gang", "Bodø, Nordland", "%s {0} \\", "Let's Anna" };
        string[] parts = { "anna", "kjøkken", "oppe", "寝", "hemmelig", "ola", "192.168", "stanbul", "stue", "bodø" };
        Func<string, string, bool> has = (text, part) => text.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;
        foreach (string name in names)
            foreach (string line in new[] { name + " cannot be read", "Nothing from " + name, "(" + name + ") is gone", name.ToUpper() + " is gone", "\"" + name + "\": gone", "'" + name + "' gone", "„" + name + "“ gone", name })
            {
                string clean = Report.Clean(line, names);
                Is(has(clean, name) || parts.Any(p => has(clean, p)), false, "a name left out of: " + line + ", which became " + clean);
            }
        Action<string, string> is_ = (line, wanted) => Is(Report.Clean(line, new string[0]), wanted, "cleaned: " + line);
        is_("2026-12-15T09:10:11 System.IO.FileNotFoundException: Could not find file 'C:\\Users\\Anna Berg\\a.txt'.", "2026-12-15T09:10:11 System.IO.FileNotFoundException: Could not find file [name].");
        is_("2026-12-15T09:10:11 System.IO.FileNotFoundException: Finner ikke filen C:\\Users\\Anna Berg\\a.txt.", "2026-12-15T09:10:11 System.IO.FileNotFoundException: Finner ikke filen [folder]");
        is_("2026-12-15T09:10:11 System.Reflection.TargetInvocationException: Failed. ---> System.Exception: Olgas look cannot be read ---> System.Exception: Olga", "2026-12-15T09:10:11 System.Reflection.TargetInvocationException: Failed. ---> System.Exception ---> System.Exception");
        is_("It's in Olga's 'Olga's folder' now", "It's in Olga's [name] now");
        is_("no answer from 192.168.1.20:80, fe80::1c2b:3456%12 or AA:BB:CC:DD:EE:FF", "no answer from [address at home] [address at home] or [address at home]");
        is_("http://olga.local/x and olga-pc.local:80 and olga@example.com", "[link] and [address at home] and [name]");
        is_("token Zq8vLkP0aZs8dFg7hJ2mmm", "token [key]");
        is_("\\\\olga\\felles\\b c", "[folder]");
        is_("2026-12-14T01:14:20 exit code 0xC0000005", "2026-12-14T01:14:20 exit code 0xC0000005");
        is_("Version 1.4.7 of 4.0.30319", "Version 1.4.7 of 4.0.30319");
        is_("   ved HomeWindow.<>c__DisplayClass12_0.<Arrange>b__1(Object sender, EventArgs e)", "   ved HomeWindow.<>c__DisplayClass12_0.<Arrange>b__1(Object sender, EventArgs e)");
        is_("   at BarWindow.Fill() in C:\\Users\\Olga\\BarWindow.cs:line 12", "   at BarWindow.Fill() in [folder]");

        string log = "half a name\r\n" + string.Concat(Enumerable.Range(1, 5).Select(i => "2026-12-1" + i + "T01:02:03 System.InvalidOperationException: Wrong for Annas lille spill\r\nsecond line Olga\r\n   ved System.Collections.X.Get(Int32 i)\r\n   ved System.Linq.Y.Next()\r\n   ved System.Linq.Z.Next()\r\n   ved HomeWindow.Arrange()\r\n\r\n"));
        var told = Report.Errors(log, names);
        Is(told.Count, 12, "three errors with four lines each"); Is(told[0], "2026-12-13T01:02:03 System.InvalidOperationException: Wrong for [name]", "the first of the last three"); Is(told[3], "  ved HomeWindow.Arrange()", "our own part of the program");
        Is(Report.Errors(null, names).Count + Report.Errors("", names).Count + Report.Errors("no date", names).Count, 0, "no errors");

        // A made-up word in every setting there is, and in others.
        var own = new Dictionary<string, object>(); foreach (string key in Look.Standard.Keys) own[key] = "Anna <" + key + ">";
        own["bold"] = true; own["theme"] = "Onyx"; own["board.side@Dashboard"] = new object[] { new Dictionary<string, object> { { "kind", "clock" }, { "x", 0 } }, new Dictionary<string, object> { { "kind", "annas" } }, new Dictionary<string, object> { { "kind", 3 } }, new Dictionary<string, object>(), "anna", null }; own["board.Annas"] = "anna"; own["annas"] = "anna";
        own["private"] = new Dictionary<string, object> { { "notes", "Ring Bestemor\nKjøp melk" }, { "weather", "Bodø, Nordland|67.28|14.4" } };
        string whole = Report.Whole(Report.Parts(own, "2560 x 1440, at 100 %", 65, log, "2026-12-14T01:14:20 exit code 0xC0000005\r\n", names));
        foreach (string part in parts.Where(p => p != "ola").Concat(new[] { "bestemor", "melk", "67.28" })) Is(has(whole, part), false, part + " in the whole text");
        Is(whole.Contains("- theme: Onyx") && whole.Contains("- bold: True") && whole.Contains("- side Dashboard: clock") && whole.Contains("- accent: own") && whole.Contains("KB.Home " + Updates.Version), true, "what the helper needs: " + whole);
        // As the program itself saves them.
        string dir = Path.Combine(Path.GetTempPath(), "kbh-" + Guid.NewGuid()); Directory.CreateDirectory(dir);
        Is(Report.Whole(Report.Parts((Dictionary<string, object>)new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject("{\"board.page\":[{\"kind\":\"mixer\",\"x\":0,\"y\":0,\"w\":4,\"h\":2},{\"kind\":\"open\",\"x\":4,\"y\":0,\"w\":4,\"h\":2}]}"), "", -1, "", "", names)).Contains("- page: mixer, open"), true, "the widgets as they are saved");
        File.WriteAllText(Path.Combine(dir, "games.txt"), "Annas lille spill | C:\\Spill\\a.exe | x\r\n"); File.WriteAllText(Path.Combine(dir, "errors.log"), "første Anna\r\nandre\r\ntredje", new UTF8Encoding(false));
        var hidden = Report.Hidden(dir, own);
        Is(new[] { "Annas lille spill", "Ring Bestemor", "Bodø, Nordland", Environment.UserName }.All(hidden.Contains), true, "what is hidden");
        Is(Report.Tail(Path.Combine(dir, "errors.log"), 16), "andre\r\ntredje", "the end of a file"); Is(Report.Tail(Path.Combine(dir, "errors.log"), 1000).Length, 26, "all of it"); Is(Report.Tail(Path.Combine(dir, "none"), 16), "", "no file");
        Directory.Delete(dir, true);

        // Names made of anything, in lines made of anything. The middle of each must not come out.
        var chance = new Random(20261215); string[] odd = { "\"", "\\", "“", "”", " ", "  ", ":", "/", "C:\\", "http://", "@", ".", "192.168.0.", "ø", "寝", "🙂", "'", "[", "]", "[name]", "-", "é", "7", "(", ")", " ---> ", "System.Exception: ", "   at X.Y(", "ß", "İ", "$1", "{0}", "\\b" };
        Func<int, string> any = most => string.Concat(Enumerable.Range(0, chance.Next(most)).Select(i => odd[chance.Next(odd.Length)]));
        int out_ = 0; string first = "";
        for (int i = 0; i < 20000; i++)
        {
            string name = any(4) + "qzvxk" + any(4), line = any(3) + " " + name + " " + any(3);
            if (has(Report.Clean(line, new[] { name }), "qzvxk")) { if (out_++ == 0) first = name + " in " + line + " became " + Report.Clean(line, new[] { name }); }
        }
        Is(out_, 0, "names made of anything, first " + first);
    }
    static void CopyOfAll()
    {
        string one = Path.Combine(Path.GetTempPath(), "kb-home-copy-" + Guid.NewGuid()), two = one + "-2";
        Directory.CreateDirectory(one); Directory.CreateDirectory(two);
        foreach (string far in new[] { @"\\pc\share", "//pc/share/x.png", "file://pc/x", @"shell:::{208D2C60-3AEA-1069-A2D7-08002B30309D}\\\pc", @"::{208D2C60-3AEA-1069-A2D7-08002B30309D}\\\pc\a", @"shell:NetworkPlacesFolder\\\pc", @"C:\a\\\pc", @"\??\UNC\pc\a", @"search-ms:query=a&crumb=location:\\pc", @" \\pc", @"steam://run\\pc" })
            Is(Copies.Away(far), true, "another PC: " + far);
        foreach (string near in new[] { "", "app:Paint", @"shell:AppsFolder\Microsoft.Paint_8wekyb3d8bbwe!App", "shell:Downloads", "shell:My Pictures", @"C:\Games\a.exe", "D:/Games/a.exe", "https://example.com/a//b", "steam://rungameid/440", "com.epicgames.launcher://apps/a?action=launch", "ms-settings:display" })
            Is(Copies.Away(near), false, "this PC or a web page: " + near);
        Func<string, string> fails = text => { try { Copies.Parse(text); return "nothing"; } catch (Exception e) { return e.Message; } };
        try
        {
            Look.Load(one);
            Look.Set("theme", "Ocean"); Look.Set(Look.Layouts["Cockpit"]); Look.SetPrivate("notes", "milk\n\u00e6gg"); Look.SetPrivate("barPins", "A | app:A\nB | \\\\other\\b.exe"); Look.SetPrivate("photos", @"\\other\photos");
            Look.SaveAs();
            File.WriteAllLines(Path.Combine(one, "apps.txt"), new[] { "# apps", "Files | shell:x", "Far | //other/x.exe", "Near | app:N | file://other/i.ico" });
            File.WriteAllLines(Path.Combine(one, "game-marks.txt"), new[] { "favourite\tmossvalley" }); File.WriteAllText(Path.Combine(one, "play-time.txt"), "mossvalley\t12\t2026-01-01 10:00\r\n");
            string name = Copies.Save(one, one, new DateTime(2026, 1, 2)), next = Copies.Save(one, one, new DateTime(2026, 1, 2));
            Is(name + "/" + next, "KB.Home copy 2026-01-02.json/KB.Home copy 2026-01-02 (2).json", "a copy never replaces another");
            Is(HomeWindow.MenuKey, "Ctrl+Alt+M", "the usual key"); Look.SetPrivate("menuKey", "K"); Is(HomeWindow.MenuKey, "Windows+Ctrl+K", "the other key"); Look.SetPrivate("menuKey", ""); Is(HomeWindow.MenuKey, "Ctrl+Alt+M", "and back");
            Look.Load(two); Look.Set("theme", "Frost"); Look.SetPrivate("notes", "other");
            File.WriteAllText(Path.Combine(two, "games.txt"), "Mine | app:Mine");
            Is(Copies.Use(two, Copies.Read(Path.Combine(one, name))), 4, "what points to another PC is left out");
            Is(Look.Theme.Name + Look.Layout + Look.Private("notes"), "OceanCockpitmilk\n\u00e6gg", "the look and the notes are back");
            Is(Look.Private("barPins") + Look.Private("photos"), "A | app:A", "and the pins without the far one");
            Is(string.Join("/", File.ReadAllLines(Path.Combine(two, "apps.txt"))), "# apps/Files | shell:x", "the apps");
            Is(File.ReadAllText(Path.Combine(two, "games.txt")), "Mine | app:Mine", "a list that is not in the copy stays");
            Is(File.ReadAllLines(Path.Combine(two, "game-marks.txt"))[0], "favourite\tmossvalley", "the favourites"); var timed = new Item { Label = "Mossvalley" }; PlayTime.Fill(two, new[] { timed }); Is(timed.Minutes, 12, "and how long they were played"); PlayTime.Forget();
            Is(string.Join("/", Look.SavedNames()), "Look 1", "the saved looks");
            Look.Load(two); Is(Look.Theme.Name + Look.Private("notes"), "Oceanmilk\n\u00e6gg", "also after a new start");
            Is(Look.Keep(@"..\x", new Dictionary<string, object>()) || Look.Keep("a/b", new Dictionary<string, object>()) || Look.Keep("", new Dictionary<string, object>()), false, "a name cannot lead to another folder");
            foreach (string bad in new[] { "", "{", "[]", "5", "{\"program\":\"KB.Setup\",\"copy\":1,\"look\":{}}", "{\"program\":\"KB.Home\",\"copy\":1}", "{\"program\":\"KB.Home\",\"copy\":\"1\",\"look\":{}}" }) Is(fails(bad), "That file is not a copy from KB.Home", bad);
            Is(fails("{\"program\":\"KB.Home\",\"copy\":2,\"look\":{}}").StartsWith("That copy is from a newer"), true, "a newer one");
            Is(Copies.Use(two, Copies.Parse("{\"program\":\"KB.Home\",\"copy\":1,\"look\":{\"theme\":7,\"private\":{\"notes\":5}},\"lists\":{\"apps.txt\":[1,null]},\"looks\":{\"x\":1}}")), 2, "wrong kinds of values");
            Is(Look.Theme.Name + Look.Private("notes"), "Midnight", "give the standard");
            Look.Undo(); Is(Look.Theme.Name, "Ocean", "and can be undone");
            Is(Directory.Exists(Path.GetDirectoryName(Copies.Downloads())), true, "there is a place for them");
        }
        finally { Directory.Delete(one, true); Directory.Delete(two, true); }
    }
    static void SingleLights()
    {
        Func<string, Dictionary<string, object>> map = t => (Dictionary<string, object>)new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(t);
        Func<object, string> text = o => new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(o);
        var devices = new[] { map("{'id':'keyboard','name':'Keys'}"), map("{'id':'mouse','name':'Mouse'}") };
        var own = map("{'mouse':{'on':false,'brightness':30},'keyboard':{'brightness':null}}");
        var lamps = new[] { map("{'id':'b','name':'Window'}"), map("{'id':'a','name':'Desk'}"), map("{'id':'c','name':'Hall'}") };
        var hue = map("{'a':{'included':true,'brightness':20},'b':{'included':true},'c':{'included':false},'d':{}}");
        List<Lights.Light> all = Lights.Read(devices, own, lamps, hue, 80);
        Is(string.Join("/", all.Select(l => l.Name + " " + l.On + " " + l.Brightness + " " + l.Single)), "Keys True 80 False/Mouse False 30 False/Hue lamps True 50 False/Desk True 20 True/Window True 80 True", "each light with its own brightness");
        Is(Lights.Read(devices, own, lamps, map("{'a':{'included':true}}"), 80).Count, 3, "a single lamp is not shown twice");
        Is(Lights.Read(devices, own, new Dictionary<string, object>[0], map("{}"), 80).Count, 2, "without Hue");
        Is(text(Lights.Dimmed(all[0], 70, 80)), "{\"devices\":{\"keyboard\":{\"on\":true,\"brightness\":70}}}", "dim one");
        Is(text(Lights.Dimmed(all[0], 80, 80)), "{\"devices\":{\"keyboard\":{\"on\":true,\"brightness\":null}}}", "as bright as the room: it follows the room again");
        Is(text(Lights.Dimmed(all[2], -5, 80)), "{\"hue\":{\"a\":{\"on\":true,\"brightness\":1},\"b\":{\"on\":true,\"brightness\":1}}}", "all lamps, and never below 1");
        Is(text(Lights.Dimmed(new Lights.Light { Kind = "hue", Ids = new[] { "a", "b" }, Lit = new[] { "b" } }, 40, 80)), "{\"hue\":{\"b\":{\"on\":true,\"brightness\":40}}}", "one that was switched off stays off");
        Is(text(Lights.Dimmed(new Lights.Light { Kind = "hue", Ids = new[] { "a", "b" }, Lit = new string[0] }, 40, 80)).Contains("\"a\""), true, "when all are off, all come on");
    }
    // Asks the real card of this PC, if it has one. Nothing is changed by that.
    static void GraphicsCards()
    {
        double work; uint heat;
        Cards.Read(out work, out heat);
        Is(work + " " + heat, "-1 0", "nothing is known the first time, as it is a share of the time between two looks");
        System.Threading.Thread.Sleep(50);
        Cards.Read(out work, out heat);
        Is(Cards.Any ? work >= 0 && work <= 100 && heat <= 150 : work == -1 && heat == 0, true, "a share and degrees that can be true: " + work + ", " + heat);
    }
    // An upright bar on low screens, with more programs than there is room for: nothing lies over anything, and all of it fits.
    static void LowScreens()
    {
        string dir = Path.Combine(Path.GetTempPath(), "kb-home-low-" + Guid.NewGuid());
        Directory.CreateDirectory(dir);
        Look.Load(dir);
        try
        {
            foreach (string place in new[] { "Left", "Bottom" })
            foreach (string shape in new[] { "Full width", "Floating", "Islands" })
            foreach (string side in new[] { "Left", "Centre", "Right" })
            foreach (double length in place == "Left" ? new double[] { 720, 864, 1080 } : new double[] { 1280, 1536, 1920 })
            {
                Look.Set("barPlace", place); Look.Set("barShape", shape); Look.Set("barSide", side);
                var programs = new StackPanel();
                for (int i = 0; i < BarWindow.Room(length - 270, 50); i++) programs.Children.Add(new Border { Width = 48, Height = 48 });
                var first = new StackPanel { Orientation = BarWindow.Along }; var last = new StackPanel { Orientation = BarWindow.Along };
                for (int i = 0; i < 2; i++) first.Children.Add(new Border { Width = 44, Height = 44 });
                last.Children.Add(new Border { Width = place == "Left" ? 46 : 260, Height = place == "Left" ? 321 : 46 });   // every button, the time and the date, as measured
                var bar = (FrameworkElement)BarWindow.Join(first, programs, last);
                bool wide = shape == "Full width", up = BarWindow.Upright;
                bar.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                double needs = up ? bar.DesiredSize.Height : bar.DesiredSize.Width;
                Size all = up ? new Size(58, wide ? length : needs) : new Size(wide ? length : needs, 58);
                bar.Measure(all); bar.Arrange(new Rect(all)); bar.UpdateLayout();
                Func<FrameworkElement, double[]> span = e => { Rect r = e.TransformToAncestor(bar).TransformBounds(new Rect(e.RenderSize)); return up ? new[] { r.Top, r.Bottom } : new[] { r.Left, r.Right }; };
                double[] a = span(first), b = span(programs), c = span(last);
                string what = place + ", " + shape + ", " + side + ", " + length + ": " + string.Join(" ", a.Concat(b).Concat(c).Select(n => Math.Round(n)));
                Is(needs <= length, true, "fits " + needs + " " + what);
                Is(a[1] <= b[0] + 0.6 && (b[1] <= c[0] + 0.6 || c[1] <= a[0] + 0.6), true, "apart " + what);
                Is(Math.Min(a[0], c[0]) >= -0.6 && Math.Max(b[1], c[1]) <= (up ? all.Height : all.Width) + 0.6, true, "within " + what);
            }
        }
        finally { Look.Set("barPlace", "Bottom"); Look.Set("barShape", "Floating"); Directory.Delete(dir, true); }
    }

    static void EdgeOfScreens()
    {
        var right = new System.Drawing.Rectangle(2560, 444, 1920, 1080);   // a smaller screen, lower than the main one
        Func<int, int, bool, bool> at = (x, y, seen) => BarWindow.AtEdge(new System.Drawing.Point(x, y), right, seen, 82);
        Is(at(3000, 1523, false), true, "the last row of that screen");
        Is(at(3000, 1500, false) || at(2500, 1523, false) || at(3000, 1439, false), false, "higher up, or on another screen");
        Is(at(3000, 1500, true), true, "still near the bar, once it shows");
        Is(at(3000, 1400, true), false, "and away from it");
        // At the other edges, each with the row or column that counts.
        var spots = new Dictionary<string, int[]> { { "Left", new[] { 2560, 1000, 2570, 1000 } }, { "Right", new[] { 4479, 1000, 4470, 1000 } }, { "Top", new[] { 3000, 444, 3000, 450 } } };
        string dir = Path.Combine(Path.GetTempPath(), "kb-home-edges-" + Guid.NewGuid());
        Directory.CreateDirectory(dir);
        Look.Load(dir);
        foreach (var s in spots)
        {
            Look.Set("barPlace", s.Key);
            Is(at(s.Value[0], s.Value[1], false) + " " + at(s.Value[2], s.Value[3], false), "True False", "the mouse at the edge: " + s.Key);
            Is(BarWindow.AtEdge(new System.Drawing.Point(s.Value[2], s.Value[3]), right, false, 82, 11), true, "near is enough where another screen begins: " + s.Key);
        }
        Look.Set("barPlace", "Bottom");
        Directory.Delete(dir, true);
        Func<int, string> part = edge => { Native.RECT r = KeptSpace.Part(right, edge, 10, 70); return r.left + "," + r.top + "," + r.right + "," + r.bottom; };
        Is(part(0), "2570,444,2630,1524", "what is kept at the left"); Is(part(1), "2560,454,4480,514", "at the top");
        Is(part(2), "4410,444,4470,1524", "at the right"); Is(part(3), "2560,1454,4480,1514", "at the bottom");
        Is(BarWindow.Stacked("08:57", true).Replace("\n", "/"), "08/57", "the time on an upright bar"); Is(BarWindow.Stacked("9:05 PM", true).Replace("\n", "/"), "9/05/PM", "with the half of the day");
        Is(BarWindow.Stacked("09.05", true).Replace("\n", "/"), "09/05", "with a point between"); Is(BarWindow.Stacked("man. 14. des.", false).Replace("\n", "/"), "man/14/des", "the date on it");
    }
    static void FolderOnBar()
    {
        Is(string.Join(" | ", BarFolder.Entry("C:\\Users\\me\\Downloads")), "Downloads | C:\\Users\\me\\Downloads\\", "a folder");
        Is(string.Join(" | ", BarFolder.Entry("D:\\")), "D: | D:\\", "a whole drive");
        Is(BarFolder.Entry("C:\\#1 best")[0] + BarFolder.Entry("C:\\#")[0], "1 bestFolder", "a name that would be read as a remark");
        Is(new[] { "C:\\a\\", "\\\\pc\\a\\", "C:\\a.exe", "app:Paint", "shell:AppsFolder\\x", "", null }.Select(p => BarFolder.Is(p) ? "1" : "0").Aggregate((a, b) => a + b), "1100000", "what is a folder");
        Is(Ui.Quoted("D:\\") + " " + Ui.Quoted("C:\\my files\\") + " " + Ui.Quoted("\\\\pc\\a"), "D:\\ \"C:\\my files\" \"\\\\pc\\a\"", "a folder as Explorer reads it");
        Is(BarFolder.Away("\\\\pc\\a\\") + " " + BarFolder.Away(Path.GetTempPath()), "True False", "on another PC");
        string dir = Path.Combine(Path.GetTempPath(), "kbhome-folder-" + System.Diagnostics.Process.GetCurrentProcess().Id);
        Directory.CreateDirectory(Path.Combine(dir, "inner"));
        try
        {
            DateTime now = DateTime.UtcNow;
            Action<string, int> put = (name, hours) => { string f = Path.Combine(dir, name); File.WriteAllText(f, ""); File.SetCreationTimeUtc(f, now.AddHours(-hours)); File.SetLastWriteTimeUtc(f, now.AddHours(-hours)); };
            put("old.txt", 50); put("song.MP3", 3); put("film.mkv", 2); put("half.crdownload", 0); put("secret.txt", 0); put("bare", 5);
            File.SetAttributes(Path.Combine(dir, "secret.txt"), FileAttributes.Hidden);
            File.SetCreationTimeUtc(Path.Combine(dir, "old.txt"), now.AddHours(-1));   // an old file that was downloaded an hour ago
            Directory.SetCreationTimeUtc(Path.Combine(dir, "inner"), now.AddHours(-4)); Directory.SetLastWriteTimeUtc(Path.Combine(dir, "inner"), now.AddHours(-4));
            Is(string.Join(" ", BarFolder.Newest(dir, 9).Select(f => f.Name)), "old.txt film.mkv song.MP3 inner bare", "the newest first, without hidden and unfinished ones");
            Is(string.Join(" ", BarFolder.Newest(dir, 9).Select(f => ((int)f.Glyph[0]).ToString("X"))), "E8A5 E714 E8D6 E8B7 E8A5", "a sign for each kind");
            Is(BarFolder.Newest(dir, 2).Count, 2, "no more than there is room for");
        }
        finally { Directory.Delete(dir, true); }
    }
    // Files in the app menu, with made-up ones. The index of Windows itself is tried in .work, as it is different on every PC.
    static void FilesByName()
    {
        Func<string, string> words = q => string.Join(",", FileSearch.Words(q));
        Is(words("annual report-2026.pdf"), "annual,report,2026,pdf", "words as the index cuts them");
        Is(words("my_file c++ 50%"), "my,file,c,50", "signs fall away");
        Is(words("a'b\"c*d%e_f[g]h;--"), "a,b,c,d,e,f,g,h", "nothing that means something in a question");
        Is(words(" ' \" * % ") + words("") + words("!?"), "", "no words at all");
        Is(words("blåbær 日本 हिन्दी"), "blåbær,日本,हिन्दी", "words in other languages stay whole");
        Is(words("bla\u030abær"), "blåbær", "a letter in two parts becomes one");
        Is(FileSearch.Words(new string('a', 500))[0].Length + " " + FileSearch.Words(string.Join(" ", Enumerable.Repeat("a", 99))).Count, "60 8", "not endless");
        Is(FileSearch.Question(FileSearch.Words("re'p x"), false).Contains("CONTAINS(System.FileName, '\"re*\" AND \"p*\" AND \"x*\"')"), true, "the question");
        Is(FileSearch.Question(FileSearch.Words("ph%o"), true).Contains("System.FileName LIKE '%ph%' AND System.FileName LIKE '%o%'"), true, "the question for the middle of words");
        Is(FileSearch.PathOf("file:C:/Users/me/My file's #1 100%.txt"), "C:\\Users\\me\\My file's #1 100%.txt", "where it is");
        Is(FileSearch.PathOf("file:///D:/a") + " " + FileSearch.PathOf("file://pc/share/a") + " " + (FileSearch.PathOf("mapi://x") ?? FileSearch.PathOf(null) ?? "none"), "D:\\a \\\\pc\\share\\a none", "other ways to write it");

        string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        foreach (string p in new[] { windows + "\\notepad.exe", "C:\\Users\\me\\AppData\\Local\\x.txt", "C:\\Users\\me\\.config\\x.txt", "D:\\web\\node_modules\\x\\readme.md", "D:\\$RECYCLE.BIN\\x.txt", "C:\\a\\~$letter.docx", "C:\\a\\film.mkv.part" }) Is(FileSearch.Clutter(p, 0), true, "not for people: " + p);
        foreach (string p in new[] { "C:\\Users\\me\\Documents\\x.txt", "D:\\Appdata notes.txt", "C:\\a\\~x.txt", "C:\\a\\b.partial notes.txt", windows + " notes\\x.txt", "D:\\x" }) Is(FileSearch.Clutter(p, 0), false, "for people: " + p);
        Is(FileSearch.Clutter("C:\\a\\x.txt", FileAttributes.Hidden) && FileSearch.Clutter("C:\\a\\x.txt", FileAttributes.System | FileAttributes.Archive), true, "hidden ones");

        var day = new DateTime(2026, 1, 1);
        Func<string, int, FileSearch.Hit> hit = (path, age) => new FileSearch.Hit { Path = path.TrimEnd('\\'), Name = Path.GetFileName(path.TrimEnd('\\')), Folder = path.EndsWith("\\"), Changed = day.AddDays(-age) };
        Func<string, string, string> best = (query, all) => string.Join(" ", FileSearch.Best(all.Split(' ').Select((p, i) => hit("C:\\x\\" + p.Replace('+', ' '), i)), query).Select(h => h.Name.Replace(' ', '+')));
        Is(best("rep", "old+report.pdf report.pdf unreported.txt"), "report.pdf old+report.pdf unreported.txt", "the one that begins with it first");
        Is(best("rep", "rep2.pdf rep1.pdf Reports\\"), "rep2.pdf rep1.pdf Reports", "then the newest");
        Is(best("rep", "rep.exe rep.xyz rep.pdf rep.lnk"), "rep.pdf rep.exe rep.xyz rep.lnk", "programs last, and with them what is not known");
        Is(best("rep", "report.json my+report.docx"), "my+report.docx report.json", "a letter before a file of a program");
        Is(best("my file", "my_file.txt"), "my_file.txt", "_ is a space"); Is(FileSearch.Fit("my_file.txt", "file"), 1, "and begins a word");
        Is(FileSearch.Best(new[] { hit("C:\\x\\a.txt", 1), hit("c:\\X\\A.txt", 1) }, "a").Count, 1, "once each");
        Is(FileSearch.Best(Enumerable.Range(0, 99).Select(i => hit("C:\\x\\a" + i + ".txt", i)), "a").Count < 20, true, "not all of them");
        Is(FileSearch.Best(FileSearch.Places().Keys.Select(p => hit(p + "\\", 1)), "d").Count, 0, "Documents and the like are in the menu already");
        Is(FileSearch.Shown(hit("C:\\x\\Game.lnk", 0)) + FileSearch.Shown(hit("C:\\x\\a.txt", 0)) + FileSearch.Shown(hit("C:\\x\\x.lnk\\", 0)), "Gamea.txtx.lnk", "the ending of a shortcut does not show");
        Is(FileSearch.Shown(hit("C:\\x\\Bill.pdf.lnk", 0)), "Bill.pdf.lnk", "but a shortcut never looks like a bill");
        Is(string.Join(" ", new[] { "a.lnk", "a.pdf.url", "a.js", "a.EXE", "a.pdf", "a", "a\\" }.Select(n => ((int)FileSearch.Glyph(hit("C:\\x\\" + n, 0))[0]).ToString("X"))), "E74C E74C E74C E74C E8A5 E8A5 E8B7", "what runs has the sign of a program");
        string own = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        Is(FileSearch.Clutter(own + "\\Documents\\x.txt", 0) + " " + FileSearch.Clutter(own + "\\AppData\\x.txt", 0) + " " + FileSearch.Clutter(own + "\\.ssh\\x.txt", 0), "False True True", "the person's own folder");

        var places = new Dictionary<string, string> { { "C:\\Users\\me\\Documents", "Dokumenter" }, { "C:\\Users\\me\\Documents\\Pictures", "Bilder" } };
        Func<string, string> where = p => FileSearch.Where(p, places, "C:\\Users\\me");
        Is(where("C:\\Users\\me\\Documents\\a.txt") + "|" + where("c:\\users\\me\\documents\\Taxes\\2025\\a.txt"), "Dokumenter|Dokumenter \u203a Taxes \u203a 2025", "in the words of Windows");
        Is(where("C:\\Users\\me\\Documents\\Pictures\\a.png") + "|" + where("C:\\Users\\me\\Documents2\\a.txt"), "Bilder|Documents2", "the nearest one");
        Is(where("D:\\a.txt") + "|" + where("D:\\x\\a.txt") + "|" + where("C:\\Users\\me\\a.txt") + "|" + where("\\\\pc\\share\\a.txt"), "D:|D: \u203a x|C: \u203a Users \u203a me|pc \u203a share", "elsewhere");

        string dir = Path.Combine(Path.GetTempPath(), "kbhome-files-" + System.Diagnostics.Process.GetCurrentProcess().Id);
        Directory.CreateDirectory(Path.Combine(dir, "in", "deep")); Directory.CreateDirectory(Path.Combine(dir, ".git"));
        try
        {
            foreach (string f in new[] { "a.txt", "half.crdownload", "secret.txt", ".git\\b.txt", "in\\c.txt", "in\\deep\\æøå 日本.txt" }) File.WriteAllText(Path.Combine(dir, f), "");
            File.SetAttributes(Path.Combine(dir, "secret.txt"), FileAttributes.Hidden);
            using (var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", "/c mklink /J \"" + Path.Combine(dir, "in", "ring") + "\" \"" + dir + "\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })) p.WaitForExit();
            Is(Directory.Exists(Path.Combine(dir, "in", "ring", "in")), true, "a folder that leads back");
            Func<string[], int, Func<bool>, string> walk = (from, most, stop) => string.Join(" ", FileSearch.Walk(from, most, TimeSpan.FromSeconds(9), stop).Select(h => h.Path.Substring(dir.Length + 1).Replace(' ', '+')).OrderBy(n => n, StringComparer.Ordinal));
            string all = "a.txt in in\\c.txt in\\deep in\\deep\\æøå+日本.txt in\\ring";
            Is(walk(new[] { dir }, 999, () => false), all, "read without the index");
            Is(walk(new[] { dir, Path.Combine(dir, "in"), Path.Combine(dir, "none") }, 999, () => false).Split(' ').Distinct().Count(), 6, "also with one folder in another, and one that is gone");
            Is(walk(new[] { dir }, 2, () => false).Split(' ').Length + " " + walk(new[] { dir }, 999, () => true).Length, "2 0", "stops at the limit, and when the menu closes");
            Directory.Delete(Path.Combine(dir, "in", "ring"));   // only the sign that leads back
        }
        finally { Directory.Delete(dir, true); }
    }

    [System.Runtime.InteropServices.DllImport("shlwapi.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern bool AssocIsDangerous(string ending);

    // What a file may do when it is opened, and how its name is written.
    static void WhatMayRun()
    {
        // What Windows itself calls dangerous is never taken for harmless here.
        foreach (string list in new[] { "known", "texts" })
        {
            object all = Get(typeof(FileKind), null, list);
            foreach (string e in all is Dictionary<string, string> ? ((Dictionary<string, string>)all).Keys : (IEnumerable<string>)all) Is(AssocIsDangerous(e), false, e + " is harmless to Windows as well");
        }
        foreach (string e in "exe com scr pif bat cmd ps1 psm1 vbs vbe js jse wsf wsh hta msi msp mst msc cpl reg lnk url jar py pyw rb pl sh appref-ms application appx msix appinstaller msixbundle settingcontent-ms library-ms search-ms searchconnector-ms iqy slk rdp chm hlp inf scf website gadget diagcab theme themepack iso img vhd vhdx docm xlsm pptm dotm xlam one ahk xll sct wsc ps1xml rgs printerexport dll sys xyz EXE Scr".Split(' '))
            Is(FileKind.MayRun("a." + e) + FileKind.Sign("a." + e), "True" + FileKind.Program, "." + e + " may run");
        foreach (string name in new[] { "a.pdf.exe", "evil.exe.", "evil.exe ", "a.pdf ", "a.txt.lnk" }) Is(FileKind.MayRun(name), true, "\u201c" + name + "\u201d may run");
        foreach (string e in "pdf docx xlsx pptx txt jpg PNG mp3 m3u mkv zip 7z html blend psd ai kra stl step dwg f3d prproj als flp aup3 ttf epub json ini cs log".Split(' ')) Is(FileKind.MayRun("a." + e), false, "." + e + " opens as before");
        Is(FileKind.MayRun("README") || FileKind.MayRun(""), false, "Windows asks what to open it with");

        Is(FileKind.Shown("Bill \u202Efdp.exe") + FileKind.Shown("a\u200Eb\u200Fc\u2066d\u2067e\u2068f\u2069g\u202Ah\u202Bi\u202Cj\u202Dk\u061Cl"), "Bill fdp.exeabcdefghijkl", "no sign that turns a name around");
        Is(FileKind.Shown("blåbær 日本 हिन्दी ‍👨‍👩‍👧.pdf"), "blåbær 日本 हिन्दी ‍👨‍👩‍👧.pdf", "other languages stay whole");
        string cut = FileKind.Shown("Invoice for the holiday in the mountains 2026.pdf.exe", 40);
        Is(cut.Length + cut.Substring(cut.Length - 8), "40.pdf.exe", "the ending is still there when a name is cut: " + cut);
        foreach (string name in new[] { string.Concat(Enumerable.Repeat("😀", 40)) + ".txt", "x" + string.Concat(Enumerable.Repeat("😀", 40)), new string('a', 90) + "." + new string('b', 90), "Well. " + new string('c', 90) })
            for (int most = 34; most < 42; most++)
            {
                string shown = FileKind.Shown(name, most);
                Is(shown.Length <= most && shown.Length > most - 3 && !shown.Where((c, i) => char.IsHighSurrogate(c) && (i + 1 == shown.Length || !char.IsLowSurrogate(shown[i + 1])) || char.IsLowSurrogate(c) && (i == 0 || !char.IsHighSurrogate(shown[i - 1]))).Any(), true, "cut to " + most + ": " + shown);
            }
        Is(FileKind.Shown("short.txt", 40), "short.txt", "a short one stays whole");

        // A shortcut the person has on the desktop opens. One in another folder, or from the web, is shown first.
        string dir = Path.Combine(Path.GetTempPath(), "kb-home-test-" + Guid.NewGuid());
        Directory.CreateDirectory(Path.Combine(dir, "Downloads"));
        try
        {
            Func<string, FileSearch.Hit> hit = name => { File.WriteAllText(Path.Combine(dir, name), "x"); return new FileSearch.Hit { Path = Path.Combine(dir, name), Name = Path.GetFileName(name) }; };
            Func<FileSearch.Hit, bool> opens = h => { h.Own = FileSearch.OnDesktop(h, @"C:\none", dir); return FileSearch.Opens(h); };
            Is(opens(hit("Game.lnk")) + " " + opens(hit("Shop.url")) + " " + opens(hit(@"Downloads\Game.lnk")) + " " + opens(hit("tool.exe")) + " " + opens(hit("list.txt")), "True True False False True", "what a press opens at once");
            FileSearch.Hit web = hit("Prize.lnk");
            using (var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", "/c echo [ZoneTransfer]> \"" + web.Path + ":Zone.Identifier\"") { UseShellExecute = false, CreateNoWindow = true })) p.WaitForExit();
            Is(opens(web), false, "a shortcut from the web, saved on the desktop");
            Is(FileSearch.Opens(new FileSearch.Hit { Path = @"C:\x\a.exe", Name = "a.exe", Folder = true }), true, "a folder with such a name is a folder");
        }
        finally { Directory.Delete(dir, true); }
    }

    // Texts, files and answers from others: they never lead to another PC, and never take all the memory or time there is.
    static void FromOthers()
    {
        foreach (string bad in new[] { null, "", @"\\far\share\a.png", "//far/a.png", @"\a.png", @"C:\a.png", "C:a.png", @"..\a.png", @"x\..\..\a.png", "x/../../a.png", "a\0.png", "http://far/a.png" }) Is(Files.Inside(@"D:\game", bad), null, "no file from " + bad);
        Is(Files.Inside(@"D:\game", @"art\logo.png") + Files.Inside(@"D:\game", "logo..big.png"), @"D:\game\art\logo.pngD:\game\logo..big.png", "a file inside");

        string dir = Path.Combine(Path.GetTempPath(), "kb-home-test-" + Guid.NewGuid()), before = (string)Get(typeof(Wallpapers), null, "workshop");
        Directory.CreateDirectory(Path.Combine(dir, "looks")); Directory.CreateDirectory(Path.Combine(dir, "77"));
        try
        {
            Look.Load(dir);
            string small = "{\"accent\":\"Teal\",\"title\":\"Sea\"}", large = "{\"accent\":\"Teal\",\"title\":\"Sea\",\"x\":" + new string(' ', 9000000) + "1}";
            Func<string, string> look = text => { File.WriteAllText(Path.Combine(dir, "looks", "one.json"), text); return Look.Read("one", true) == null ? "not read" : "read"; };
            Is(look(small) + ", " + look(large), "read, not read", "a saved look without end");
            Put(typeof(Wallpapers), null, "workshop", dir);
            Func<string, string> title = text => { File.WriteAllText(Path.Combine(dir, "77", "project.json"), text); try { return (string)typeof(Wallpapers).GetMethod("Name", Within).Invoke(null, new object[] { "77" }); } catch (System.Reflection.TargetInvocationException e) { return e.InnerException.GetType().Name; } };
            Is(title(small) + ", " + title(large), "Sea, InvalidDataException", "a wallpaper's own words without end");
            File.WriteAllText(Path.Combine(dir, "copy.json"), new string(' ', 2000001));
            string said = ""; try { Copies.Read(Path.Combine(dir, "copy.json")); } catch (Exception e) { said = e.Message; }
            Is(said, "That file is not a copy from KB.Home", "a copy without end");
        }
        finally { Put(typeof(Wallpapers), null, "workshop", before); Look.Load(Path.GetTempPath() + Guid.NewGuid()); Directory.Delete(dir, true); }

        string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        foreach (string tool in new[] { "taskmgr.exe", "shutdown.exe", "control.exe", "explorer.exe" }) Is(Ui.Tool(tool).StartsWith(windows + "\\", StringComparison.OrdinalIgnoreCase) && File.Exists(Ui.Tool(tool)), true, tool + " by its full path");
        foreach (string other in new[] { "no-such-program.exe", @"C:\x\a.exe", @"x\taskmgr.exe", "ms-settings:display", "shell:Downloads", "steam://rungameid/1", "taskmgr" }) Is(Ui.Tool(other), other, other + " stays as it is");

        Is(WeatherWidget.Address("Bergen|60.39|-5.32", false).Contains("latitude=60.39&longitude=-5.32&current="), true, "where the weather is asked for");
        Is(WeatherWidget.Address("x|1&a=b#|2 /?", false).Contains("latitude=1%26a%3Db%23&longitude=2%20%2F%3F&current="), true, "a place from someone else adds nothing to the question");
    }

    static string TextsOf(DependencyObject o) { return string.Join("", (o is TextBlock ? new[] { "|" + ((TextBlock)o).Text } : new string[0]).Concat(LogicalTreeHelper.GetChildren(o).OfType<DependencyObject>().Select(TextsOf))); }

    // What a widget without anything says fits inside it in every size it can have, and a bar at the edge has its room on the page.
    static void NothingYet()
    {
        string dir = Path.Combine(Path.GetTempPath(), "kbhome-nothing-" + System.Diagnostics.Process.GetCurrentProcess().Id);
        Directory.CreateDirectory(dir); Look.Load(dir); File.WriteAllText(Path.Combine(dir, "windows-taskbar"), "");
        try
        {
            System.Threading.SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());   // the home screen asks for the music beside the window
            var home = new HomeWindow(dir, 1920, 1080);
            var board = new Board(home, "side");
            foreach (string id in new[] { "notes", "photos", "games", "weather" })
            {
                WidgetKind kind = Widgets.Find(id);
                for (int w = kind.MinW; w <= 8; w++) for (int h = kind.MinH; h <= 4; h++)
                {
                    Widget one = kind.Make(); one.Enter(board, new Spot { Kind = id, W = w, H = h }); one.Tick();
                    var inside = (FrameworkElement)one.Frame.Child;
                    double wide = Cells.Width(w) - 2 * one.Frame.Padding.Left, high = Cells.Height(h) - 2 * one.Frame.Padding.Top;
                    string words = TextsOf(inside);
                    if (id != "weather") Is(words.Contains("|" + kind.Name + "|"), true, id + " says what it is, " + w + " by " + h);
                    foreach (FrameworkElement part in new[] { inside }.Concat(Below(inside)).Where(e => e is StackPanel))
                    {
                        part.Measure(new Size(wide, double.PositiveInfinity));
                        if (part.DesiredSize.Height > high + 1 || part.DesiredSize.Width > wide + 1) Is(part.DesiredSize + "", wide + " x " + high, id + " fits, " + w + " by " + h);
                    }
                    passed++;
                    one.Leave();
                }
            }
            BarWindow bar = home.Bar;
            Is(bar.Foot, 0.0, "no bar, no room for it");
            File.Delete(Path.Combine(dir, "windows-taskbar")); typeof(BarWindow).GetField("enabled", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(bar, null);
            foreach (string when in new[] { "Always", "At the edge", "With the app menu" })
            {
                Look.Set("barShow", when);
                Look.Set("barPlace", "Bottom"); Is((bar.Foot > 0) + " " + bar.Flank, when != "With the app menu" ? "True 0" : "False 0", "room below, " + when);
                Look.Set("barPlace", "Left"); Is(bar.Foot + " " + (bar.Flank > 0), when != "With the app menu" ? "0 True" : "0 False", "room beside, " + when);
            }
        }
        finally { Directory.Delete(dir, true); }
    }
    static IEnumerable<FrameworkElement> Below(DependencyObject o) { return LogicalTreeHelper.GetChildren(o).OfType<FrameworkElement>().SelectMany(e => new[] { e }.Concat(Below(e))); }

    static void BesideTheApps()
    {
        const string auto = "Microsoft.AutoGenerated.{0D2F5B1C-0000-0000-0000-000000000000}";
        foreach (string name in new[] { "Player Help", "Player website", "Add a new virtual network adapter", "App Recovery", "Release Notes", "Read me" }) Is(AppEntry.Aside(name, auto), true, name + " is beside the apps");
        foreach (string name in new[] { "Control Panel", "Helper", "Rust Game", "Recover It" }) Is(AppEntry.Aside(name, auto), false, name + " stays");
        foreach (string file in new[] { "guide.chm", "GUIDE.PDF", "start.html", "licence.txt" }) Is(AppEntry.Aside("Player", @"C:\none\" + file), true, file + " is a paper");
        // An app by the same name stays, and so does a game: Steam puts those there as addresses.
        Is(AppEntry.Aside("Help Desk", @"C:\none\desk.exe") || AppEntry.Aside("Recovery", "Vendor.Recovery_abc!App") || AppEntry.Aside("A game", @"C:\none\A game.url"), false, "apps and games stay");
        Is(AppEntry.Aside("Player website", @"C:\none\Player.url"), true, "an address that says it is one");
    }

    // What the app menu does with them. The last of all, as the home screen it makes goes on listening to what other tests change.
    static void FilesInTheMenu()
    {
        const System.Reflection.BindingFlags mine = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance, shared = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
        string dir = Path.Combine(Path.GetTempPath(), "kbhome-filemenu-" + System.Diagnostics.Process.GetCurrentProcess().Id);
        Directory.CreateDirectory(dir); Look.Load(dir);
        var apps = typeof(AppEntry).GetField("startApps", shared); object before = apps.GetValue(null);
        var source = FileSearch.Source;
        try
        {
            apps.SetValue(null, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "Paint", @"C:\none\paint.exe" }, { "Notes", @"C:\none\notes.exe" } });
            System.Threading.SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
            FileSearch.AtOnce = true;
            var menu = new AppsWindow(new HomeWindow(dir, 1920, 1080));
            typeof(AppsWindow).GetMethod("Shape", mine).Invoke(menu, null); menu.Fill();
            Func<string, object> field = name => typeof(AppsWindow).GetField(name, mine).GetValue(menu);
            Func<object, string, string> of = (tile, name) => tile == null ? "none" : (string)tile.GetType().GetField(name).GetValue(tile);
            Func<string> rows = () => string.Join(",", ((System.Collections.IEnumerable)field("shown")).Cast<object>().Where(t => of(t, "File") != null).Select(t => of(t, "Name")));
            Func<string> order = () => string.Join(",", ((System.Collections.IEnumerable)field("shown")).Cast<object>().Where(t => of(t, "Setting") == null).Select(t => of(t, "Name")));   // without the settings
            Func<string> chosen = () => of(field("chosen"), "Name");
            Func<string> line = () => ((TextBlock)field("hint")).Text;
            Action<int, int> move = (x, y) => typeof(AppsWindow).GetMethod("Move", mine).Invoke(menu, new object[] { x, y });
            ((TextBlock)field("hint")).Text = "Type to search    Arrows to choose    Enter to open    Esc to close";
            var asked = new List<string>();
            Func<string, FileSearch.Hit> hit = name => new FileSearch.Hit { Path = "C:\\x\\" + name, Name = name, Where = "x" };
            string[] lies = { "Paint plan.docx", "Paint.lnk", "holiday.jpg", "holiday plan.docx", "Holiday.lnk" };
            FileSearch.Source = delegate(string q, bool inside)
            {
                lock (asked) asked.Add(q + (inside ? "+" : ""));
                return new FileSearch.Answer { Hits = lies.Where(n => n.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0).Select(hit).ToList() };
            };
            menu.Type("pai");
            Is(order(), "Paint,Paint plan.docx,Search in Explorer,Search with Google", "files stand between the apps and what is always last");
            Is(chosen() + " " + line().Contains("Ctrl"), "Paint False", "an app that fits is still the first");
            // The settings that fit stand by themselves: the name of the choice, and under it where it is. Nothing is cut off either.
            foreach (string q in new[] { "size", "wall", "kb." })
            {
                menu.Type(q);
                List<object> set = ((System.Collections.IEnumerable)field("shown")).Cast<object>().Where(t => of(t, "Setting") != null).ToList();
                Is(string.Join(",", set.Select(t => of(t, "Setting") + "/" + of(t, "Name"))), string.Join(",", ((HomeWindow)field("home")).Menu.Find(q).Where(f => f.Item1 != "Apps").Select(f => f.Item1 + "/" + f.Item2)), "the settings for " + q);
                Is(set.All(t => TextsOf((DependencyObject)t.GetType().GetField("Box").GetValue(t)).EndsWith("|" + of(t, "Name") + "|" + of(t, "Setting"))), true, "each says its name and its section");
            }
            // The papers that lie beside the apps are not in the list, but a search finds them, after the apps.
            apps.SetValue(null, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "Paint", @"C:\none\paint.exe" }, { "A Paint manual", @"C:\none\paint.chm" } });
            menu.Fill(); menu.Type(""); Is(order().EndsWith(",Paint"), true, "only the app is in the list");
            menu.Type("pai"); Is(order(), "Paint,A Paint manual,Paint plan.docx,Search in Explorer,Search with Google", "and both are found");
            apps.SetValue(null, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "Paint", @"C:\none\paint.exe" }, { "Notes", @"C:\none\notes.exe" } }); menu.Fill();
            menu.Type("hol");
            Is(rows() + " > " + chosen(), "holiday.jpg,holiday plan.docx,Holiday > holiday.jpg", "with no app, the first file is the one that Enter opens");
            Is(line().Contains("Ctrl+Enter"), true, "and the line at the bottom says what can be done");
            // What may run is shown in its folder first, and the row says so. A document, and a shortcut on the desktop, open.
            Func<string, object> row = name => ((System.Collections.IEnumerable)field("shown")).Cast<object>().Single(t => of(t, "File") != null && of(t, "Name") == name);
            Func<object, string, object> part = (tile, name) => tile.GetType().GetField(name).GetValue(tile);
            Func<DependencyObject, IEnumerable<string>> texts = null;
            texts = o => (o is TextBlock ? new[] { ((TextBlock)o).Text } : new string[0]).Concat(LogicalTreeHelper.GetChildren(o).OfType<DependencyObject>().SelectMany(texts));
            Func<string, string> words = name => string.Join("|", texts((DependencyObject)part(row(name), "Box")));
            Func<string, bool> opens = name => part(row(name), "Run") == part(row(name), "Open");
            Is(opens("holiday plan.docx") + words("holiday plan.docx"), "True" + FileKind.Plain + "|.docx|holiday plan|x", "a document opens, and its ending is a part of its own");
            Is(opens("Holiday") + words("Holiday"), "False" + FileKind.Program + "||Holiday|A press shows it in x", "a shortcut found somewhere shows its folder");
            typeof(AppsWindow).GetMethod("Choose", mine).Invoke(menu, new object[] { row("Holiday"), false });
            Is(line().StartsWith("Enter to show where it is"), true, "and the line at the bottom says so");
            var plain = FileSearch.Source;
            FileSearch.Source = (q, inside) => new FileSearch.Answer { Hits = new List<FileSearch.Hit> { new FileSearch.Hit { Path = "C:\\x\\Trip.lnk", Name = "Trip.lnk", Where = "Desktop", Own = true }, new FileSearch.Hit { Path = "C:\\x\\Trip \u202Efdp.exe", Name = "Trip \u202Efdp.exe", Where = "" } } };
            menu.Type("trip");
            Is(opens("Trip") + words("Trip"), "True" + FileKind.Program + "||Trip|Desktop", "a shortcut on the desktop opens");
            Is(opens("Trip fdp.exe") + words("Trip fdp.exe"), "False" + FileKind.Program + "|.exe|Trip fdp|A press shows where it is", "a program that calls itself a document");
            FileSearch.Source = plain;
            menu.Type("h"); Is(rows() + line().Contains("Ctrl"), "False", "one letter is too little");
            menu.Type("2+2"); Is(rows(), "", "a sum is not a file");
            menu.Type("holiday"); menu.Type(""); Is(rows() + ((List<FileSearch.Hit>)field("files")).Count, "0", "nothing left of it in the list of apps");
            asked.Clear(); Look.Set("menuFiles", false); menu.Type("holiday");
            Is(rows() + asked.Count + order(), "0Search files,Search with Google", "switched off, it is as before and nothing is asked"); Look.Set("menuFiles", true);
            foreach (string view in new[] { "Tiles", "List", "Cards" }) { Look.Set("menuView", view); typeof(AppsWindow).GetMethod("Shape", mine).Invoke(menu, null); menu.Fill(); menu.Type(""); menu.Type("hol"); Is(rows().Split(',').Length, 3, "as " + view); }
            Is(Look.Menus.All(m => !m.Value.ContainsKey("menuFiles")) && Look.Standard["menuFiles"].Equals(true), true, "a ready-made menu leaves it alone");

            // Now as it is in use: the answers come later, and from other threads.
            Action<int> wait = ms => { var frame = new System.Windows.Threading.DispatcherFrame(); var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) }; t.Tick += delegate { t.Stop(); frame.Continue = false; }; t.Start(); System.Windows.Threading.Dispatcher.PushFrame(frame); };
            FileSearch.AtOnce = false;
            menu.Type(""); asked.Clear();
            bool slow = true;
            FileSearch.Source = delegate(string q, bool inside)
            {
                lock (asked) asked.Add(q + (inside ? "+" : ""));
                System.Threading.Thread.Sleep(inside ? 1200 : slow ? 150 : 1);
                return new FileSearch.Answer { Off = q == "offline", Hits = (inside ? new[] { "myHoliday.txt" } : new string[0]).Concat(lies).Where(n => n.IndexOf(q.Trim('+'), StringComparison.OrdinalIgnoreCase) >= 0).Select(hit).ToList() };
            };
            menu.Type("ho"); menu.Type("hol"); menu.Type("holi"); menu.Type("holid");
            Is(chosen() + rows(), "Search in Explorer", "before the answer");
            wait(500);
            Is(string.Join(" ", asked.Take(2)), "ho holid", "what was typed in between is not asked for"); Is(rows() + " > " + chosen(), "holiday.jpg,holiday plan.docx,Holiday > holiday.jpg", "the answer to the last one");
            move(1, 0); string at = chosen(); Is(at != "holiday.jpg", true, "the mark moves");
            menu.Type("holida"); Is(rows(), "holiday.jpg,holiday plan.docx,Holiday", "those that still fit stay while it is asked");
            wait(100); menu.Type("holiday p"); wait(400); Is(rows() + " " + asked.Contains("holiday p"), "holiday plan.docx True", "the slow look into words holds nothing up");
            menu.Type("holiday"); wait(400); move(1, 0); at = chosen(); wait(2800);
            Is(rows().Contains("myHoliday.txt") + " " + (chosen() == at), "True True", "more come, and a mark that was moved stays");
            menu.Type("holi"); wait(20); menu.Type(""); wait(400); Is(rows(), "", "an answer that comes too late is not shown"); wait(1600); Is(rows(), "", "the slow one neither");
            menu.Type("offline"); wait(400); Is(line().Contains("does not answer") + " " + chosen(), "True Search in Explorer", "says so when the index is off");
            lock (asked) Is(asked.Contains("offline+"), false, "and does not read it all again"); menu.Type(""); Is(line().Contains("does not answer"), false, "only while searching");
            // A slow look that came to nothing takes nothing away, and what it finds comes below the rest.
            FileSearch.Source = (q, inside) => new FileSearch.Answer { Hits = inside ? q == "zqlate" ? new List<FileSearch.Hit>() : new List<FileSearch.Hit> { hit("a first.txt"), hit("TWO.txt") } : new List<FileSearch.Hit> { hit("two.txt") } };
            menu.Type("zqlate"); wait(700); Is(rows() + " > " + chosen(), "two.txt > two.txt", "nothing more was found");
            menu.Type("zqmore"); wait(700); Is(rows() + " > " + chosen(), "two.txt,a first.txt > two.txt", "more was found");
            // The list of apps may be read again after the menu has closed, with the last words still in the field.
            asked.Clear(); FileSearch.Source = delegate(string q, bool inside) { lock (asked) asked.Add(q); return new FileSearch.Answer(); };
            typeof(AppsWindow).GetField("closed", mine).SetValue(menu, true); menu.Type("holiday"); wait(500); Is(asked.Count, 0, "nothing is looked for while it is closed");
            }
        finally { FileSearch.AtOnce = false; FileSearch.Source = source; apps.SetValue(null, before); Directory.Delete(dir, true); }
    }
    static void Voices()
    {
        Func<string, string, bool, Voice> v = (id, name, plays) => new Voice { Id = id, Name = name, Plays = plays };
        var all = new List<Voice> { v("1", "Web", false), v("2", "chat", true), v("3", "Film", false), v("4", "Music", true) };
        Func<List<Voice>, string> say = l => string.Join(" ", l.Select(x => x.Name));
        Is(say(Mixer.Fitting(all, 9)), "chat Film Music Web", "by name");
        Is(say(Mixer.Fitting(all, 3)), "chat Music Web", "those that play come before the rest, still by name");
        Is(say(Mixer.Fitting(all, 1)) + say(Mixer.Fitting(all, -2)), "chat", "very little room");
    }
    static void OwnList()
    {
        Is(OwnGames.NameOf(@"D:\Games\Moss Valley\MossValley.exe", "Moss Valley", "Moss Valley Launcher"), "Moss Valley", "the maker's name for it");
        Is(OwnGames.NameOf(@"D:\Games\Moss Valley\MossValley.exe", "BootstrapPackagedGame", "BootstrapPackagedGame"), "MossValley", "not what the engine calls it");
        Is(OwnGames.NameOf(@"D:\Games\Moss Valley\Game.exe", "", null), "Moss Valley", "a program called Game has the name of its folder");
        Is(OwnGames.NameOf(@"C:\Users\a\Desktop\Moss | Valley.lnk".Replace(" | ", " "), "Windows", "x"), "Moss Valley", "a shortcut has its own name");
        Is(OwnGames.NameOf(@"D:\a\b.exe", "# Moss | Valley", null), "Moss   Valley", "signs that the file uses itself");
        Is(OwnGames.NameOf(@"D:\game.exe", null, null), "game", "right on a drive there is no folder to ask");
        var saved = new List<string>();
        var list = new AppList(new[] { "# a comment", "Old | app:Old" }, lines => { saved.Clear(); saved.AddRange(lines); });
        Is(OwnGames.Add(list, @"D:\a\b.exe", "Moss"), "Moss", "added");
        Is(OwnGames.Add(list, @"d:\A\B.EXE", "Moss"), null, "only once");
        OwnGames.Add(list, @"D:\c.url", "Fern");
        Is(string.Join("/", saved), @"# a comment/Old | app:Old/Moss | D:\a\b.exe | D:\a\b.exe/Fern | D:\c.url", "kept as the file wants it");
        string self = System.Reflection.Assembly.GetExecutingAssembly().Location;
        Is(Ui.Home(self), Path.GetDirectoryName(self), "a program starts in its own folder");
        Is(Ui.Home("steam://run/1") + Ui.Home("ms-settings:sound") + Ui.Home("notepad.exe") + Ui.Home(@"D:\not here.exe"), "", "nothing else does");
    }
    static void WhatFills()
    {
        IntPtr game = (IntPtr)1, chat = (IntPtr)2, none = IntPtr.Zero;
        Is(Filler.Next(none, game, true, false, false), game, "a game comes in front");
        Is(Filler.Next(game, chat, false, true, true), game, "a chat on another screen is clicked: the game still fills this one");
        Is(Filler.Next(game, none, false, false, true), game, "no window is in front for a moment");
        Is(Filler.Next(game, chat, false, false, true), none, "a chat on this screen lies over the game");
        Is(Filler.Next(none, chat, false, true, true), none, "and a click on another screen does not bring that back");
        Is(Filler.Next(game, chat, false, true, false), none, "the game was closed or minimised");
        Is(Filler.Next(game, chat, true, false, true), chat, "another one fills the screen");

        Is(WindowsTaskbar.Cut(new IntPtr(0x94CF0000L)) & 0x40000, 0x40000, "the style of a popup, which has the highest bit");
        Is(BarWindow.Whole(false, false, false) && BarWindow.Whole(false, true, true), true, "a game is not maximised, it has the size of the screen");
        Is(BarWindow.Whole(true, true, true) || BarWindow.Whole(true, true, false), false, "an ordinary maximised window");
        Is(BarWindow.Whole(true, false, true) + " " + BarWindow.Whole(true, false, false), "True False", "a film lies over the kept space; without any, a program with its own frame looks the same");
        IntPtr browser = (IntPtr)70001, own = (IntPtr)70002;
        Is(BarWindow.HadFrame(browser, false, 10) + " " + BarWindow.HadFrame(browser, true, 20) + " " + BarWindow.HadFrame(browser, true, 2000) + " " + BarWindow.HadFrame(browser, false, 2100) + " " + BarWindow.HadFrame(own, false, 2100), "False True True True False", "a browser had a frame before the film, a program with its own frame never");
        Is(BarWindow.HadFrame(own, true, 3000) + " " + BarWindow.HadFrame(own, true, 3400) + " " + BarWindow.HadFrame(own, false, 3500) + " " + BarWindow.HadFrame(own, false, 9000), "True True False False", "nor one that had it for a moment while it was being maximised");
        for (int i = 0; i < 1200; i++) { BarWindow.HadFrame((IntPtr)(80000 + i), true, 10000); BarWindow.HadFrame((IntPtr)(80000 + i), true, 12000); }
        Is(BarWindow.HadFrame((IntPtr)81199, false, 13000), true, "the newest are remembered, however many there were");
        // With every button, the time and three programs an upright bar measures at most 559, in islands.
        foreach (double high in new double[] { 720, 768, 864, 1080, 1440 })
        foreach (double large in new[] { 0.7, 1, 1.25, 1.3, 1.625 })
        {
            double k = BarWindow.Within(large, true, high);
            Is(559 * k <= high && k <= large, true, "an upright bar of size " + large + " on " + high);
            Is(BarWindow.Within(large, false, high), large, "a lying bar keeps its size");
        }

        // With real windows, out of sight: the first stands in for a game.
        Func<double, double, Window> window = (x, y) => new Window { WindowStyle = WindowStyle.None, ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = x, Top = y, Width = 200, Height = 200 };
        Window big = window(-9000, -9000), beside = window(SystemParameters.PrimaryScreenWidth + 300, 100), over = window(200, 200);
        Func<Window, IntPtr> of = w => new System.Windows.Interop.WindowInteropHelper(w).EnsureHandle();
        big.Show();
        IntPtr bigOne = of(big);
        var filler = new Filler(h => h == bigOne);
        Is(filler.Now(of(beside)), false, "nothing fills the screen yet");
        Is(filler.Now(bigOne) && filler.Now(of(beside)) && filler.Now(IntPtr.Zero), true, "it stays while another screen is used");
        Is(filler.Now(of(over)) || filler.Now(of(beside)), false, "not after a window on this screen");
        filler.Now(bigOne);
        big.WindowState = WindowState.Minimized;
        Is(filler.Now(of(beside)), false, "not when it is minimised");
        big.WindowState = WindowState.Normal;
        filler.Now(bigOne); big.Close();
        Is(filler.Now(of(beside)), false, "not when it is closed");
        beside.Close(); over.Close();
    }
    static void ScreenNumbers()
    {
        var kept = new[] { "", "", "", "", "" };
        Func<string, string> now = here => string.Join(",", PlayStation.Numbers(kept, here.Split(' ').Where(s => s != "").ToList()));
        Is(now("A B"), "0,1", "two extra screens, from left to right");
        Is(now("B"), "1", "the left one is off: the other one keeps its number");
        Is(now("A B"), "0,1", "and it comes back");
        Is(now("B A"), "1,0", "moved around on the desk");
        Is(now(""), "", "no extra screen");
        Is(now("C"), "0", "another desk with a new screen: it is the second screen there");
        Is(now("C B"), "0,1", "a known one beside it");
        Is(now("A"), "0", "back at the first desk");
        Is(now("A B C D E"), "0,1,2,3,4", "as many as there is room for");
        Is(now("D E F G H"), "3,4,0,1,2", "new ones take what is free");
        Is(PlayStation.Numbers(new[] { "", "", "" }, new[] { "A", "A" }.ToList()).Distinct().Count(), 2, "two screens that say the same");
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
            var worn = new Dictionary<string, object> { { "menu", "top" }, { "size", "large" }, { "accent", "Blue" } };
            Look.Set("theme", "Frost"); Lights.Dress(worn); Is(string.Join(" ", worn.Select(p => p.Key + "=" + p.Value)), "menu=top theme=Frost", "what is standard here is left out, and the rest stays");
            Look.Set(new Dictionary<string, object> { { "accent", "Room lights" }, { "corners", "Soft" }, { "size", "Extra large" } }); Lights.Dress(worn);
            Is(worn["accent"] + " " + worn["corners"] + " " + worn["size"] + " " + worn["menu"], "Lights soft larger top", "by the names KB.Setup has for them");
            Look.Set(new Dictionary<string, object> { { "corners", "Square" }, { "size", "Small" } }); Lights.Dress(worn); Is(worn["corners"] + " " + worn.ContainsKey("size"), "square False", "no small text there");
            foreach (Theme t in Look.Themes)
                foreach (string accent in Look.Accents)
                {
                    Look.Set(new Dictionary<string, object> { { "theme", t.Name }, { "accent", accent } });
                    Is(Contrast(Ui.Fore.Color, t.Top) >= 7 && Contrast(Ui.Fore.Color, t.Bottom) >= 7, true, "text can be read on " + t.Name);
                    Is(Contrast(Ui.Soft.Color, t.Top) >= 4.5, true, "soft text can be read on " + t.Name);
                    Is(Contrast(Ui.Alarm, t.Top) >= 4.5 && Contrast(Ui.Alarm, t.Bottom) >= 4.5, true, "a warning can be read on " + t.Name);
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
            int tried = 0, could = 0;
            foreach (var l in Look.Layouts)
                foreach (string surface in new[] { "side", "side2", "strip", "home" })
                    foreach (int cols in new[] { 3, 7, 12, 13, 14, 16, 23 })
                        for (int rows = 1; rows < 9; rows++)
                        {
                            string what = l.Key + " " + surface + " " + cols + "x" + rows;
                            List<Spot> all = Board.Of(null, surface, (string)l.Value["screens"], (string)l.Value["strip"], cols, rows);
                            Is(all.All(s => Cells.Free(all, s, cols, rows) && Widgets.Find(s.Kind) != null), true, what + " fits");
                            Is(all.Select(s => s.Kind).Distinct().Count(), all.Count, what + " has nothing twice");
                            // Every widget can be dragged to every place, and nothing is lost or too small after it
                            if (cols > 11 && cols < 17 && rows > 1 && rows < 7)
                                foreach (Spot s in all)
                                {
                                    int can = 0, places = 0; bool good = true;
                                    for (int x = 0; x + s.W <= cols; x++)
                                        for (int y = 0; y + s.H <= rows; y++)
                                        {
                                            Spot to = s.Copy(); to.X = x; to.Y = y;
                                            List<Spot> next = Cells.Place(all, s, to, cols, rows);
                                            places++;
                                            if (next == null) continue;
                                            can++;
                                            good &= next.Count == all.Count && Apart(next, cols, rows) && next.All(o => o.W >= Math.Min(Widgets.Find(o.Kind).MinW, all.First(a => a.Kind == o.Kind).W) && o.H >= Math.Min(Widgets.Find(o.Kind).MinH, all.First(a => a.Kind == o.Kind).H));
                                        }
                                    Is(good, true, what + " stays whole when " + s.Kind + " is moved");
                                    tried += places; could += can;
                                }
                            if (cols >= 12 && rows >= 5 && surface.StartsWith("side") && l.Key != "Zen" && l.Key != "Clean" && l.Key != "Minimal" && l.Key != "Console" && l.Key != "Corners")
                                Is(all.Sum(s => s.W * s.H), cols * rows, what + " fills the screen");
                        }
            Is(could > 0.95 * tried, true, "widgets can be dragged nearly anywhere: " + could + " of " + tried);
            Is(Look.Layouts.Values.Select(v => string.Join("|", v.Values)).Distinct().Count(), Look.Layouts.Count, "no two layouts are the same");
        }
        finally { Directory.Delete(dir, true); }
    }

    // A made-up monitor: what it shows, what it obeys and whether it answers. The real ones are never asked.
    static void Monitors()
    {
        string dir = Path.Combine(Path.GetTempPath(), "kb-home-test-" + Guid.NewGuid()), file = Path.Combine(dir, "ps5");
        Directory.CreateDirectory(dir);
        Func<int> ask = PlayStation.Ask; Func<uint, bool> tell = PlayStation.Tell;
        int pause = PlayStation.Pause, settle = PlayStation.Settle, patience = PlayStation.Patience;
        try
        {
            int shows = 15; bool answers = true, obeys = true, onlyOwn = false;
            PlayStation.Ask = () => answers && !(onlyOwn && shows != 15) ? shows : -1;
            PlayStation.Tell = input => { if (!answers) return false; if (obeys) shows = (int)input; return true; };
            PlayStation.Pause = 1; PlayStation.Settle = 1; PlayStation.Patience = 600;
            string said = "";
            Func<PlayStation> fresh = () => new PlayStation(s => said = s, dir);

            PlayStation p = fresh();
            Is(p.Enabled, false, "off until someone turns it on");
            File.WriteAllText(file, ""); p = fresh();
            Is(p.Enabled + p.Kind + p.InputName + p.PcInputName, "TruePS5HDMI 1Automatic", "an empty file from before");
            File.WriteAllText(file, "18|6|SAM0000"); p = fresh();
            Is(p.Kind + p.InputName + p.MonitorName, "PS5HDMI 2Not connected", "a file from before, for a monitor that is not here");
            p.NextKind(1); Is(File.ReadAllText(file), "18|6|SAM0000|Xbox", "keeps what was there");
            File.Delete(file); p = fresh(); p.Enabled = true;
            Is(p.Enabled && p.Kind == (PlayStation.Possible ? "PS5" : "Other device"), true, "turned on");
            File.WriteAllText(file, "0|0||Laptop"); p = fresh();
            Is(p.Called, "the laptop", "in a sentence"); Is(p.Wakes, false, "a laptop is not woken");

            p.Toggle().Wait(); Is(shows + said + p.OnScreen, "17Showing the laptop.True", "to the laptop");
            p.Toggle().Wait(); Is(shows + said + p.OnScreen, "15Showing the PCFalse", "and back to where the PC was");
            Is(p.Try(1).Result + shows, "It went to HDMI 1 and back.15", "a try comes back by itself");

            obeys = false; Is(p.Try(1).Result, "The monitor stayed on the PC. Try another input, or find it.", "does nothing"); obeys = true;
            answers = false; Is(p.Try(1).Result.StartsWith("The monitor does not answer. Turn on DDC/CI"), true, "says what to do when it is silent");
            Is(p.Find(5).Result.StartsWith("The monitor does not answer"), true, "cannot find anything then"); answers = true;

            // One that only answers the device it shows.
            onlyOwn = true; p.Toggle().Wait(); Is(shows + "" + p.OnScreen, "17True", "silent after the switch");
            p.Refresh().Wait(); Is(p.OnScreen, true, "no answer is not the PC");
            p.Toggle().Wait(); Is(shows + "" + p.OnScreen, "15False", "and back all the same"); onlyOwn = false;

            int asked = 0;
            PlayStation.Ask = () => ++asked < 5 ? 6 : asked < 8 ? 7 : 6;
            Is(p.Find(2000).Result + File.ReadAllText(file), "Found: Input 7.7|6||Laptop", "learns an input that is on no list");
            PlayStation.Ask = () => 6; Is(p.Find(5).Result, "No other input was seen. Choose it from the list instead.", "nobody pressed anything");
            p.NextInput(1); Is(p.InputName, "HDMI 1", "from an unknown input to the list");
            p.NextInput(-1); Is(p.InputName, PlayStation.Inputs.Last(), "round the list");
            p.NextPcInput(1); Is(p.PcInputName + fresh().PcInputName, "HDMI 1HDMI 1", "the input of the PC, also after a restart");
            p.NextPcInput(-1); Is(fresh().PcInputName, "Automatic", "and automatic again");
        }
        finally { PlayStation.Ask = ask; PlayStation.Tell = tell; PlayStation.Pause = pause; PlayStation.Settle = settle; PlayStation.Patience = patience; Directory.Delete(dir, true); }

        string[] three = { "DEL1#0001", "DEL1#0002", "SAM2#0003" };
        Is(PlayStation.Pick("DEL1#0002", three), 1, "the second of two alike");
        Is(PlayStation.Pick("DEL1#0009", three) + "" + PlayStation.Pick("SAM2", three), "02", "moved to another connection, or saved without one");
        Is(PlayStation.Pick("", three) + "" + PlayStation.Pick("ACR3", three) + PlayStation.Pick("", new string[0]), "0-1-1", "the main one, one that is away, and none");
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
    // Pictures are read when they can be seen, and only once.
    static void Covers()
    {
        int read = 0;
        BitmapSource dot = BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32, null, new byte[4], 4); dot.Freeze();
        var one = new Item { Later = () => { read++; return dot; } };
        Is(read, 0, "not read yet"); Is(one.Image == dot && one.Image == dot && read == 1, true, "read once");
        one = new Item { Image = dot, Later = () => null };
        Is(one.Image == dot, true, "keeps the old one when the new cannot be read");
        one.Later = () => { read++; return null; }; one.Image = null;
        Is(one.Image == null && read == 1, true, "one that was set is not read over");

        read = 0;
        var row = new Strip(2560, 236, 346, 0.8, 16) { Picked = delegate { }, Opened = delegate { }, Hovered = delegate { } };
        row.Fill(Enumerable.Range(0, 60).Select(i => new Item { Label = "Game " + i, Cover = true, Later = () => { read++; return dot; } }).ToList());
        Is(read > 10 && read < 20, true, "the first ones of sixty: " + read);
        int first = read;
        row.Select(1, false); row.Select(2, false); row.Select(3, false);
        Is(read > first && read <= first + 3, true, "a few more on the way: " + read);
        row.Select(59, false); Is(read, 60, "all that passed by");
        row.Select(0, false); Is(read, 60, "none twice");
        Is(row.Children.Cast<Border>().All(t => ((Border)t.Child).Background != null), true, "every tile has its picture");
        row.Fill(new List<Item> { new Item { Label = "No picture", Cover = true, Later = () => null } });
        Is(((Border)((Border)row.Children[0]).Child).Child is TextBlock, true, "the name when there is no picture");

        // The fade at the foot of a game's picture.
        var white = BitmapSource.Create(4, 100, 96, 96, PixelFormats.Bgr32, null, Enumerable.Repeat((byte)255, 1600).ToArray(), 16);
        Func<BitmapSource, double, int, int> strength = (p, shape, y) => { BitmapSource f = Pictures.Faded(p, shape); var px = new byte[4]; f.CopyPixels(new Int32Rect(1, y, 1, 1), px, 4, 0); return px[3] == px[0] ? px[3] : -1; };
        Is(strength(white, 0.01, 0) + " " + strength(white, 0.01, 49) + " " + strength(white, 0.01, 99), "255 255 0", "whole above the middle, gone at the foot");
        int half = strength(white, 0.01, 73); Is(half > 115 && half < 140, true, "half of it in between: " + half);
        Is(strength(white, 0.08, 49), 0, "fades at the edge of its place when the rest is cut off");
        Is(Pictures.Faded(BitmapSource.Create(5, 3, 96, 96, PixelFormats.Bgr32, null, new byte[60], 20), 0).PixelHeight, 32, "a tiny one gets rows to fade over");
        Is(Pictures.Faded(null, 1) == null, true, "no picture");
    }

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
            Look.Changed -= again; again = null;
            // Where widgets on the home page open
            Look.Use(null);
            Is(HomeWindow.WithWidgets(), HomeWindow.Anywhere, "anywhere, where the games were");
            Look.Set("middle", "Nothing"); Is(HomeWindow.WithWidgets(), HomeWindow.Anywhere, "anywhere on a page with nothing on it");
            Look.Set(Look.Layouts["Dashboard"]); Is(HomeWindow.WithWidgets(), "Widgets", "a layout made for the strip keeps it");
            Look.Set(new Dictionary<string, object> { { "middle", "Widgets" }, { "middleBefore", "Nothing" }, { "strip", "Standard" }, { "board.strip", new object[0] } });
            Is(HomeWindow.WithWidgets(), HomeWindow.Anywhere, "an empty strip from before gives the whole page");
            Look.Set("board.strip", new object[] { new Dictionary<string, object> { { "kind", "timer" }, { "x", 0 }, { "y", 0 }, { "w", 4 }, { "h", 1 } } });
            Is(HomeWindow.WithWidgets(), "Widgets", "a strip with something in it stays");
            // The whole page: a widget reaches every corner, and what stands in the way moves
            List<Spot> page = Board.Of(null, "home", "Console", "Standard", 16, 5);
            Is(page.Count + page[0].Kind + At(page[0]), "1timer0,3 4x1", "what stood in the strip comes along, in the lowest rows");
            Look.Set("board.page", new object[] { new Dictionary<string, object> { { "kind", "calendar" }, { "x", int.MaxValue }, { "y", int.MaxValue }, { "w", 3 }, { "h", 2 } }, new Dictionary<string, object> { { "kind", "clock" }, { "x", int.MinValue }, { "y", -7 }, { "w", 3 }, { "h", 2 } } });
            Is(string.Join(" ", Board.Of(null, "page", "Console", "Standard", 12, 5).Select(s => s.Kind + s.X + "," + s.Y)), "calendar9,3 clock0,0", "a damaged place far away");
            Look.Set("board.page", null);
            Look.Set("board.strip", null); Look.Set("clock", "Centre"); page = Board.Of(null, "home", "Minimal", "Standard", 16, 5);
            Is(page.Count + page[0].Kind + page[0].X, "1clock5", "the clock starts in the middle");
            foreach (var to in new[] { Tuple.Create(0, 0), Tuple.Create(10, 0), Tuple.Create(0, 3), Tuple.Create(10, 3) })
            {
                Spot there = page[0].Copy(); there.X = to.Item1; there.Y = to.Item2;
                Is(Cells.Place(page, page[0], there, 16, 5) != null, true, "the clock goes to " + to);
                Is(Cells.Place(page.Concat(new[] { new Spot { Kind = "notes", X = to.Item1, Y = to.Item2, W = 4, H = 2 } }).ToList(), page[0], there, 16, 5) != null, true, "also where something stands");
            }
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

    // The welcome guide shows a few themes and layouts first.
    static void FewFirst()
    {
        string[] all = { "a", "b", "c", "d", "e" };
        Is(string.Join("", MenuWindow.Some(all, "d", 3, "a", "b", "c")), "dab", "the one in use comes first");
        Is(string.Join("", MenuWindow.Some(all, "b", 3, "a", "b", "c")), "bac", "and only once");
        Is(string.Join("", MenuWindow.Some(all, "x", 3, "a", "y", "b")), "ab", "what there is not is left out");
        Is(string.Join("", MenuWindow.Some(all, null, 3, "c")), "c", "nothing in use");
    }

    // Choosing apps in the welcome guide.
    static void RowOfApps()
    {
        FewFirst();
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
        // What a wallpaper from a stranger says its picture is called: only a file beside it, never one on another PC.
        Is(Wallpapers.Beside(@"C:\w\1", "preview.jpg"), @"C:\w\1\preview.jpg", "a picture beside the wallpaper");
        foreach (string bad in new[] { null, "", @"\\far\share\a.jpg", "//far/share/a.jpg", @"C:\a.jpg", "C:a.jpg", @"..\2\a.jpg", @"\??\UNC\far\a.jpg", "http://far/a.jpg", "a\0.jpg" }) Is(Wallpapers.Beside(@"C:\w\1", bad), null, "no picture from " + bad);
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
        Is(HomeWindow.HintsFor(false, false, false, false)[0][1], "Open", "hints on the home row");

        // From button to button on the widgets: two rows of three, and a wide slider under them.
        var stops = new List<Rect> { new Rect(0, 0, 60, 60), new Rect(80, 0, 60, 60), new Rect(160, 0, 60, 60), new Rect(0, 100, 60, 60), new Rect(80, 100, 60, 60), new Rect(160, 100, 60, 60), new Rect(40, 200, 180, 30), new Rect(400, 10, 40, 40) };
        Func<int, int, int, int> goes = (from, x, y) => Reach.Next(stops, stops[from], x, y);
        Is(goes(0, 1, 0), 1, "right to the next button"); Is(goes(2, 1, 0), 7, "right over a gap to the next widget"); Is(goes(7, 1, 0), -1, "nothing further right");
        Is(goes(0, 0, 1), 3, "straight down"); Is(goes(4, 0, 1), 6, "down to the slider"); Is(goes(6, 0, 1), -1, "nothing further down, so it leaves the board");
        Is(goes(5, 0, -1), 2, "straight up"); Is(goes(0, -1, 0), -1, "nothing further left"); Is(goes(5, -1, 0), 4, "left stays in the row");
        Is(goes(7, 0, 1), 5, "down to the nearest in another column");
        Is(goes(5, 1, 0), 7, "right to one that stands higher, when nobody else is in the row"); Is(goes(3, -1, 0), -1, "nothing further left in any row"); Is(goes(6, 1, 0), 7, "and from the slider, past all that stand over it");
        Is(HomeWindow.HintsFor(true, false, false, false)[0][1], "Play", "hints for games");
        var gl = new List<Item> { new Item { Label = "Beta", Minutes = 5, Played = new DateTime(2026, 1, 3) }, new Item { Label = "Alpha", Minutes = 90, Played = new DateTime(2026, 1, 1) }, new Item { Label = "Gamma", Minutes = 30, Played = new DateTime(2026, 1, 2) } };
        Is(string.Join(",", HomeWindow.InList(gl, 0, g => false, g => false).Select(g => g.Label)), "Beta,Gamma,Alpha", "recent games first");
        Is(string.Join(",", HomeWindow.InList(gl, 2, g => false, g => g.Label == "Gamma").Select(g => g.Label)), "Alpha,Beta", "A to Z leaves hidden games out");
        Is(string.Join(",", HomeWindow.InList(gl, 3, g => false, g => false).Select(g => g.Label)), "Alpha,Gamma,Beta", "most played first");
        Is(string.Join(",", HomeWindow.InList(gl, 1, g => g.Label != "Beta", g => g.Label == "Gamma").Select(g => g.Label)), "Alpha", "favourites, not hidden ones");
        Is(string.Join(",", HomeWindow.InList(gl, 4, g => false, g => g.Label == "Gamma").Select(g => g.Label)), "Gamma", "the hidden list");
        Is(HomeWindow.HintsFor(false, false, true, false).Length, 3, "hints in the bar");
        Is(BarWindow.Fits("x", pf + @"Steam\steam.exe", "", pf + @"Steam\bin\cef\steamwebhelper.exe"), 1, "Steam");
        Is(BarWindow.Fits("", "\"C:\\Odd<Shortcut>.exe\" -run", "", pf + @"Odd\odd.exe"), 0, "a shortcut target that is no path");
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
            // Ready-made bars and app menus change the looks and leave the habits
            Is(Look.Bars.Count + " " + Look.Menus.Count, "12 8", "full rows of each to choose from");
            foreach (var sets in new[] { Look.Bars, Look.Menus })
            {
                Look.Use(null); Is(Look.Chosen(sets), "Standard", "the standard one at first");
                Look.Set(new Dictionary<string, object> { { "barShow", "Always" }, { "barScroll", false }, { "barMiddle", false }, { "menuWeb", "Off" } });
                foreach (string name in sets.Keys)
                {
                    Look.Set(sets[name]);
                    Is(Look.Chosen(sets), name, "ready-made " + name);
                    Is(Look.Text("barShow") + Look.On("barScroll") + Look.On("barMiddle") + Look.Text("menuWeb"), "AlwaysFalseFalseOff", name + " leaves the habits");
                    Is(sets[name].Keys.All(k => Look.Standard.ContainsKey(k) && Look.Standard[k].GetType() == sets[name][k].GetType()), true, name + " has only settings there are");
                }
                string last = sets.Keys.Last(); Look.Set(sets.First().Value); Look.Undo(); Is(Look.Chosen(sets), last, "taken back in one step");
            }
            foreach (Theme t in Look.Themes)
                foreach (string accent in Look.Accents)
                {
                    Look.Set(new Dictionary<string, object> { { "theme", t.Name }, { "accent", accent }, { "barFill", "Tinted" } });
                    Is(Contrast(Ui.Fore.Color, Ui.Bar.GradientStops[0].Color) >= 7 && Contrast(Ui.Fore.Color, Ui.Bar.GradientStops[1].Color) >= 7, true, "text on a bar tinted " + accent + " in " + t.Name);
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
        Func<int, string[], int, string> fits = (pins, from, most) => string.Join(" ", BarWindow.Fitting(BarWindow.Tiles(pins, from.Length, (p, w) => from[w] == "p" + p, w => from[w], false), most).Select(t => t.Key + ":" + string.Join(",", t.Value)));
        Is(fits(4, new[] { "a", "p2", "b" }, 4), "0: 2:1 -1:0 -1:2", "open programs stay when there is little room, and kept ones that are closed go");
        Is(fits(4, new[] { "a", "p2", "b" }, 2), "2:1 -1:0", "with less room yet, the last open ones too");
        Is(fits(3, new[] { "a" }, 4) + "/" + fits(3, new string[0], 3), "0: 1: 2: -1:0/0: 1: 2:", "nothing goes while there is room");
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
        Is(AppsWindow.Score("Big Walk", "steam://rungameid/123", "ste"), -1, "the address of a game is not searched");
        Is(AppsWindow.Score("Steam", @"C:\Steam\steam.exe", "ste"), 0, "a name that begins with it");
        Is(AppsWindow.Score("Kalkulator", @"shell:AppsFolder\Microsoft.WindowsCalculator_8we!App", "calc"), 3, "the English name still is");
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
        // The lights fade out first
        string faded = ""; bool dims = false; Rest.Dims = () => dims; Rest.Fade = m => faded += m + " ";
        Rest.SleepIn(15); now = now.AddMinutes(6); Rest.Look(); Is(faded, "", "not unless chosen");
        dims = true; Rest.Look(); Rest.Look(); Is(faded, "9 ", "once, and done before the PC sleeps");
        Rest.SleepIn(30); Is(faded, "9 0 ", "more time takes it back"); Rest.SleepIn(0); Is(faded, "9 0 ", "only once");
        Rest.SleepIn(15); now = now.AddMinutes(5); Rest.Look(); now = now.AddMinutes(10); Rest.Look(); Is(faded, "9 0 10 ", "asleep: they stay out");
        Rest.Dims = () => false; Rest.Fade = delegate { };
        WhenDownloaded(ref now, () => slept);
        TimerAndLights();
        Rest.Off = off; Rest.Now = clock; Rest.Say = say;
    }

    class TestTimer : TimerWidget { public TestTimer() { Build(); } }
    static void TimerAndLights()
    {
        string dir = Path.Combine(Path.GetTempPath(), "kbh-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir); Look.Load(dir);
        string told = ""; Action<int, int> before = TimerWidget.ToLights; TimerWidget.ToLights = (left, whole) => told += left + "/" + whole + " ";
        try
        {
            var t = new TestTimer();
            t.Toggle(); t.Add(5); t.Toggle(); Is(told, "", "the lights hear nothing unless chosen");
            t.Add(-5); t.Add(-5); t.Add(5); t.Add(5);
            Look.Set("timerLights", true);
            t.Toggle(); t.Add(-5); t.Add(5); t.Add(5); t.Toggle(); Is(told, "900/900 600/900 900/900 1200/1200 0/1200 ", "less, more and a pause");
            t.Toggle(); told = ""; Look.Set("timerLights", false); TimerWidget.Share(false); Is(told, "0/1200 ", "switched off while it runs");
            told = ""; TimerWidget.Share(true); Is(told, "1200/1200 ", "and on again"); t.Toggle();
            told = ""; TimerWidget.Share(true); Is(told, "0/1200 ", "a timer that stands still is not shown");
        }
        finally { TimerWidget.ToLights = before; Look.Set("timerLights", false); Directory.Delete(dir, true); }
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

    // Every ready-made layout on the screens people have, also laptops where Windows enlarges everything: nothing is lost or lies over the tabs.
    static void Screens()
    {
        string dir = Path.Combine(Path.GetTempPath(), "kb-home-test-" + Guid.NewGuid());
        Directory.CreateDirectory(dir);
        try
        {
            Look.Load(dir);
            File.WriteAllText(Path.Combine(dir, "windows-taskbar"), "");   // without KB.Home's bar
            System.Threading.SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());   // as in the program: answers come on the page's own thread
            var home = new HomeWindow(dir, 1920, 1080);
            foreach (string size in new[] { "1366x768", "1440x900", "1536x864", "1600x900", "1680x1050", "1920x1080", "1920x1200", "2560x1080", "2560x1440", "3440x1440" })
                foreach (var l in Look.Layouts)
                {
                    string[] s = size.Split('x');
                    home.Cover(new Rect(0, 0, int.Parse(s[0]), int.Parse(s[1])));
                    Look.Set(l.Value);
                    home.Arrange();
                    Is(home.Crowded, false, l.Key + " on " + size + ": the page starts under the tabs");
                    Is(home.Missing(), "", l.Key + " on " + size + ": no widget is lost");
                    if (Look.Pages.Contains((string)l.Value["strip"])) Is(home.PageRows >= 3, true, l.Key + " on " + size + ": the rows it is drawn for");
                }

            // Widgets that lose their room for a while come back, also when another one was taken away in the meantime.
            Look.Set(Look.Layouts["Console"]);
            var b = new Board(home, "side");
            b.Take(12, 5, 1);
            string all = string.Join(" ", Kinds(b)), one = Kinds(b)[0];
            b.Remove(one); b.Add(one);   // now they are saved
            b.Take(12, 1, 1); one = Kinds(b)[0]; b.Remove(one);
            b.Take(12, 5, 1);
            Is(string.Join(" ", Kinds(b).OrderBy(k => k)), string.Join(" ", all.Split(' ').Where(k => k != one).OrderBy(k => k)), "nothing is lost with fewer rows");
            b.Close();

            // A clock in the middle is there, also when the widgets were arranged without one.
            Look.Set(Look.Layouts["Console"]); Look.Set("middle", HomeWindow.Anywhere); Look.Set("clock", "Centre"); home.Arrange();
            Is(home.HasClock, true, "the clock is one of the widgets");
            Look.Set(Board.KeyOf("home", Look.Text("screens"), Look.Text("strip")), new object[] { new Dictionary<string, object> { { "kind", "notes" }, { "x", 0 }, { "y", 0 }, { "w", 4 }, { "h", 1 } } });
            home.Arrange();
            Is(home.HasClock, true, "a clock without a widget for it");

            // Habits stay when a style is chosen.
            Look.Set(new Dictionary<string, object> { { "barPanels", "Windows" }, { "barScroll", false }, { "menuWeb", "Bing" } });
            Look.Set(Look.WholeStyle("Workday"));
            Is(Look.Text("barPanels") + Look.On("barScroll") + Look.Text("menuWeb"), "WindowsFalseBing", "habits stay with a style");
        }
        finally { Directory.Delete(dir, true); }
    }

    static List<string> Kinds(Board b) { return Widgets.All.Select(k => k.Id).Where(b.Has).ToList(); }

    // The small windows from the bar, and the quick settings in every size.
    static void Panels()
    {
        Is(PanelWindow.Key(PanelWindow.Notices) + " " + PanelWindow.Key(PanelWindow.Quick), "78 65", "Windows+N and Windows+A open the ones from Windows");
        Is(Speakers.Inner(@"\\?\SWD#MMDEVAPI#{0.0.0.00000000}.{ab}#{e6}"), "{0.0.0.00000000}.{ab}", "what the sound system calls a speaker");
        Is(Speakers.Inner("{0.0.0.00000000}.{ab}"), "{0.0.0.00000000}.{ab}", "a name that is right already");
        Func<int, int, string> after = (count, used) => { var one = Speakers.After(Enumerable.Range(0, count).Select(i => new Speakers.One { Name = "" + i, Used = i == used }).ToList()); return one == null ? "" : one.Name; };
        Is(after(0, -1) + after(1, 0) + after(3, 0) + after(3, 2) + after(3, -1), "0100", "the next speaker, and round again");
        string dir = Path.Combine(Path.GetTempPath(), "kb-home-test-" + Guid.NewGuid());
        Directory.CreateDirectory(dir);
        try
        {
            Look.Load(dir);
            for (int rows = 3; rows <= 6; rows++)
            {
                Is(string.Join(" ", Board.Of(null, PanelWindow.Notices, "Console", "Standard", 4, rows).Select(s => s.Kind + s.H)), "notices" + Math.Min(3, rows - 2) + " calendar2", "notifications with " + rows + " rows");
                Is(string.Join(" ", Board.Of(null, PanelWindow.Quick, "Console", "Standard", 4, rows).Select(s => s.Kind + s.H).Take(rows == 3 ? 2 : 3)), "switches2 mixer" + (rows > 5 ? 2 : 1) + (rows > 3 ? " music1" : ""), "quick settings with " + rows + " rows");
            }
            for (int w = 2; w <= 12; w++)
                for (int h = 1; h <= 5; h++)
                {
                    Look.Set("board." + PanelWindow.Quick, new object[] { new Dictionary<string, object> { { "kind", "switches" }, { "x", 0 }, { "y", 0 }, { "w", w }, { "h", h } } });
                    var b = new Board(null, PanelWindow.Quick);
                    b.Take(w, h, 0.72);
                    new Grid { UseLayoutRounding = true }.Children.Add(b);   // as on a screen
                    var frame = (Border)((Canvas)b.Children[0]).Children[0];
                    var inside = (FrameworkElement)frame.Child;
                    inside.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                    Is(inside.DesiredSize.Width <= frame.Width - 44 + 0.5 && inside.DesiredSize.Height <= frame.Height - 44 + 0.5, true, "quick settings " + w + "x" + h + " stay inside: " + inside.DesiredSize);
                    Is(b.Used, h, "rows in use");
                    b.Close();
                }
        }
        finally { Directory.Delete(dir, true); }
    }

    static void Mishaps()
    {
        string dir = Path.Combine(Path.GetTempPath(), "kb-home-test-" + Guid.NewGuid()), file = Path.Combine(dir, "lights.json"), look = Path.Combine(dir, "look.json");
        Directory.CreateDirectory(dir);
        try
        {
            foreach (string damaged in new[] { "", "{\"match\":true,\"bef", "\0\0\0\0\0\0", "{}", "[1]", "null", "{\"match\":\"yes\",\"before\":null}" })
            {
                File.WriteAllText(file, damaged);
                Is(new Lights(dir).Match, false, "damaged lights.json " + damaged);
            }
            File.WriteAllText(file, "{\"match\":true,\"before\":{\"color\":\"#ff0000\"}}");
            Is(new Lights(dir).Match, true, "a whole lights.json");
            Files.Write(file, "one"); Files.Write(file, "two"); Files.Write(Path.Combine(dir, "new"), "three");
            Is(File.ReadAllText(file) + File.ReadAllText(Path.Combine(dir, "new")) + Directory.GetFiles(dir).Length, "twothree2", "written whole, and nothing is left beside it");

            File.WriteAllText(look, "{\"theme\":\"Ocean\" \"names\":true}");
            Look.Load(dir); Look.Set("theme", "Frost");
            Look.Set("theme", "Plum");
            Is(Look.Broken && File.ReadAllText(look + ".bad").Contains("Ocean") && File.ReadAllText(look).Contains("Plum"), true, "what could not be read is kept, also after another change");
            Look.Load(dir);
            Is(Look.Broken, false, "a whole look.json");
            File.WriteAllText(look, "{\"note\":\"milk\"}");
            using (new FileStream(look, FileMode.Open, FileAccess.Read, FileShare.None)) Look.Load(dir);
            Look.Set("corners", "Soft");
            Is(Look.Broken && File.ReadAllText(look + ".bad").Contains("milk"), true, "kept as well when another program had it open");
            // With a name that is taken by a folder nothing can be kept. KB.Home has to start all the same.
            File.Delete(look + ".bad"); Directory.CreateDirectory(look + ".bad"); File.WriteAllText(look, "{"); Look.Load(dir);
            Is(Look.Broken, true, "starts when nothing can be kept");
            Directory.Delete(look + ".bad");
            File.WriteAllText(look, "{\"mine\":null,\"theme\":\"Frost\"}"); Look.Load(dir); Look.Set("theme", "Ocean");
            Is(File.ReadAllText(look).Contains("Ocean"), true, "nothing in a setting written by hand");

            // What the person chose for Windows' taskbar, through hiding, a short look and a file that cannot be used.
            string kept = Path.Combine(dir, "taskbar"); bool hides = true;
            Action<bool, bool> bar = (hide, peek) => WindowsTaskbar.Keep(kept, hide, peek, () => hides, on => hides = on);
            bar(true, false); bar(false, true); Is(hides + " " + File.Exists(kept), "False True", "a short look shows it and forgets nothing");
            bar(true, false); bar(false, false); Is(hides + " " + File.Exists(kept), "True False", "the choice to hide it comes back");
            hides = false; bar(true, false); Is(hides, true, "out of the way"); bar(false, false); Is(hides, false, "the choice to show it comes back");
            hides = true; bar(true, false); using (new FileStream(kept, FileMode.Open, FileAccess.Read, FileShare.Read)) bar(false, false);
            Is(hides, true, "also when the file cannot be deleted"); File.Delete(kept);
            Directory.CreateDirectory(kept); bar(true, false); bar(false, false); Is(hides, false, "never stays away because of the file"); Directory.Delete(kept);

            int ran = 0;
            Errors.Folder = dir;
            Action fails = delegate { ran++; throw new InvalidOperationException("broken"); };
            for (int i = 0; i < 5; i++) Errors.Catch(fails);
            Is(ran, 5, "goes on after an error");
            string log = File.ReadAllText(Path.Combine(dir, "errors.log"));
            Is(log.Split(new[] { "broken" }, StringSplitOptions.None).Length, 2, "and writes it down once");
        }
        finally { Directory.Delete(dir, true); }

        Is(Played.Belongs(@"D:\Steam\steamapps\common\Example\game.exe", @"\common\Example\", "Example"), true, "a game in its folder");
        Is(Played.Belongs(@"D:\Steam\steamapps\common\Example 2\game.exe", @"\common\Example\", "Example"), false, "not the one that came after it");
        Is(Played.Belongs(@"d:\steam\STEAMAPPS\common\example 2\bin\game.exe", @"\common\Example 2\", "Example 2"), true, "in other letters");
        Is(Played.Belongs(@"C:\Games\Some Game\some-game.exe", null, "Some Game") && !Played.Belongs(@"C:\Games\abc\abc.exe", null, "abc") && !Played.Belongs(@"C:\x.exe", @"\", "x"), true, "by its title");

        // One damaged line in Steam's files must not take the other games along.
        Is(string.Join(",", Steam.LibrariesIn("\"path\" \"D:\\\\Ga\0\0s\"\n\"path\" \"E:\\\\Steam\"")), @"E:\Steam\steamapps", "a damaged library");
        Is(Steam.Time("1765700000").HasValue && Steam.Time("1765700000").Value.Year == 2025, true, "when a game was played");
        Is(Steam.Time("9223372036854775807") ?? Steam.Time("253402300799") ?? Steam.Time("-5") ?? Steam.Time("0") ?? Steam.Time(""), null, "times that cannot be");

        // A server that takes the question and never answers.
        var silent = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        silent.Start();
        try
        {
            string address = "http://127.0.0.1:" + ((System.Net.IPEndPoint)silent.LocalEndpoint).Port + "/";
            var clock = System.Diagnostics.Stopwatch.StartNew();
            string got = System.Threading.Tasks.Task.Run(async () =>
            {
                using (var web = new System.Net.WebClient { Proxy = null })
                    try { return await Web.Within(web, web.DownloadStringTaskAsync(address), 0.5); } catch (System.Net.WebException e) { return e.Status.ToString(); }
            }).Result;
            Is(got + (clock.Elapsed.TotalSeconds < 5), "TimeoutTrue", "does not wait for ever");
        }
        finally { silent.Stop(); }
    }

    const System.Reflection.BindingFlags Within = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance;
    static Downloads.Game Of(string id, int state, bool updating = false) { return new Downloads.Game { Id = id, Name = "Game " + id, State = state, Updating = updating }; }

    static void Reads()
    {
        // What the numbers of Steam mean.
        Func<Downloads, bool, Downloads.Game[], string> take = (d, running, games) => { d.Take(games.ToList(), running); return d.Active + " " + d.Done + " " + d.Text; };
        var one = new Downloads();
        Is(take(one, true, new[] { Of("1", 4), Of("2", 6) }), "False False Waits for a download to begin", "nothing is on its way, and an update that waits for its hour is not");
        Is(take(one, true, new[] { Of("1", 4), Of("2", 1026) }), "True False Waits for Game 2", "one");
        Is(take(one, true, new[] { Of("1", 6, true), Of("2", 1026) }), "True False Waits for 2 downloads", "two, one known from the registry");
        Is(take(one, false, new[] { Of("1", 6), Of("2", 1026) }), "False False Waits, the download has stopped", "Steam was closed");
        Is(take(one, true, new[] { Of("1", 4), Of("2", 1538) }), "False True Done, waits until nobody is here", "one is whole, and the other was paused by hand");
        Is(take(one, true, new[] { Of("1", 4), Of("2", 2) }), "False False Waits, the download has stopped", "in the line and not begun");
        Is(take(one, true, new[] { Of("1", 4) }), "False True Done, waits until nobody is here", "cancelled: not waited for");
        var two = new Downloads(); take(two, true, new[] { Of("5", 1026) });
        Is(take(two, true, new[] { Of("5", 1538) }), "False False Waits, the download has stopped", "all of it paused is not done"); Is(take(two, true, new Downloads.Game[0]), "False False Waits, the download has stopped", "nor is all of it cancelled");

        string dir = Path.Combine(Path.GetTempPath(), "kb-home-test-" + Guid.NewGuid());
        Directory.CreateDirectory(dir);
        try
        {
            string file = Path.Combine(dir, "appmanifest_7.acf");
            File.WriteAllText(file, "\"AppState\"\n{\n\t\"appid\"\t\t\"7\"\n\t\"name\"\t\t\"Seven\"\n\t\"StateFlags\"\t\t\"1026\"\n}");
            var got = Downloads.Read(new[] { dir }, id => id == "7");
            Is(got.Count + got[0].Id + got[0].Name + got[0].State + got[0].Updating, "17Seven1026True", "read from Steam's file");
            using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None)) Is(Downloads.Read(new[] { dir }, id => false), null, "a file being written says nothing");
            File.WriteAllText(file, ""); Is(Downloads.Read(new[] { dir }, id => false), null, "nor does an empty one"); Is(Downloads.Read(new[] { dir + "x" }, id => false), null, "or a drive that is away");
        }
        finally { Directory.Delete(dir, true); }
        float loud = MediaVolume.Loudest(); Is(loud >= 0 && loud <= 1, true, "how loud it is");
    }

    static void WhenDownloaded(ref DateTime now, Func<int> slept)
    {
        Reads();
        var somebody = Rest.Somebody; var ask = Rest.Ask; var say = Rest.Say; var fade = Rest.Fade; var clock = Rest.Now;
        DateTime at = now; bool here = false; string said = "", faded = ""; int before = slept(), asked = 0;
        var games = new List<Downloads.Game> { Of("1", 1026) };
        Action<double> on = minutes => { for (double m = 0; m < minutes * 60; m += 5) { at = at.AddSeconds(5); Rest.Look(); } };
        try
        {
            Rest.Now = () => at; Rest.Somebody = () => here; Rest.Ask = answer => { asked++; answer(games, true); }; Rest.Say = t => said += t.Contains("five minutes") ? "5" : "1"; Rest.Fade = m => faded += m + " "; Rest.Dims = () => true;
            Is(Rest.AfterDownloads + Rest.DownloadsText, "FalseOff", "off from the start");
            Rest.AfterDownloads = true; Is(Rest.DownloadsText, "Waits for Game 1", "asked at once");
            on(60); Is(slept() - before + Rest.SleepText, "0Off", "waits as long as it takes"); Is(asked > 150 && asked < 185, true, "asks three times a minute: " + asked);
            games = null; on(1); Is(Rest.DownloadsText, "Waits for Game 1", "no answer changes nothing");
            games = new List<Downloads.Game> { Of("1", 4) }; on(2.5); Is(Rest.SleepText + said, "Off", "a moment for the next one in the line");
            games = new List<Downloads.Game> { Of("1", 4), Of("2", 1026) }; on(5); Is(Rest.DownloadsText + said, "Waits for Game 2", "which came");
            here = true; games = new List<Downloads.Game> { Of("1", 4), Of("2", 4) }; on(20); Is(Rest.DownloadsText + said, "Done, waits until nobody is here", "not while somebody is here");
            here = false; on(4.5); Is(said, "", "nor right after"); on(1); Is(said + Rest.DownloadsText, "5Done, sleeps in 5 min", "then it says so"); Is(faded.Split(' ').Length, 2, "and the lights go out slowly");
            on(2); here = true; on(0.1); here = false; Is(Rest.SleepText + slept() + faded.EndsWith(" 0 "), "Off" + before + "True", "a touch of the mouse stops it, and the lights come back");
            on(5.5); Is(said, "55", "it is tried again when nobody is here"); on(5.2); Is(slept() - before + said + Rest.AfterDownloads + Rest.SleepText, "1551FalseOff", "it sleeps once, and is done with it");
            on(30); Is(slept() - before, 1, "and not again");

            games = new List<Downloads.Game> { Of("3", 1026) }; Rest.AfterDownloads = true; Rest.SleepIn(60); games = new List<Downloads.Game> { Of("3", 4) }; on(30); Is(Rest.SleepText, "In 30 min", "a time that was chosen stays");
            Rest.SleepIn(0); on(1.5); Is(Rest.DownloadsText, "Done, sleeps in 4 min", "without it, the downloads decide"); Rest.AfterDownloads = false; Is(Rest.SleepText + Rest.DownloadsText, "OffOff", "switched off just before");
            int last = asked; on(5); Is(asked, last, "nothing is asked while it is off");
        }
        finally { Rest.AfterDownloads = false; Rest.SleepIn(0); Rest.Somebody = somebody; Rest.Ask = ask; Rest.Say = say; Rest.Fade = fade; Rest.Now = clock; Rest.Dims = () => false; }
        now = at;
    }

    static object Get(Type t, object o, string field) { return t.GetField(field, Within).GetValue(o); }
    static void Put(Type t, object o, string field, object value) { t.GetField(field, Within).SetValue(o, value); }

    // The screens of a PC, with what each of them shows.
    class Screenful : Native.IDesktopWallpaper
    {
        public readonly List<string> Shown = new List<string>();
        public int Away = -1;       // one that is remembered but not connected
        public int Refuses = -1;
        static int Number(string id) { return int.Parse(id.Substring(1)); }
        public void SetWallpaper(string id, string file) { if (id == null) { for (int i = 0; i < Shown.Count; i++) Shown[i] = file; return; } if (Number(id) == Refuses) throw new InvalidOperationException("no"); Shown[Number(id)] = file; }
        public string GetWallpaper(string id) { return Shown[Number(id)]; }
        public string GetMonitorDevicePathAt(uint i) { return "m" + i; }
        public uint GetMonitorDevicePathCount() { return (uint)Shown.Count; }
        public int GetMonitorRECT(string id, out Native.RECT r) { r = new Native.RECT(); return Number(id) == Away ? 1 : 0; }
        public void SetBackgroundColor(uint color) { }
        public uint GetBackgroundColor() { return 0; }
        public void SetPosition(int position) { }
    }

    // Taking KB.Home away brings back what each screen showed before, and leaves what was chosen since.
    static void OldPictures()
    {
        string dir = Path.Combine(Path.GetTempPath(), "kb-home-test-" + Guid.NewGuid()), backup = Path.Combine(dir, "backup"), list = Path.Combine(backup, "screens.txt");
        string own = Path.Combine(dir, "wallpaper.png"), a = Path.Combine(backup, "screen0.jpg"), b = Path.Combine(backup, "screen1.jpg"), mine = Path.Combine(dir, "mine.jpg");
        Directory.CreateDirectory(backup);
        try
        {
            foreach (string file in new[] { own, a, b, mine }) File.WriteAllText(file, "x");
            Func<string[], int, int, string> after = (shown, away, refuses) =>
            {
                var pc = new Screenful { Away = away, Refuses = refuses }; pc.Shown.AddRange(shown);
                bool plain = false; string error = "";
                try { Program.OldWallpaper(pc, dir, delegate { plain = true; }); } catch (InvalidOperationException) { error = " error"; }
                return string.Join(",", pc.Shown.Select(s => Path.GetFileName(s))) + (plain ? " plain" : "") + error;
            };
            File.WriteAllLines(list, new[] { "m0|" + a, "m1|" + b });
            Is(after(new[] { own, own }, -1, -1), "screen0.jpg,screen1.jpg", "each screen gets its own picture back");
            Is(after(new[] { own.ToUpperInvariant(), mine }, -1, -1), "screen0.jpg,mine.jpg", "what was chosen since stays");
            Is(after(new[] { own, own, own }, -1, -1), "screen0.jpg,screen1.jpg,screen0.jpg", "a screen that came later");
            Is(after(new[] { own, "" }, -1, -1), "screen0.jpg,", "a colour that was chosen since");
            File.WriteAllLines(list, new[] { @"m0|D:\another place\backup\screen0.jpg", @"m1|D:\another place\backup\gone.jpg", "half a line" });
            Is(after(new[] { @"D:\another place\wallpaper.png", own }, -1, -1), "screen0.jpg,screen0.jpg", "after the folder was moved");
            File.WriteAllLines(list, new[] { "m0|" + mine });
            Is(after(new[] { own }, -1, -1), "mine.jpg", "a picture that could not be copied is used where it lies");
            File.WriteAllLines(list, new string[0]);
            Is(after(new[] { own, own }, -1, -1), "wallpaper.png,wallpaper.png plain", "only a colour before");
            Is(after(new[] { own, mine }, -1, -1), "wallpaper.png,mine.jpg", "never takes away someone's own picture");
            Is(after(new[] { own, mine }, 1, -1), "wallpaper.png,mine.jpg plain", "a screen that is not connected does not count");
            File.Delete(list);
            Is(after(new[] { own }, -1, -1), "wallpaper.png plain", "nothing was ever kept"); Is(after(new[] { mine }, -1, -1), "mine.jpg", "nothing to do");
            File.WriteAllLines(list, new[] { "m0|" + a, "m1|" + b });
            Is(after(new[] { own, own }, -1, 1), "screen0.jpg,wallpaper.png error", "an error is told"); Is(after(new[] { own, own }, 1, 1), "screen0.jpg,wallpaper.png", "but not one of a screen that is not there");
        }
        finally { Directory.Delete(dir, true); }
        Is(Desktop.SwitchedOff(new byte[] { 3, 0, 0, 0 }) && Desktop.SwitchedOff(new byte[] { 7 }), true, "switched off in Windows");
        Is(Desktop.SwitchedOff(new byte[] { 2, 0, 0, 0 }) || Desktop.SwitchedOff(new byte[] { 6 }) || Desktop.SwitchedOff(null) || Desktop.SwitchedOff(new byte[0]) || Desktop.SwitchedOff("text"), false, "switched on, or never touched");
    }

    // Setting the desktop up, putting it back, and what setup.ps1 and uninstall.ps1 make of it. Only the rules in those two are tried
    // here, on folders made for it: neither is run, and the screens and icons are made up.
    static void Installing()
    {
        string all = Path.Combine(Path.GetTempPath(), "kb-home-test-" + Guid.NewGuid()), mine = Path.Combine(all, "beach.jpg"), other = Path.Combine(all, "hills.jpg");
        Directory.CreateDirectory(all);
        try
        {
            File.WriteAllText(mine, "beach"); File.WriteAllText(other, "hills");
            Func<string, string> make = name => { string d = Path.Combine(all, name); Directory.CreateDirectory(d); File.WriteAllText(Path.Combine(d, "wallpaper.png"), "dark"); return d; };
            Func<string, string[], Action, string> apply = (d, shown, hide) =>
            {
                var pc = new Screenful(); pc.Shown.AddRange(shown); string says = "";
                try { Program.Apply(pc, d, true, false, hide ?? delegate { says = "icons away"; }); } catch (InvalidOperationException) { says = "stopped"; }
                return says + " " + string.Join(",", pc.Shown.Select(Path.GetFileName));
            };
            Func<string, string> backup = d => string.Join(" ", Directory.GetFiles(Path.Combine(d, "backup")).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal));
            Func<string, string> list = d => string.Join(" ", File.ReadAllLines(Path.Combine(d, "backup", "screens.txt")).Select(l => l.Split('|')[0] + "=" + File.ReadAllText(l.Split('|')[1])));
            Action fails = delegate { throw new InvalidOperationException("no"); };

            make("new");
            string used = make("used");
            Is(apply(used, new[] { mine, "" }, null), "icons away wallpaper.png,wallpaper.png", "a new PC");
            Is(backup(used) + " " + list(used), "screen0.jpg screens.txt m0=beach", "what is kept of it");
            File.WriteAllText(Path.Combine(used, "apps.txt"), "");

            // It stops halfway, and the setup is run once more.
            string halfway = make("halfway");
            Is(apply(halfway, new[] { mine }, fails), "stopped wallpaper.png", "Windows refuses to hide the icons");
            Is(backup(halfway), "screen0.jpg screens.txt unfinished", "that is noted");
            string twice = make("twice"), own = Path.Combine(twice, "wallpaper.png"); apply(twice, new[] { mine }, fails);
            Is(apply(twice, new[] { own }, null) + " " + backup(twice) + " " + list(twice), "icons away wallpaper.png screen0.jpg screens.txt m0=beach", "the second time finishes it, and the old picture is still the one from before");
            // Started by hand instead: then the icons go away, and it is in use from there on.
            string byHand = make("by hand"); apply(byHand, new[] { mine }, fails); int hidden = 0;
            Program.InUse(byHand, delegate { hidden++; }); File.WriteAllText(Path.Combine(byHand, "guide"), ""); Program.InUse(byHand, delegate { hidden++; });
            Is(hidden + " " + backup(byHand), "1 screen0.jpg screens.txt", "started by hand after it stopped halfway");

            // From before there were such notes: long in use, and stopped halfway.
            foreach (string sign in new[] { "apps.txt", "guide", "look.json", "start.profile" })
            {
                string old = make("old " + sign); Directory.CreateDirectory(Path.Combine(old, "backup")); File.WriteAllText(Path.Combine(old, "backup", "screens.txt"), ""); File.WriteAllText(Path.Combine(old, sign), "");
            }
            string oldHalf = make("old half"); Directory.CreateDirectory(Path.Combine(oldHalf, "backup")); File.WriteAllText(Path.Combine(oldHalf, "backup", "screens.txt"), "");

            // Everything put back, and installed again over a folder that stayed.
            string undone = make("undone"); apply(undone, new[] { mine }, null); File.WriteAllText(Path.Combine(undone, "apps.txt"), "");
            int steps = 0; Program.Undo(undone, delegate { steps++; }, delegate { steps++; });
            Is(steps + " " + backup(undone), "2 screen0.jpg screens.txt undone", "everything was put back");
            string again = make("again"); apply(again, new[] { mine }, null); Program.Undo(again);
            Is(apply(again, new[] { other }, null) + " " + backup(again) + " " + list(again) + " " + File.ReadAllText(Path.Combine(again, "backup", "screen0.jpg")), "icons away wallpaper.png screen0-2.jpg screen0.jpg screens.txt m0=hills beach", "what is chosen since is kept, and nothing is written over");
            string same = make("same"); apply(same, new[] { mine }, null); Program.Undo(same);
            Is(apply(same, new[] { Path.Combine(same, "backup", "screen0.jpg") }, null) + " " + backup(same) + " " + list(same), "icons away wallpaper.png screen0.jpg screens.txt m0=beach", "the picture that came back from there is kept as it is");

            // Something could not be put back.
            string stuck = make("stuck"); apply(stuck, new[] { mine }, null); steps = 0; string error = "";
            try { Program.Undo(stuck, delegate { steps++; }, fails, delegate { steps++; }); } catch (Exception e) { error = e.Message + ": " + e.InnerException.Message; }
            Is(steps + " " + error + " " + backup(stuck), "2 Not everything could be put back: no screen0.jpg screens.txt", "one step fails, the others are taken, and it is told");
            foreach (string d in new[] { stuck, make("gone") })
            {
                Directory.CreateDirectory(Path.Combine(d, "backup")); Directory.CreateDirectory(Path.Combine(d, "looks"));
                foreach (string file in new[] { "apps.txt", "error.log", "KB.Home.exe", "notes of someone.txt" }) File.WriteAllText(Path.Combine(d, file), "");
                File.WriteAllLines(Path.Combine(d, "files.txt"), new[] { "KB.Home.exe", "wallpaper.png", "files.txt" });
            }

            File.WriteAllText(Path.Combine(twice, "apps.txt"), "");
            string got = Rules(all, "setup.ps1", "Test-First", string.Join("; ", "new,halfway,undone,old half,used,twice,by hand,old apps.txt,old guide,old look.json,old start.profile".Split(',').Select(n => "'" + n + "=' + (Test-First '" + n + "')")));
            Is(got, "new=True|halfway=True|undone=True|old half=True|used=False|twice=False|by hand=False|old apps.txt=False|old guide=False|old look.json=False|old start.profile=False", "when the setup sets the desktop up, and when it leaves it alone");
            got = Rules(all, "uninstall.ps1", "Remove-Own", "Remove-Own 'stuck' $false; Remove-Own 'gone' $true");
            Func<string, string> left = d => string.Join(" ", Directory.GetFiles(Path.Combine(all, d), "*", SearchOption.AllDirectories).Select(f => f.Substring(Path.Combine(all, d).Length + 1)).OrderBy(n => n, StringComparer.Ordinal));
            Is(got + left("stuck"), @"backup\screen0.jpg backup\screens.txt error.log notes of someone.txt", "the old wallpaper stays when it could not be put back");
            Is(left("gone") + Directory.GetDirectories(Path.Combine(all, "gone")).Length, "notes of someone.txt0", "and otherwise everything goes but what is someone's own");
            Is(Rules(all, "setup.ps1", "Test-First", "Test-First 'stuck'"), "True", "installed again after that");
            Is(apply(stuck, new[] { Path.Combine(stuck, "wallpaper.png") }, null) + " " + list(stuck), "icons away wallpaper.png m0=beach", "and the old picture is still there");
        }
        finally { Directory.Delete(all, true); }
        int taken = 0; Exception problem = Program.Each(delegate { taken++; }, delegate { throw new InvalidOperationException("first"); }, delegate { throw new InvalidOperationException("second"); }, delegate { taken++; });
        Is(taken + problem.Message, "2first", "every step is taken, and the first error is the one that counts");
    }

    // Takes one function out of a script and uses that alone. The script itself is only read.
    static string Rules(string folder, string script, string function, string use)
    {
        string code = "$tree = [Management.Automation.Language.Parser]::ParseFile('" + Path.GetFullPath(@"install\" + script).Replace("'", "''") + "', [ref]$null, [ref]$null); "
            + "Invoke-Expression $tree.Find({ param($n) $n -is [Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq '" + function + "' }, $true).Extent.Text; " + use;
        var start = new System.Diagnostics.ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"), "-NoProfile -NonInteractive -Command \"" + code + "\"") { UseShellExecute = false, RedirectStandardOutput = true, WorkingDirectory = folder };
        using (var shell = System.Diagnostics.Process.Start(start)) { string text = shell.StandardOutput.ReadToEnd(); shell.WaitForExit(); return string.Join("|", text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)); }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);

    // Alt+F4, on windows that are never shown here.
    static void KeptOpen()
    {
        int asked = 0;
        var kept = new Window(); Ui.KeepOpen(kept, delegate { asked++; });
        IntPtr one = new System.Windows.Interop.WindowInteropHelper(kept).EnsureHandle();
        var plain = new Window(); IntPtr other = new System.Windows.Interop.WindowInteropHelper(plain).EnsureHandle();
        foreach (int how in new[] { 0xF060, 0xF063 }) SendMessage(one, 0x0112, (IntPtr)how, IntPtr.Zero);   // Windows uses the last four bits itself
        SendMessage(other, 0x0112, (IntPtr)0xF060, IntPtr.Zero);
        Is(IsWindow(one) + " " + asked + " " + IsWindow(other), "True 2 False", "Alt+F4 on a window that is kept, and on another one");
        kept.Close(); Is(IsWindow(one), false, "it can still be closed by the program");
        var hook = typeof(DesktopWindow).GetMethod("Hook", Within);
        Func<int, int, bool> stops = (msg, what) => { var all = new object[] { IntPtr.Zero, msg, (IntPtr)what, IntPtr.Zero, false }; hook.Invoke(null, all); return (bool)all[4]; };
        Is(stops(0x0112, 0xF060) + " " + stops(0x0112, 0xF120) + " " + stops(0x0010, 0), "True False False", "the desktop stays at Alt+F4, and goes when KB.Home closes it");
    }

    // An answer from Windows that never comes.
    class Never : Windows.Foundation.IAsyncOperation<int>
    {
        public bool Fails;
        public Windows.Foundation.AsyncOperationCompletedHandler<int> Completed { get; set; }
        public int GetResults() { if (Fails) throw new InvalidOperationException("no"); return 5; }
        public void Cancel() { }
        public void Close() { }
        public Exception ErrorCode { get { return null; } }
        public uint Id { get { return 1; } }
        public Windows.Foundation.AsyncStatus Status { get { return Windows.Foundation.AsyncStatus.Started; } }
    }

    static void Waiting()
    {
        var never = new Never(); var clock = System.Diagnostics.Stopwatch.StartNew(); string got = "";
        try { Music.Wait(never, 0.3).Wait(8000); } catch (AggregateException e) { got = e.InnerException.GetType().Name; }
        Is(got + (clock.Elapsed.TotalSeconds < 5), "TimeoutExceptionTrue", "Windows never answers");
        never.Completed(never, Windows.Foundation.AsyncStatus.Completed);   // and then does: nothing happens
        var late = new Never(); var answer = Music.Wait(late, 30); late.Completed(late, Windows.Foundation.AsyncStatus.Completed);
        Is(answer.Wait(5000) ? answer.Result : 0, 5, "an answer in time");
        var bad = new Never { Fails = true }; answer = Music.Wait(bad, 30); got = "";
        try { bad.Completed(bad, Windows.Foundation.AsyncStatus.Completed); } catch (InvalidOperationException) { got = "lost inside Windows "; }
        try { got += answer.Wait(3000) ? "answer" : "waits for ever"; } catch (AggregateException e) { got += e.InnerException.GetType().Name; }
        Is(got, "InvalidOperationException", "an answer that turns out to be an error");

        // The copy that reads the Start menu hangs.
        object apps = Get(typeof(AppEntry), null, "startApps"), read = Get(typeof(AppEntry), null, "startRead"), patience = Get(typeof(AppEntry), null, "patience");
        bool silent = AppEntry.Silent;
        var known = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "Paint", @"C:\none\paint.exe" } };
        Put(typeof(AppEntry), null, "startApps", known); Put(typeof(AppEntry), null, "patience", 700);
        string dir = Path.Combine(Path.GetTempPath(), "kb-home-test-" + Guid.NewGuid()); Directory.CreateDirectory(dir);
        var copies = new HashSet<int>(Alike());
        Environment.SetEnvironmentVariable("KB_TEST_HANGS", "1");
        try
        {
            clock.Restart(); AppEntry.ReadStartMenu(); Is(string.Join(",", AppEntry.StartMenuNames()) + (clock.Elapsed.TotalSeconds < 8), "PaintTrue", "a reader that hangs is stopped, and the old list stays");
            Is(Alike().Count(c => !copies.Contains(c)), 0, "and does not stay behind");
            // The rest of it: nothing that someone waits for tries again, and no list is made from nothing.
            Func<Action, string> quick = run => { clock.Restart(); string said = ""; try { run(); } catch (Exception e) { said = e.Message; } return said + (clock.ElapsedMilliseconds < 350 ? "" : " after waiting"); };
            Is(quick(delegate { new AppEntry { Label = "New", Target = "app:New one" }.Launch(); }), "The Start menu does not answer. Try again in a while", "an app that is not known while the Start menu does not answer");
            string row = Path.Combine(dir, "apps.txt"); File.WriteAllText(row, "New | app:New one\r\nPaint | app:Paint\r\n");
            Put(typeof(AppEntry), null, "startRead", DateTime.MinValue);
            Is(quick(delegate { Is(string.Join(",", AppEntry.Load(row).Select(a => a.Label)), "New,Paint", "the row is still read"); }) + AppEntry.Lost(row), "1", "an app that is not known in the row");
            File.Delete(row);
            Is(AppEntry.Load(row).Count + " " + AppEntry.Lost(row) + " " + new AppList(row).Has("Paint"), "0 0 False", "the row was not made yet");
            Put(typeof(AppEntry), null, "startApps", null); clock.Restart();
            try { FirstRun.Write(dir); got = "written"; } catch (Exception e) { got = e.Message; }
            Is(got + " " + string.Join(",", Directory.GetFiles(dir).Select(Path.GetFileName)), "the Start menu does not answer. It is tried again later. guide", "the first list is not made without an answer");
            Is(quick(delegate { try { FirstRun.Write(dir); } catch (Exception) { } AppEntry.StartMenuNames(); }), "", "and nothing waits for it again");
        }
        finally { Environment.SetEnvironmentVariable("KB_TEST_HANGS", null); }
        try
        {
            Put(typeof(AppEntry), null, "startApps", known); AppEntry.ReadStartMenu();
            Is(AppEntry.Silent, false, "it answers again");
            Put(typeof(AppEntry), null, "startApps", known); FirstRun.Write(dir);
            Is(File.Exists(Path.Combine(dir, "apps.txt")) && File.Exists(Path.Combine(dir, "games.txt")), true, "and then the first lists are made");
        }
        finally
        {
            Put(typeof(AppEntry), null, "startApps", apps); Put(typeof(AppEntry), null, "startRead", read); Put(typeof(AppEntry), null, "patience", patience); typeof(AppEntry).GetProperty("Silent").SetValue(null, silent, null);
            Directory.Delete(dir, true);
        }

        // The kind tells the two clocks apart on every PC. The time alone does not, where they say the same.
        Load.Read(); var kept = (DateTime)Get(typeof(Load), null, "read");
        Is(kept.Kind + " " + (Math.Abs((DateTime.UtcNow - kept).TotalMinutes) < 1), "Utc True", "waiting times do not follow summer time");
    }
    static IEnumerable<int> Alike() { using (var me = System.Diagnostics.Process.GetCurrentProcess()) return System.Diagnostics.Process.GetProcessesByName(me.ProcessName).Where(p => p.MainModule.FileName == me.MainModule.FileName).Select(p => p.Id).ToList(); }

    // Lets the window's thread go on until something is so, at most so many seconds.
    static bool Until(Func<bool> so, double seconds = 8)
    {
        for (DateTime end = DateTime.UtcNow.AddSeconds(seconds); !so(); System.Threading.Thread.Sleep(10))
        {
            if (DateTime.UtcNow > end) return false;
            System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(new Action(delegate { }), System.Windows.Threading.DispatcherPriority.Background);
        }
        return true;
    }
    // Waits for it, and gives "done", what went wrong, or "waits for ever".
    static string End(Task work, double seconds = 8) { return !Until(() => work.IsCompleted, seconds) ? "waits for ever" : work.IsFaulted ? work.Exception.InnerException.Message : "done"; }

    // Stands in for KB.Setup, on a port of its own. What gives null for a page never answers. The real one is not asked for anything.
    class Setup : IDisposable
    {
        readonly System.Net.Sockets.TcpListener door = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        readonly List<System.Net.Sockets.TcpClient> guests = new List<System.Net.Sockets.TcpClient>();
        public readonly List<string> Asked = new List<string>();
        public Func<string, string> Says;
        public string Address { get { return "http://127.0.0.1:" + ((System.Net.IPEndPoint)door.LocalEndpoint).Port; } }
        public Setup(Func<string, string> says) { Says = says; door.Start(); new System.Threading.Thread(Work) { IsBackground = true }.Start(); }
        void Work()
        {
            try
            {
                while (true)
                {
                    var guest = door.AcceptTcpClient(); lock (guests) guests.Add(guest);
                    System.Threading.ThreadPool.QueueUserWorkItem(delegate { try { Serve(guest.GetStream()); } catch (Exception) { } });
                }
            }
            catch (Exception) { }   // closed
        }
        void Serve(Stream s)
        {
            while (true)
            {
                string head = ""; while (!head.EndsWith("\r\n\r\n")) { int c = s.ReadByte(); if (c < 0) return; head += (char)c; }
                if (head.IndexOf("100-continue", StringComparison.OrdinalIgnoreCase) > 0) Send(s, "HTTP/1.1 100 Continue\r\n\r\n");
                var size = System.Text.RegularExpressions.Regex.Match(head, @"Content-Length: (\d+)");
                string body = ""; for (int left = size.Success ? int.Parse(size.Groups[1].Value) : 0; left > 0; left--) body += (char)s.ReadByte();
                string page = head.Split(' ')[1]; lock (Asked) Asked.Add((page + " " + body).Trim());
                string answer = Says(page);
                if (answer == null) return;
                Send(s, "HTTP/1.1 200 OK\r\nContent-Length: " + System.Text.Encoding.UTF8.GetByteCount(answer) + "\r\n\r\n" + answer);
            }
        }
        static void Send(Stream s, string text) { byte[] all = System.Text.Encoding.UTF8.GetBytes(text); s.Write(all, 0, all.Length); }
        public void Dispose() { door.Stop(); lock (guests) foreach (var g in guests) g.Close(); }
    }

    // What others say late, never, or not at all, and files that are in use for a moment.
    static void Answers()
    {
        string dir = Path.Combine(Path.GetTempPath(), "kb-home-test-" + Guid.NewGuid()), file = Path.Combine(dir, "lights.json"), console = Path.Combine(dir, "ps5");
        Directory.CreateDirectory(dir);
        System.Threading.SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
        var places = (string[])Get(typeof(Lights), null, "Places"); string place = places[0], app = Lights.App; double patience = Web.Patience; bool pretend = Lights.Pretend; string[] effects = Lights.Effects;
        try
        {
            Look.Load(dir);
            // ---- KB.Setup
            const string room = "{\"state\":{\"power\":true,\"color\":\"#ff0000\",\"effect\":\"static\",\"brightness\":80,\"speed\":40,\"devices\":{},\"hue\":{}},\"devices\":[]}";
            places[0] = System.Reflection.Assembly.GetExecutingAssembly().Location; Lights.Pretend = false; Web.Patience = 0.7;
            bool deaf = true;
            using (var setup = new Setup(page => page == "/color.js" ? (deaf ? null : "const EFFECTS = ['static', 'new']") : room))
            {
                Lights.App = setup.Address; var lights = new Lights(dir);
                Is(End(lights.Refresh()), "There was no answer", "the list of effects does not come");
                Is(lights.Online + " " + lights.Brightness, "True 80", "and the rest is known all the same");
                deaf = false; Is(End(lights.Refresh()) + " " + string.Join(",", Lights.Effects), "done static,new", "it is asked for again");
                Is(End(lights.Refresh()) + " " + setup.Asked.Count(a => a == "/color.js"), "done 2", "and then no more");
                setup.Says = page => null;
                Is(End(lights.Refresh()) + " " + lights.Online, "KB.Setup is not running False", "KB.Setup hangs");
                Is(End(lights.SetPower(false)), "KB.Setup is not running", "a change while it hangs");
                Is(End(lights.FadeOut(5)) + ", " + End(lights.Count(5, 5)), "There was no answer, There was no answer", "fading out and the timer while it hangs");
                setup.Says = page => room; Is(End(lights.Refresh()) + " " + lights.Online, "done True", "and it answers again");

                // Its own file is held by another program, such as one that makes copies.
                const string saved = "{\"match\":false,\"before\":{\"color\":\"#00ff00\"}}"; File.WriteAllText(file, saved);
                using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None))
                {
                    lights = new Lights(dir);
                    try { End(lights.SetMatch(false)); } catch (Exception) { }
                }
                Is(File.ReadAllText(file), saved, "lights.json could not be read, and is not written over");
                Is(End(lights.Refresh()) + " " + lights.Match + " " + (Get(typeof(Lights), lights, "before") != null), "done False True", "it is read when it is free again");
            }
            using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None)) { var clock = System.Diagnostics.Stopwatch.StartNew(); Is(Files.Own(file) + (clock.ElapsedMilliseconds < 2000), "True", "a file in use is not waited for long"); }

            // ---- The other device on the monitor
            File.WriteAllText(console, "16|15|some monitor|Xbox|fixed"); PlayStation ps5;
            using (new FileStream(console, FileMode.Open, FileAccess.Read, FileShare.None)) ps5 = new PlayStation(delegate { }, dir);
            ps5.NextInput(1);
            Is(File.ReadAllText(console), "18|15|some monitor|Xbox|fixed", "what was chosen before stays when the file was in use");
            Is(new PlayStation(delegate { }, dir).Kind + Directory.GetFiles(dir, "ps5*").Length, "Xbox1", "and it is a whole file");
            File.Delete(console); new PlayStation(delegate { }, dir);

            // ---- The home network. Only within this PC here.
            var answered = typeof(PlayStation).GetMethod("Answered", Within);
            using (var ear = new System.Net.Sockets.UdpClient(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 0)))
            using (var mouth = new System.Net.Sockets.UdpClient())
            {
                ear.Client.ReceiveTimeout = 1500; string word = "noise"; bool stop = false; var to = (System.Net.IPEndPoint)ear.Client.LocalEndPoint;
                var noise = Task.Run(delegate { while (!stop) { byte[] b = System.Text.Encoding.ASCII.GetBytes(word); mouth.Send(b, b.Length, to); System.Threading.Thread.Sleep(20); } });
                var look = Task.Run(() => (bool)answered.Invoke(null, new object[] { ear }));
                Is(look.Wait(6000) ? look.Result.ToString() : "waits for ever", "False", "something else that keeps sending");
                word = "HTTP/1.1 620 Standby"; Is(answered.Invoke(null, new object[] { ear }), false, "a console that rests");
                word = "HTTP/1.1 200 Ok"; System.Threading.Thread.Sleep(100); Is(answered.Invoke(null, new object[] { ear }), true, "a console that is on");
                stop = true; noise.Wait(1000);
            }

            // ---- Weather for a place that is not the chosen one any more
            var boards = new List<Board>(); foreach (string name in new[] { "side", "side2" }) { Look.Set("board." + name, new object[0]); var board = new Board(null, name); board.Fill(1760, 980, 1); boards.Add(board); }
            Func<Board, string, Widget> only = (board, kind) => { board.Add(kind); board.Sync(); return ((System.Collections.IEnumerable)Get(typeof(Board), board, "widgets")).Cast<Widget>().First(); };
            Type weather = typeof(WeatherWidget); string[] names = { "last", "lastFor", "asked", "asking" }; object[] was = names.Select(n => Get(weather, null, n)).ToArray(); var from = WeatherWidget.From;
            try
            {
                var asks = new List<string>(); var answers = new List<TaskCompletionSource<Dictionary<string, object>>>();
                WeatherWidget.From = url => { asks.Add(url.Contains("=11") ? "Old" : "New"); answers.Add(new TaskCompletionSource<Dictionary<string, object>>()); return answers.Last().Task; };
                Func<int, Dictionary<string, object>> warm = degrees => (Dictionary<string, object>)new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject("{\"current\":{\"temperature_2m\":" + degrees + ",\"weather_code\":3,\"is_day\":1},\"daily\":{\"time\":[\"2026-12-15\",\"2026-12-16\",\"2026-12-17\",\"2026-12-18\"],\"weather_code\":[3,3,3,3],\"temperature_2m_max\":[7,7,7,7],\"temperature_2m_min\":[1,1,1,1]}}");
                Put(weather, null, "last", null); Put(weather, null, "lastFor", ""); Put(weather, null, "asking", false);
                Look.SetPrivate("weather", "Oldtown|11|12"); Widget sky = only(boards[0], "weather"); if (asks.Count == 0) sky.Tick();
                Look.SetPrivate("weather", "Newtown|21|22"); sky.Tick();
                answers[0].SetResult(warm(5)); Until(() => asks.Count > 1, 3);
                Is(string.Join(",", asks) + " " + (Get(weather, null, "last") == null), "Old,New True", "the answer for the old place is not shown, and the new one is asked for at once");
                answers.Last().SetResult(warm(9)); Until(() => Get(weather, null, "last") != null, 3);
                Is(((string)Get(weather, null, "lastFor") ?? "").StartsWith("Newtown") && !(bool)Get(weather, null, "asking"), true, "the weather of the new place");
            }
            finally { WeatherWidget.From = from; for (int i = 0; i < names.Length; i++) Put(weather, null, names[i], was[i]); }

            // ---- Wi-Fi and Bluetooth
            Type quick = typeof(SwitchesWidget); var switches = only(boards[1], "switches"); var answer = quick.GetMethod("Answer", Within); var away = (HashSet<Windows.Devices.Radios.RadioKind>)Get(quick, null, "away"); away.Clear();
            var grid = (System.Windows.Controls.Primitives.UniformGrid)Get(quick, switches, "tiles");
            Func<string> tiles = () => { var next = (DateTime)Get(quick, switches, "next"); return string.Join(",", grid.Children.Cast<UIElement>().Select(c => System.Windows.Automation.AutomationProperties.GetName(c)).Where(n => n.StartsWith("Wi-Fi") || n.StartsWith("Bluetooth"))) + (next == DateTime.MaxValue ? "" : " again in " + Math.Round((next - DateTime.UtcNow).TotalMinutes)); };
            Action<bool, Windows.Devices.Radios.RadioKind[]> said = (asked, found) => answer.Invoke(switches, new object[] { asked, found });
            int full = grid.Children.Count, leaves = ((System.Collections.ICollection)Get(typeof(Widget), switches, "leaving")).Count;
            said(false, new Windows.Devices.Radios.RadioKind[0]); Is(tiles(), "Wi-Fi, No answer,Bluetooth, No answer again in 1", "Windows does not answer: they stay, and it is asked again");
            said(true, new[] { Windows.Devices.Radios.RadioKind.WiFi }); Is(tiles().Replace(", No answer", "") + " " + grid.Children.Count, "Wi-Fi again in 5 " + Math.Min(full, 1 + ((System.Collections.ICollection)Get(quick, switches, "links")).Count), "a PC without Bluetooth, for now");
            said(false, new Windows.Devices.Radios.RadioKind[0]); Is(tiles(), "Wi-Fi, No answer again in 1", "what is known stays known");
            said(true, new[] { Windows.Devices.Radios.RadioKind.Bluetooth, Windows.Devices.Radios.RadioKind.WiFi }); Is(tiles().Replace(", No answer", "") + " " + grid.Children.Count, "Wi-Fi,Bluetooth " + full, "it is back, in its own place");
            Put(quick, switches, "next", DateTime.UtcNow.AddSeconds(-1)); switches.Tick(); switches.Tick();
            Is((DateTime)Get(quick, switches, "next") == DateTime.MaxValue, true, "it is looked for when the time has come"); Is(((System.Collections.ICollection)Get(typeof(Widget), switches, "leaving")).Count, leaves, "and nothing piles up");
            away.Clear();

            // ---- One folder that the index of Windows has trouble with
            var known = typeof(FileSearch).GetField("Known", Within); object index = known.GetValue(null); var missed = typeof(FileSearch).GetMethod("Missed", Within); string[] all = FileSearch.Places().Keys.ToArray();
            try
            {
                Func<Func<string, bool>, string> without = has =>
                {
                    known.SetValue(null, new Func<System.Data.OleDb.OleDbConnection, string, bool>((i, p) => has(p))); FileSearch.Forget();
                    try { return string.Join(",", ((List<string>)missed.Invoke(null, new object[] { null })).Select(p => Array.IndexOf(FileSearch.Places().Keys.ToArray(), p))); } catch (System.Reflection.TargetInvocationException) { return "error"; }
                };
                if (all.Length > 1)
                {
                    Is(without(p => { if (p == FileSearch.Places().Keys.First()) throw new InvalidOperationException("no"); return true; }), "0", "one folder it cannot tell about is read without it, and only that one");
                    Is(without(p => true) + without(p => { throw new InvalidOperationException("no"); }), "error", "all of them: then the index is of no use");
                }
            }
            finally { known.SetValue(null, index); FileSearch.Forget(); }
        }
        finally { places[0] = place; Lights.App = app; Web.Patience = patience; Lights.Pretend = pretend; Lights.Effects = effects; Directory.Delete(dir, true); }
    }

    // What the settings say at the bottom fits the row that is marked, the search finds nothing twice, and a long message lies over nothing.
    static void SaidRight()
    {
        string dir = Path.Combine(Path.GetTempPath(), "kb-home-test-" + Guid.NewGuid());
        Directory.CreateDirectory(dir);
        System.Threading.SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
        var apps = typeof(AppEntry).GetField("startApps", Within); object before = apps.GetValue(null);
        object read = Get(typeof(AppEntry), null, "startRead");
        try
        {
            Look.Load(dir); File.WriteAllText(Path.Combine(dir, "windows-taskbar"), ""); File.WriteAllText(Path.Combine(dir, "apps.txt"), "Paint | app:Paint\r\n");
            apps.SetValue(null, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "Paint", @"C:\none\paint.exe" }, { "Quizzle", @"C:\none\quizzle.exe" } });
            Put(typeof(AppEntry), null, "startRead", DateTime.UtcNow);   // or the menu reads this PC's own apps in over these
            var home = new HomeWindow(dir, 1920, 1080);
            Type kind = typeof(MenuWindow); var menu = home.Menu; var select = kind.GetMethod("Select", Within); var mark = kind.GetMethod("Mark", Within);
            Func<MenuWindow, string> hint = m => ((TextBlock)Get(kind, m, "hint")).Text;
            var keys = new System.Windows.Interop.HwndSource(0, 0, 0, 0, 0, "", IntPtr.Zero); var onKey = kind.GetMethod("OnKey", Within);
            Action<MenuWindow, System.Windows.Input.Key> press = (m, key) => onKey.Invoke(m, new object[] { m, new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, keys, 0, key) { RoutedEvent = System.Windows.Input.Keyboard.KeyDownEvent } });
            var sections = (List<Tuple<string, string, Func<List<Option>>>>)Get(kind, menu, "sections");
            for (int i = 0; i < sections.Count; i++)
            {
                select.Invoke(menu, new object[] { i });
                var options = (List<Option>)Get(kind, menu, "options");
                Is(options.Count > 0, true, sections[i].Item1 + " has something to show");
                for (int r = 0; r < options.Count; r++)
                {
                    Option o = options[r]; string where = sections[i].Item1 + ", " + o.Name;
                    Put(kind, menu, "row", r); mark.Invoke(menu, null);
                    string says = hint(menu);
                    Is(says.EndsWith("Esc to close"), true, where + ": how to close it");
                    if (o.Samples != null) continue;
                    if (o.Words) { Is(says.Contains("Left") || says.Contains("Enter"), false, where + ": a text has no keys"); continue; }
                    // The keys are really pressed, but what they do is only counted: some of it would change this PC.
                    int turned = 0, chosen = 0; var change = o.Change; var run = o.Run;
                    if (change != null) o.Change = by => turned += by;
                    if (run != null) o.Run = delegate { chosen++; };
                    Func<System.Windows.Input.Key, int> moves = key => { turned = chosen = 0; press(menu, key); return turned * 10 + chosen; };
                    int right = moves(System.Windows.Input.Key.Right), left = moves(System.Windows.Input.Key.Left), enter = moves(System.Windows.Input.Key.Enter);
                    o.Change = change; o.Run = run;
                    if (o.Also != null) Is(right + " " + says.Contains("Right to delete it"), "10 True", where + ": the right arrow presses the second button");
                    else if (o.On != null && run == null) Is(enter + " " + says.Contains("Enter to switch on or off") + says.Contains("Left"), "10 TrueFalse", where + ": Enter switches it");
                    else Is(says.Contains("Left and right"), right == 10 && left == -10, where + ": left and right");
                    Is(says.Contains("Enter"), enter != 0 && (run != null || o.On != null), where + ": Enter");
                    if (o.Name.StartsWith("Open ")) Is(o.Out, true, where + ": the arrow that says it opens something else");
                }
            }
            // Words in the field at the top take the place of the section, and a press goes to the setting.
            var find = (System.Windows.Controls.TextBox)Get(kind, menu, "find"); Func<string> listed = () => string.Join("|", ((List<Option>)Get(kind, menu, "options")).Select(o => o.Name + "/" + o.Value()));
            find.Text = "accent colour"; Is(listed(), "Accent colour/Look", "a setting is found in the menu itself");
            find.Text = "zzqx"; Is(listed().StartsWith("No setting"), true, "nothing found is said");
            select.Invoke(menu, new object[] { 0 }); Is(find.Text + listed().Contains("No setting"), "False", "another section ends the search");
            Is(listed().Contains("Show all " + Look.Themes.Count() + " themes"), true, "a few themes first, and all of them one press away");
            // What was reported stays when another row is marked.
            select.Invoke(menu, new object[] { 0 }); ((TextBlock)Get(kind, menu, "hint")).Text = "Saved"; mark.Invoke(menu, null);
            Is(hint(menu), "Saved", "a report is not written over");
            Is(sections.Single(s => s.Item1 == "Bar").Item3().Any(o => o.Words), true, "without the bar its page says what the bar is");
            Is(menu.Find("mute").Contains(Tuple.Create("Sound", "Volume")), true, "the sound is found by another word too");

            var guide = new MenuWindow(home, true); int steps = ((System.Collections.ICollection)Get(kind, guide, "sections")).Count;
            select.Invoke(guide, new object[] { 0 }); Is(hint(guide).Contains("Tab for the next step"), true, "the first step of the guide");
            select.Invoke(guide, new object[] { steps - 1 }); Is(hint(guide).EndsWith("Tab to finish"), true, "the last step has no next one");

            var all = new AppsWindow(home);
            typeof(AppsWindow).GetMethod("Shape", Within).Invoke(all, null); all.Fill();
            ((TextBox)Get(typeof(AppsWindow), all, "search")).Text = "quizz";
            Func<string> found = () => string.Join(",", ((System.Collections.IEnumerable)Get(typeof(AppsWindow), all, "shown")).Cast<object>().Select(t => (string)t.GetType().GetField("Name").GetValue(t)).Where(n => n.Contains("Quizzle")));
            Is(found(), "Quizzle", "an app stands once in the search");

            var show = typeof(HomeWindow).GetMethods(Within).Single(m => m.Name == "Show" && m.DeclaringType == typeof(HomeWindow) && m.GetParameters().Length == 1);
            string words = string.Concat(Enumerable.Repeat("The computer with the lights did not answer this time. ", 6));
            foreach (string size in new[] { "1366x768", "1920x1080", "2560x1440" })
                foreach (string side in new[] { "Left", "Right" })
                    foreach (string page in new[] { "home", "games" })
                    {
                        string[] s = size.Split('x'); string where = "a long message on " + size + ", " + side + ", " + page;
                        Look.Set("align", side); home.Cover(new Rect(0, 0, int.Parse(s[0]), int.Parse(s[1])));
                        show.Invoke(home, new object[] { Enum.Parse(show.GetParameters()[0].ParameterType, page == "home" ? "Home" : "Games") }); home.Arrange();
                        if (size == "1366x768") home.Say(words);   // also when it comes before the page is laid out
                        var root = (FrameworkElement)typeof(HomeWindow).GetProperty("Root", Within).GetValue(home, null); var room = new Size(int.Parse(s[0]), int.Parse(s[1]));
                        Action lay = delegate { root.Measure(room); root.Arrange(new Rect(room)); root.UpdateLayout(); };
                        lay(); if (size != "1366x768") home.Say(words); lay();
                        Func<string, Rect> of = name => { var e = (FrameworkElement)Get(typeof(HomeWindow), home, name); return e.IsVisible || e.Visibility == Visibility.Visible ? e.TransformToAncestor(root).TransformBounds(new Rect(e.RenderSize)) : Rect.Empty; };
                        Rect said = of("said");
                        Is(said.Width > 200 && said.Height > 20, true, where + ": it is there");
                        foreach (string other in new[] { "tabs", "time", "listRow" }) Is(said.IntersectsWith(of(other)), false, where + ": clear of " + other + ", " + said + " and " + of(other));
                        Is(of("listRow").IsEmpty, page == "home", where + ": the lists");
                        home.Say("");
                    }
        }
        finally { apps.SetValue(null, before); Put(typeof(AppEntry), null, "startRead", read); Directory.Delete(dir, true); }
    }

    // What someone has chosen or typed, through files that are held or away.
    static void SideScreen()
    {
        string dir = Path.Combine(Path.GetTempPath(), "kb-home-test-" + Guid.NewGuid());
        Directory.CreateDirectory(dir);
        try
        {
            Look.Load(dir);
            var home = new HomeWindow(dir, 1920, 1080);
            var side = new SideWindow(new Rect(0, 0, 1920, 1080), home, 0);
            var glow = (GradientStop)Get(typeof(SideWindow), side, "roomGlow");
            Action answer = delegate { typeof(SideWindow).GetMethod("Answered", Within).Invoke(side, null); };
            glow.Color = Colors.Lime; answer();
            Is(glow.Color, Colors.Lime, "the same answer from KB.Setup colours nothing again on the side screen");
            home.Lights.Online = !home.Lights.Online; answer();
            Is(glow.Color == Colors.Lime, false, "a new one does");
            glow.Color = Colors.Lime; side.Arrange();
            Is(glow.Color == Colors.Lime, false, "and so does another look");
            Is(Get(typeof(HomeWindow), home, "covered"), 0, "nothing covers the screen here");
            Func<object> resting = () => typeof(HomeWindow).GetProperty("Resting", Within).GetValue(home, null);
            Is(resting(), false, "so everything is asked for");
            Put(typeof(HomeWindow), home, "covered", 1);
            Is(resting(), true, "but not what only the home screen shows during a game");
        }
        finally { Directory.Delete(dir, true); }
    }

    static void Kept()
    {
        string dir = Path.Combine(Path.GetTempPath(), "kb-home-test-" + Guid.NewGuid()), marks = Path.Combine(dir, "game-marks.txt"), row = Path.Combine(dir, "apps.txt"), photos = Path.Combine(dir, "photos");
        Directory.CreateDirectory(dir);
        System.Threading.SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());   // as in the program: answers arrive on this thread
        try
        {
            Look.Load(dir);
            File.WriteAllText(marks, "favourite\tone\r\nhidden\ttwo\r\n"); File.WriteAllText(Path.Combine(dir, "windows-taskbar"), "");
            var home = new HomeWindow(dir, 1920, 1080);
            var games = Get(typeof(HomeWindow), home, "games"); var mark = typeof(HomeWindow).GetMethod("MarkGame", Within); var again = typeof(HomeWindow).GetMethod("ReadMarks", Within);
            var three = new List<Item> { new Item { Label = "Three" } };
            Put(typeof(HomeWindow), home, "allGames", three); games.GetType().GetMethod("Fill").Invoke(games, new object[] { three });
            using (new FileStream(marks, FileMode.Open, FileAccess.Read, FileShare.None)) { again.Invoke(home, null); mark.Invoke(home, new object[] { true }); }
            Is(File.ReadAllText(marks), "favourite\tone\r\nhidden\ttwo\r\n", "nothing is written over a file that could not be read");
            mark.Invoke(home, new object[] { true });
            Is(string.Join("|", File.ReadAllLines(marks).OrderBy(l => l)), "favourite\tone|favourite\tthree|hidden\ttwo", "and the next press adds to it");
            using (new FileStream(marks, FileMode.Open, FileAccess.Read, FileShare.None)) again.Invoke(home, null);
            mark.Invoke(home, new object[] { true });
            Is(File.ReadAllText(marks).Contains("favourite\tthree"), true, "a favourite that did not show as one stays one");
            mark.Invoke(home, new object[] { true }); Is(File.ReadAllText(marks).Contains("three"), false, "and the press after that takes the mark off");

            // A drive that is nearly full.
            const long Gb = 1L << 30;
            Is(StorageWidget.Tight(9 * Gb, 100 * Gb), true, "more than nine tenths is nearly full"); Is(StorageWidget.Tight(10 * Gb, 100 * Gb), false, "nine tenths is not yet");
            Is(StorageWidget.Tight(0, 100 * Gb), true, "nothing left"); Is(StorageWidget.Tight(0, 0), false, "a drive that does not say how large it is");
            var level = new Level(200, null) { Value = 0.95 }; Func<System.Windows.Media.Color> shade = () => ((System.Windows.Media.SolidColorBrush)((System.Windows.Controls.Border)Get(typeof(Level), level, "fill")).Background).Color;
            level.Alarm = true; Is(shade(), Ui.Alarm, "its bar is red"); level.Colour(); Is(shade(), Ui.Alarm, "and stays so when the lights change"); level.Alarm = false; Is(shade(), Ui.Accent.Color, "and goes back");

            // Just start typing, on the games page.
            var meant = typeof(HomeWindow).GetMethod("Meant", Within);
            var names = new[] { "Alpha", "Beta Two", "\u00C9clair", "Beta One", "The Gamma", "7 Steps", "Delta: Eleven", null, "Aaron" };
            Func<string, int, object> go = (w, now) => meant.Invoke(null, new object[] { names, w, now });
            Is(go("b", 0), 1, "a letter goes to the first name with it"); Is(go("b", 1), 3, "and on to the next"); Is(go("B", 3), 1, "and around");
            Is(go("be", 3), 3, "more letters stay on a name that fits"); Is(go("beta o", 1), 3, "with a space in it"); Is(go("e", 0), 2, "accents do not matter");
            Is(go("g", 0), 4, "a word inside the name, when no name begins with it"); Is(go("ele", 0), 6, "also after a sign"); Is(go("7", 0), 5, "a number");
            Is(go("aa", 0), 8, "the same letter twice is a name first"); Is(go("bb", 1), 3, "or else the next one with that letter");
            Is(go("x", 0), -1, "nothing"); Is(go("-", 0), -1, "a sign alone"); Is(go(" ", 0), -1, "a space alone"); Is(meant.Invoke(null, new object[] { new string[0], "a", 0 }), -1, "no games");
            // How long the games are played.
            string times = Path.Combine(Path.GetTempPath(), "kb-home-times-" + Guid.NewGuid()); Directory.CreateDirectory(times);
            try
            {
                var steamy = new Item { Label = "Mossvalley", Folder = @"\common\Mossvalley\", Timed = true, Minutes = 600 }; var other = new Item { Label = "Tidebreaker", Folder = @"D:\Games\Tidebreaker\" }; var inner = new Item { Label = "Tidebreaker 2", Folder = @"D:\Games\Tidebreaker\Two\" }; var byName = new Item { Label = "Paper Fox" };
                var list = new List<Item> { steamy, other, inner, byName }; var day = new DateTime(2026, 5, 6, 20, 0, 0); string kept = PlayTime.FileOf(times);
                Is(PlayTime.GameOf(@"D:\Games\Tidebreaker\bin\t.exe", list) == other, true, "the game by its folder"); Is(PlayTime.GameOf(@"d:\games\tidebreaker\two\t.exe", list) == inner, true, "the inner one"); Is(PlayTime.GameOf(@"C:\Windows\explorer.exe", list) == null && PlayTime.GameOf("", list) == null, true, "no game");
                PlayTime.Forget(); PlayTime.Count(times, @"C:\Windows\explorer.exe", list, day); Is(File.Exists(kept), false, "nothing played, nothing written");
                PlayTime.Count(times, @"E:\steamapps\common\Mossvalley\m.exe", list, day); Is(steamy.Minutes, 600, "Steam counts its own");
                for (int i = 0; i < 90; i++) PlayTime.Count(times, @"D:\Games\Tidebreaker\t.exe", list, day.AddMinutes(i)); Is(other.Minutes, 90, "ninety minutes"); Is(Played.About(other).EndsWith(", 1 hour counted so far"), true, "says since when: " + Played.About(other)); Is(Played.About(steamy).EndsWith("10 hours in total"), true, "Steam's is the whole time");
                PlayTime.Count(times, @"C:\Paper Fox\p.exe", list, day.AddMinutes(90)); PlayTime.Count(times, "", list, day.AddMinutes(91)); Is(File.ReadAllText(kept), "tidebreaker\t90\t2026-05-06 21:29\r\npaperfox\t1\t2026-05-06 21:30\r\n", "in the file once the game is over");
                PlayTime.Forget(); var later = new List<Item> { new Item { Label = "Tidebreaker" }, new Item { Label = "Paper Fox", Timed = true, Minutes = 7 } }; PlayTime.Fill(times, later); Is(later[0].Minutes + " " + later[0].Played.ToString("HH:mm") + " " + later[1].Minutes, "90 21:29 7", "back after a new start");
                PlayTime.On = false; PlayTime.Count(times, @"D:\Games\Tidebreaker\t.exe", list, day.AddHours(3)); Is(other.Minutes, 90, "switched off"); PlayTime.On = true;
                File.WriteAllText(kept, "a\tx\t\r\n\t5\t\nb\t-3\t\nc\t4\tnever\r\nd\t99999999999\t\r\n"); PlayTime.Forget(); var odd = new List<Item> { new Item { Label = "a" }, new Item { Label = "b" }, new Item { Label = "c" }, new Item { Label = "d" } }; PlayTime.Fill(times, odd); Is(string.Join(",", odd.Select(o => o.Minutes)) + Played.When(odd[2]), "0,0,4,0Not played yet", "a damaged file");
                using (new FileStream(kept, FileMode.Open, FileAccess.Read, FileShare.None)) { PlayTime.Forget(); PlayTime.Count(times, @"D:\Games\Tidebreaker\t.exe", list, day); PlayTime.Save(day); } Is(File.ReadAllText(kept).StartsWith("a\tx"), true, "one that another program holds is not written over");
            }
            finally { PlayTime.Forget(); Directory.Delete(times, true); }

            // Pick a game for me.
            var pick = typeof(HomeWindow).GetMethod("Pick", Within); var had = new List<string>(); var dice = new Random(5); var five = new[] { "a", "b", "c", "d", "e" }; int now9 = 0; var turns = new List<string>();
            for (int i = 0; i < 4; i++) { now9 = (int)pick.Invoke(null, new object[] { five, now9, had, dice }); turns.Add(five[now9]); }
            Is(turns.Distinct().Count(), 4, "four picks are four games"); bool stays = false; for (int i = 0; i < 200; i++) { int was = now9; now9 = (int)pick.Invoke(null, new object[] { five, now9, had, dice }); stays |= was == now9; }
            Is(stays, false, "never the one that is marked"); Is(pick.Invoke(null, new object[] { new[] { "a" }, 0, had, dice }), -1, "no other one"); Is(pick.Invoke(null, new object[] { new string[0], 0, had, dice }), -1, "none at all");
            Is(Gamepad.FromXbox(0x80, 0, 0), 32768, "the right stick of an Xbox controller, pressed"); var stick = new byte[64]; stick[0] = 1; stick[1] = stick[2] = 128; stick[8] = 8; stick[9] = 0x80; Is(Gamepad.Parse(stick, 0, 64, false), 32768, "and of a PlayStation one");

            // Rain that is coming, and lines to tick off.
            Func<int, int, WeatherWidget.Hour> hour = (h, c) => new WeatherWidget.Hour { At = new DateTime(2026, 1, 1).AddHours(h), Code = c }; Look.Set("clockStyle", "24 hours"); var noon = new DateTime(2026, 1, 1, 12, 15, 0);
            Is(WeatherWidget.Soon(3, noon, new[] { hour(12, 61), hour(13, 3), hour(18, 61), hour(19, 71) }), "Rain from 18:00", "an hour that has begun is not coming"); Is(WeatherWidget.Soon(3, noon, new[] { hour(20, 71) }), "Snow from 20:00", "snow");
            Is(WeatherWidget.Soon(61, noon, new[] { hour(13, 63), hour(15, 2) }), "Dry from 15:00", "when it is over"); Is(WeatherWidget.Soon(3, noon, new[] { hour(13, 1), hour(25, 61) }), "", "tomorrow is far away"); Is(WeatherWidget.Soon(61, noon, new WeatherWidget.Hour[0]), "", "no hours known");
            Look.SetPrivate("notes", ""); var note = new NotesWidget(); typeof(Widget).GetField("Spot").SetValue(note, new Spot { Kind = "notes", W = 4, H = 2 }); typeof(NotesWidget).GetMethod("Build", Within).Invoke(note, null);
            var paper = (System.Windows.Controls.TextBox)Get(typeof(NotesWidget), note, "box"); Action tick = () => typeof(NotesWidget).GetMethod("ToTick", Within).Invoke(note, null);
            paper.Text = "one\ntwo"; paper.CaretIndex = 5; tick(); Is(paper.Text + paper.CaretIndex, "one\n\u2610 two7", "a line gets a box, and the writing goes on where it was"); tick(); Is(paper.Text, "one\n\u2611 two", "ticked off"); tick(); Is(paper.Text, "one\n\u2610 two", "and not");
            paper.CaretIndex = 0; tick(); Is(paper.Text, "\u2610 one\n\u2610 two", "the first line"); paper.Text = ""; tick(); Is(paper.Text + paper.CaretIndex, "\u2610 2", "an empty note");
            var able = typeof(NotesWidget).GetMethod("Tickable", Within); Is(able.Invoke(null, new object[] { "a \u2610", 2 }), false, "a box in the middle of a line is only a sign"); Is(able.Invoke(null, new object[] { "a\n\u2611", 2 }), true, "one that begins it is not"); Is(able.Invoke(null, new object[] { "", -1 }), false, "nothing under the mouse");

            var typed = typeof(HomeWindow).GetMethod("Typed", Within); var showing = typeof(HomeWindow).GetField("view", Within); object before = showing.GetValue(home);
            Func<int> at = () => (int)games.GetType().GetField("Selected").GetValue(games);
            games.GetType().GetMethod("Fill").Invoke(games, new object[] { new[] { "Alpha", "Beta", "Bravo" }.Select(n => new Item { Label = n }).ToList() });
            showing.SetValue(home, Enum.Parse(showing.FieldType, "Games"));
            typed.Invoke(home, new object[] { "b" }); Is(at(), 1, "typing a letter marks the game"); typed.Invoke(home, new object[] { "r" }); Is(at(), 2, "the next letter belongs to it");
            Put(typeof(HomeWindow), home, "wrote", DateTime.UtcNow.AddSeconds(-5)); typed.Invoke(home, new object[] { "a" }); Is(at(), 0, "after a pause it begins again");
            typed.Invoke(home, new object[] { "x" }); Is(at(), 0, "no such game leaves the mark");
            Is(typed.Invoke(home, new object[] { "\u0017" }), false, "Ctrl and a letter is not writing"); Is(typed.Invoke(home, new object[] { "" }), false, "nor is nothing");
            showing.SetValue(home, before); games.GetType().GetMethod("Fill").Invoke(games, new object[] { three });

            File.WriteAllText(row, "# mine\r\nPaint | app:Paint\r\n");
            new AppList(row).Toggle("Notes");
            Is(File.ReadAllText(row) + Directory.GetFiles(dir, "apps*").Length, "# mine\r\nPaint | app:Paint\r\nNotes | app:Notes\r\n1", "the row of apps");

            // Weather on two boards. The place is chosen in one of them.
            var boards = new List<Board>();
            foreach (string name in new[] { "side", "side2", "side3" }) { Look.Set("board." + name, new object[0]); var board = new Board(null, name); board.Fill(1760, 980, 1); boards.Add(board); }
            boards[0].Add("weather"); boards[1].Add("weather"); boards[2].Add("photos");
            Func<Board, Widget> only = board => { board.Sync(); return ((System.Collections.IEnumerable)Get(typeof(Board), board, "widgets")).Cast<Widget>().First(); };
            Type weather = typeof(WeatherWidget); Widget one = only(boards[0]), two = only(boards[1]);
            Func<Widget, bool> asks = w => (bool)weather.GetProperty("Asked", Within).GetValue(w, null);
            Is(asks(one) && asks(two), true, "both ask for a place");
            object last = Get(weather, null, "last"), lastFor = Get(weather, null, "lastFor"), asked = Get(weather, null, "asked");
            Look.SetPrivate("weather", "Testville|1|2");
            Put(weather, null, "last", new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject("{\"current\":{\"temperature_2m\":7.4,\"weather_code\":3,\"is_day\":1},\"daily\":{\"time\":[\"2026-12-15\",\"2026-12-16\",\"2026-12-17\",\"2026-12-18\"],\"weather_code\":[3,3,3,3],\"temperature_2m_max\":[7,7,7,7],\"temperature_2m_min\":[1,1,1,1]}}"));
            Put(weather, null, "lastFor", "Testville|1|2" + ((bool)weather.GetProperty("Warm", Within).GetValue(null, null) ? "|F" : "|C")); Put(weather, null, "asked", DateTime.UtcNow);
            two.Tick(); Is(asks(two), false, "the other field goes away too");
            weather.GetMethod("Ask", Within).Invoke(two, null); two.Tick(); Is(asks(two), true, "but not while someone changes the place");
            Put(weather, null, "last", last); Put(weather, null, "lastFor", lastFor); Put(weather, null, "asked", asked);

            // Photos on a drive that is away, and one from a phone that was held upright.
            Look.SetPrivate("photos", photos);
            Widget wall = only(boards[2]); var face = (Border)Get(typeof(PhotosWidget), wall, "face");
            Func<string> says = () => face.Child == null ? "photo" : TextsOf(face.Child).Split('|').Last();   // under the sign and the name
            wall.Tick(); Is(says(), "The folder with your photos cannot be reached", "the drive is away");
            Directory.CreateDirectory(photos); wall.Tick(); Is(says(), "No photos in that folder", "nothing in it");
            string broken = Path.Combine(photos, "broken.jpg"); File.WriteAllText(broken, "x"); wall.Tick(); Is(says(), "The photos in that folder cannot be read", "only a damaged one");
            foreach (int held in new[] { 1, 2, 3, 4, 5, 6, 7, 8 })
            {
                var about = new BitmapMetadata("jpg"); about.SetQuery("/app1/ifd/{ushort=274}", (ushort)held);
                var pixels = new byte[400 * 200 * 3]; for (int y = 0; y < 100; y++) for (int x = 0; x < 200 * 3; x++) pixels[y * 1200 + x] = 255;   // white in the first corner
                var maker = new JpegBitmapEncoder(); maker.Frames.Add(BitmapFrame.Create(BitmapSource.Create(400, 200, 96, 96, PixelFormats.Bgr24, null, pixels, 1200), null, about, null));
                using (var f = File.Create(Path.Combine(photos, held + ".jpg"))) maker.Save(f);
            }
            wall.Tick(); Is(face.Child, null, "and back");
            string shownAll = ""; for (int i = 0; i < 40; i++) { Put(typeof(PhotosWidget), wall, "turn", 0); wall.Tick(); shownAll += says(); }
            Is(shownAll.Replace("photo", ""), "", "a damaged photo among others is passed over"); File.Delete(broken); Put(typeof(PhotosWidget), wall, "files", null); wall.Tick();
            // Two widgets with photos, and the folder is chosen in the other one.
            string second = Path.Combine(dir, "second"); Directory.CreateDirectory(second); Put(typeof(PhotosWidget), wall, "turn", 1);
            Look.SetPrivate("photos", second); wall.Tick(); Is(says(), "No photos in that folder", "another folder counts in every widget at once");
            Look.SetPrivate("photos", photos); Put(typeof(PhotosWidget), wall, "turn", 1); wall.Tick(); Is(says(), "photo", "and the first one again");
            // On the screen the folder is read beside the window, and one that was chosen meanwhile counts.
            string empty = Path.Combine(dir, "empty"); Directory.CreateDirectory(empty); Look.SetPrivate("photos", empty); Put(typeof(PhotosWidget), wall, "files", null); Put(typeof(PhotosWidget), wall, "turn", 0);
            Ui.Still = false;
            try
            {
                wall.Tick(); Is(face.Child, null, "the picture stays while the next folder is read"); Look.SetPrivate("photos", photos);
                for (int i = 0; i < 200 && Get(typeof(PhotosWidget), wall, "files") == null; i++) { System.Threading.Thread.Sleep(20); System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(new Action(delegate { }), System.Windows.Threading.DispatcherPriority.Background); }
            }
            finally { Ui.Still = true; }
            var there = (string[])Get(typeof(PhotosWidget), wall, "files"); Is(there != null && there.Length == 8 && face.Child == null, true, "the folder that was chosen last");
            Ui.Still = false;
            try
            {
                Brush was = face.Background; Put(typeof(PhotosWidget), wall, "turn", 0); wall.Tick(); bool atOnce = face.Background != was;
                for (int i = 0; i < 200 && face.Background == was; i++) { System.Threading.Thread.Sleep(20); System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(new Action(delegate { }), System.Windows.Threading.DispatcherPriority.Background); }
                Is(atOnce + " " + (face.Background != was), "False True", "the next photo is read beside the window");
            }
            finally { Ui.Still = true; }
            Func<int, int, string> loaded = (held, width) =>
            {
                var p = new FormatConvertedBitmap(Pictures.Load(Path.Combine(photos, held + ".jpg"), width), PixelFormats.Bgr24, null, 0);
                Func<int, int, bool> white = (x, y) => { var dot = new byte[3]; p.CopyPixels(new Int32Rect(x, y, 1, 1), dot, 3, 0); return dot[0] > 128; };
                int r = p.PixelWidth - 5, d = p.PixelHeight - 5;
                return p.PixelWidth + "x" + p.PixelHeight + " " + (white(4, 4) ? "left top" : white(r, 4) ? "right top" : white(4, d) ? "left bottom" : white(r, d) ? "right bottom" : "none");
            };
            Is(string.Join(", ", new[] { 1, 3, 6, 8 }.Select(h => loaded(h, 100))), "100x50 left top, 100x50 right bottom, 100x200 right top, 100x200 left bottom", "photos are upright, and as wide as asked for");
            Is(string.Join(", ", new[] { 2, 4, 5, 7 }.Select(h => loaded(h, 100))), "100x50 right top, 100x50 left bottom, 100x200 left top, 100x200 right bottom", "also those that were saved as in a mirror");
            Is(loaded(6, 300) + ", " + loaded(1, 900), "200x400 right top, 400x200 left top", "and never made larger");
        }
        finally { Directory.Delete(dir, true); }
        Is(string.Join(",", FileSearch.Words("a\uD83D holiday")).Contains("holiday"), true, "half of an emoji in the search field");
    }

    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length > 0 && Environment.GetEnvironmentVariable("KB_TEST_HANGS") != null) System.Threading.Thread.Sleep(30000);
        if (args.Length > 0) return 0;   // a part of the program that starts itself for one job must not start all the tests again
        Ui.Still = true;
        Boards(); BesideTheApps(); Pads(); ShopFiles(); First(); ScreenNumbers(); WhatFills(); OwnList(); Voices(); FolderOnBar(); FilesByName(); WhatMayRun(); FromOthers(); EdgeOfScreens(); LowScreens(); GraphicsCards(); SingleLights(); CopyOfAll(); ForTheHelper(); MenuRows(); StartMenuOnce(); Months(); Looks(); Layouts(); Heard(); Monitors(); Widgetry(); Covers(); News(); Minimised(); RowOfApps(); FontChoice(); WallpaperFolders(); StylesAndBar(); Panels(); Helpers(); Mishaps(); Screens(); FilesInTheMenu(); OldPictures(); Installing(); KeptOpen(); Waiting(); Answers(); SaidRight(); Kept(); SideScreen(); NothingYet();
        Is(NetworkWidget.Speed(12500000), "100 Mb/s", "network speed");
        Console.WriteLine(passed + " passed, " + failed + " failed");
        return failed;
    }
}
