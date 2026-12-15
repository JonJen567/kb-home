using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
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
        Is(Shops.XboxFolder(Encoding.ASCII.GetBytes("RGBX").Concat(new byte[] { 1, 0, 0, 0 }).Concat(Encoding.Unicode.GetBytes("XboxGames\0")).ToArray()), "XboxGames", "Xbox folder");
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
            File.WriteAllLines(Path.Combine(one, "game-marks.txt"), new[] { "favourite\tmossvalley" });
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
            Is(File.ReadAllLines(Path.Combine(two, "game-marks.txt"))[0], "favourite\tmossvalley", "the favourites");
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
                Is(Board.Of(null, PanelWindow.Quick, "Console", "Standard", 4, rows).First().Kind, "switches", "quick settings with " + rows + " rows");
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

    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length > 0) return 0;   // a part of the program that starts itself for one job must not start all the tests again
        Ui.Still = true;
        Boards(); Pads(); ShopFiles(); First(); ScreenNumbers(); WhatFills(); OwnList(); Voices(); FolderOnBar(); EdgeOfScreens(); LowScreens(); GraphicsCards(); SingleLights(); CopyOfAll(); ForTheHelper(); MenuRows(); StartMenuOnce(); Months(); Looks(); Layouts(); Heard(); Monitors(); Widgetry(); Covers(); News(); Minimised(); RowOfApps(); FontChoice(); WallpaperFolders(); StylesAndBar(); Panels(); Helpers(); Mishaps(); Screens();
        Is(NetworkWidget.Speed(12500000), "100 Mb/s", "network speed");
        Console.WriteLine(passed + " passed, " + failed + " failed");
        return failed;
    }
}
