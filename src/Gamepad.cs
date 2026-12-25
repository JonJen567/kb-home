using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

struct PadInput { public int X, Y; public bool Held /* X and Y come again, as the button is still down */, Confirm, Back, Play, Wallpaper, Previous, Next, Menu, Pick; }

// PlayStation controllers through Raw Input, and Xbox controllers (and all that pretend to be one) through XInput.
// The older joystick calls (winmm) are not used, because they may not survive unplugging.
class Gamepad
{
    [StructLayout(LayoutKind.Sequential)] struct Device { public ushort page, usage; public int flags; public IntPtr window; }
    [DllImport("user32.dll")] static extern bool RegisterRawInputDevices(ref Device device, int count, int size);
    [DllImport("user32.dll")] static extern int GetRawInputData(IntPtr input, int command, byte[] data, ref int size, int headerSize);
    [DllImport("user32.dll", EntryPoint = "GetRawInputDeviceInfoW")] static extern int GetRawInputDeviceInfo(IntPtr device, int command, byte[] data, ref int size);

    const int Left = 1, Right = 2, Up = 4, Down = 8, Square = 16, Cross = 32, Circle = 64, Triangle = 128, L1 = 256, R1 = 512, Options = 8192, R3 = 32768;
    readonly byte[] data = new byte[1024];
    readonly Dictionary<IntPtr, int> kinds = new Dictionary<IntPtr, int>();   // 0 not from Sony, 1 DualSense, 2 DualShock 4
    IntPtr window;
    bool listening, sampling, heardBattery;
    DateTime sampleEnd;

    // In percent, or -1 when there is no controller or it does not say.
    public int Battery = -1;
    public bool Charging;
    int held, lastHeld = -1, lastX, lastY;
    DateTime heard, repeatAt;

    public void Attach(System.Windows.Interop.HwndSource source) { window = source.Handle; source.AddHook(OnMessage); }

    // ---- PlayStation ----

    readonly HashSet<IntPtr> asked = new HashSet<IntPtr>();
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFile(string name, uint access, int share, IntPtr security, int how, int flags, IntPtr template);
    [DllImport("hid.dll")] static extern bool HidD_GetFeature(Microsoft.Win32.SafeHandles.SafeFileHandle device, byte[] report, int size);

