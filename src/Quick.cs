using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Windows.Devices.Enumeration;
using Windows.Devices.Radios;
using Windows.Media.Devices;

// Wi-Fi and Bluetooth. Asked for only while something shows them.
static class Radios
{
    // What this PC has. An empty list when Windows does not let programs switch them.
    public static async Task<List<Radio>> Find()
    {
        if (await Music.Wait(Radio.RequestAccessAsync(), Music.Asking) != RadioAccessStatus.Allowed) return new List<Radio>();
        return (await Music.Wait(Radio.GetRadiosAsync())).Where(r => r.Kind == RadioKind.WiFi || r.Kind == RadioKind.Bluetooth).ToList();
    }
    public static async Task<bool> Set(Radio radio, bool on) { return await Music.Wait(radio.SetStateAsync(on ? RadioState.On : RadioState.Off)) == RadioAccessStatus.Allowed; }
}

// The speakers, headsets and screens that sound can come out of.
static class Speakers
{
    public class One { public string Id, Name; public bool Used; }

    public static string Current() { return MediaDevice.GetDefaultAudioRenderId(AudioDeviceRole.Default); }
    public static async Task<List<One>> Find()
    {
        string used = Current();
        return (await Music.Wait(DeviceInformation.FindAllAsync(DeviceClass.AudioRender))).Where(d => d.IsEnabled).Select(d => new One { Id = d.Id, Name = d.Name, Used = d.Id == used }).ToList();
    }
    public static One After(List<One> all) { return all.Count == 0 ? null : all[(all.FindIndex(o => o.Used) + 1) % all.Count]; }

    // Sound and calls both come out of it from now on. Windows has no official way to do this from a program. This is the one
    // every program for it uses, and it has been the same since Windows 7. False when it is gone one day.
    public static bool Use(One one)
    {
        object policy = null;
        try
        {
            policy = new Policy();
            string id = Inner(one.Id);
            for (int role = 0; role < 3; role++) if (((IPolicy)policy).SetDefaultEndpoint(id, role) != 0) return false;
            return true;
        }
        catch (Exception) { return false; }
        finally { if (policy != null) Marshal.ReleaseComObject(policy); }
    }

    // \\?\SWD#MMDEVAPI#{0.0.0.00000000}.{...}#{...}: the part in the middle is what the sound system calls it.
    public static string Inner(string id) { string[] parts = id.Split('#'); return parts.Length > 2 ? parts[2] : id; }

