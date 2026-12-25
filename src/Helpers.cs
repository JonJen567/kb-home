using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Threading;

// What Windows calls its own folders and tools on this PC, whatever language it is in, so that they are found by that name too.
static class LocalNames
{
    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItem { [PreserveSig] int BindToHandler(IntPtr a, IntPtr b, IntPtr c, out IntPtr d); [PreserveSig] int GetParent(out IShellItem parent); [PreserveSig] int GetDisplayName(uint kind, out IntPtr name); }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHCreateItemFromParsingName(string path, IntPtr context, [MarshalAs(UnmanagedType.LPStruct)] Guid iid, [MarshalAs(UnmanagedType.Interface)] out IShellItem item);
    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] static extern int SHLoadIndirectString(string source, StringBuilder text, int size, IntPtr reserved);

    // A place such as "shell:Downloads", or a text in one of Windows' own files such as "@shell32.dll,-22067". Empty when there is none.
    public static string Of(string source)
    {
        if (string.IsNullOrEmpty(source)) return "";
        if (source[0] == '@')
        {
            var text = new StringBuilder(260);
            return SHLoadIndirectString("@%SystemRoot%\\system32\\" + source.Substring(1), text, text.Capacity, IntPtr.Zero) == 0 ? text.ToString() : "";
        }
        IShellItem item;
        IntPtr name;
        if (SHCreateItemFromParsingName(source, IntPtr.Zero, typeof(IShellItem).GUID, out item) != 0 || item.GetDisplayName(0, out name) != 0) return "";
        string found = Marshal.PtrToStringUni(name);
        Marshal.FreeCoTaskMem(name);
        return found.StartsWith("::") ? "" : found;
    }
}

// Errors in places Windows or a clock calls. A clock that meets one never ticks again, and one in a call from Windows closes the program.
static class Errors
{
    static readonly HashSet<string> known = new HashSet<string>();
    public static string Folder;
    public static Action<string> Say = delegate { };

    public static void Catch(Action run) { try { run(); } catch (Exception e) { Note(e); } }

    // Written down once: what fails every second would fill the disk.
    public static void Note(Exception e)
    {
        if (!known.Add(e.GetType().Name + e.StackTrace)) return;
        Write(e);
        try { Say("An error was written to errors.log. KB.Home is still running."); } catch (Exception) { }
    }
    public static void Write(Exception e)
    {
        try { File.AppendAllText(Path.Combine(Folder, "errors.log"), DateTime.Now.ToString("s") + " " + e + "\r\n\r\n"); } catch (Exception) { }
    }
}

static class Files
{
    // The folder someone chooses, or null. The home screen owns the window for it, as a small panel closes when another window
    // comes in front, and takes with it what it owns.
    public static string AskFolder(System.Windows.Window home, string what, string now)
    {
        using (var ask = new System.Windows.Forms.FolderBrowserDialog { Description = what, SelectedPath = now })
            return ask.ShowDialog(new Owner { Handle = new System.Windows.Interop.WindowInteropHelper(home).Handle }) == System.Windows.Forms.DialogResult.OK ? ask.SelectedPath : null;
    }
    class Owner : System.Windows.Forms.IWin32Window { public IntPtr Handle { get; set; } }

    // The text of a file that may come from someone else, or an error when it is far larger than such a file ever is: reading that
    // would take all the memory there is.
    public static string Text(string file, int most = 8000000)
    {
        using (var open = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            if (open.Length > most) throw new InvalidDataException(Path.GetFileName(file) + " is too large");
            using (var text = new StreamReader(open, Encoding.UTF8)) return text.ReadToEnd();
        }
    }

    // The text of one of KB.Home's own small files, or null when another program holds it, such as one that makes copies. That
    // takes a moment as a rule, so it is tried a few times. Whoever gets null must not write over the file.
    public static string Own(string file, int again = 5)
    {
        for (int tries = 0; ; tries++)
        {
            try { return File.ReadAllText(file); }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
            if (tries == again) return null;
            System.Threading.Thread.Sleep(100);
        }
    }

    // A file named by a description that came with something else, such as a game: only one inside the folder it came in, or null.
    // For a path on another PC, Windows would go there and try to sign in with this person's account.
    public static string Inside(string folder, string name)
    {
        if (string.IsNullOrEmpty(name) || name.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || name.Contains(":") || name[0] == '\\' || name[0] == '/' || name.Split('\\', '/').Contains("..")) return null;
        return Path.Combine(folder, name);
    }