    // Reading the controller's calibration makes it send full reports over Bluetooth until it disconnects, as Steam also does.
    public static bool AskForFullReports(IntPtr device, bool older)
    {
        var name = new byte[1024];
        int size = 512;   // in characters
        int length = GetRawInputDeviceInfo(device, 0x20000007, name, ref size);
        if (length <= 0) return false;
        using (var file = CreateFile(Encoding.Unicode.GetString(name, 0, length * 2).TrimEnd('\0'), 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
        {
            var report = new byte[64];
            report[0] = (byte)(older ? 2 : 5);
            return !file.IsInvalid && HidD_GetFeature(file, report, report.Length);
        }
    }

    // Asks for the battery level. Listens until the next message from the controller, a fraction of a second.
    public void ReadBattery() { sampling = true; heardBattery = false; sampleEnd = DateTime.UtcNow.AddSeconds(1); }

    // The battery byte of one report, or -1. The short Bluetooth report has none.
    public static int BatteryByte(byte[] b, int at, int length, bool older)
    {
        if (older) return length == 64 && b[at] == 1 ? b[at + 30] : length > 34 && b[at] == 0x11 ? b[at + 32] : -1;
        if (length == 64 && b[at] == 1) return b[at + 53];
        if (length > 55 && b[at] == 0x31) return b[at + 54];
        return -1;
    }

    void OnBattery(int state, bool older)
    {
        if (state < 0) return;
        if (older)
        {
            // The DualShock 4 counts to 8 on battery and to 11 on its cable.
            Charging = (state & 16) != 0;
            Battery = Math.Min(100, (state & 15) * 100 / (Charging ? 11 : 8));
        }
        else
        {
            int mode = state >> 4;   // 0 on battery, 1 charging, 2 full, others are faults
            Battery = mode == 2 ? 100 : Math.Min(100, (state & 15) * 10 + 5);
            Charging = mode == 1 || mode == 2;
        }
        heardBattery = true; sampling = false;
    }

    // Listens only while asked to, so a game does not share its controller messages with this program.
    void Listen(bool on)
    {
        if (on == listening || window == IntPtr.Zero) return;
        var pads = new Device { page = 1, usage = 5, flags = on ? 0x100 : 1, window = on ? window : IntPtr.Zero };
        RegisterRawInputDevices(ref pads, 1, Marshal.SizeOf(typeof(Device)));
        listening = on;
    }

    IntPtr OnMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool done)
    {
        if (msg != 0x00FF) return IntPtr.Zero;
        int size = data.Length;
        if (GetRawInputData(l, 0x10000003, data, ref size, 24) < 33 || BitConverter.ToInt32(data, 0) != 2) return IntPtr.Zero;
        IntPtr device = (IntPtr)BitConverter.ToInt64(data, 8);
        int kind = Kind(device);
        if (kind == 0) return IntPtr.Zero;
        int length = Math.Min(BitConverter.ToInt32(data, 24), data.Length - 32);
        int now = Parse(data, 32, length, kind == 2);
        OnBattery(BatteryByte(data, 32, length, kind == 2), kind == 2);
        if (sampling && length < 34 && data[32] == 1)   // Bluetooth, short report: ask for the full one, once per connection
            if (asked.Add(device)) System.Threading.Tasks.Task.Run(() => AskForFullReports(device, kind == 2));
        if (now >= 0) { held = now; heard = DateTime.UtcNow; }
        return IntPtr.Zero;
    }

    int Kind(IntPtr device)
    {
        int kind;
        if (kinds.TryGetValue(device, out kind)) return kind;
        var info = new byte[32];
        info[0] = 32;
        int size = 32;
        if (GetRawInputDeviceInfo(device, 0x2000000B, info, ref size) > 0 && BitConverter.ToInt32(info, 8) == 0x054C)
        {
            int product = BitConverter.ToInt32(info, 12);
            kind = product == 0x05C4 || product == 0x09CC || product == 0x0BA0 ? 2 : 1;
        }
        return kinds[device] = kind;
    }

    // What is held down in one report from the controller, or -1 for other reports.
    public static int Parse(byte[] b, int at, int length, bool older)
    {
        int sticks, buttons;
        if (older && length >= 10 && b[at] == 1) { sticks = 1; buttons = 5; }        // cable and short Bluetooth report
        else if (older && length > 12 && b[at] == 0x11) { sticks = 3; buttons = 7; } // Bluetooth, full report
        else if (older) return -1;
        else if (length == 64 && b[at] == 1) { sticks = 1; buttons = 8; }       // cable
        else if (length > 10 && b[at] == 0x31) { sticks = 2; buttons = 9; }     // Bluetooth, full report
        else if (length >= 10 && b[at] == 1) { sticks = 1; buttons = 5; }       // Bluetooth, short report
        else return -1;
        int x = b[at + sticks], y = b[at + sticks + 1], hat = b[at + buttons] & 15;
        int result = (b[at + buttons] & 0xF0) | b[at + buttons + 1] << 8;
        if (x < 51 || hat >= 5 && hat <= 7) result |= Left;
        if (x > 204 || hat >= 1 && hat <= 3) result |= Right;
        if (y < 51 || hat == 7 || hat <= 1) result |= Up;
        if (y > 204 || hat >= 3 && hat <= 5) result |= Down;
        return result;
    }

    // ---- Xbox ----

    [StructLayout(LayoutKind.Sequential)] struct XState { public uint packet; public ushort buttons; public byte left, right; public short lx, ly, rx, ry; }
    [DllImport("xinput1_4.dll")] static extern int XInputGetState(int index, out XState state);
    [DllImport("xinput1_4.dll")] static extern int XInputGetBatteryInformation(int index, byte what, out uint battery);
    readonly bool[] there = new bool[4];
    DateTime lookedForXbox;
    bool noXInput;

    // The same marks as above, so A is Cross, B is Circle, X is Square and Y is Triangle.
    public static int FromXbox(ushort b, short x, short y)
    {
        int r = 0;
        if ((b & 1) != 0 || y > 19000) r |= Up;
        if ((b & 2) != 0 || y < -19000) r |= Down;
        if ((b & 4) != 0 || x < -19000) r |= Left;
        if ((b & 8) != 0 || x > 19000) r |= Right;
        if ((b & 0x10) != 0) r |= Options;
        if ((b & 0x80) != 0) r |= R3;
        if ((b & 0x100) != 0) r |= L1;
        if ((b & 0x200) != 0) r |= R1;
        if ((b & 0x1000) != 0) r |= Cross;
        if ((b & 0x2000) != 0) r |= Circle;
        if ((b & 0x4000) != 0) r |= Square;
        if ((b & 0x8000) != 0) r |= Triangle;
        return r;
    }

    void ReadXbox()
    {
        if (noXInput) return;
        // Asking for a controller that is not there is slow, so that happens only now and then.
        bool look = (DateTime.UtcNow - lookedForXbox).TotalSeconds > 4;
        if (look) lookedForXbox = DateTime.UtcNow;
        try
        {
            int now = -1;
            for (int i = 0; i < 4; i++)
            {
                if (!there[i] && !look) continue;
                XState s;
                there[i] = XInputGetState(i, out s) == 0;
                if (there[i]) now = Math.Max(now, 0) | FromXbox(s.buttons, s.lx, s.ly);
            }
            if (now > 0 || now == 0 && (DateTime.UtcNow - heard).TotalSeconds > 0.1) { held = now; heard = DateTime.UtcNow; }   // a PlayStation controller in use goes first
        }
        catch (DllNotFoundException) { noXInput = true; }
    }

    // An Xbox controller only says empty, low, medium or full.
    void ReadXboxBattery()
    {
        if (noXInput) return;
        try
        {
            for (int i = 0; i < 4; i++)
            {
                uint b;
                if (XInputGetBatteryInformation(i, 0, out b) != 0) continue;
                int type = (int)(b & 255), level = (int)(b >> 8 & 255);
                if (type != 2 && type != 3) continue;   // on a cable, or unknown
                Battery = new[] { 5, 25, 60, 100 }[Math.Min(3, level)]; Charging = false; heardBattery = true;
                return;
            }
        }
        catch (DllNotFoundException) { noXInput = true; }
    }

    // No controller has said anything for a while.
    public bool Quiet { get { return (DateTime.UtcNow - heard).TotalSeconds > 2; } }

    public PadInput Poll(bool active)
    {
        var result = new PadInput();
        if (sampling && DateTime.UtcNow > sampleEnd) { sampling = false; if (!heardBattery) ReadXboxBattery(); if (!heardBattery) Battery = -1; }
        Listen(active || sampling);
        // While inactive, treat every button as held, so one still down from a game does nothing on return.
        if (!active) { lastHeld = -1; heard = DateTime.MinValue; return result; }
        ReadXbox();
        if ((DateTime.UtcNow - heard).TotalSeconds > 0.5) { lastHeld = -1; lastX = lastY = 0; return result; }   // unplugged or asleep
        int x = (held & Right) != 0 ? 1 : (held & Left) != 0 ? -1 : 0;
        int y = x != 0 ? 0 : (held & Down) != 0 ? 1 : (held & Up) != 0 ? -1 : 0;
        bool changed = x != lastX || y != lastY;
        if ((x != 0 || y != 0) && (changed || DateTime.UtcNow >= repeatAt))
        {
            result.X = x; result.Y = y; result.Held = !changed;
            repeatAt = DateTime.UtcNow.AddMilliseconds(changed ? 400 : 140);
        }
        int pressed = held & ~lastHeld;
        result.Confirm = (pressed & Cross) != 0;
        result.Back = (pressed & Circle) != 0;
        result.Play = (pressed & Square) != 0;
        result.Wallpaper = (pressed & Triangle) != 0;
        result.Previous = (pressed & L1) != 0;
        result.Next = (pressed & R1) != 0;
        result.Menu = (pressed & Options) != 0;
        result.Pick = (pressed & R3) != 0;
        lastX = x; lastY = y; lastHeld = held;
        return result;
    }
}
