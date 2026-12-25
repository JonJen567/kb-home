// KB.Home: files and folders by name, for the search in the app menu. The index that is part of Windows answers.
// Where it does not reach, or when it is switched off, the folders people keep their things in are read here instead.
using System;
using System.Collections.Generic;
using System.Data.OleDb;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

static class FileSearch
{
    public const int Most = 8, Letters = 2;   // rows that show, and how much has to be typed first

    public class Hit { public string Path, Name, Where; public bool Folder, Own; public DateTime Changed; }   // Own: a shortcut the person has on the desktop
    public class Answer { public List<Hit> Hits = new List<Hit>(); public bool Off; }   // Off: without the index of Windows

    // Who is asked, and whether the window waits for the answer. Pictures and tests put something else here.
    public static Func<string, bool, Answer> Source = Find;
    public static bool AtOnce;

    const string Index = "Provider=Search.CollatorDSO;Extended Properties='Application=Windows';";
    static DateTime again;   // not asked before this, after it did not answer

    // `inside` also finds it in the middle of a word, as in HolidayPhotos. That takes longer. For a thread of its own.
    public static Answer Find(string query, bool inside)
    {
        var answer = new Answer();
        List<string> words = Words(query);
        if (words.Count == 0) return answer;
        var found = new List<Hit>();
        List<string> missing = null;
        if (DateTime.UtcNow >= again)
            try
            {
                using (var index = new OleDbConnection(Index))
                {
                    index.Open();
                    missing = Missed(index);
                    try { Read(index, Question(words, inside), inside ? 4 : 30, found); } catch (OleDbException) { }   // it took too long, or these words mean nothing to it
                }
            }
            catch (Exception) { again = DateTime.UtcNow.AddMinutes(5); missing = null; }   // switched off, or not a part of this Windows
        answer.Off = missing == null;
        found.AddRange(Walked(missing ?? Places().Keys.ToList()).Where(h => Has(h.Name, words)));
        answer.Hits = Best(found, query);
        foreach (Hit h in answer.Hits) { h.Where = Where(h.Path); h.Own = OnDesktop(h, desks); }
        return answer;
    }

    // For a picture, which must not show what one PC has.
    public static Answer Example(string query, bool inside)
    {
        const string All = "Holiday plan.docx|Documents;Holiday photos\\|Pictures;Holiday budget.xlsx|Documents \u203a Money;Beach holiday.mp4|Videos \u203a 2026;Holiday tickets.pdf|Downloads;Holiday songs.m3u|Music;Maps for the holiday.zip|Downloads";
        var all = All.Split(';').Select(l => l.Split('|')).Select(l => new Hit { Path = "C:\\" + l[0].TrimEnd('\\'), Name = l[0].TrimEnd('\\'), Folder = l[0].EndsWith("\\"), Where = l[1] });
        return new Answer { Hits = Best(all.Where(h => Has(h.Name, Words(query))), query) };
    }

    // ---- What was typed ----

    // Only letters and numbers, so that nothing typed can mean something in the question. The index cuts names the same way.
    public static List<string> Words(string query)
    {
        var words = new List<string>();
        var word = new StringBuilder();
        try { query = query.Normalize(); } catch (ArgumentException) { }   // half of an emoji
        foreach (char c in query + " ")
        {
            UnicodeCategory kind = char.GetUnicodeCategory(c);
            bool part = char.IsLetterOrDigit(c) || kind == UnicodeCategory.NonSpacingMark || kind == UnicodeCategory.SpacingCombiningMark;   // vowels in Hindi and Thai are marks
            if (part && word.Length < 60) word.Append(c);
            else if (!part && word.Length > 0) { words.Add(word.ToString()); word.Clear(); }
        }
        return words.Take(8).ToList();
    }

    public static string Question(List<string> words, bool inside)
    {
        string names = inside ? string.Join(" AND ", words.Select(w => "System.FileName LIKE '%" + w + "%'"))
            : "CONTAINS(System.FileName, '" + string.Join(" AND ", words.Select(w => "\"" + w + "*\"")) + "')";
        return "SELECT System.ItemUrl, System.DateModified, System.FileAttributes FROM SystemIndex WHERE SCOPE='file:' AND " + names + " ORDER BY System.DateModified DESC";
    }

