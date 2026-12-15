using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

// Short sounds for moving and choosing. The first ones are calculated here. The others are recordings by Kenney (www.kenney.nl, CC0): Drops,
// Clicks and Round from Interface Sounds, Switches from UI Audio, Tones from Digital Audio and Knocks from Impact Sounds. The files
// are in the sounds folder and lie inside the program.
static class Sounds
{
    public const int Rate = 48000;
    public static readonly string[] Sets = { "Off", "Soft", "Wood", "Glass", "Deep", "Arcade", "Drops", "Clicks", "Round", "Switches", "Tones", "Knocks" };
    public static readonly string[] Volumes = { "Quiet", "Normal", "Loud" };
    public static readonly string[] Names = { "move", "up", "down", "open", "back", "bell" };

    static readonly Dictionary<string, byte[]> ready = new Dictionary<string, byte[]>();
    static DateTime last;
    static int turn;

    public static void Play(string name)
    {
        string set = Look.Text("sounds");
        if (name == "bell" && Array.IndexOf(Sets, set) < 1) set = "Glass";   // a timer is always heard
        if (Ui.Still || Array.IndexOf(Sets, set) < 1) return;
        // A key held down or a quick wheel would otherwise rattle.
        bool small = name == "move" || name == "up" || name == "down";
        if (small && DateTime.UtcNow - last < TimeSpan.FromMilliseconds(70)) return;
        last = DateTime.UtcNow;
        int variant = name == "move" ? turn++ % 3 : 0;
        string volume = Look.Text("volume");
        ThreadPool.QueueUserWorkItem(delegate
        {
            try
            {
                byte[] data;
                string key = set + name + variant + volume;
                lock (ready) if (!ready.TryGetValue(key, out data)) ready[key] = data = Bytes(Make(set, name, variant), Loudness(volume));
                Speaker.Play(data);
            }
            catch (Exception) { }   // no speaker: nothing to hear
        });
    }

    public static double Loudness(string volume) { return volume == "Loud" ? 1 : volume == "Normal" ? 0.5 : 0.25; }

    static byte[] Bytes(double[] sound, double gain)
    {
        var data = new byte[sound.Length * 2];
        for (int i = 0; i < sound.Length; i++)
        {
            short v = (short)(Math.Max(-1, Math.Min(1, sound[i] * gain)) * short.MaxValue);
            data[i * 2] = (byte)v; data[i * 2 + 1] = (byte)(v >> 8);
        }
        return data;
    }

    // ---- Making them ----

    // What something sounds like when struck: for each tone in it how high, how loud and how long compared with the lowest.
    class Body { public double[][] Tones; public double Ring, Tick, Room, Drop, Level; }
    static readonly Dictionary<string, Body> bodies = new Dictionary<string, Body>
    {
        // A felt hammer on a short string
        { "Soft", new Body { Tones = new[] { new[] { 1, 1, 1.0 }, new[] { 2, 0.16, 0.5 }, new[] { 3, 0.04, 0.3 } }, Ring = 0.055, Tick = 0.10, Room = 0.16, Level = 0.36 } },
        // A wooden bar
        { "Wood", new Body { Tones = new[] { new[] { 1, 1, 1.0 }, new[] { 3.93, 0.26, 0.32 }, new[] { 9.2, 0.07, 0.12 } }, Ring = 0.042, Tick = 0.22, Room = 0.12, Level = 0.36 } },
        // A small glass
        { "Glass", new Body { Tones = new[] { new[] { 1, 1, 1.0 }, new[] { 2.01, 0.22, 0.7 }, new[] { 2.76, 0.20, 0.45 }, new[] { 5.4, 0.06, 0.2 } }, Ring = 0.12, Tick = 0.03, Room = 0.30, Level = 0.20 } },
        // A finger on a drum: it begins high and falls. The octave above is for small speakers.
        { "Deep", new Body { Tones = new[] { new[] { 1, 1, 1.0 }, new[] { 2, 0.34, 0.6 }, new[] { 3, 0.10, 0.4 } }, Ring = 0.065, Tick = 0.12, Room = 0.10, Drop = 0.9, Level = 0.46 } },
        // An old game, with its sharpest edges taken off
        { "Arcade", new Body { Tones = new[] { new[] { 1, 1, 1.0 }, new[] { 3, 0.28, 0.9 }, new[] { 5, 0.12, 0.8 }, new[] { 7, 0.05, 0.7 } }, Ring = 0.045, Tick = 0, Room = 0, Level = 0.20 } }
    };
    static readonly Dictionary<string, double> home = new Dictionary<string, double> { { "Soft", 392.0 }, { "Wood", 440.0 }, { "Glass", 880.0 }, { "Deep", 130.8 }, { "Arcade", 440.0 } };

