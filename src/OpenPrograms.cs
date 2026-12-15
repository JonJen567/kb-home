// KB.Home: the windows that are open, as a widget. It is also how a controller switches between programs.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

class OpenWidget : Widget
{
    const double Tall = 52;
    readonly StackPanel list = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
    readonly List<TextBlock> titles = new List<TextBlock>();
    string shown;

    public override int Every { get { return 2; } }
    protected override double Padding { get { return 18; } }
    protected override UIElement Build() { return list; }

    public override void Tick()
    {
        List<BarWindow.Running> all = Ui.Still   // a test picture must not show what one PC has open
            ? new[] { "Browser", "Music player", "A letter \u00b7 Writing", "Photos", "Voice chat", "Sums" }.Select(t => new BarWindow.Running { Title = t }).ToList()
            : Home.Bar.Programs();
        int room = Math.Max(1, (int)(High / Tall)), over = Math.Max(0, all.Count - room);
        if (over > 0) { over++; all = all.Take(room - 1).ToList(); }   // the last line tells how many more
        string now = over + "|" + string.Join("|", all.Select(w => w.Window.ToInt64() + (w.Icon == null ? "" : "i")));
        if (now != shown) { shown = now; Make(all, over); }
        // A player or a browser changes its title all the time. That must not take a button away from under the mouse.
        for (int i = 0; i < all.Count; i++) if (titles[i].Text != all[i].Title) titles[i].Text = all[i].Title;
    }

    void Make(List<BarWindow.Running> all, int over)
    {
        list.Children.Clear(); titles.Clear();
        if (all.Count == 0 && over == 0) list.Children.Add(Ui.Text("No program is open", 17, Ui.Soft));
        foreach (BarWindow.Running one in all)
        {
            IntPtr window = one.Window; string name = one.Title;
            TextBlock title = Ui.Text(name, 17, Ui.Fore);
            title.VerticalAlignment = VerticalAlignment.Center; title.Width = Math.Max(40, Wide - 44 - 28 - 14 - 24);
            UIElement icon = one.Icon == null ? (UIElement)new TextBlock { Text = "\uE7C4", FontFamily = Ui.Icons, FontSize = 20, Width = 28, TextAlignment = TextAlignment.Center, Foreground = Ui.Soft, VerticalAlignment = VerticalAlignment.Center } : new Image { Source = one.Icon, Width = 28, Height = 28 };
            title.Margin = new Thickness(14, 0, 0, 0);
            var face = new Border { Background = Brushes.Transparent, Padding = new Thickness(12, 0, 12, 0), Height = 44, BorderThickness = new Thickness(0), Child = Row(icon, title) };
            Border close = Button("\uE711", "Close " + name, 34, delegate { if (!BarWindow.AskToClose(window)) Home.Say(titles[all.IndexOf(one)].Text + " runs as administrator, so it has to be closed in its own window"); });
            close.Margin = new Thickness(10, 0, 0, 0);
            StackPanel row = Row(HomeWindow.Click(Ui.Round(face, 14), "Go to " + name, delegate { Home.Bar.Bring(window); }), close);
            row.Height = Tall;
            list.Children.Add(row); titles.Add(title);
        }
        if (over > 0)
        {
            TextBlock more = Ui.Text("and " + over + " more", 15, Ui.Soft);
            more.Margin = new Thickness(12, 12, 0, 0); more.Height = Tall - 12;
            list.Children.Add(more);
        }
    }
    public override void Recolour() { shown = null; if (list.IsLoaded || Ui.Still) Tick(); }
}
