using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;

// Shows another device that shares a monitor with this PC, such as a console or a laptop, and the PC again. For a PS5 it also
// opens Remote Play (which wakes the console) and lets go of the controller.
// Turned on in the menu. Kept in the file "ps5", from when it was only for that: the device's input, the PC's input, the monitor,
// what the device is, and "fixed" when the PC's input was chosen and not found. An empty file means a PS5 on HDMI.
class PlayStation
{
    // There is no agreed number for USB-C: many monitors call it DisplayPort 2. Find asks the monitor instead.
    public static readonly string[] Inputs = { "HDMI 1", "HDMI 2", "DisplayPort 1", "DisplayPort 2", "USB-C", "DVI", "Samsung HDMI" };
    static readonly int[] codes = { 17, 18, 15, 16, 27, 3, 5 };
    public static readonly string[] Kinds = { "PS5", "Xbox", "Switch", "Steam Deck", "Console", "Laptop", "Work PC", "Other PC", "TV box", "Camera", "Other device" };
    const string NoAnswer = "The monitor does not answer. Turn on DDC/CI in the monitor's own menu, and connect it without a hub or dock.";
    static string file = "";
    static int console, pc;
    static bool fixedPc;
    static string monitorId = "", kind = "PS5";
    readonly Action<string> say;
    bool waiting, skip, silent;
    bool onScreen;
    public event Action Changed = delegate { };

    // True while the monitor shows the other device.
    public bool OnScreen { get { return onScreen; } private set { onScreen = value; Changed(); } }

    public PlayStation(Action<string> report, string folder)
    {
        say = report; file = System.IO.Path.Combine(folder, "ps5");
        Read();
    }

    static bool unread;   // the file is there, but could not be read
    static void Read()
    {
        console = pc = 0; monitorId = ""; kind = "PS5"; fixedPc = unread = false;
        if (!System.IO.File.Exists(file)) return;
        string text = Files.Own(file);
        if (text == null) { unread = true; return; }
        string[] p = text.Trim().Split('|');
        int.TryParse(p[0], out console);
        if (p.Length > 2) { int.TryParse(p[1], out pc); monitorId = p[2]; }
        if (p.Length > 3 && Array.IndexOf(Kinds, p[3]) >= 0) kind = p[3];
        fixedPc = p.Length > 4 && p[4] == "fixed";
    }
    static void Save()
    {
        if (unread)
        {
            // What was chosen since then counts, and the rest is as it is in the file.
            int c = console, p = pc; string m = monitorId, k = kind; bool f = fixedPc;
            Read();
            if (c != 0) console = c; if (p != 0) pc = p; if (m != "") monitorId = m; if (k != "PS5") kind = k; fixedPc |= f;
            if (unread) return;
        }
        Files.Write(file, console + "|" + pc + "|" + monitorId + "|" + kind + (fixedPc ? "|fixed" : ""));
    }

