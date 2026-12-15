// KB.Home: games that their owner adds by choosing the program. They are kept in games.txt, as "Name | program | icon".
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

static class OwnGames
{
    public static string FileOf(string folder) { return Path.Combine(folder, "games.txt"); }
    public static AppList Read(string folder)
    {
        if (!File.Exists(FileOf(folder))) File.WriteAllText(FileOf(folder), "");
        return new AppList(FileOf(folder));
    }

    // What engines call a game whose maker gave it no name, and what programs are called that only start one.
    static readonly string[] Engine = { "bootstrappackagedgame", "unityplayer", "unrealengine", "ue4game", "ue5game", "electron", "nwjs", "godotengine" };
    static readonly string[] Plain = { "game", "launcher", "start", "play", "main", "client", "run", "setup" };

    // What a program is called: by its maker when that says something, else by its file, else by its folder.
    public static string NameOf(string path, string product, string description)
    {
        string file = Path.GetFileNameWithoutExtension(path);
        string end = Path.GetExtension(path).ToLowerInvariant();
        string name = null;
        if (end == ".exe") name = new[] { product, description }.FirstOrDefault(n => !string.IsNullOrWhiteSpace(n) && !Engine.Contains(Played.Plain(n)) && !Plain.Contains(Played.Plain(n)) && Played.Plain(n) != "");
        if (name == null) name = end == ".exe" && Plain.Contains(Played.Plain(file)) ? Path.GetFileName(Path.GetDirectoryName(path)) : file;
        name = (string.IsNullOrEmpty(name) ? file : name).Replace("|", " ").Trim(' ', '#', '\t');
        return name == "" ? "Game" : name.Length > 60 ? name.Substring(0, 60).Trim() : name;
    }

    // Adds it last. Null when it is in the list already.
    public static string Add(AppList list, string path, string name)
    {
        if (list.Entries.Any(e => e.Length > 1 && string.Equals(e[1], path, StringComparison.OrdinalIgnoreCase))) return null;
        list.Entries.Add(path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? new[] { name, path, path } : new[] { name, path });   // the third tells which program it is, for its picture
        list.Save();
        return name;
    }

    public static string Add(string folder, string path)
    {
        string product = null, description = null;
        try { FileVersionInfo v = FileVersionInfo.GetVersionInfo(path); product = v.ProductName; description = v.FileDescription; } catch (Exception) { }   // a file that tells nothing about itself
        return Add(Read(folder), path, NameOf(path, product, description));
    }
}