    const CompareOptions Loose = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;
    static bool Has(string name, List<string> words) { return words.All(w => CultureInfo.CurrentCulture.CompareInfo.IndexOf(name, w, Loose) >= 0); }

    // How well a name fits: 0 is the best, -1 is not at all. The same as for apps.
    public static int Fit(string name, string query) { return AppsWindow.Score(name.Replace('_', ' '), "", query.Replace('_', ' ').Trim()); }

    // ---- The answer ----

    // "file:C:/Users/..." is where it really is. System.ItemPathDisplay looks more like it, but has the names of folders in the language of Windows.
    public static string PathOf(string url)
    {
        if (url == null || !url.StartsWith("file:", StringComparison.OrdinalIgnoreCase)) return null;
        string path = url.Substring(5).Replace('/', '\\');
        return path.StartsWith("\\\\\\") ? path.TrimStart('\\') : path;
    }

    static void Read(OleDbConnection index, string question, int seconds, List<Hit> found)
    {
        using (var ask = new OleDbCommand(question, index) { CommandTimeout = seconds })
        using (OleDbDataReader rows = ask.ExecuteReader())
        {
            // The newest come first. Most of what programs keep for themselves is left out here, as asking for that takes seconds.
            for (int seen = 0; found.Count < 400 && seen < 8000 && rows.Read(); seen++)
            {
                string path = PathOf(rows[0] as string);
                long about = rows[2] is DBNull ? 0 : Convert.ToInt64(rows[2]);
                if (path == null || Clutter(path, (FileAttributes)about)) continue;
                found.Add(new Hit { Path = path, Name = Path.GetFileName(path), Folder = (about & (long)FileAttributes.Directory) != 0, Changed = rows[1] is DateTime ? (DateTime)rows[1] : DateTime.MinValue });
            }
            ask.Cancel();   // or closing waits for all the rest
        }
    }

    static readonly string[] programs = new[] { Environment.SpecialFolder.Windows, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.CommonApplicationData }
        .Select(f => Environment.GetFolderPath(f)).Where(f => f != "").Select(f => f + "\\").ToArray();

