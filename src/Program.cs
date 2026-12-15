using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Path = System.IO.Path;

[assembly: AssemblyTitle("KB.Home")]
[assembly: AssemblyProduct("KB.Home")]
[assembly: AssemblyVersion(Updates.Version)]
[assembly: AssemblyFileVersion(Updates.Version)]

static class Native
{
    [DllImport("kernel32.dll")] static extern bool SetProcessWorkingSetSize(IntPtr process, IntPtr least, IntPtr most);
    // Lets Windows have the memory that is not in use right now. What is needed again comes back by itself.
    public static void GiveBack() { using (Process me = Process.GetCurrentProcess()) SetProcessWorkingSetSize(me.Handle, (IntPtr)(-1), (IntPtr)(-1)); }
    [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int cx, cy; }
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int left, top, right, bottom; }
    [StructLayout(LayoutKind.Sequential)] public struct WINDOWPOS { public IntPtr hwnd, after; public int x, y, cx, cy; public uint flags; }
    [StructLayout(LayoutKind.Sequential)]
    public struct BITMAP { public int type, width, height, widthBytes; public ushort planes, bitsPixel; public IntPtr bits; }
    [StructLayout(LayoutKind.Sequential)]
    public struct BITMAPINFOHEADER
    {
        public int size, width, height; public short planes, bitCount;
        public int compression, sizeImage, xppm, yppm, clrUsed, clrImportant;
    }

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IShellItemImageFactory { [PreserveSig] int GetImage(SIZE size, int flags, out IntPtr hbitmap); }

    [ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IDesktopWallpaper
    {
        void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitor, [MarshalAs(UnmanagedType.LPWStr)] string file);
        [return: MarshalAs(UnmanagedType.LPWStr)] string GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitor);
        [return: MarshalAs(UnmanagedType.LPWStr)] string GetMonitorDevicePathAt(uint index);
        uint GetMonitorDevicePathCount();
        [PreserveSig] int GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string monitor, out RECT rect);
        void SetBackgroundColor(uint color);
        uint GetBackgroundColor();
        void SetPosition(int position);
    }
    [ComImport, Guid("C2CF3110-460E-4fc1-B9D0-8A1C0C9CC4BD")] public class DesktopWallpaper { }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    public static extern int SHCreateItemFromParsingName(string path, IntPtr ctx, [MarshalAs(UnmanagedType.LPStruct)] Guid iid,
        [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory item);
    [DllImport("gdi32.dll")] public static extern int GetObject(IntPtr h, int size, out BITMAP bmp);
    [DllImport("gdi32.dll")] public static extern int GetDIBits(IntPtr dc, IntPtr bmp, uint start, uint lines, byte[] bits, ref BITMAPINFOHEADER info, uint usage);
    [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr h);
    [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string cls, string title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
    [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int tall, uint flags);
    [DllImport("user32.dll")] public static extern void keybd_event(byte key, byte scan, int flags, IntPtr extra);

    // A press on a key that no keyboard has and no program listens to.
    public static void UnusedKey() { keybd_event(0xE8, 0, 0, IntPtr.Zero); keybd_event(0xE8, 0, 2, IntPtr.Zero); }
    public static void ToFront(IntPtr window)
    {
        if (GetForegroundWindow() == window) return;
        UnusedKey();   // Windows only lets a program come to the front right after it handled a key press
        SetForegroundWindow(window);
    }

    [DllImport("dwmapi.dll")] public static extern int DwmExtendFrameIntoClientArea(IntPtr h, ref RECT margins);
    [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr h, int attribute, ref int value, int size);
    [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h, int id, int modifiers, int key);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);
    [DllImport("user32.dll")] public static extern bool LockWorkStation();
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT rect);
    [DllImport("powrprof.dll")] public static extern bool SetSuspendState(bool hibernate, bool force, bool noWake);
}

class AppEntry
{
    public string Label, Target, IconFile, Problem;
    public ImageSource Icon;
    public Color Tint = Color.FromRgb(120, 130, 150);

    static Dictionary<string, string> startApps;
    static DateTime startRead;

