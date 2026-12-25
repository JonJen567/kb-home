using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

// What Steam is downloading, for a PC that should sleep when it is done. Asked only while that is chosen.
class Downloads
{
    public struct Game { public string Id, Name; public int State; public bool Updating; }

    // Steam's own signs in its file about each game.
    const int Wanted = 2, Missing = 64, Paused = 512, Started = 1024;

    readonly Dictionary<string, string> seen = new Dictionary<string, string>();   // what has been downloading since this was chosen, and its name
    int active, left;
    string first = "";
    public bool Any { get { return seen.Count > 0; } }
    public bool Active { get { return active > 0; } }
    public bool Done { get; private set; }

    static bool Goes(Game g) { return g.Updating || (g.State & Started) != 0 && (g.State & (Paused | Missing)) == 0; }

    // Done is when something that was downloading is whole, and nothing is on its way. A game that somebody paused does not
    // come tonight, so it is not waited for. One that is gone was cancelled.
    public void Take(List<Game> games, bool running)
    {
        List<Game> now = running ? games.Where(Goes).ToList() : new List<Game>();
        foreach (Game g in now) seen[g.Id] = g.Name;
        List<Game> mine = games.Where(g => seen.ContainsKey(g.Id)).ToList();
        active = now.Count;
        left = mine.Count(g => !now.Contains(g) && (g.State & (Wanted | Started)) != 0 && (g.State & Paused) == 0);
        first = active > 0 ? now[0].Name : "";
        Done = active == 0 && left == 0 && mine.Any(g => (g.State & (Wanted | Started)) == 0);
    }

    public string Text
    {
        get
        {
            if (active == 1) return "Waits for " + (first == "" ? "one download" : first);
            if (active > 1) return "Waits for " + active + " downloads";
            return Done ? "Done, waits until nobody is here" : Any ? "Waits, the download has stopped" : "Waits for a download to begin";
        }
    }

    // Reads all of it. Null when a file is being written: then nothing is known this time, and it is asked again.
    public static List<Game> Read(IEnumerable<string> libraries, Func<string, bool> updating)
    {
        var all = new List<Game>();
        try
        {
            foreach (string folder in libraries)
                foreach (string file in Directory.GetFiles(folder, "appmanifest_*.acf"))
                {
                    string t = File.ReadAllText(file, Encoding.UTF8), id = Steam.Value(t, "appid");
                    int state;
                    if (id == "" || !int.TryParse(Steam.Value(t, "StateFlags"), out state)) return null;
                    all.Add(new Game { Id = id, Name = Steam.Value(t, "name"), State = state, Updating = updating(id) });
                }
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
        return all;
    }

    public static bool Updating(string id)
    {
        try { using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam\Apps\" + id)) return k != null && k.GetValue("Updating") is int && (int)k.GetValue("Updating") != 0; }
        catch (Exception) { return false; }
    }

    public static bool Running()
    {
        Process[] all = Process.GetProcessesByName("steam");
        foreach (Process p in all) p.Dispose();
        return all.Length > 0;
    }

    // ---- Whether somebody is here ----

    [StructLayout(LayoutKind.Sequential)] struct Input { public uint Size, Time; }
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref Input last);

    // The mouse or the keyboard was used in the last ten seconds, or something can be heard. The sound stands for a film, and
    // for a game with a controller, which Windows does not count as being used.
    public static bool Somebody()
    {
        var last = new Input { Size = 8 };
        return GetLastInputInfo(ref last) && unchecked((uint)Environment.TickCount - last.Time) < 10000 || MediaVolume.Loudest() > 0.0005;
    }
}