    [ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")] class Policy { }

    [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPolicy
    {
        void GetMixFormat(); void GetDeviceFormat(); void ResetDeviceFormat(); void SetDeviceFormat(); void GetProcessingPeriod(); void SetProcessingPeriod();
        void GetShareMode(); void SetShareMode(); void GetPropertyValue(); void SetPropertyValue();
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
    }
}

// Quick settings: what is switched now and then, the volume, and where the sound comes out.
class SwitchesWidget : Widget
{
    class Tile { public Border Box; public TextBlock Sign, Name, State; }

    // What Windows lets nobody else switch: these open its own page.
    static readonly string[][] pages =
    {
        new[] { "Flight mode", "\uE709", "ms-settings:network-airplanemode" },
        new[] { "Night light", "\uE708", "ms-settings:nightlight" },
        new[] { "Do not disturb", "\uE7ED", "ms-settings:notifications" },
        new[] { "Accessibility", "\uE776", "ms-settings:easeofaccess" }
    };
    const double Between = 12, Low = 92;   // Low: how high a tile is at least
    static readonly HashSet<RadioKind> away = new HashSet<RadioKind>();   // what this PC turned out not to have

    readonly Dictionary<RadioKind, Tile> switches = new Dictionary<RadioKind, Tile>();
    readonly List<Tile> links = new List<Tile>();   // to Windows' own pages
    readonly System.Windows.Controls.Primitives.UniformGrid tiles = new System.Windows.Controls.Primitives.UniformGrid();   // always the same number in a row, however the screen rounds
    readonly TextBlock speaker = Ui.Text("", 16, null);
    List<Radio> radios = new List<Radio>();
    List<Speakers.One> speakers = new List<Speakers.One>();
    Border mute;
    Level volume;
    double high;   // of a tile
    bool left, looking;

    public override int Every { get { return 2; } }
    protected override double Padding { get { return 22; } }

    // How many tiles stand in a row. Never more than there are, so that the last one stands above the last button under them:
    // a controller cannot come past the slider, only down from above.
    public static int InRow(double wide, int tiles) { return Math.Max(1, Math.Min(tiles, (int)((wide + Between) / (150 + Between)))); }

    protected override UIElement Build()
    {
        int across = InRow(Wide, int.MaxValue);
        bool loud = High > 2 * Low;   // room for the volume under the tiles
        double room = High - (loud ? 60 : 0) + Between;
        int down = Math.Max(1, Math.Min((int)(room / (Low + Between)), (pages.Length + 1 + across) / across));
        high = Math.Min(116, Math.Floor(room / down - Between) - 1);   // 1: the screen rounds each of them
        tiles.Width = Wide + Between; tiles.Margin = new Thickness(0, 0, -Between, -Between);
        most = across * down;
        foreach (RadioKind one in Kinds)
        {
            RadioKind kind = one;
            switches[kind] = Make(kind == RadioKind.WiFi ? "Wi-Fi" : "Bluetooth", kind == RadioKind.WiFi ? "\uE701" : "\uE702", " ", delegate { Switch(kind); });
        }
        foreach (string[] page in pages) { string address = page[2]; Tile t = Make(page[0], page[1], " ", delegate { Open(address); }); Leaves(t); links.Add(t); }
        Fill();
        OnLeave(delegate { left = true; });
        Find();
        if (!loud) return Column(tiles);

        mute = Button("\uE767", "Sound on or off", 48, delegate { Volume.Muted = !Volume.Muted; Tick(); });
        mute.Margin = new Thickness(0, 0, 14, 0);
        double name = Math.Min(230, Wide * 0.36);
        volume = new Level(Wide - 62 - name - 14, delegate(double v) { Volume.Set((float)v); if (Volume.Muted && v > 0) Volume.Muted = false; });
        speaker.VerticalAlignment = VerticalAlignment.Center;
        var box = new DockPanel { VerticalAlignment = VerticalAlignment.Center };
        TextBlock sign = Ui.Glyph("\uE7F5", 18);
        sign.Margin = new Thickness(0, 0, 10, 0); sign.VerticalAlignment = VerticalAlignment.Center;
        box.Children.Add(sign); box.Children.Add(speaker);
        Border other = HomeWindow.Click(Ui.Round(new PressBox { Width = name, Height = 48, Padding = new Thickness(14, 0, 12, 0), Margin = new Thickness(14, 0, 0, 0), Background = Ui.Fill(26), Cursor = Cursors.Hand, Child = box }, 18), "Use the next speaker", Next);
        StackPanel sound = Row(mute, volume, other);
        sound.Margin = new Thickness(0, Between, 0, 0);
        return Column(tiles, sound);
    }

    // The switches this PC has, and then as many of Windows' own pages as there is room for.
    int most;
    void Fill()
    {
        tiles.Children.Clear();
        foreach (Tile t in Kinds.Where(k => !away.Contains(k)).Select(k => switches[k]).Concat(links).Take(most)) tiles.Children.Add(t.Box);
        tiles.Columns = InRow(Wide, tiles.Children.Count);
    }

    Tile Make(string name, string glyph, string state, Action run)
    {
        var t = new Tile { Sign = Ui.Glyph(glyph, 20), Name = Ui.Bold(name, 16), State = Ui.Text(state, 15, null) };
        t.Sign.HorizontalAlignment = HorizontalAlignment.Left; t.Sign.Margin = new Thickness(0, 0, 0, 8);
        t.State.Opacity = 0.75;
        t.Box = Ui.Round(new PressBox { Height = high, Margin = new Thickness(0, 0, Between, Between), Padding = new Thickness(16, 0, 10, 0), Background = Ui.Fill(26), Cursor = Cursors.Hand, Child = Column(t.Sign, t.Name, t.State) }, 20);
        HomeWindow.Click(t.Box, name, run);
        return t;
    }

    // These are no switches: a small arrow in the corner, no fill, and no state, as Windows does not tell it. The empty line keeps the names
    // in a row with those of the switches.
    static void Leaves(Tile t)
    {
        UIElement inside = t.Box.Child; t.Box.Child = null;
        TextBlock arrow = Ui.Glyph("\uE8A7", 13);
        arrow.HorizontalAlignment = HorizontalAlignment.Right; arrow.VerticalAlignment = VerticalAlignment.Top; arrow.Margin = new Thickness(0, 14, 4, 0); arrow.Opacity = 0.65;
        var both = new Grid(); both.Children.Add(inside); both.Children.Add(arrow);
        t.Box.Child = both; t.Box.Background = System.Windows.Media.Brushes.Transparent; t.Box.BorderThickness = new Thickness(1); t.Box.BorderBrush = Ui.Fill(40);
        t.Box.ToolTip = "Opens in Windows";
        System.Windows.Automation.AutomationProperties.SetName(t.Box, t.Name.Text + ", opens in Windows");
    }

    static void Light(Tile t, string state, bool on)
    {
        t.State.Text = state;
        t.Box.Background = on ? (System.Windows.Media.Brush)Ui.Accent : Ui.Fill(26);
        t.Sign.Foreground = t.Name.Foreground = t.State.Foreground = on ? Ui.OnAccent : Ui.Fore;
        System.Windows.Automation.AutomationProperties.SetName(t.Box, t.Name.Text + ", " + state);
    }

    void Open(string address) { try { Ui.Start(address); } catch (Exception) { Home.Say("Windows could not open its settings."); } }

    static readonly RadioKind[] Kinds = { RadioKind.WiFi, RadioKind.Bluetooth };
    DateTime next = DateTime.MaxValue;   // when Windows is asked again

    async void Find()
    {
        next = DateTime.MaxValue;
        if (Ui.Still)   // a test picture must not show what one PC has
        {
            foreach (var one in switches) Light(one.Value, one.Key == RadioKind.WiFi ? "On" : "Off", one.Key == RadioKind.WiFi);
            speaker.Text = "Speakers";
            return;
        }
        bool asked = false;
        try { radios = await Radios.Find(); asked = true; speakers = await Speakers.Find(); }
        catch (Exception) { }   // the service behind it is not running
        if (!left) Answer(asked, radios.Select(r => r.Kind));
    }

    // Only an answer takes a switch away. The service behind it may still be starting, as when the PC was just turned on, and a radio
    // can come back, as after flight mode or with a new driver: so while one is missing it is looked for again.
    void Answer(bool asked, IEnumerable<RadioKind> found)
    {
        if (asked)
        {
            away.Clear(); away.UnionWith(Kinds.Except(found));
            if (Kinds.Any(k => tiles.Children.Contains(switches[k].Box) == away.Contains(k))) Fill();
        }
        else foreach (Tile t in switches.Values) Light(t, "No answer", false);
        next = asked && away.Count == 0 ? DateTime.MaxValue : DateTime.UtcNow.AddMinutes(asked ? 5 : 1);
        Tick();
    }

    public override void Tick()
    {
        if (DateTime.UtcNow > next) Find();
        foreach (Radio r in radios) if (switches.ContainsKey(r.Kind)) Light(switches[r.Kind], r.State == RadioState.On ? "On" : "Off", r.State == RadioState.On);
        Speakers.One now = speakers.FirstOrDefault(o => o.Used);
        if (now != null && !Ui.Still && !looking && Speakers.Current() != now.Id) Again();
        if (now != null) { speaker.Text = now.Name; speaker.ToolTip = now.Name; }
        if (volume == null) return;
        bool silent = !Ui.Still && Volume.Muted;
        ((TextBlock)mute.Child).Text = silent ? "\uE74F" : "\uE767";
        Lit(mute, silent);
        if (!volume.Dragging) volume.Value = Ui.Still ? 0.6 : Volume.Get();
    }

    // Sound comes out of another one than last time: a headset was put on, or it was changed in Windows.
    async void Again()
    {
        looking = true;
        try { speakers = await Speakers.Find(); } catch (Exception) { }
        looking = false;
        if (!left) Tick();
    }

    static string Page(RadioKind kind) { return kind == RadioKind.WiFi ? "ms-settings:network-wifi" : "ms-settings:bluetooth"; }
    async void Switch(RadioKind kind)
    {
        var all = radios.Where(r => r.Kind == kind).ToList();
        if (all.Count == 0) { Open(Page(kind)); return; }
        bool on = all[0].State != RadioState.On, done = true;
        try { foreach (Radio r in all) done &= await Radios.Set(r, on); } catch (Exception) { done = false; }
        if (left) return;
        if (!done) Open(Page(kind));
        Tick();
    }

    async void Next()
    {
        try { speakers = await Speakers.Find(); } catch (Exception) { }
        if (left) return;
        Speakers.One next = speakers.Count > 1 ? Speakers.After(speakers) : null;
        if (next == null || !Speakers.Use(next)) { Open("ms-settings:sound"); return; }
        foreach (Speakers.One o in speakers) o.Used = o == next;
        Tick();
    }

    public override void Recolour() { if (volume != null) volume.Colour(); }
}