    // Names and paths of everything in the Start menu that can be a tile: no web links and no uninstallers.
    public static List<KeyValuePair<string, string>> StartMenuApps()
    {
        var list = new List<KeyValuePair<string, string>>();
        foreach (var app in startApps ?? new Dictionary<string, string>())
            if (!app.Value.Contains("\\http") && app.Key.IndexOf("uninstall", StringComparison.OrdinalIgnoreCase) < 0 && !app.Key.Contains("|")) list.Add(app);
        list.Sort((a, b) => StringComparer.CurrentCultureIgnoreCase.Compare(a.Key, b.Key));
        return list;
    }

    // Reading takes most of a second, about as long as making the window does. So at the start both happen at once:
    // 1.04 seconds together instead of 1.25.
    static System.Threading.Tasks.Task ahead;
    public static void ReadAhead() { ahead = System.Threading.Tasks.Task.Run(new Action(ReadStartMenu)); }
    static void Known()
    {
        if (ahead != null) try { ahead.Wait(); } catch (Exception) { }   // then it is read here, where the error is told
        ahead = null;
        if (startApps == null) ReadStartMenu();
    }

    // As they were last read: reading them again takes most of a second.
    public static List<string> StartMenuNames()
    {
        Known();
        return StartMenuApps().ConvertAll(a => a.Key);
    }

