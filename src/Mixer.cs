// KB.Home: the volume of every program that can make a sound, for the widget and for the Sound page of the menu.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

class Voice
{
    public string Id, Name;      // Id: the file's name, as a program can have several streams and processes
    public float Level;
    public bool Muted, Plays;
}

static class Mixer
{
    public static List<Voice> Read()
    {
        if (Ui.Still)   // a test picture must not show what one PC has
            return new List<Voice> { new Voice { Id = "a", Name = "Browser", Level = 0.8f }, new Voice { Id = "b", Name = "Music player", Level = 0.45f, Plays = true }, new Voice { Id = "c", Name = "Voice chat", Level = 1, Plays = true }, new Voice { Id = "d", Name = "Webinar", Level = 0.6f, Muted = true } };
        var all = new Dictionary<string, Voice>(StringComparer.OrdinalIgnoreCase);
        MediaVolume.Each(name => name != "", delegate(string name, string file, MediaVolume.ISession session, MediaVolume.IProgramVolume volume)
        {
            float level; bool muted; int state;
            if (volume.GetMasterVolume(out level) != 0 || volume.GetMute(out muted) != 0 || session.GetState(out state) != 0 || state == 2) return;   // 2: over
            Voice v;
            if (!all.TryGetValue(name, out v)) all[name] = v = new Voice { Id = name, Name = Files.NameOf(file), Level = level, Muted = muted };
            v.Level = Math.Max(v.Level, level); v.Muted &= muted; v.Plays |= state == 1;
        });
        return Sorted(all.Values);
    }
    public static List<Voice> Sorted(IEnumerable<Voice> all) { return all.OrderBy(v => v.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(v => v.Id, StringComparer.OrdinalIgnoreCase).ToList(); }

    // With too little room those that are playing come first. They stay in the order of their names, so that a row does not jump
    // away from under the mouse when a program falls silent.
    public static List<Voice> Fitting(List<Voice> all, int room) { return Sorted(all.OrderBy(v => v.Plays ? 0 : 1).Take(Math.Max(0, room))); }

    public static void Set(string id, double level)
    {
        Guid none = Guid.Empty;
        MediaVolume.Each(n => Same(n, id), delegate(string name, string file, MediaVolume.ISession session, MediaVolume.IProgramVolume volume)
        {
            volume.SetMasterVolume((float)Math.Max(0, Math.Min(1, level)), ref none);
            if (level > 0) volume.SetMute(false, ref none);
        });
    }
    public static void Mute(string id, bool on)
    {
        Guid none = Guid.Empty;
        MediaVolume.Each(n => Same(n, id), delegate(string name, string file, MediaVolume.ISession session, MediaVolume.IProgramVolume volume) { volume.SetMute(on, ref none); });
    }
    static bool Same(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
}

// A row for each program: its sound on or off, its name and its volume. The name of one that is silent now is softer.
class MixerWidget : Widget
{
    class Line { public Border Mute; public TextBlock Name, Number; public Level Level; public Voice Voice; }
    const double Tall = 50;
    readonly StackPanel list = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
    readonly List<Line> lines = new List<Line>();
    string shown;
    bool left, reading;
    int changes;   // made here. What was read before one of them is no longer true

    public override int Every { get { return 2; } }
    protected override double Padding { get { return 22; } }
    protected override UIElement Build() { OnLeave(delegate { left = true; }); return list; }

    public override async void Tick()
    {
        if (reading || lines.Any(l => l.Level.Dragging)) return;
        reading = true;
        int made = changes;
        List<Voice> all;
        try { all = Ui.Still ? Mixer.Read() : await Task.Run(() => Mixer.Read()); } finally { reading = false; }
        if (!left && made == changes && !lines.Any(l => l.Level.Dragging)) Show(Mixer.Fitting(all, (int)(High / Tall)));
    }

    void Show(List<Voice> all)
    {
        string now = string.Join("|", all.Select(v => v.Id + v.Name));
        if (now != shown)
        {
            shown = now; list.Children.Clear(); lines.Clear();
            if (all.Count == 0)
            {
                TextBlock words = Ui.Text("No program has a sound now. Those that do come up here by themselves.", 17, Ui.Soft);
                words.TextWrapping = TextWrapping.Wrap;
                list.Children.Add(words);
            }
            foreach (Voice v in all) Make(v);
        }
        for (int i = 0; i < all.Count; i++) { lines[i].Voice = all[i]; Update(lines[i]); }
    }

    void Make(Voice v)
    {
        var line = new Line { Voice = v };
        double name = Math.Min(210, Wide * 0.3), number = 60;
        line.Mute = Button("", "Sound of " + v.Name + " on or off", 38, delegate { changes++; line.Voice.Muted = !line.Voice.Muted; Mixer.Mute(line.Voice.Id, line.Voice.Muted); Update(line); });
        line.Mute.Margin = new Thickness(0);
        line.Name = Ui.Bold(v.Name, 16); line.Name.Width = name; line.Name.Margin = new Thickness(14, 0, 14, 0);
        line.Name.TextTrimming = TextTrimming.CharacterEllipsis; line.Name.VerticalAlignment = VerticalAlignment.Center;
        line.Level = new Level(Math.Max(40, Wide - 38 - 28 - name - number), delegate(double level) { changes++; line.Voice.Level = (float)level; line.Voice.Muted &= level <= 0; Mixer.Set(line.Voice.Id, level); Update(line); });
        System.Windows.Automation.AutomationProperties.SetName(line.Level, "Volume of " + v.Name);
        line.Number = Ui.Text("", 16, Ui.Soft); line.Number.Width = number; line.Number.TextAlignment = TextAlignment.Right; line.Number.VerticalAlignment = VerticalAlignment.Center;
        StackPanel row = Row(line.Mute, line.Name, line.Level, line.Number);
        row.Height = Tall;
        lines.Add(line); list.Children.Add(row);
    }

    void Update(Line line)
    {
        Voice v = line.Voice;
        ((TextBlock)line.Mute.Child).Text = v.Muted ? "" : "";
        line.Name.Foreground = v.Plays && !v.Muted ? Ui.Fore : Ui.Soft;
        if (!line.Level.Dragging) line.Level.Value = v.Level;
        line.Level.Opacity = v.Muted ? 0.45 : 1;
        line.Number.Text = v.Muted ? "Off" : Math.Round(v.Level * 100) + " %";
    }
    public override void Recolour() { foreach (Line l in lines) { l.Level.Colour(); Update(l); } }
}
