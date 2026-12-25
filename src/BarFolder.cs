// KB.Home: a folder that is kept on the bar. A press shows what is newest in it.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

static class BarFolder
{
    public const int Most = 10;

    public class Found { public string Path, Name, Glyph; }

    // Kept with a \ at the end. So the disk is not asked what it is, which takes long when it is on a PC that is switched off.
    public static bool Is(string path) { return path != null && path.Length > 2 && path.EndsWith("\\") && (path[1] == ':' || path.StartsWith("\\\\")); }

    // The line for the list of the bar: a name, and where it is.
    public static string[] Entry(string folder)
    {
        string whole = folder.TrimEnd('\\'), name = whole.Substring(whole.LastIndexOf('\\') + 1).TrimStart('#', ' ');   // a # at the start would make it a remark
        return new[] { name == "" ? "Folder" : name, whole + "\\" };
    }

    // On another PC, or on a drive that stands for one.
    public static bool Away(string folder)
    {
        if (folder.StartsWith("\\\\")) return true;
        try { return new DriveInfo(folder.Substring(0, 1)).DriveType == DriveType.Network; } catch (ArgumentException) { return true; }
    }

    public static readonly string[] Unfinished = { ".crdownload", ".part", ".partial", ".download", ".tmp" };

    // What came or changed last comes first.
    public static List<Found> Newest(string folder, int most)
    {
        return new DirectoryInfo(folder).EnumerateFileSystemInfos()
            .Where(f => (f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0 && !Unfinished.Contains(f.Extension.ToLowerInvariant()))
            .OrderByDescending(f => f.CreationTimeUtc > f.LastWriteTimeUtc ? f.CreationTimeUtc : f.LastWriteTimeUtc).Take(most)
            .Select(f => new Found { Path = f.FullName, Name = f.Name, Glyph = f is DirectoryInfo ? FileKind.Folder : FileKind.Sign(f.Name) }).ToList();
    }
}
