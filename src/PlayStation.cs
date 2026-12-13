using System;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;

// Moves play from the PC to the PS5: opens Remote Play (which wakes the console), lets go of the
// controller and switches the monitor to the input the console is on. Also switches back.
// Turned on in the menu. Kept in the file "ps5": the console's input, the PC's input and the monitor. An empty file means HDMI.
class PlayStation
{
    public static readonly string[] Inputs = { "HDMI 1", "HDMI 2", "DisplayPort 1", "DisplayPort 2", "Samsung HDMI" };
    static readonly int[] codes = { 17, 18, 15, 16, 5 };
    static string file = "";
    static int console, pc;
    static string monitorId = "";
    readonly Action<string> say;
    bool waiting, skip;
    bool onScreen;
    public event Action Changed = delegate { };

    // True while the monitor shows the console.
    public bool OnScreen { get { return onScreen; } private set { onScreen = value; Changed(); } }

    public PlayStation(Action<string> report, string folder)
    {
        say = report; file = System.IO.Path.Combine(folder, "ps5");
        Read();
    }

    static void Read()
    {
        console = pc = 0; monitorId = "";
        if (!System.IO.File.Exists(file)) return;
        string[] p = System.IO.File.ReadAllText(file).Trim().Split('|');
        int.TryParse(p[0], out console);
        if (p.Length > 2) { int.TryParse(p[1], out pc); monitorId = p[2]; }
    }
    static void Save() { System.IO.File.WriteAllText(file, console + "|" + pc + "|" + monitorId); }

    // Remote Play is what wakes the console, so without it there is nothing to offer.
    public static bool Possible
    {
        get { return System.IO.File.Exists(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Sony\PS Remote Play\RemotePlay.exe")); }
    }
    public bool Enabled
    {
        get { return file != "" && System.IO.File.Exists(file); }
        set { if (value) { System.IO.File.WriteAllText(file, ""); Read(); } else System.IO.File.Delete(file); }
    }

    // Which input of the monitor the console is on.
    public string InputName { get { return Inputs[Math.Max(0, Array.IndexOf(codes, ConsoleInput))]; } }
    public void NextInput(int step) { console = codes[(Math.Max(0, Array.IndexOf(codes, ConsoleInput)) + step + codes.Length) % codes.Length]; Save(); }
    static int ConsoleInput { get { return console != 0 ? console : Samsung ? 5 : 17; } }

    // Some Samsung monitors, such as the Odyssey G5, report DisplayPort as 6 but only obey 15.
    static bool samsung;
    static bool Samsung { get { return samsung; } }
    static uint Order(int input) { return (uint)(Samsung && input == 6 ? 15 : input); }

    // Asks the monitor, because its own button can change the input too.
    public async Task Refresh() { OnScreen = await Task.Run(() => Input()) == ConsoleInput; }

    public async Task Toggle()
    {
        if (waiting) { skip = true; return; }
        waiting = true; skip = false;
        try
        {
            await Refresh();
            if (OnScreen) { await Show(false); return; }
            say("Looking for the PS5");
            if (!await Task.Run(() => IsOn()) && !await Wake()) return;
            string pad = await Task.Run(() => ReleaseController());
            await Show(true);
            if (OnScreen) say("Showing the PS5. " + pad);
        }
        finally { waiting = false; }
    }

    // Opens Remote Play, presses the button for the console used last, and waits until the console is on.
    async Task<bool> Wake()
    {
        OpenRemotePlay();
        DateTime end = DateTime.Now.AddSeconds(100);
        bool pressed = false;
        while (!skip)
        {
            if (DateTime.Now > end)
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
                    var from = new IPEndPoint(IPAddress.Any, 0);
                    while (true) if (Encoding.ASCII.GetString(udp.Receive(ref from)).StartsWith("HTTP/1.1 200")) return true;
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

    // The monitor used before, or else the main one. Null when there is none. Zero is a real handle here.
    static IntPtr? Monitor()
    {
        IntPtr? found = null;
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate(IntPtr m, IntPtr dc, IntPtr r, IntPtr d)
        {
            var info = new MonitorInfo { size = Marshal.SizeOf(typeof(MonitorInfo)) };
            var device = new DisplayDevice { size = Marshal.SizeOf(typeof(DisplayDevice)) };
            var list = new Physical[1];
            if (!GetMonitorInfo(m, ref info) || !EnumDisplayDevices(info.device, 0, ref device, 0)) return true;
            string[] parts = device.id.Split('\\');   // MONITOR\SAM7052\{...}
            string model = parts.Length > 1 ? parts[1] : "";
            if (model == "" || (monitorId == "" ? (info.flags & 1) == 0 : model != monitorId) || !GetPhysicalMonitorsFromHMONITOR(m, 1, list)) return true;
            found = list[0].handle; samsung = model.StartsWith("SAM");
            if (monitorId == "") monitorId = model;   // it must be found again when it is no longer the main one
            return false;
        }, IntPtr.Zero);
        return found;
    }

    // The monitor misses a command now and then, so reading and setting are tried several times.
    static int Input()
    {
        for (int i = 0; i < 8; i++)
        {
            IntPtr? monitor = Monitor();
            if (monitor != null)
            {
                uint type, value, max;
                bool ok = GetVCPFeatureAndVCPFeatureReply(monitor.Value, 0x60, out type, out value, out max);
                DestroyPhysicalMonitor(monitor.Value);
                if (ok) return (int)(value & 255);
            }
            Thread.Sleep(250);
        }
        return -1;
    }

    public async Task Show(bool play)
    {
        bool done = await Task.Run(() => Switch(play));
        if (done) OnScreen = play;
        if (!done) say("The monitor did not switch. Use the button on the monitor.");
        else if (!play) say("Showing the PC");
    }

    // Counts as done only when the monitor itself reports the new input. It sometimes refuses a command, or
    // accepts one and does nothing, so this keeps trying for a while.
    static bool Switch(bool play)
    {
        int now = Input();
        if (play && now > 0 && now != ConsoleInput && now != pc) { pc = now; Save(); }   // the way back
        DateTime end = DateTime.Now.AddSeconds(20);
        while (DateTime.Now < end)
        {
            bool sent = false;
            for (int i = 0; i < 4 && !sent; i++)
            {
                IntPtr? monitor = Monitor();
                if (monitor != null)
                {
                    sent = SetVCPFeature(monitor.Value, 0x60, play ? (uint)ConsoleInput : pc > 0 ? Order(pc) : 15);
                    DestroyPhysicalMonitor(monitor.Value);
                }
                if (!sent) Thread.Sleep(250);
            }
            Thread.Sleep(1500);
            now = Input();
            if (play ? now == ConsoleInput : now > 0 && now != ConsoleInput) return true;
        }
        return false;
    }
}