    static readonly string IconFolder = Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), "icons");

    // The number is raised when icons are drawn differently, so that the old pictures are not used any more.
    public static string IconFileOf(string path)
    {
        using (var md5 = System.Security.Cryptography.MD5.Create())
            return Path.Combine(IconFolder, BitConverter.ToString(md5.ComputeHash(Encoding.UTF8.GetBytes("2" + path))).Replace("-", "") + ".png");
    }

    // Draws the icons for the app menu that are missing. Drawn again after a month, in case an app got a new one.
    public static void WriteIcons()
    {
        Directory.CreateDirectory(IconFolder);
        foreach (string file in Directory.GetFiles(IconFolder)) if (File.GetLastWriteTime(file) < DateTime.Now.AddDays(-30)) File.Delete(file);
        ReadStartMenu();
        foreach (var app in StartMenuApps())
        {
            string file = IconFileOf(app.Value);
            if (File.Exists(file)) continue;
            var entry = new AppEntry { IconFile = app.Value };
            const string game = "steam://rungameid/";
            int at = app.Value.IndexOf(game);
            if (at >= 0) entry.Icon = Steam.Square(app.Value.Substring(at + game.Length));   // Steam often deletes the icon files its shortcuts use
            try { if (entry.Icon == null) entry.LoadIcon(); } catch (Exception) { }   // the tile then shows a letter
            if (entry.Icon == null) continue;
            var big = (BitmapSource)entry.Icon;
            double scale = Math.Min(1, 104.0 / Math.Max(big.PixelWidth, big.PixelHeight));
            var drawing = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(drawing, BitmapScalingMode.HighQuality);
            int wide = Math.Max(1, (int)Math.Round(big.PixelWidth * scale)), high = Math.Max(1, (int)Math.Round(big.PixelHeight * scale));
            using (DrawingContext dc = drawing.RenderOpen()) dc.DrawImage(big, new Rect(0, 0, wide, high));
            var shrunk = new RenderTargetBitmap(wide, high, 96, 96, PixelFormats.Pbgra32);
            shrunk.Render(drawing);
            Program.SavePng(shrunk, file);
        }
    }

    // Asks a separate copy of this program for the list: Windows' own code for it once crashed the home screen.
    // When that copy fails, the list from last time stays in use.
    public static void ReadStartMenu()
    {
        var found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var start = new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, "--apps") { UseShellExecute = false, RedirectStandardOutput = true, StandardOutputEncoding = System.Text.Encoding.UTF8 };
        using (var reader = Process.Start(start))
        {
            string line;
            while ((line = reader.StandardOutput.ReadLine()) != null)
            {
                string[] p = line.Split('\t');
                if (p.Length == 2) found[p[0]] = p[1];
            }
            reader.WaitForExit();
            if (reader.ExitCode == 0 || startApps == null) startApps = found;
            BarWindow.ReadTargets();   // what the shortcuts point at, for the bar's right-click
            startRead = DateTime.Now;
        }
    }

    public static void WriteStartMenu()
    {
        var found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
        foreach (dynamic item in shell.NameSpace("shell:AppsFolder").Items())
        {
            string name = item.Name;
            if (!found.ContainsKey(name)) found[name] = "shell:AppsFolder\\" + (string)item.Path;
        }
        using (var output = new StreamWriter(Console.OpenStandardOutput(), new System.Text.UTF8Encoding(false)))
            foreach (var app in found) output.WriteLine(app.Key + "\t" + app.Value);
    }

    // What opens it, or null when it is not on this PC.
    public string Where { get { return startApps == null && Target.StartsWith("app:") ? null : Resolve(); } }

    string Resolve()
    {
        if (!Target.StartsWith("app:")) return Target;
        string path;
        return startApps.TryGetValue(Target.Substring(4).Trim(), out path) ? path : null;
    }

    public void Launch()
    {
        string path = startApps == null ? null : Resolve();
        if (path == null) { ReadStartMenu(); path = Resolve(); }   // installed after the home screen started
        if (path == null) throw new Exception("Not found in the Start menu");
        if (BarWindow.BringBackApp(path)) return;
        // Opened directly and not through explorer.exe, which some programs that change Windows react to.
        Ui.Start(path);
    }

    public void LoadIcon() { if (!LoadIcon(256)) LoadIcon(48); }

    // False when the program only has a small icon, which Windows then puts in the middle of a large empty frame.
    bool LoadIcon(int pixels)
    {
        string path = string.IsNullOrEmpty(IconFile) ? Resolve() : IconFile;
        if (path == null) { Problem = "not in the Start menu"; return true; }
        Native.IShellItemImageFactory factory;
        if (Native.SHCreateItemFromParsingName(path, IntPtr.Zero, typeof(Native.IShellItemImageFactory).GUID, out factory) != 0)
        { Problem = "icon source not found"; return true; }
        IntPtr h;
        if (factory.GetImage(new Native.SIZE { cx = pixels, cy = pixels }, 4, out h) != 0) { Problem = "no icon"; return true; }
        try
        {
            Native.BITMAP bmp;
            Native.GetObject(h, Marshal.SizeOf(typeof(Native.BITMAP)), out bmp);
            int w = bmp.width, ht = Math.Abs(bmp.height);
            var info = new Native.BITMAPINFOHEADER { size = 40, width = w, height = -ht, planes = 1, bitCount = 32 };
            var px = new byte[w * ht * 4];
            IntPtr dc = Native.GetDC(IntPtr.Zero);
            Native.GetDIBits(dc, h, 0, (uint)ht, px, ref info, 0);
            Native.ReleaseDC(IntPtr.Zero, dc);

            int x0 = w, y0 = ht, x1 = -1, y1 = -1, filled = 0;
            bool straight = false;   // Windows hands out icons with two kinds of transparency. Read as the wrong one, they get a hard, coloured edge
            double r = 0, g = 0, b = 0, total = 0;
            for (int y = 0; y < ht; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = (y * w + x) * 4;
                    if (Math.Max(px[i], Math.Max(px[i + 1], px[i + 2])) > px[i + 3] + 2) straight = true;
                    if (px[i + 3] < 16) continue;
                    filled++;
                    if (x < x0) x0 = x; if (x > x1) x1 = x;
                    if (y < y0) y0 = y; if (y > y1) y1 = y;
                    int max = Math.Max(px[i], Math.Max(px[i + 1], px[i + 2])), min = Math.Min(px[i], Math.Min(px[i + 1], px[i + 2]));
                    double weight = (max - min) / 255.0;
                    b += px[i] * weight; g += px[i + 1] * weight; r += px[i + 2] * weight; total += weight;
                }
            if (x1 < 0) { Problem = "empty icon"; return true; }
            if (pixels == 256 && x1 - x0 > 200 && filled < w * ht * 0.2 && px[(40 * w + 40) * 4 + 3] < 16 && px[(40 * w + w / 2) * 4 + 3] < 16 && px[(ht / 2 * w + 40) * 4 + 3] < 16) return false;
            if (total > w * ht * 0.01) Tint = Color.FromRgb((byte)(r / total), (byte)(g / total), (byte)(b / total));
            BitmapSource full = BitmapSource.Create(w, ht, 96, 96, straight ? PixelFormats.Bgra32 : PixelFormats.Pbgra32, null, px, w * 4);
            if (straight) full = new FormatConvertedBitmap(full, PixelFormats.Pbgra32, null, 0);
            x0 = Math.Max(0, x0 - 2); y0 = Math.Max(0, y0 - 2); x1 = Math.Min(w - 1, x1 + 2); y1 = Math.Min(ht - 1, y1 + 2);   // keeps the soft edge
            var crop = new CroppedBitmap(full, new Int32Rect(x0, y0, x1 - x0 + 1, y1 - y0 + 1));
            crop.Freeze();
            Icon = crop;
            return true;
        }
        finally { Native.DeleteObject(h); }
    }

    public static bool StartMenuOld { get { return (DateTime.Now - startRead).TotalSeconds > 30; } }

    // True for an app that was not in the Start menu when it was last read.
    public static bool Unknown(string line)
    {
        string[] p = line.Split('|');
        return p.Length > 1 && !line.TrimStart().StartsWith("#") && p[1].Trim().StartsWith("app:") && !startApps.ContainsKey(p[1].Trim().Substring(4).Trim());
    }

    public static List<AppEntry> Load(string file)
    {
        var list = new List<AppEntry>();
        string[] lines = File.ReadAllLines(file, Encoding.UTF8);
        Known();
        if (StartMenuOld && Array.Exists(lines, Unknown)) ReadStartMenu();
        foreach (string line in lines)
        {
            if (line.Trim().Length == 0 || line.TrimStart().StartsWith("#")) continue;
            string[] p = line.Split('|');
            if (p.Length < 2 || p[0].Trim() == "") continue;
            var a = new AppEntry { Label = p[0].Trim(), Target = p[1].Trim(), IconFile = p.Length > 2 ? p[2].Trim() : null };
            try { a.LoadIcon(); } catch (Exception e) { a.Problem = e.Message; }
            list.Add(a);
        }
        return list;
    }
}