    // Each note: steps of the scale above the set's own tone, when it begins, how long it rings and how loud it is.
    static double[][] Notes(string name, int variant)
    {
        switch (name)
        {
            case "move": return new[] { new[] { variant == 1 ? 0.35 : variant == 2 ? -0.35 : 0, 0, 0.7, 0.6 } };   // never twice quite the same
            case "up": return new[] { new[] { 2.0, 0, 0.7, 0.6 } };
            case "down": return new[] { new[] { -2.0, 0, 0.7, 0.6 } };
            case "back": return new[] { new[] { 2.0, 0, 0.9, 0.7 }, new[] { -5.0, 0.065, 1.4, 0.8 } };
            case "bell": return Enumerable.Range(0, 3).SelectMany(i => new[] { new[] { 0, i * 0.62, 2.4, 0.7 }, new[] { 4, i * 0.62 + 0.11, 2.4, 0.7 }, new[] { 7, i * 0.62 + 0.22, 3.2, 0.7 } }).ToArray();
            default: return new[] { new[] { 0, 0, 1.0, 0.75 }, new[] { 7.0, 0.07, 1.9, 0.9 } };
        }
    }

    // A recording, played a little faster or slower for a higher or lower tone.
    static double[] Recorded(string set, string name, int variant)
    {
        bool step = name == "up" || name == "down";
        byte[] file;
        using (Stream s = typeof(Sounds).Assembly.GetManifestResourceStream(set.ToLowerInvariant() + "-" + (step ? "move" : name) + ".wav"))
        using (var all = new MemoryStream()) { s.CopyTo(all); file = all.ToArray(); }
        const int head = 44;
        int length = (file.Length - head) / 2;
        double speed = name == "bell" ? 1 : Math.Pow(2, Notes(name, variant)[0][0] * (name == "back" || name == "open" ? 0 : 1) / 12);
        var sound = new double[(int)(length / speed) * 2];
        for (int i = 0; i < sound.Length / 2; i++)
        {
            double at = i * speed;
            int n = (int)at;
            double one = n < length ? BitConverter.ToInt16(file, head + n * 2) : 0, two = n + 1 < length ? BitConverter.ToInt16(file, head + n * 2 + 2) : 0;
            sound[i * 2] = sound[i * 2 + 1] = (one + (two - one) * (at - n)) / 32768;
        }
        return sound;
    }

    // Left and right in turn, from -1 to 1.
    public static double[] Make(string set, string name, int variant)
    {
        if (!bodies.ContainsKey(set)) return Recorded(set, name, variant);
        Body body = bodies[set];
        double[][] notes = Notes(name, variant);
        double ring = name == "bell" ? body.Ring * 1.4 : body.Ring;
        int count = (int)(Rate * (notes.Max(n => n[1] + ring * n[2] * 6) + 0.08));
        var dry = new double[count];
        var chance = new Random(7 + variant);
        foreach (double[] n in notes)
        {
            double f = home[set] * Math.Pow(2, n[0] / 12), low = 0;
            int begin = (int)(n[1] * Rate);
            foreach (double[] tone in body.Tones)
            {
                double phase = 0, high = f * tone[0], lasts = ring * n[2] * tone[2];
                if (high > 14000) continue;
                for (int i = begin; i < count; i++)
                {
                    double at = (i - begin) / (double)Rate, level = Math.Exp(-at / lasts);
                    if (level < 0.0005) break;
                    phase += 2 * Math.PI * high * (1 + body.Drop * Math.Exp(-at / 0.012)) / Rate;
                    dry[i] += Math.Sin(phase) * tone[1] * n[3] * level * Math.Min(1, at / 0.0025);
                }
            }
            // The touch itself: a breath of noise, a few thousandths of a second long, without its highest part.
            for (int i = begin; i < Math.Min(count, begin + Rate / 60); i++)
            {
                double at = (i - begin) / (double)Rate;
                low += (chance.NextDouble() * 2 - 1 - low) * 0.22;
                dry[i] += low * body.Tick * n[3] * Math.Exp(-at / 0.0028) * Math.Min(1, at / 0.0006);
            }
        }
        // A small room: the walls answer a little later on each side.
        double[][] walls = { new[] { 0.0171, 0.0293, 0.0437 }, new[] { 0.0213, 0.0341, 0.0509 } };
        var sound = new double[count * 2];
        int end = Rate / 100;
        for (int side = 0; side < 2; side++)
            for (int i = 0; i < count; i++)
            {
                double v = dry[i], share = body.Room;
                foreach (double wall in walls[side]) { int from = i - (int)(wall * Rate); if (from > 0) v += (dry[from] + dry[from - 1]) / 2 * share; share *= 0.6; }
                sound[i * 2 + side] = v * body.Level * Math.Min(1, (count - 1 - i) / (double)end);
            }
        return sound;
    }
}