    // What belongs to Windows and to programs, and not to the person.
    public static bool Clutter(string path, FileAttributes about)
    {
        if ((about & (FileAttributes.Hidden | FileAttributes.System)) != 0) return true;
        if (programs.Any(p => path.StartsWith(p, StringComparison.OrdinalIgnoreCase))) return true;
        if (BarFolder.Unfinished.Any(e => path.EndsWith(e, StringComparison.OrdinalIgnoreCase))) return true;
        // The name of the person may begin with a dot too.
        return (home != "" && path.StartsWith(home + "\\", StringComparison.OrdinalIgnoreCase) ? path.Substring(home.Length + 1) : path).Split('\\').Any(Theirs);
    }
    static readonly string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile).TrimEnd('\\');
    static bool Theirs(string name)
    {
        return name.Length > 1 && (name[0] == '.' || name[0] == '$' || name[0] == '~' && name[1] == '$')
            || name.Equals("AppData", StringComparison.OrdinalIgnoreCase) || name.Equals("node_modules", StringComparison.OrdinalIgnoreCase) || name == "__pycache__";
    }

    static int Kind(Hit h) { return h.Folder ? 0 : FileKind.Rank(h.Name); }
    public static string Glyph(Hit h) { return h.Folder ? FileKind.Folder : FileKind.Sign(h.Name); }
    public static bool Link(Hit h) { return !h.Folder && (h.Name.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) || h.Name.EndsWith(".url", StringComparison.OrdinalIgnoreCase)); }
    // Windows leaves the ending of a shortcut out as well. Not here when there is another one before it, or "Bill.pdf.lnk" looks like a bill.
    public static string Shown(Hit h) { return FileKind.Shown(Link(h) && h.Name.IndexOf('.') == h.Name.Length - 4 ? h.Name.Substring(0, h.Name.Length - 4) : h.Name); }

    // Whether a press opens it at once. The first one is chosen by itself, and Enter comes quickly: what may run is only shown where it
    // lies, and starts from there. Not so for a shortcut of the person's own.
    public static bool Opens(Hit h) { return h.Folder || h.Own || !FileKind.MayRun(h.Name); }

    // A shortcut on the desktop itself was put there by the person, or by something they installed. One from the web has a mark from Windows.
    public static bool OnDesktop(Hit h, params string[] desktops)
    {
        return Link(h) && desktops.Contains(h.Path.Substring(0, Math.Max(0, h.Path.LastIndexOf('\\'))), StringComparer.OrdinalIgnoreCase) && GetFileAttributes(h.Path + ":Zone.Identifier") == uint.MaxValue;
    }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern uint GetFileAttributes(string path);
    static readonly string[] desks = { Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory) };

    // The best first, and some more than show, as those that are apps already fall away.
    public static List<Hit> Best(IEnumerable<Hit> found, string query)
    {
        var own = new HashSet<string>(Places().Keys, StringComparer.OrdinalIgnoreCase);   // Documents and the like are in the menu already
        return found.Where(h => h.Name != "" && !own.Contains(h.Path)).GroupBy(h => h.Path, StringComparer.OrdinalIgnoreCase).Select(g => g.First())
            .Select(h => { int fit = Fit(Shown(h), query), kind = Kind(h); return new { Hit = h, Kind = kind, Place = (fit < 0 ? 3 : fit) + kind }; })
            .OrderBy(h => h.Place).ThenBy(h => h.Kind).ThenByDescending(h => h.Hit.Changed).Take(Most + 6).Select(h => h.Hit).ToList();
    }

    // ---- Where it lies, as a person would say it ----

    static Dictionary<string, string> places;
    // The folders people keep their things in, with the names Windows shows for them.
    public static Dictionary<string, string> Places()
    {
        Dictionary<string, string> known = places;
        if (known != null) return known;
        var all = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        Action<string, string> add = delegate(string folder, string shell)
        {
            folder = (folder ?? "").TrimEnd('\\');
            if (folder.Length < 4 || all.ContainsKey(folder)) return;   // a whole drive would be endless
            string name = LocalNames.Of(shell);
            all[folder] = name == "" ? Path.GetFileName(folder) : name;
        };
        add(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "shell:Desktop");
        add(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "shell:Personal");
        add(Copies.Downloads(), "shell:Downloads");
        add(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "shell:My Pictures");
        add(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), "shell:My Music");
        add(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "shell:My Video");
        return places = all;
    }

    const string Then = " \u203a ";
    public static string Where(string path, Dictionary<string, string> places, string home)
    {
        int cut = path.TrimEnd('\\').LastIndexOf('\\');
        string folder = cut < 0 ? "" : path.Substring(0, cut);
        Func<string, bool> within = p => folder.Equals(p, StringComparison.OrdinalIgnoreCase) || folder.StartsWith(p + "\\", StringComparison.OrdinalIgnoreCase);
        string near = places.Keys.Where(within).OrderByDescending(p => p.Length).FirstOrDefault();
        if (near != null) return places[near] + folder.Substring(near.Length).Replace("\\", Then);
        if (home != "" && within(home) && folder.Length > home.Length) folder = folder.Substring(home.Length);
        return string.Join(Then, folder.Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries));
    }
    public static string Where(string path) { return Where(path, Places(), home); }

    // ---- Where the index does not reach ----

    static List<string> missed;    // folders that are not in the index
    static List<Hit> walked;       // what lies in those
    static string walkedOf;        // and which they were
    static volatile int turn;      // another number when the menu has closed
    static readonly object gate = new object(), hold = new object();   // gate: one at a time. hold: only for a moment, as the window waits for it

    // Nothing is kept while the menu is closed.
    public static void Forget() { lock (hold) { turn++; missed = null; walked = null; places = null; } }

    static Func<OleDbConnection, string, bool> Known = InIndex;   // the tests answer here themselves
    static bool InIndex(OleDbConnection index, string place)
    {
        using (var ask = new OleDbCommand("SELECT TOP 2 System.ItemUrl FROM SystemIndex WHERE SCOPE='file:" + place.Replace('\\', '/').Replace("'", "''") + "'", index))
        using (OleDbDataReader rows = ask.ExecuteReader())
        {
            while (rows.Read()) if (!place.Equals(PathOf(rows[0] as string), StringComparison.OrdinalIgnoreCase)) return true;   // the folder itself belongs to the one around it
            return false;
        }
    }

    static List<string> Missed(OleDbConnection index)
    {
        lock (gate)
        {
            List<string> kept = missed;
            if (kept != null) return kept;
            int now = turn;
            var missing = new List<string>();
            int errors = 0;
            foreach (string place in Places().Keys)
                // One folder that it has trouble with is read without it, like those it does not know. The others are not to suffer for it.
                try { if (!Known(index, place)) missing.Add(place); } catch (Exception) { missing.Add(place); if (++errors == Places().Count) throw; }
            lock (hold) if (now == turn) missed = missing;
            return missing;
        }
    }

    static List<Hit> Walked(List<string> folders)
    {
        if (folders.Count == 0) return new List<Hit>();
        lock (gate)
        {
            string these = string.Join("|", folders);
            lock (hold) if (walked != null && walkedOf == these) return walked;
            int now = turn;
            List<Hit> kept = Walk(folders.Where(f => !BarFolder.Away(f)), 100000, TimeSpan.FromSeconds(4), () => now != turn);
            lock (hold) if (now == turn) { walked = kept; walkedOf = these; }
            return kept;
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Entry
    {
        public uint About;
        public System.Runtime.InteropServices.ComTypes.FILETIME Made, Read, Written;
        public uint High, Low, Tag, Spare;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string Short;
    }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr FindFirstFileEx(string what, int level, out Entry found, int kind, IntPtr filter, int flags);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool FindNextFile(IntPtr search, out Entry found);
    [DllImport("kernel32.dll")] static extern bool FindClose(IntPtr search);

    // Everything in these folders, the upper ones first, so that a limit leaves out what lies deepest. Nothing is opened, so files that
    // are only in the cloud stay there.
    public static List<Hit> Walk(IEnumerable<string> folders, int most, TimeSpan time, Func<bool> stop)
    {
        var all = new List<Hit>();
        var next = new Queue<string>(folders);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);   // one may lie inside another
        Stopwatch clock = Stopwatch.StartNew();
        while (next.Count > 0 && all.Count < most && clock.Elapsed < time && !stop())
        {
            string folder = next.Dequeue();
            if (!seen.Add(folder)) continue;
            Entry e;
            IntPtr search = FindFirstFileEx("\\\\?\\" + folder + "\\*", 1, out e, 0, IntPtr.Zero, 2);   // without the short names, and in large pieces
            if (search == new IntPtr(-1)) continue;   // gone, or not allowed
            try
            {
                do
                {
                    var about = (FileAttributes)e.About;
                    if (e.Name == "." || e.Name == ".." || (about & (FileAttributes.Hidden | FileAttributes.System)) != 0 || Theirs(e.Name) || BarFolder.Unfinished.Any(u => e.Name.EndsWith(u, StringComparison.OrdinalIgnoreCase))) continue;
                    string path = folder + "\\" + e.Name;
                    bool inner = (about & FileAttributes.Directory) != 0;
                    long when = (long)e.Written.dwHighDateTime << 32 | (uint)e.Written.dwLowDateTime;
                    all.Add(new Hit { Path = path, Name = e.Name, Folder = inner, Changed = when > 0 && when < DateTime.MaxValue.ToFileTimeUtc() ? DateTime.FromFileTimeUtc(when) : DateTime.MinValue });
                    // A folder that only points to another one could lead round in a ring. Folders in the cloud are marked in another way.
                    bool points = (about & FileAttributes.ReparsePoint) != 0 && (e.Tag == 0xA0000003 || e.Tag == 0xA000000C);
                    if (inner && !points) next.Enqueue(path);
                }
                while (all.Count < most && FindNextFile(search, out e));
            }
            finally { FindClose(search); }
        }
        return all;
    }
}
