// KB.Home: how long each game is played. Steam counts that itself, and its number is used for its own games. For all others KB.Home
// counts, from the day it is there: a minute for each minute the game's window is in front. It stays in a small file on this PC.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

static class PlayTime
{
    class Times { public int Minutes; public DateTime Last; }
    const string Form = "yyyy-MM-dd HH:mm";
    static Dictionary<string, Times> all;
    static string file;
    static bool changed;
    static DateTime saved;

    public static string FileOf(string folder) { return Path.Combine(folder, "play-time.txt"); }
    public static bool On
    {
        get { return Look.Private("playTime") != "off"; }
        set { Look.SetPrivate("playTime", value ? "" : "off"); }
    }

    // A file that cannot be read now is read another time. Until then nothing is counted, so nothing is written over it.
    static bool Known(string folder)
    {
        if (all != null && file == FileOf(folder)) return true;
        Forget();
        file = FileOf(folder);
        string text = File.Exists(file) ? Files.Own(file, 1) : "";
        if (text == null) return false;
        all = Parse(text);
        return true;
    }
    static Dictionary<string, Times> Parse(string text)
    {
        var found = new Dictionary<string, Times>();
        foreach (string line in text.Split('\n'))
        {
            string[] parts = line.TrimEnd('\r').Split('\t');
            int minutes;
            DateTime last;
            if (parts.Length != 3 || parts[0] == "" || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out minutes)) continue;
            DateTime.TryParseExact(parts[2], Form, CultureInfo.InvariantCulture, DateTimeStyles.None, out last);
            found[parts[0]] = new Times { Minutes = minutes, Last = last };
        }
        return found;
    }

    // What is in the file counts again, such as after a copy was put back.
    public static void Forget() { all = null; changed = false; }

    // Gives the games the time that was counted.
    public static void Fill(string folder, IEnumerable<Item> games)
    {
        if (!Known(folder)) return;
        foreach (Item game in games)
        {
            Times t;
            if (game.Timed || !all.TryGetValue(Played.Plain(game.Label), out t)) continue;
            game.Minutes = t.Minutes;
            if (t.Last > game.Played) game.Played = t.Last;
        }
    }

    // The game a program belongs to. One inside another's folder belongs to the inner one.
    public static Item GameOf(string program, IEnumerable<Item> games)
    {
        if (string.IsNullOrEmpty(program)) return null;
        return games.Where(g => string.Equals(g.Program, program, StringComparison.OrdinalIgnoreCase) || Played.Belongs(program, g.Folder, g.Label)).OrderByDescending(g => (g.Folder ?? "").Length).FirstOrDefault();
    }

    // Asked once a minute, with the program that is in front.
    public static void Count(string folder, string program, IEnumerable<Item> games, DateTime now)
    {
        Item game = On ? GameOf(program, games) : null;
        if (game != null && !game.Timed && Known(folder))
        {
            string key = Played.Plain(game.Label);
            if (key != "")
            {
                Times t;
                if (!all.TryGetValue(key, out t)) all[key] = t = new Times();
                t.Minutes++; t.Last = now;
                game.Minutes = t.Minutes; game.Played = now;
                changed = true;
            }
        }
        // Not to the disk each minute of a game.
        if (changed && (game == null || (now - saved).Duration().TotalMinutes >= 5)) Save(now);
    }

    public static void Save(DateTime now)
    {
        if (!changed || all == null) return;
        try
        {
            Files.Write(file, string.Concat(all.Select(t => t.Key + "\t" + t.Value.Minutes.ToString(CultureInfo.InvariantCulture) + "\t" + t.Value.Last.ToString(Form, CultureInfo.InvariantCulture) + "\r\n")));
            changed = false; saved = now;
        }
        catch (IOException) { } catch (UnauthorizedAccessException) { }   // tried again a minute later
    }
}