static class Program
{
    static string dir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
    const string QuitName = "KB.Home.Quit";

    public static void SavePng(BitmapSource image, string file)
    {
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(image));
        using (var f = File.Create(file)) enc.Save(f);
    }

    // Dark gradient with a little noise, which prevents visible bands.
    static void MakeWallpaper(string file, int w, int h)
    {
        var px = new byte[w * h * 3];
        var rnd = new Random(7);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                double dx = (x / (double)w - 0.5) * 1.1, dy = y / (double)h - 1.05;
                double k = Math.Max(0, 1 - Math.Sqrt(dx * dx + dy * dy));
                k *= k;
                int i = (y * w + x) * 3;
                px[i] = (byte)(17 + 26 * k + rnd.NextDouble()); px[i + 1] = (byte)(13 + 19 * k + rnd.NextDouble()); px[i + 2] = (byte)(12 + 16 * k + rnd.NextDouble());
            }
        SavePng(BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr24, null, px, w * 3), file);
    }

    static IntPtr IconView()
    {
        IntPtr view = Native.FindWindowEx(Native.FindWindow("Progman", null), IntPtr.Zero, "SHELLDLL_DefView", null), worker = IntPtr.Zero;
        while (view == IntPtr.Zero && (worker = Native.FindWindowEx(IntPtr.Zero, worker, "WorkerW", null)) != IntPtr.Zero)
            view = Native.FindWindowEx(worker, IntPtr.Zero, "SHELLDLL_DefView", null);
        return view;
    }

    public static bool IconsShown()
    {
        return Native.IsWindowVisible(Native.FindWindowEx(IconView(), IntPtr.Zero, "SysListView32", null));
    }

    public static void ShowIcons(bool show)
    {
        IntPtr view = IconView();
        if (view == IntPtr.Zero) throw new Exception("Desktop icon window not found");
        if (IconsShown() != show) Native.SendMessage(view, 0x111, (IntPtr)0x7402, IntPtr.Zero);   // Explorer's own "Show desktop icons"
    }

    static void Apply(bool picture)
    {
        var wp = (Native.IDesktopWallpaper)new Native.DesktopWallpaper();
        string backup = Path.Combine(dir, "backup");
        bool first = !Directory.Exists(backup);   // never overwrite the original backup
        Directory.CreateDirectory(backup);
        var lines = new List<string>();
        for (uint i = 0; i < wp.GetMonitorDevicePathCount(); i++)
        {
            string id = wp.GetMonitorDevicePathAt(i);
            Native.RECT r;
            if (wp.GetMonitorRECT(id, out r) != 0) continue;   // remembered but not connected
            if (first)
            {
                string old = wp.GetWallpaper(id), copy = Path.Combine(backup, "screen" + i + Path.GetExtension(old));
                if (!File.Exists(old)) continue;   // a plain colour or a slide show: there is no picture to keep
                File.Copy(old, copy, true);
                lines.Add(id + "|" + copy);
            }
        }
        if (first) File.WriteAllLines(Path.Combine(backup, "screens.txt"), lines.ToArray());
        if (picture) wp.SetWallpaper(null, Path.Combine(dir, "wallpaper.png"));
        ShowIcons(false);
    }

    static void Undo()
    {
        EventWaitHandle quit;
        if (EventWaitHandle.TryOpenExisting(QuitName, out quit)) quit.Set();
        ShowIcons(true);
        Desktop.Autostart = false;
        WindowsTaskbar.Hide(false);
        var wp = (Native.IDesktopWallpaper)new Native.DesktopWallpaper();
        foreach (string line in File.ReadAllLines(Path.Combine(dir, "backup", "screens.txt")))
        {
            string[] p = line.Split('|');
            wp.SetWallpaper(p[0], Path.Combine(dir, "backup", Path.GetFileName(p[1])));   // still right after the folder is moved
        }
    }

    // Runs as a second, idle copy. Starts the home screen again if it crashes, but not when it is closed or
    // ended in Task Manager (crash codes are negative). After three crashes in ten minutes it gives up and shows
    // the desktop icons, so the desktop is never left empty.
    const int SignedOut = 3;

    static void Watch(int id)
    {
        Process home;
        try { home = Process.GetProcessById(id); } catch (ArgumentException) { return; }   // already gone
        var crashes = new List<DateTime>();
        while (true)
        {
            IntPtr keep = home.Handle;   // needed to read the exit code afterwards
            Native.GiveBack();   // nothing is needed until that ends
            home.WaitForExit();
            if (home.ExitCode == SignedOut)
            {
                // Windows was asked to sign out or shut down. If it does, this watcher ends too. If someone chose Cancel, KB.Home is missed.
                Thread.Sleep(60000);
                home = Process.Start(Assembly.GetExecutingAssembly().Location, "--watched");
                continue;
            }
            if (home.ExitCode >= 0) { if (home.ExitCode > 0) WindowsTaskbar.Hide(false); return; }   // ended in Task Manager
            crashes.Add(DateTime.Now);
            crashes.RemoveAll(t => (DateTime.Now - t).TotalMinutes > 10);
            File.AppendAllText(Path.Combine(dir, "crashes.log"), DateTime.Now.ToString("s") + " exit code 0x" + home.ExitCode.ToString("X8") + "\r\n");
            if (crashes.Count >= 3) { ShowIcons(true); WindowsTaskbar.Hide(false); return; }
            Thread.Sleep(1000);
            home = Process.Start(Assembly.GetExecutingAssembly().Location, "--watched");
        }
    }

    // --preview picture.png view background.jpg [width height]: draws one part of KB.Home into a picture, for the README and for checking changes.
    static int Preview(string[] args)
    {
        System.Threading.Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("en-GB");   // the pictures are the same from any PC
        // --preview picture.png home|cards|games|page|edit|tray|side|side2|bar|apps|apps=query|panel-notices|panel-quick|desk|menu0..menu12|guide0..guide4 background.jpg
        // "guest-" before the view shows it as on a PC without KB.Setup.
        Ui.Still = true;
        // "lifted-" shows it as when it lies over other windows.
        if (args[2].StartsWith("lifted-")) { DesktopWindow.Lifted = true; args[2] = args[2].Substring(7); }
        if (args[2].StartsWith("guest-")) { Lights.Pretend = true; args[2] = args[2].Substring(6); }
        // Two numbers after the background make it another screen size.
        var w = new HomeWindow(dir, args.Length > 5 ? int.Parse(args[4]) : 2560, args.Length > 5 ? int.Parse(args[5]) : 1440);
        // A style and a colon before the view: "Pearl:desk".
        if (args[2].Contains(":")) { Look.Set(Look.WholeStyle(args[2].Split(':')[0])); args[2] = args[2].Split(':')[1]; }
        w.Preview(args[2]);
        Window shown = w;
        if (args[2].StartsWith("side") || args[2].StartsWith("menu") || args[2].StartsWith("guide"))
        {
            SideWindow side = w.PreviewSide(args[2] == "side2" ? 1 : 0);
            shown = side;
            var wait = new DispatcherFrame();   // gives music and lights time to answer
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
            timer.Tick += delegate { timer.Stop(); wait.Continue = false; };
            timer.Start();
            Dispatcher.PushFrame(wait);
            side.Board.Refresh();
        }
        if (args[2].StartsWith("menu") || args[2].StartsWith("guide"))
        {
            MenuWindow m = args[2][0] == 'g' ? new MenuWindow(w, true) : w.Menu;
            m.Select(int.Parse(args[2].TrimStart("menuguid".ToCharArray())));
            shown = Lifted(m, m.Width, m.Height);
        }
        if (args[2].StartsWith("apps"))
        {
            w.AppMenu.Open(); w.AppMenu.Hide();
            w.AppMenu.Fill();
            if (args[2].Contains("=")) w.AppMenu.Type(args[2].Substring(5));
            shown = Lifted(w.AppMenu, w.AppMenu.Width, w.AppMenu.Height);
        }
        if (args[2].StartsWith("panel"))
        {
            w.PreviewSide(0);   // made-up notifications
            var small = new PanelWindow(w, args[2], null);
            shown = Lifted(small, small.Width, small.Height);
        }
        if (args[2] == "tray")
        {
            var tray = new TrayWindow(w.PageBoard);
            shown = Lifted(tray, tray.Width, 520);
        }
        if (args[2] == "bar2")
        {
            var second = new SecondBar(w.Bar, new System.Drawing.Rectangle(0, 0, 1920, 1080));
            second.Fill();
            shown = Lifted(second, BarWindow.Upright ? 130 : Look.Text("barShape") == "Full width" ? 1920 : 700, BarWindow.Upright ? 1080 : 110);
        }
        if (args[2] == "bar")
        {
            w.Bar.Fill();
            shown = Lifted(w.Bar, BarWindow.Upright ? 130 : Look.Text("barShape") == "Full width" ? SystemParameters.PrimaryScreenWidth : 1300, BarWindow.Upright ? 1080 : 110);
        }
        if (args[2] == "desk") w.Dress();   // the home screen with the bar and the line at the top
        var root = (Grid)shown.Content;
        shown.Content = null;
        Size size = new Size(root.Width, root.Height);
        root.Children.Insert(0, new Image { Source = new BitmapImage(new Uri(args[3])), Stretch = Stretch.UniformToFill });
        Fonts.Wear(root);
        System.Windows.Documents.TextElement.SetForeground(root, shown is DesktopWindow ? Brushes.White : Ui.Fore);
        root.Measure(size); root.Arrange(new Rect(size)); root.UpdateLayout();
        var t = new RenderTargetBitmap((int)size.Width, (int)size.Height, 96, 96, PixelFormats.Pbgra32);
        t.Render(root);
        SavePng(t, args[1]);
        File.WriteAllLines(args[1] + ".txt", w.Problems.ToArray());
        return 0;
    }

    // Takes a window's content out into a plain window of the given size, so it can be drawn into a picture.
    static Window Lifted(Window from, double width, double height)
    {
        var panel = (UIElement)from.Content;
        from.Content = null;
        return new Window { Content = new Grid { Width = width, Height = height, UseLayoutRounding = from.UseLayoutRounding, Children = { panel } } };   // rounded as on the screen
    }

    [STAThread]
    static int Main(string[] args)
    {
        // The watcher waits for as long as the PC is on. On its own here, so that nothing of the window is loaded for it.
        if (args.Length > 1 && args[0] == "--watch") { Watch(int.Parse(args[1])); return 0; }
        return Start(args);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static int Start(string[] args)
    {
        string mode = args.Length > 0 ? args[0] : "";
        // Makes replies from music and lights arrive on the window's own thread.
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        try
        {
            if (mode == "--wallpaper") { MakeWallpaper(Path.Combine(dir, "wallpaper.png"), 2560, 1440); return 0; }
            if (mode == "--apps") { AppEntry.WriteStartMenu(); return 0; }
            if (mode == "--icons") { AppEntry.WriteIcons(); return 0; }
            if (mode == "--apply") { Apply(Array.IndexOf(args, "keep") < 0); return 0; }   // "keep" leaves the wallpaper as it is
            if (mode == "--undo") { Undo(); return 0; }
            if (mode == "--preview") return Preview(args);
        }
        catch (Exception e) { File.WriteAllText(Path.Combine(dir, "error.log"), mode + "\r\n" + e); return 1; }

        if (mode == "--restarted") Thread.Sleep(4000);   // Explorer is coming back up
        bool created;
        var quitEvent = new EventWaitHandle(false, EventResetMode.AutoReset, QuitName, out created);
        if (!created) return 0;   // already running
        AppEntry.ReadAhead();
        string self = Assembly.GetExecutingAssembly().Location;
        if (mode != "--watched") Process.Start(self, "--watch " + Process.GetCurrentProcess().Id);
        // .NET notes what the start needed and prepares it on another core the next time: 0.53 seconds instead of 0.59. It only
        // writes that down when told to stop, or at an orderly end, which signing out is not.
        System.Runtime.ProfileOptimization.SetProfileRoot(dir);
        System.Runtime.ProfileOptimization.StartProfile("start.profile");
        var started = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
        started.Tick += delegate { started.Stop(); System.Runtime.ProfileOptimization.StartProfile(null); };
        started.Start();
        var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
        Errors.Folder = dir;
        HomeWindow home;
        try { home = new HomeWindow(dir, SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight); }
        catch (Exception e) { Errors.Write(e); throw; }
        Errors.Say = home.Say;
        if (Look.Broken) home.Loaded += delegate { home.Say("look.json could not be read, so the standard look is used. The old file is kept as look.json.bad when you change something."); };
        new Thread(delegate() { quitEvent.WaitOne(); app.Dispatcher.BeginInvoke(new Action(delegate { home.UserQuit = true; home.Close(); })); }) { IsBackground = true }.Start();
        bool ending = false;
        app.SessionEnding += delegate { ending = true; };
        // One error in one click must not close the home screen. It is written down and said instead.
        // Many in a short time mean something is broken for good: then it closes, and the watcher starts it again.
        var errors = new List<DateTime>();
        app.DispatcherUnhandledException += delegate(object s, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
        {
            errors.Add(DateTime.Now);
            errors.RemoveAll(t => (DateTime.Now - t).TotalSeconds > 60);
            Errors.Write(e.Exception);
            if (errors.Count > 10) return;
            e.Handled = true;
            try { home.Say("An error was written to errors.log. KB.Home is still running."); } catch (Exception) { }
        };
        app.Run(home);
        // Restarting Explorer destroys the window along with the desktop that owns it.
        if (!home.UserQuit && !ending) { quitEvent.Close(); Process.Start(self, "--restarted"); }
        return ending ? SignedOut : 0;
    }
}