    // Written beside the old one first, so that a power cut never leaves half a file. The old one can be kept under another name.
    public static void Write(string file, string text, string old = null)
    {
        string fresh = file + ".new";
        File.WriteAllText(fresh, text, new UTF8Encoding(false));
        if (File.Exists(file)) File.Replace(fresh, file, old); else File.Move(fresh, file);
    }

    // What a program calls itself, such as "Google Chrome". Also asked for beside the window's own work.
    static readonly Dictionary<string, string> names = new Dictionary<string, string>();
    public static string NameOf(string program)
    {
        if (string.IsNullOrEmpty(program)) return "";
        string name;
        lock (names) if (names.TryGetValue(program, out name)) return name;
        try { name = System.Diagnostics.FileVersionInfo.GetVersionInfo(program).FileDescription; } catch (Exception) { name = null; }   // no rights to read it
        if (string.IsNullOrWhiteSpace(name) || name.Length > 40) name = Path.GetFileNameWithoutExtension(program);
        lock (names) names[program] = name.Trim();
        return name.Trim();
    }
}

static class Web
{
    // The answer, or an error when none has come after so many seconds. By itself a WebClient waits for ever.
    public static double Patience = 20;   // seconds. The tests have less
    public static async Task<T> Within<T>(WebClient web, Task<T> answer, double seconds = 0)
    {
        if (await Task.WhenAny(answer, Task.Delay(TimeSpan.FromSeconds(seconds > 0 ? seconds : Patience))) != answer)
        {
            Task seen = answer.ContinueWith(t => t.Exception, TaskContinuationOptions.OnlyOnFaulted);   // looked at, so that it is not reported later
            web.CancelAsync();
            throw new WebException("There was no answer", WebExceptionStatus.Timeout);
        }
        return await answer;
    }
}

// Sums typed in the search field: + - * / ^ % and brackets, with a point or a comma.
class Sum
{
    readonly string text;
    int at;
    Sum(string t) { text = t; }

