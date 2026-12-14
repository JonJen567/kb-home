using System;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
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
    static bool told;
    static DispatcherTimer timer;
    public static Action<string> Say = delegate { };
    public static Action Off = delegate { Native.SetSuspendState(false, false, false); };
    public static Func<DateTime> Now = () => DateTime.UtcNow;

    static string Left(DateTime end) { int m = Math.Max(1, (int)Math.Ceiling((end - Now()).TotalMinutes)); return m < 60 ? m + " min" : m / 60 + " h" + (m % 60 == 0 ? "" : " " + m % 60 + " min"); }
    public static string AwakeText { get { return Awake == 0 ? "Off" : Awake < 0 ? "Until switched off" : Left(awakeUntil) + " more"; } }
    public static string SleepText { get { return Sleep == 0 ? "Off" : "In " + Left(sleepAt); } }

    public static void StayAwake(int minutes)
    {
        Awake = minutes; awakeUntil = Now().AddMinutes(minutes);
        SetThreadExecutionState(minutes == 0 ? 0x80000000u : 0x80000000u | 1 | 2);   // the PC and the screen
        Watch();
    }
    public static void SleepIn(int minutes) { Sleep = minutes; sleepAt = Now().AddMinutes(minutes); told = false; Watch(); }

    static void Watch()
    {
        if (timer == null) { timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) }; timer.Tick += delegate { Look(); }; }
        timer.IsEnabled = Awake > 0 || Sleep > 0;
    }

    public static void Look()
    {
        if (Awake > 0 && Now() >= awakeUntil) StayAwake(0);
        if (Sleep <= 0) return;
        double left = (sleepAt - Now()).TotalSeconds;
        // Woken up long after it should have slept: then it has done so already.
        if (left < -60) { SleepIn(0); return; }
        if (left <= 0) { SleepIn(0); StayAwake(0); Off(); return; }
        if (left <= 60 && !told) { told = true; Say("The PC goes to sleep in a minute. Ctrl+Alt+M, then Power, to stop it."); }
    }
}
