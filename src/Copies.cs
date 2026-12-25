// KB.Home: a copy of everything a person has set up here, as one file to keep or to take to another PC. Notes and the place of the
// weather are in it, so it is meant for its owner. A look for a friend is saved under Look instead.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using Map = System.Collections.Generic.Dictionary<string, object>;

static class Copies
{
    const int Way = 1;   // how a copy is written. A later way gets a higher number
    const string Marks = "game-marks.txt";
    static readonly string[] Lists = { "apps.txt", "games.txt", Marks, "play-time.txt" };

    // This person's Downloads folder, wherever they have moved it.
    public static string Downloads()
    {
        string usual = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders"))
        {
            string own = key == null ? null : key.GetValue("{374DE290-123F-4565-9164-39C4925E467B}") as string;
            return !string.IsNullOrEmpty(own) && Directory.Exists(own) ? own : usual;
        }
    }

    public static string Make(string folder)
    {
        var lists = new Map();
        foreach (string list in Lists) if (File.Exists(Path.Combine(folder, list))) lists[list] = File.ReadAllLines(Path.Combine(folder, list), Encoding.UTF8);
        var looks = Look.SavedNames().Select(n => new { Name = n, Look = Look.Read(n, true) }).Where(l => l.Look != null).ToDictionary(l => l.Name, l => (object)l.Look);
        return new JavaScriptSerializer().Serialize(new Map { { "program", "KB.Home" }, { "copy", Way }, { "look", Look.Everything }, { "looks", looks }, { "lists", lists } });
    }

    // The name of the new file. One that is there already is never written over.
    public static string Save(string folder, string to, DateTime day)
    {
        string text = Make(folder);
        for (int i = 1; ; i++)
        {
            string name = "KB.Home copy " + day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) + (i == 1 ? "" : " (" + i + ")") + ".json";
            if (File.Exists(Path.Combine(to, name))) continue;
            using (var file = new StreamWriter(new FileStream(Path.Combine(to, name), FileMode.CreateNew), new UTF8Encoding(false))) file.Write(text);
            return name;
        }
    }

    public static Map Read(string file)
    {
        string text;
        try { text = Files.Text(file, 2000000); } catch (InvalidDataException) { throw new Exception("That file is not a copy from KB.Home"); }
        return Parse(text);
    }
    public static Map Parse(string text)
    {
        Map copy = null;
        try { copy = new JavaScriptSerializer().DeserializeObject(text) as Map; } catch (ArgumentException) { } catch (InvalidOperationException) { }
        object v;
        if (copy == null || !copy.TryGetValue("program", out v) || !"KB.Home".Equals(v) || !copy.TryGetValue("copy", out v) || !(v is int) || !copy.TryGetValue("look", out v) || !(v is Map)) throw new Exception("That file is not a copy from KB.Home");
        if ((int)copy["copy"] > Way) throw new Exception("That copy is from a newer KB.Home. Update this one first");
        return copy;
    }

    // Windows signs in at another PC by itself when something there is opened, if only for its icon. So a copy brings nothing from a network.
    // A network has other names than the one with two lines: as a file address, and by its number among the folders of Windows.
    public static bool Away(string place)
    {
        string p = place.Trim().Replace('/', '\\');
        Func<string, bool> starts = with => p.StartsWith(with, StringComparison.OrdinalIgnoreCase);
        if (starts("\\") || starts("file:") || starts("search") || p.Contains("::{") || starts("shell:") && p.Contains("\\") && !starts(@"shell:AppsFolder\")) return true;   // shell:Downloads is fine
        if (starts("http:") || starts("https:")) return false;
        var kind = System.Text.RegularExpressions.Regex.Match(p, @"^[A-Za-z][A-Za-z0-9+.\-]+:\\\\");   // such as steam://
        return p.IndexOf(@"\\", kind.Length) >= 0;
    }
    static bool Fits(string line) { return line.Length <= 1000 && line.IndexOfAny(new[] { '\r', '\n' }) < 0 && !line.Split('|').Skip(1).Any(Away); }

    // Puts a copy in the place of what is here. The answer is how many lines were left out.
    public static int Use(string folder, Map copy)
    {
        int without = 0;
        object v;
        var lists = copy.TryGetValue("lists", out v) ? v as Map : null;
        foreach (string list in Lists)
        {
            object[] lines = lists != null && lists.TryGetValue(list, out v) ? v as object[] : null;
            if (lines == null) continue;
            string[] all = lines.OfType<string>().Take(2000).ToArray(), good = all.Where(Fits).ToArray();
            without += lines.Length - good.Length;
            Files.Write(Path.Combine(folder, list), string.Join("\r\n", good) + "\r\n");
        }
        PlayTime.Forget();
        var looks = copy.TryGetValue("looks", out v) ? v as Map : null;
        foreach (var one in looks ?? new Map()) if (one.Value is Map && !Look.Keep(one.Key, (Map)one.Value)) without++;
        var look = new Map((Map)copy["look"]);
        var mine = look.TryGetValue("private", out v) ? v as Map : null;
        if (mine != null)
        {
            mine = mine.Where(p => p.Value is string).ToDictionary(p => p.Key, p => p.Value);
            foreach (string key in mine.Keys.Where(k => k == "photos" || k.StartsWith("wallpaper.")).ToList()) if (Away((string)mine[key])) { mine.Remove(key); without++; }
            if (mine.ContainsKey("barPins")) { string[] pins = ((string)mine["barPins"]).Split('\n'); mine["barPins"] = string.Join("\n", pins.Where(Fits)); without += pins.Count(p => !Fits(p)); }
            look["private"] = mine;
        }
        else look.Remove("private");
        Look.PutBack(look);
        return without;
    }
}