    // Null when it is not a sum.
    public static string Of(string typed)
    {
        string t = typed.Replace(" ", "").Replace('×', '*').Replace('÷', '/').Replace('−', '-').Replace(',', '.').TrimEnd('=');
        bool number = false, sign = false;
        for (int i = 0; i < t.Length; i++)
        {
            if (char.IsDigit(t[i])) number = true;
            else if ("+-*/^%".IndexOf(t[i]) >= 0) { if (i > 0) sign = true; }
            else if ("().".IndexOf(t[i]) < 0) return null;
        }
        if (!number || !sign || t.Length > 200) return null;
        var s = new Sum(t);
        try
        {
            double v = s.Adds();
            if (s.at != t.Length || double.IsNaN(v) || double.IsInfinity(v)) return null;
            v = double.Parse(v.ToString("G14", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);   // 0.1 + 0.2 is 0.3
            return v.ToString(Math.Abs(v) >= 1e15 || v != 0 && Math.Abs(v) < 1e-9 ? "G10" : "#,0.##########", CultureInfo.CurrentCulture);
        }
        catch (FormatException) { return null; }
    }

    char Next { get { return at < text.Length ? text[at] : '\0'; } }
    double Adds() { double v = Times(); while (Next == '+' || Next == '-') v = text[at++] == '+' ? v + Times() : v - Times(); return v; }
    double Times() { double v = Signed(); while (Next == '*' || Next == '/') v = text[at++] == '*' ? v * Signed() : v / Signed(); return v; }
    double Signed() { if (Next == '-') { at++; return -Signed(); } if (Next == '+') { at++; return Signed(); } return Power(); }
    double Power()
    {
        double v = One();
        while (Next == '%') { at++; v /= 100; }
        if (Next != '^') return v;
        at++;
        return Math.Pow(v, Signed());
    }
    double One()
    {
        if (Next == '(')
        {
            at++;
            double v = Adds();
            if (Next != ')') throw new FormatException();
            at++;
            return v;
        }
        int from = at;
        while (char.IsDigit(Next) || Next == '.') at++;
        return double.Parse(text.Substring(from, at - from), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
    }
}

// Keeps the PC awake for a while, or lets it sleep after a while. Both are forgotten when the program closes.
static class Rest
{
    [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint state);
    public static readonly int[] AwakeSteps = { 0, 60, 120, 240, 480, -1 }, SleepSteps = { 0, 15, 30, 45, 60, 90, 120, 180 };   // minutes; -1 is until it is switched off
    public static int Awake, Sleep;
    static DateTime awakeUntil, sleepAt;
    static bool told, fading;
    static DispatcherTimer timer;
    public static Func<bool> Dims = () => false;             // whether the room's lights fade out before the PC sleeps
    public static Action<int> Fade = delegate { };           // over so many minutes; 0 takes it back
    public static Action<string> Say = delegate { };
    public static Action Off = delegate { Native.SetSuspendState(false, false, false); };
    public static Func<DateTime> Now = () => DateTime.UtcNow;

    static string Left(DateTime end) { int m = Math.Max(1, (int)Math.Ceiling((end - Now()).TotalMinutes)); return m < 60 ? m + " min" : m / 60 + " h" + (m % 60 == 0 ? "" : " " + m % 60 + " min"); }
    public static string AwakeText { get { return Awake == 0 ? "Off" : Awake < 0 ? "Until switched off" : Left(awakeUntil) + " more"; } }
    public static string SleepText { get { return Sleep == 0 ? "Off" : "In " + Left(sleepAt); } }

    public static void StayAwake(int minutes)
    {
        Awake = minutes; awakeUntil = Now().AddMinutes(minutes);
        Hold();
        Watch();
    }
    // The PC and the screen, or only the PC while something is being downloaded.
    static void Hold() { SetThreadExecutionState(0x80000000u | (Awake != 0 ? 1u | 2u : 0) | (loads != null && loads.Active ? 1u : 0)); }
    public static void SleepIn(int minutes) { if (fading) { fading = false; Fade(0); } Sleep = minutes; sleepAt = Now().AddMinutes(minutes); told = ours = false; Watch(); }

    // ---- To sleep when Steam is done downloading ----

    static Downloads loads;       // only while this is chosen
    static bool ours, asking;     // the PC is about to sleep because of this, and an answer is on its way
    static DateTime asked, busy, here;   // when it was asked last, when something was last on its way, and when somebody was last here
    public static Func<bool> Somebody = Downloads.Somebody;
    public static Action<Action<List<Downloads.Game>, bool>> Ask = async answer =>
    {
        List<Downloads.Game> games = null; bool running = false;
        try { games = await Task.Run(() => { running = Downloads.Running(); return Downloads.Read(Steam.Libraries(), Downloads.Updating); }); }
        catch (Exception) { }   // the next one is twenty seconds away
        answer(games, running);
    };

    public static bool AfterDownloads
    {
        get { return loads != null; }
        set
        {
            if (value == AfterDownloads) return;
            if (ours) SleepIn(0);
            loads = value ? new Downloads() : null;
            asked = DateTime.MinValue; asking = false; busy = here = Now();
            Hold(); Watch();
            if (value) Look();
        }
    }
    public static string DownloadsText { get { return loads == null ? "Off" : ours ? "Done, sleeps in " + Left(sleepAt) : loads.Text; } }

    // Three quiet minutes, as the next one in the line takes a moment to begin, and five without anybody here. Then it is said, and
    // there are five more in which a touch of the mouse stops it.
    static void Follow()
    {
        Downloads mine = loads;
        DateTime now = Now();
        if (Somebody()) here = now;
        if (!asking && (now - asked).TotalSeconds >= 20)
        {
            asking = true; asked = now;
            Ask((games, running) =>
            {
                if (loads != mine) return;   // switched off meanwhile
                asking = false;
                if (games != null) { mine.Take(games, running); Hold(); }
            });
        }
        if (!mine.Done) busy = now;
        if (ours) { if (here == now || busy == now) SleepIn(0); return; }
        if (Sleep > 0 || (now - busy).TotalMinutes < 3 || (now - here).TotalMinutes < 5) return;
        SleepIn(5); ours = true;
        Say("The downloads are done. The PC goes to sleep in five minutes. Move the mouse to stop it.");
    }

    static void Watch()
    {
        if (timer == null) { timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) }; timer.Tick += delegate { Look(); }; }
        timer.IsEnabled = Awake > 0 || Sleep > 0 || loads != null;
    }

    public static void Look()
    {
        if (Awake > 0 && Now() >= awakeUntil) StayAwake(0);
        if (loads != null) Follow();
        if (Sleep <= 0) return;
        double left = (sleepAt - Now()).TotalSeconds;
        // Woken up long after it should have slept: then it has done so already.
        if (left <= 0) fading = false;   // the lights are out, and stay so
        if (left < -60) { SleepIn(0); return; }
        if (left <= 0) { SleepIn(0); StayAwake(0); AfterDownloads = false; Off(); return; }
        if (left <= 600 && left >= 60 && !fading && Dims()) { fading = true; Fade((int)(left / 60)); }   // out just before it sleeps, as lamps keep what they had then
        if (left <= 60 && !told) { told = true; Say("The PC goes to sleep in a minute. " + HomeWindow.MenuKey + ", then Power, to stop it."); }
    }
}