// Plays short sounds over each other, so that a new one never cuts off the one before. The connection to the speakers is
// closed when nothing has sounded for a while.
static class Speaker
{
    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    struct Format { public short tag, channels; public int rate, bytes; public short align, bits, extra; }
    [StructLayout(LayoutKind.Sequential)]
    struct Header { public IntPtr data; public int length, recorded; public IntPtr user; public int flags, loops; public IntPtr next, reserved; }
    [DllImport("winmm.dll")] static extern int waveOutOpen(out IntPtr h, int device, ref Format format, IntPtr callback, IntPtr instance, int flags);
    [DllImport("winmm.dll")] static extern int waveOutPrepareHeader(IntPtr h, IntPtr header, int size);
    [DllImport("winmm.dll")] static extern int waveOutUnprepareHeader(IntPtr h, IntPtr header, int size);
    [DllImport("winmm.dll")] static extern int waveOutWrite(IntPtr h, IntPtr header, int size);
    [DllImport("winmm.dll")] static extern int waveOutReset(IntPtr h);
    [DllImport("winmm.dll")] static extern int waveOutClose(IntPtr h);

    class Voice { public IntPtr Device, Header; public DateTime Free; }
    const int Most = 5;
    static readonly int size = Marshal.SizeOf(typeof(Header));
    static readonly List<Voice> voices = new List<Voice>();
    static Timer quiet;

    public static void Play(byte[] data)
    {
        lock (voices)
        {
            DateTime now = DateTime.UtcNow;
            Voice v = voices.FirstOrDefault(x => x.Free <= now);
            if (v == null && voices.Count >= Most) v = voices.OrderBy(x => x.Free).First();   // the one that has nearly died away
            if (v == null)
            {
                var format = new Format { tag = 1, channels = 2, rate = Sounds.Rate, bytes = Sounds.Rate * 4, align = 4, bits = 16 };
                IntPtr device;
                if (waveOutOpen(out device, -1, ref format, IntPtr.Zero, IntPtr.Zero, 0) != 0) return;
                voices.Add(v = new Voice { Device = device });
            }
            Clear(v);
            // The sound lies right behind its header.
            v.Header = Marshal.AllocHGlobal(size + data.Length);
            IntPtr body = IntPtr.Add(v.Header, size);
            Marshal.Copy(data, 0, body, data.Length);
            Marshal.StructureToPtr(new Header { data = body, length = data.Length }, v.Header, false);
            bool went = waveOutPrepareHeader(v.Device, v.Header, size) == 0 && waveOutWrite(v.Device, v.Header, size) == 0;
            v.Free = now.AddSeconds(data.Length / (Sounds.Rate * 4.0) + 0.25);
            if (!went) { Close(v); voices.Remove(v); }   // the speakers were taken away: the next sound finds the new ones
            if (quiet == null) quiet = new Timer(delegate { Rest(); });
            quiet.Change(8000, Timeout.Infinite);
        }
    }

    static void Clear(Voice v)
    {
        if (v.Header == IntPtr.Zero) return;
        waveOutReset(v.Device);
        waveOutUnprepareHeader(v.Device, v.Header, size);
        Marshal.FreeHGlobal(v.Header);
        v.Header = IntPtr.Zero;
    }
    static void Close(Voice v) { Clear(v); waveOutClose(v.Device); }
    static void Rest() { lock (voices) { foreach (Voice v in voices) Close(v); voices.Clear(); } }
}
