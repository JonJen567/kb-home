using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

// The fonts to choose from: some that come with the program, some that are part of Windows, and whatever else there is on
// the PC or has been put in the folder "fonts".
static class Fonts
{
    public const string Usual = "Windows", Same = "As the text";
    // The last one is for signs, so that the empty box and the ticked one in a note come from the same font.
    const string Plain = "Segoe UI Variable Display, Segoe UI, Segoe UI Symbol";
    // Easy to read from across a room: no thin lines, tall small letters.
    static readonly string[] Good = { "Outfit", "Lexend", "Space Grotesk", "Sora", "Oxanium", "Bahnschrift", "Cascadia Code", "Trebuchet MS", "Georgia" };
    public static readonly string Folder = Path.Combine(Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location), "fonts");

    static List<string> near, installed;
    static readonly Dictionary<string, FontFamily> made = new Dictionary<string, FontFamily>();

    static string NameOf(FontFamily f) { return f.Source.Substring(f.Source.LastIndexOf('#') + 1); }
    static List<string> Near
    {
        get
        {
            if (near != null) return near;
            try { near = Directory.Exists(Folder) ? System.Windows.Media.Fonts.GetFontFamilies(new Uri(Folder + "\\")).Select(NameOf).Distinct().ToList() : new List<string>(); }
            catch (Exception) { near = new List<string>(); }   // a file that is no font
            return near;
        }
    }
    static bool Here(string name) { return Near.Contains(name) || System.Windows.Media.Fonts.SystemFontFamilies.Any(f => f.Source == name); }

    // The short list. What someone added to the folder comes after it.
    public static List<string> Names() { return new[] { Usual }.Concat(Good.Where(Here)).Concat(Near.Where(n => !Good.Contains(n))).ToList(); }

    // Every font that has letters and numbers, and not only signs.
    public static List<string> All()
    {
        if (installed == null)
            installed = System.Windows.Media.Fonts.SystemFontFamilies.Where(Readable).Select(f => f.Source).Where(n => !n.StartsWith("Segoe UI Variable")).OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase).ToList();
        List<string> first = Names();
        return first.Concat(installed.Where(n => !first.Contains(n))).ToList();
    }
    static bool Readable(FontFamily f)
    {
        try
        {
            GlyphTypeface face;
            return !f.Source.StartsWith("Global ") && new Typeface(f, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal).TryGetGlyphTypeface(out face) && !face.Symbol && "Aag019:".All(c => face.CharacterToGlyphMap.ContainsKey(c));
        }
        catch (Exception) { return false; }   // a damaged font
    }
    // Looks again, after files were added.
    public static void Forget() { near = installed = null; made.Clear(); }

    // A font that is not there any more, or never was on this PC, gives the usual one. So does a letter it does not have.
    public static FontFamily Family(string name)
    {
        FontFamily f;
        if (made.TryGetValue(name, out f)) return f;
        if (name == Usual || name.IndexOfAny(new[] { ',', '#', '/', '\\' }) >= 0) f = new FontFamily(Plain);
        else f = Near.Contains(name) ? new FontFamily(new Uri(Folder + "\\"), "./#" + name + ", " + Plain) : new FontFamily(name + ", " + Plain);
        return made[name] = f;
    }

    public static FontFamily Text { get { return Family(Look.Text("font")); } }
    public static FontFamily Big { get { string n = Look.Text("clockFont"); return n == Same ? Text : Family(n); } }
    public static double ClockSize { get { string s = Look.Text("clockSize"); return s == "Small" ? 0.8 : s == "Large" ? 1.3 : 1; } }

    // ---- Kept up to date everywhere through the resources of the program ----

    public static void Apply()
    {
        if (Application.Current == null) new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };   // only in tests and for test pictures
        ResourceDictionary all = Application.Current.Resources;
        if (!Text.Equals(all["Text"])) all["Text"] = Text;
        if (!Big.Equals(all["Big"])) all["Big"] = Big;
        FontWeight weight = Look.On("bold") ? FontWeights.SemiBold : FontWeights.Normal;
        if (!weight.Equals(all["Weight"])) all["Weight"] = weight;
    }
    // All text in a window.
    public static void Wear(FrameworkElement e) { e.SetResourceReference(TextElement.FontFamilyProperty, "Text"); e.SetResourceReference(TextElement.FontWeightProperty, "Weight"); }
    // The clock and headings.
    // Digits of one height: those of Georgia hang below the line by themselves, and a clock would touch what is under it.
    public static void Head(params FrameworkElement[] all)
    {
        foreach (FrameworkElement e in all) { e.SetResourceReference(TextElement.FontFamilyProperty, "Big"); Typography.SetNumeralStyle(e, FontNumeralStyle.Lining); }
    }
}
