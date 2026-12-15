// KB.Home: the text for "Something is wrong" under Help. It has what someone who helps needs to know, and nothing about who asks.
// The upper part is made from a fixed list of facts. What programs wrote, such as the list of errors, is cleaned first.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Globalization;
using Map = System.Collections.Generic.Dictionary<string, object>;

static class Report
{
    const RegexOptions Any = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    // Words for everyone: the choices KB.Home has itself. Others, such as a font someone put in the folder, are only called their own.
    public static string Plain(object value)
    {
        string s = Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
        return s == "" ? "none" : Regex.IsMatch(s, @"\A[A-Za-z0-9 .,_()-]{1,60}\z") ? s : "own";
    }

    // One line that a program wrote, without anything that tells who or where.
    public static string Clean(string line, IEnumerable<string> hidden)
    {
        line = Hide(line, hidden);
        // Our own errors can begin with a name that was chosen here, so only that there was one is told.
        line = Regex.Replace(line, @"\b(System\.Exception): .*?(?= ---> |\z)", "$1", RegexOptions.CultureInvariant);
        line = Regex.Replace(line, @"[\""“”„«‹].*[\""“”»›]|(?<!\w)['‘].*['’](?!\w)", "[name]");
        line = Regex.Replace(line, @"[\""“„«‹].*\z", "[name]");
        // Folders have names with spaces, so nothing after the start of one is kept.
        line = Regex.Replace(line, @"((?<![A-Za-z0-9])[A-Za-z]:[\\/](?!/)|\\\\).*\z", "[folder]");
        if (!Frame.IsMatch(line)) line = Regex.Replace(line, @"\S+", m => Token(m.Value));
        return new string(line.Select(c => char.IsControl(c) ? ' ' : c).ToArray());
    }
    // A line that says where in the program it was. The word before the name is in the language of Windows.
    static readonly Regex Frame = new Regex(@"\A\s+\S+ [\w.<>`+$\[\],|]+\([^()]*\)\z", RegexOptions.CultureInvariant);

    static string Token(string piece)
    {
        string core = Regex.Replace(piece, @"\A\W+|\W+\z", "");
        if (piece.Contains("://") || Regex.IsMatch(piece, @"\bwww\.", Any)) return "[link]";
        if (piece.Contains("@")) return "[name]";
        if (Regex.IsMatch(piece, @"(?<![\d.])\d{1,3}(\.\d{1,3}){3}(?![\d.]*\d)") || piece.Contains("::") || core != "" && Regex.IsMatch(piece, @"\A[^\w]*[0-9A-F]{0,4}([:-][0-9A-F]{0,4}){3,}(%\w+)?[^\w]*\z", Any) && !Regex.IsMatch(piece, @"\A\d{4}-\d\d-\d\d\z")
            || Regex.IsMatch(core, @"\.(local|lan|home|internal)(:\d+)?\z", Any)) return "[address at home]";
        return core.Length >= 20 && core.Any(char.IsDigit) && !Regex.IsMatch(core, @"\A\d{4}-\d\d-\d\dT[\d:]+\z") ? "[key]" : piece;
    }

    // Whole words only, so that a game called "It" leaves "Item" alone. The longest first, as one name can stand in another.
    static string Hide(string line, IEnumerable<string> hidden)
    {
        foreach (string word in hidden.Select(w => (w ?? "").Trim()).Where(w => w != "").Distinct().OrderByDescending(w => w.Length))
            line = Regex.Replace(line, (char.IsLetterOrDigit(word[0]) ? @"(?<![\p{L}\p{Nd}])" : "") + Regex.Escape(word) + (char.IsLetterOrDigit(word[word.Length - 1]) ? @"(?![\p{L}\p{Nd}])" : ""), "[name]", Any);
        return line;
    }

    // Of each error: when, which kind, what it says, and where in the program. The last three.
    public static List<string> Errors(string log, IEnumerable<string> hidden)
    {
        var all = new List<List<string>>();
        foreach (string line in (log ?? "").Split('\n').Select(l => l.TrimEnd()))
        {
            if (Regex.IsMatch(line, @"\A\d{4}-\d\d-\d\dT[\d:]+ ")) all.Add(new List<string>());
            if (line != "" && all.Count > 0) all[all.Count - 1].Add(line);
        }
        var words = hidden.ToList();
        var told = new List<string>();
        foreach (var error in all.Skip(Math.Max(0, all.Count - 3)))
        {
            told.Add(Short(Clean(error[0], words)));
            var where = error.Skip(1).Where(l => Frame.IsMatch(l)).ToList();
            var ours = where.Skip(2).Where(l => !Regex.IsMatch(l, @"\A\s+\S+ (System|MS|Microsoft)\."));
            told.AddRange(where.Take(2).Concat(ours.Take(4)).Select(l => "  " + Short(Clean(l, words)).Trim()));
        }
        return told;
    }
    static string Short(string line) { return line.Length > 260 ? line.Substring(0, 260) : line; }

