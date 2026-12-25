// KB.Home: what a file may do when it is opened, and how its name is written. The only place that decides either, so that the
// search and the folders on the bar never tell two stories about the same file.
using System;
using System.Collections.Generic;
using System.Linq;

static class FileKind
{
    public const string Folder = "\uE8B7", Plain = "\uE8A5", Program = "\uE74C";   // the signs of a folder, of a document, and of what may run

    // The endings that are known to do no harm. Every other one counts as something that may run: a list of those is never complete,
    // as Windows and the programs on a PC add to it. Left out on purpose are
    //   .iso .img .vhd .vhdx     opening one puts a new drive in place, and what lies in it no longer counts as downloaded
    //   .docm .xlsm .pptm .one   documents that carry programs, or files that are programs
    // Web pages are here, as the browser holds one from the disk in as well as any other.
    static readonly Dictionary<string, string> known = new[]
    {
        new[] { "\uE8B9", ".png .jpg .jpeg .gif .bmp .webp .heic .heif .avif .jxl .tif .tiff .svg .ico" },
        new[] { "\uE8D6", ".mp3 .wav .flac .m4a .ogg .opus .aac .wma .aiff .m3u .m3u8" },
        new[] { "\uE714", ".mp4 .mkv .mov .avi .webm .wmv .m4v .mpg .mpeg .3gp" },
        new[] { "\uE7B8", ".zip .rar .7z .gz .tar .tgz .bz2 .xz .zst" },
        new[] { Plain, ".pdf .doc .docx .odt .rtf .txt .md .tex .pages .xls .xlsx .ods .csv .tsv .numbers .ppt .pptx .odp .key .odg .epub .mobi .azw3 .vsdx .drawio .eml .msg .ics .vcf .html .htm .ttf .otf .torrent "
            + ".psd .psb .ai .eps .indd .idml .afdesign .afphoto .afpub .kra .clip .xcf .cdr .fig .sketch .xd .ase .aseprite .raw .cr2 .cr3 .nef .arw .dng .orf .rw2 .lrcat "
            + ".blend .c4d .skp .dwg .dxf .stl .obj .fbx .glb .gltf .3mf .ply .step .stp .f3d .sldprt .sldasm .gcode "
            + ".aep .prproj .drp .veg .kdenlive .als .flp .cpr .rpp .aup3 .mid .midi .mscz .sib .rbxl .rbxlx" },
    }.SelectMany(k => k[1].Split(' ').Select(e => new { Ending = e, Sign = k[0] })).ToDictionary(k => k.Ending, k => k.Sign, StringComparer.OrdinalIgnoreCase);
    // Text that programs keep for themselves. No more harm in it, but it comes after what people make.
    static readonly HashSet<string> texts = new HashSet<string>(".json .xml .yml .yaml .toml .ini .cfg .conf .log .srt .vtt .css .c .h .cpp .cs .java .sql".Split(' '), StringComparer.OrdinalIgnoreCase);

    // With the dot. Not Path.GetExtension, which finds nothing in a name that ends in a dot, and throws on signs that Windows itself never writes.
    public static string Ending(string name) { int at = name.LastIndexOf('.'); return at < 0 ? "" : name.Substring(at); }

    // Without an ending Windows asks what to open it with, so nothing runs.
    public static bool MayRun(string name) { string e = Ending(name); return e != "" && !known.ContainsKey(e) && !texts.Contains(e); }

    public static string Sign(string name)
    {
        string sign;
        return MayRun(name) ? Program : known.TryGetValue(Ending(name), out sign) ? sign : Plain;
    }

    // What people make comes first, and what may run last: what lies in Downloads may be from anyone.
    public static int Rank(string name) { return known.ContainsKey(Ending(name)) ? 0 : MayRun(name) ? 2 : 1; }

    // ---- The name ----

    // Signs that are not seen, but turn the direction of what follows: with one of them "Bill fdp.exe" reads as "Bill exe.pdf".
    const string Turns = "\u061C\u200E\u200F\u202A\u202B\u202C\u202D\u202E\u2066\u2067\u2068\u2069";

    // A name as it may be shown: without those, and no longer than there is room for. It is cut in the middle, as the ending tells what it is.
    public static string Shown(string name, int most = int.MaxValue)
    {
        string clean = new string(name.Where(c => Turns.IndexOf(c) < 0).ToArray());
        if (clean.Length <= most) return clean;
        int end = Math.Max(Tail(clean).Length, most / 3), start = most - 1 - end;
        if (char.IsHighSurrogate(clean[start - 1])) start--;   // not through the middle of an emoji
        if (char.IsLowSurrogate(clean[clean.Length - end])) end--;
        return clean.Substring(0, start) + "\u2026" + clean.Substring(clean.Length - end);
    }

    // The part of a name that always has to be seen. What comes after the last dot of a sentence is no ending, so then only the last letters.
    public static string Tail(string name) { string e = Ending(name); return e.Length <= 20 ? e : name.Substring(name.Length - 12); }
}