    // Remote Play is what wakes the console, so without it a PS5 is only shown, as any other device.
    public static bool Possible
    {
        get { return System.IO.File.Exists(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Sony\PS Remote Play\RemotePlay.exe")); }
    }
    public bool Enabled
    {
        get { return file != "" && System.IO.File.Exists(file); }
        set
        {
            if (!value) { System.IO.File.Delete(file); return; }
            if (System.IO.File.Exists(file)) return;
            Read(); kind = Possible ? "PS5" : "Other device"; Save();
        }
    }
    public bool Wakes { get { return kind == "PS5" && Possible; } }

    public string Kind { get { return kind; } }
    public void NextKind(int step) { kind = Kinds[(Array.IndexOf(Kinds, kind) + step + Kinds.Length) % Kinds.Length]; Save(); Changed(); }
    // In a sentence: "the laptop", but "the PS5".
    public string Called { get { return "the " + (Array.IndexOf(Kinds, kind) < 4 || kind == "TV box" ? kind : char.ToLower(kind[0]) + kind.Substring(1)); } }

    // Which input of the monitor the device is on, and which the PC. Zero is automatic: what the monitor showed before the first switch.
    static string NameOf(int input) { int i = Array.IndexOf(codes, input); return i < 0 ? "Input " + input : Inputs[i]; }
    static int Next(int input, int step) { int i = Array.IndexOf(codes, input); return codes[i < 0 ? 0 : (i + step + codes.Length) % codes.Length]; }
    public string InputName { get { return NameOf(ConsoleInput); } }
    public void NextInput(int step) { console = Next(ConsoleInput, step); Save(); }
    public string PcInputName { get { return fixedPc ? NameOf(pc) : "Automatic"; } }
    public void NextPcInput(int step)
    {
        int i = fixedPc ? Array.IndexOf(codes, pc) + 1 : 0;   // automatic stands before the first
        i = (i + step + codes.Length + 1) % (codes.Length + 1);
        fixedPc = i > 0; pc = i > 0 ? codes[i - 1] : 0;
        Save();
    }
    static int ConsoleInput { get { return console != 0 ? console : Samsung ? 5 : 17; } }

    // Some Samsung monitors, such as the Odyssey G5, report DisplayPort as 6 but only obey 15.
    static bool samsung;
    static bool Samsung { get { return samsung; } }
    static uint Order(int input) { return (uint)(Samsung && input == 6 ? 15 : input); }

    // Asks the monitor, because its own button can change the input too.
    public async Task Refresh()
    {
        int now = await Task.Run(() => Input());
        silent = now < 0;
        if (!silent) OnScreen = now == ConsoleInput;   // some do not answer the PC while they show something else
    }

    public async Task Toggle()
    {
        if (waiting) { skip = true; return; }
        waiting = true; skip = false;
        try
        {
            await Refresh();
            if (OnScreen) { await Show(false); return; }
            string pad = "";
            if (Wakes)
            {
                say("Looking for the PS5");
                if (!await Task.Run(() => IsOn()) && !await Wake()) return;
                pad = " " + await Task.Run(() => ReleaseController());
            }
            await Show(true);
            if (OnScreen) say("Showing " + Called + "." + pad);
        }
        finally { waiting = false; }
    }

    // Shows the device for a moment and comes back by itself, as nobody can press anything here while the monitor shows something else.
    public async Task<string> Try(int milliseconds = 10000)
    {
        if (waiting) return "The monitor is being switched already.";
        waiting = true;
        try
        {
            await Show(true);
            if (!OnScreen) return silent ? NoAnswer : "The monitor stayed on the PC. Try another input, or find it.";
            await Task.Delay(milliseconds);
            await Show(false);
            return OnScreen ? "The monitor did not come back by itself. Use its own button." : "It went to " + InputName + " and back.";
        }
        finally { waiting = false; }
    }

    // Learns the input of the device from the monitor, while the person changes it with the monitor's own button.
    public async Task<string> Find(int milliseconds = 60000)
    {
        if (waiting) return "The monitor is being switched already.";
        waiting = true;
        try
        {
            int start = await Task.Run(() => Input());
            if (start < 0) return NoAnswer;
            int seen = await Task.Run(() =>
            {
                for (DateTime end = DateTime.UtcNow.AddMilliseconds(milliseconds); DateTime.UtcNow < end; Thread.Sleep(Pause)) { int now = Ask(); if (now > 0 && now != start) return now; }
                return 0;
            });
            if (seen == 0) return "No other input was seen. Choose it from the list instead.";
            console = seen; if (!fixedPc) pc = start;
            Save();
            return "Found: " + InputName + ".";
        }
        finally { waiting = false; }
    }

    // Opens Remote Play, presses the button for the console used last, and waits until the console is on.
    async Task<bool> Wake()
    {
        OpenRemotePlay();
        DateTime end = DateTime.UtcNow.AddSeconds(100);
        bool pressed = false;
        while (!skip)
        {
            if (DateTime.UtcNow > end)
            {
                say(pressed ? "The PS5 did not turn on. Nothing was switched." : "Remote Play did not show your PS5. Nothing was switched.");
                return false;
            }
            say(pressed ? "Waking the PS5" : "Opening Remote Play");
            if (!pressed) { pressed = await Task.Run(() => PressConsole()); await Task.Delay(1000); }
            else if (await Task.Run(() => IsOn())) return true;
        }
        return true;   // the button was pressed again: switch without waiting
    }

    static bool PressConsole()
    {
        foreach (Process app in Process.GetProcessesByName("RemotePlay"))
        {
            try
            {
                var window = AutomationElement.RootElement.FindFirst(TreeScope.Children, new PropertyCondition(AutomationElement.ProcessIdProperty, app.Id));
                var button = window == null ? null : window.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "StartButton"));
                if (button == null || !button.Current.IsEnabled || button.Current.IsOffscreen) continue;
                ((InvokePattern)button.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
                return true;
            }
            catch (ElementNotAvailableException) { }   // the window is still being built
        }
        return false;
    }

    public void OpenRemotePlay() { new AppEntry { Target = "app:PS Remote Play" }.Launch(); }

    // ---- Console ----

    // Something else that keeps sending to this place must not hold it here for ever.
    static bool Answered(UdpClient udp)
    {
        var from = new IPEndPoint(IPAddress.Any, 0);
        for (DateTime end = DateTime.UtcNow.AddSeconds(3); DateTime.UtcNow < end; ) if (Encoding.ASCII.GetString(udp.Receive(ref from)).StartsWith("HTTP/1.1 200")) return true;
        return false;
    }

    // Asks the home network for a console. A console in rest mode answers 620, one that is on answers 200.
    static bool IsOn()
    {
        byte[] question = Encoding.ASCII.GetBytes("SRCH * HTTP/1.1\ndevice-discovery-protocol-version:00030010\n");
        foreach (IPAddress own in Dns.GetHostAddresses(Dns.GetHostName()))
        {
            if (own.AddressFamily != AddressFamily.InterNetwork) continue;
            try
            {
                using (var udp = new UdpClient(new IPEndPoint(own, 0)))
                {
                    udp.EnableBroadcast = true; udp.Client.ReceiveTimeout = 1500;
                    udp.Send(question, question.Length, new IPEndPoint(IPAddress.Broadcast, 9302));
                    if (Answered(udp)) return true;
                }
            }
            catch (SocketException) { }   // no answer on this network
        }
        return false;
    }

    // ---- Controller ----

    [StructLayout(LayoutKind.Sequential)]
    struct SearchParams { public int size; public int authenticated, remembered, unknown, connected, inquiry; public byte timeout; public IntPtr radio; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DeviceInfo
    {
        public int size; public long address; public uint deviceClass; public int connected, remembered, authenticated;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)] public short[] times;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 248)] public string name;
    }
    [DllImport("bthprops.cpl")] static extern IntPtr BluetoothFindFirstRadio(ref int size, out IntPtr radio);
    [DllImport("bthprops.cpl")] static extern bool BluetoothFindRadioClose(IntPtr find);
    [DllImport("bthprops.cpl", CharSet = CharSet.Unicode)] static extern IntPtr BluetoothFindFirstDevice(ref SearchParams p, ref DeviceInfo d);
    [DllImport("bthprops.cpl", CharSet = CharSet.Unicode)] static extern bool BluetoothFindNextDevice(IntPtr find, ref DeviceInfo d);
    [DllImport("bthprops.cpl")] static extern bool BluetoothFindDeviceClose(IntPtr find);
    [DllImport("kernel32.dll")] static extern bool DeviceIoControl(IntPtr h, uint code, ref long input, int inSize, IntPtr output, int outSize, out int got, IntPtr overlapped);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

    // Ends the Bluetooth link. A controller on a cable stays with the PC until the cable is out.
    public static string ReleaseController()
    {
        IntPtr radio;
        int size = 4;
        IntPtr find = BluetoothFindFirstRadio(ref size, out radio);
        if (find != IntPtr.Zero)
        {
            BluetoothFindRadioClose(find);
            try
            {
                var search = new SearchParams { size = Marshal.SizeOf(typeof(SearchParams)), connected = 1, radio = radio };
                var device = new DeviceInfo { size = Marshal.SizeOf(typeof(DeviceInfo)) };
                IntPtr list = BluetoothFindFirstDevice(ref search, ref device);
                if (list != IntPtr.Zero)
                {
                    try
                    {
                        do
                        {
                            if (device.connected == 0 || !(device.name.Contains("DualSense") || device.name == "Wireless Controller")) continue;
                            int got;
                            if (DeviceIoControl(radio, 0x41000C, ref device.address, 8, IntPtr.Zero, 0, out got, IntPtr.Zero))
                                return "Controller let go: connect it to the PS5.";
                        } while (BluetoothFindNextDevice(list, ref device));
                    }
                    finally { BluetoothFindDeviceClose(list); }
                }
            }
            finally { CloseHandle(radio); }
        }
        return "Unplug the controller's cable, then press its PS button.";
    }

    // ---- Monitor ----

    delegate bool MonitorProc(IntPtr monitor, IntPtr dc, IntPtr rect, IntPtr data);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct MonitorInfo { public int size; public Native.RECT all, work; public int flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string device; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DisplayDevice
    {
        public int size; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string name; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string text;
        public int flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string id; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string key;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Physical { public IntPtr handle; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string text; }
    [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorProc proc, IntPtr data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplayDevices(string name, int index, ref DisplayDevice device, int flags);
    [DllImport("dxva2.dll")] static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr monitor, int count, [Out] Physical[] list);
    [DllImport("dxva2.dll")] static extern bool DestroyPhysicalMonitor(IntPtr handle);
    [DllImport("dxva2.dll")] static extern bool SetVCPFeature(IntPtr handle, byte code, uint value);
    [DllImport("dxva2.dll")] static extern bool GetVCPFeatureAndVCPFeatureReply(IntPtr handle, byte code, out uint type, out uint value, out uint max);

    class Place { public IntPtr Handle; public string Model, Id, Name; public bool Main; }

    // Every screen, the main one first. Two of the same model are told apart by where they are connected.
    static List<Place> Places()
    {
        var found = new List<Place>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate(IntPtr m, IntPtr dc, IntPtr r, IntPtr d)
        {
            var info = new MonitorInfo { size = Marshal.SizeOf(typeof(MonitorInfo)) };
            var device = new DisplayDevice { size = Marshal.SizeOf(typeof(DisplayDevice)) };
            if (!GetMonitorInfo(m, ref info) || !EnumDisplayDevices(info.device, 0, ref device, 0)) return true;
            string[] parts = device.id.Split('\\');   // MONITOR\SAM7052\{...}
            if (parts.Length < 2 || parts[1] == "") return true;
            found.Add(new Place { Handle = m, Model = parts[1], Id = parts[1] + (parts.Length > 3 ? "#" + parts[3] : ""), Main = (info.flags & 1) != 0, Name = (info.all.right - info.all.left) + " x " + (info.all.bottom - info.all.top) });
            return true;
        }, IntPtr.Zero);
        return found.OrderBy(p => p.Main ? 0 : 1).ToList();
    }

    // The same name for a screen as above, from what Windows calls it now ("\\\\.\\DISPLAY2"). That one when the screen says nothing.
    public static string IdOf(string name)
    {
        var device = new DisplayDevice { size = Marshal.SizeOf(typeof(DisplayDevice)) };
        string[] parts = EnumDisplayDevices(name, 0, ref device, 0) ? device.id.Split('\\') : new string[0];
        return parts.Length < 2 || parts[1] == "" ? name : parts[1] + (parts.Length > 3 ? "#" + parts[3] : "");
    }

    // Which number each of these screens has among the extra ones. `kept` is which screen had each number the last time, and is
    // brought up to date. A known screen keeps its number, also while one before it is off. A new one takes the lowest number
    // whose screen is not here, so that the second screen at another desk gets the widgets of the second screen.
    public static int[] Numbers(string[] kept, IList<string> here)
    {
        var numbers = Enumerable.Repeat(-1, here.Count).ToArray();
        for (int i = 0; i < numbers.Length; i++) numbers[i] = Enumerable.Range(0, kept.Length).Where(n => kept[n] == here[i] && !numbers.Contains(n)).DefaultIfEmpty(-1).First();
        for (int i = 0; i < numbers.Length; i++)
        {
            if (numbers[i] >= 0) continue;
            numbers[i] = Enumerable.Range(0, kept.Length).First(n => !numbers.Contains(n));
            kept[numbers[i]] = here[i];
        }
        return numbers;
    }

    // Which of these is meant: that very one, another of its model when it was moved, or the main one when none was chosen. -1 for none.
    public static int Pick(string wanted, string[] ids)
    {
        if (wanted == "") return ids.Length > 0 ? 0 : -1;
        int at = Array.IndexOf(ids, wanted);
        return at >= 0 ? at : Array.FindIndex(ids, id => id.Split('#')[0] == wanted.Split('#')[0]);
    }

    public string MonitorName
    {
        get
        {
            List<Place> all = Places();
            int at = Pick(monitorId, all.Select(p => p.Id).ToArray());
            return at < 0 ? "Not connected" : (all[at].Main ? "Main screen, " : "Screen " + (at + 1) + ", ") + all[at].Name;
        }
    }
    public void NextMonitor(int step)
    {
        List<Place> all = Places();
        if (all.Count == 0) return;
        monitorId = all[(Math.Max(0, Pick(monitorId, all.Select(p => p.Id).ToArray())) + step + all.Count) % all.Count].Id;
        if (!fixedPc) pc = 0;   // the PC is on another input there
        Save();
    }

    // Null when the monitor is not there. Zero is a real handle here.
    static IntPtr? Monitor()
    {
        List<Place> all = Places();
        int at = Pick(monitorId, all.Select(p => p.Id).ToArray());
        var list = new Physical[1];
        if (at < 0 || !GetPhysicalMonitorsFromHMONITOR(all[at].Handle, 1, list)) return null;
        samsung = all[at].Model.StartsWith("SAM");
        if (monitorId == "") monitorId = all[at].Id;   // it must be found again when it is no longer the main one
        return list[0].handle;
    }

    // One question and one order to the monitor. The tests put a made-up monitor here.
    public static Func<int> Ask = AskMonitor;
    public static Func<uint, bool> Tell = TellMonitor;
    public static int Pause = 250, Settle = 1500, Patience = 20000;   // thousandths of a second

    static int AskMonitor()
    {
        IntPtr? monitor = Monitor();
        if (monitor == null) return -1;
        uint type, value, max;
        bool ok = GetVCPFeatureAndVCPFeatureReply(monitor.Value, 0x60, out type, out value, out max);
        DestroyPhysicalMonitor(monitor.Value);
        return ok ? (int)(value & 255) : -1;
    }
    static bool TellMonitor(uint input)
    {
        IntPtr? monitor = Monitor();
        if (monitor == null) return false;
        bool sent = SetVCPFeature(monitor.Value, 0x60, input);
        DestroyPhysicalMonitor(monitor.Value);
        return sent;
    }

    // The monitor misses a command now and then, so reading and setting are tried several times.
    static int Input()
    {
        for (int i = 0; i < 8; i++)
        {
            int now = Ask();
            if (now >= 0) return now;
            Thread.Sleep(Pause);
        }
        return -1;
    }

    public async Task Show(bool play)
    {
        bool done = await Task.Run(() => Switch(play));
        if (done) OnScreen = play;
        if (!done) { silent = await Task.Run(() => Ask()) < 0; say(silent ? NoAnswer : "The monitor did not switch. Use the button on the monitor."); }
        else if (!play) say("Showing the PC");
    }

    // Counts as done only when the monitor itself reports the new input. It sometimes refuses a command, or
    // accepts one and does nothing, so this keeps trying for a while. One that took the order and then stays silent has gone to the
    // other device: some only answer the one they show.
    static bool Switch(bool play)
    {
        int now = Input();
        if (play && now > 0 && now != ConsoleInput && now != pc && !fixedPc) { pc = now; Save(); }   // the way back
        bool answered = now >= 0;
        int quiet = 0;
        DateTime end = DateTime.UtcNow.AddMilliseconds(Patience);
        while (DateTime.UtcNow < end)
        {
            bool sent = false;
            for (int i = 0; i < 4 && !sent; i++)
            {
                sent = Tell(play ? (uint)ConsoleInput : pc > 0 ? Order(pc) : 15);
                if (!sent) Thread.Sleep(Pause);
            }
            Thread.Sleep(Settle);
            now = Input();
            quiet = sent && now < 0 ? quiet + 1 : 0;
            if (play && answered && quiet == 2) return true;
            if (play ? now == ConsoleInput : now > 0 && now != ConsoleInput) return true;
        }
        return false;
    }
}