    // The whole text, part by part: a heading and its lines.
    public static List<Tuple<string, List<string>>> Parts(Map own, string screens, int battery, string errors, string crashes, IEnumerable<string> hidden)
    {
        var parts = new List<Tuple<string, List<string>>>();
        Action<string, IEnumerable<string>> add = (head, lines) => { var all = lines.ToList(); parts.Add(Tuple.Create(head, all.Count == 0 ? new List<string> { "None" } : all)); };
        add("This PC", new[] { "KB.Home " + Updates.Version + " on Windows " + Windows() + ", language " + Plain(CultureInfo.CurrentCulture.Name), "Screens: " + screens, "Graphics: " + Graphics(), "Controller: " + (battery >= 0 ? "yes, battery " + battery + " %" : "none, or one that does not tell its battery") });
        add("Changed settings", Look.Standard.Where(p => own.ContainsKey(p.Key) && !Equals(own[p.Key], p.Value)).OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Key + ": " + (p.Key.EndsWith("ont") ? "own" : Plain(own[p.Key]))));
        add("Widgets", own.Where(p => Regex.IsMatch(p.Key, @"\Aboard\.(strip|home|page|side\d*)(@[A-Za-z ]+)?\z")).OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => Plain(p.Key.Substring(6).Replace('@', ' ')) + ": " + string.Join(", ", Kinds(p.Value as object[]))));
        add("The last errors", Errors(errors, hidden));
        var ends = (crashes ?? "").Split('\n').Select(l => l.Trim()).Where(l => l != "").ToList();
        add("Ended by itself", ends.Skip(Math.Max(0, ends.Count - 5)).Select(l => Short(Clean(l, hidden))));
        return parts;
    }
    static IEnumerable<string> Kinds(object[] board)
    {
        object id;
        var found = (board ?? new object[0]).OfType<Map>().Select(w => w.TryGetValue("kind", out id) ? Widgets.Find(id as string) : null).Where(k => k != null).Select(k => k.Id).ToList();
        return found.Count == 0 ? new List<string> { "none" } : found;
    }
    public static string Whole(List<Tuple<string, List<string>>> parts) { return string.Join("\r\n\r\n", parts.Select(p => p.Item1 + "\r\n" + string.Join("\r\n", p.Item2.Select(l => "- " + l)))); }

    static string Machine(string key, string name)
    {
        try { return Convert.ToString(Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\" + key, name, ""), CultureInfo.InvariantCulture) ?? ""; } catch (Exception) { return ""; }
    }
    static string Windows()
    {
        const string Key = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";
        string build = Machine(Key, "CurrentBuild"); int number; int.TryParse(build, out number);
        return (number >= 22000 ? "11 " : "10 ") + Plain(Machine(Key, "DisplayVersion")) + " (" + Plain(build + "." + Machine(Key, "UBR")) + ")";
    }
    static string Graphics()
    {
        var cards = Enumerable.Range(0, 8).Select(i => @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}\000" + i)
            .Select(k => new { Name = Machine(k, "DriverDesc"), Driver = Machine(k, "DriverVersion") }).Where(c => c.Name != "").Select(c => Plain(c.Name) + ", driver " + Plain(c.Driver)).Distinct().ToList();
        return cards.Count == 0 ? "unknown" : string.Join("; ", cards);
    }

    // What a person here chose or wrote: notes, places, pinned and hidden apps, the lists of apps and games, names of saved looks, and who and what is signed in.
    public static List<string> Hidden(string folder, Map own)
    {
        var words = new List<string> { Environment.UserName, Environment.MachineName, Environment.UserDomainName };
        object held;
        if (own.TryGetValue("private", out held) && held is Map) foreach (object v in ((Map)held).Values) words.AddRange((v as string ?? "").Split('\n', '|'));
        foreach (string list in new[] { "apps.txt", "games.txt", "game-marks.txt" }) words.AddRange(Tail(Path.Combine(folder, list), 400000).Split('\n').SelectMany(l => l.Split('|', '\t', '=').Concat(new[] { l })));
        words.AddRange(Look.SavedNames());
        return words.Select(w => w.Trim()).Where(w => w.Length > 1).Distinct().ToList();
    }
    // The end of a file, also while it is written to. Nothing when there is none.
    public static string Tail(string file, int most)
    {
        try
        {
            using (var f = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                bool cut = f.Length > most;
                if (cut) f.Seek(-most, SeekOrigin.End);
                string text = new StreamReader(f, Encoding.UTF8).ReadToEnd();
                return cut ? text.Substring(Math.Min(text.Length, text.IndexOf('\n') + 1)) : text;   // the first line may be half a name
            }
        }
        catch (Exception) { return ""; }
    }
}
