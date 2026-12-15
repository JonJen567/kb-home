// KB.Home: the bar on another screen, with the programs whose window is there, and the time.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Screen = System.Windows.Forms.Screen;

// It looks the way the first bar does and is steered by that one: that looks at the mouse and the window in front for both.
class SecondBar : Window
{
    readonly BarWindow main;
    readonly StackPanel windows = new StackPanel { Orientation = Orientation.Horizontal };
    readonly TextBlock clock = BarWindow.ClockText(), date = BarWindow.DateText();
    readonly Border face = new Border { BorderBrush = Ui.Fill(40), Background = Ui.Bar };
    readonly Grid room = new Grid();
    readonly KeptSpace space = new KeptSpace();
    readonly Filler filler;
    readonly IntPtr handle;
    string shown = "", shownTitles = "";
    DateTime wanted, listed;

    public readonly System.Drawing.Rectangle Place;   // the screen it is for, in points

    public SecondBar(BarWindow first, System.Drawing.Rectangle screen)
    {
        main = first; Place = screen;
        Title = "KB.Home bar on another screen";
        BarWindow.Flat(this);
        room.Children.Add(face);
        Content = room;
        filler = new Filler(h => BarWindow.FillsScreen(h, Place), () => Place);
        face.MouseRightButtonUp += delegate(object s, System.Windows.Input.MouseButtonEventArgs e) { if (!e.Handled) main.OfferBar(face); };
        MouseWheel += delegate(object s, System.Windows.Input.MouseWheelEventArgs e) { if (Look.On("barScroll")) main.Louder(e.Delta > 0 ? 1 : -1, face); };
        windows.MouseMove += delegate { BarWindow.Grow(windows, true); };
        windows.MouseLeave += delegate { BarWindow.Grow(windows, false); };
        SizeChanged += delegate { Stand(); };
        if (!Ui.Still) handle = new WindowInteropHelper(this).EnsureHandle();
        Build();
    }

    void Build()
    {
        foreach (FrameworkElement part in new FrameworkElement[] { windows, clock, date }) Ui.Free(part);
        var time = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = BarWindow.Upright ? new Thickness(0, 8, 0, 8) : new Thickness(12, 0, 12, 0) };
        if (BarWindow.Upright) time.Width = 44;   // as wide as a tile, so that a long date is made smaller
        if (Look.On("barClock")) time.Children.Add(BarWindow.Narrow(clock));
        if (Look.On("barDate")) time.Children.Add(BarWindow.Narrow(date));
        face.Child = BarWindow.Join(null, windows, time.Children.Count > 0 ? time : null);
        BarWindow.Dress(this, room, face, new Size(Place.Width * Point, Place.Height * Point));
        face.Visibility = Visibility.Visible;   // an empty one may have hidden it, see Fill
        shown = "";
    }

    // After something about the bar was changed, or the screens were.
    public void Renew()
    {
        Build();
        if (Ui.Still) return;
        Fill(); Stand();
        double k = 1 / Point;
        if (BarWindow.Always) space.Take(handle, Place, BarWindow.Edge, 0, (int)Math.Round((BarWindow.Thick + 2 * BarWindow.Gap) * k)); else space.Free();
    }
    public void End() { space.Free(); Close(); }
    public void Away() { wanted = DateTime.MinValue; Hide(); }   // something was chosen
    public void Free() { space.Free(); }   // Explorer has restarted and forgot it. The next Renew asks again

    // How long a point of the screen is in this program.
    public static double Point { get { return SystemParameters.PrimaryScreenWidth / Screen.PrimaryScreen.Bounds.Width; } }

    void Stand() { BarWindow.Stand(this, new Rect(Place.X * Point, Place.Y * Point, Place.Width * Point, Place.Height * Point), 0); }

    // One look at what goes on. `busy` while something chosen from this bar is open.
    public void Follow(IntPtr front, System.Drawing.Point mouse, DateTime now, bool busy)
    {
        space.Check();
        bool filled = filler.Now(front), edge = BarWindow.When == "At the edge";
        if (busy || !filled && BarWindow.Over(this, handle, mouse) || edge && !filled && BarWindow.AtEdge(mouse, Place, IsVisible, (BarWindow.Thick + 24) / Point, BarWindow.Reach(Place))) wanted = now;
        bool show = (now - wanted).TotalMilliseconds < (edge ? 400 : 250) || !filled && (BarWindow.Always || !edge && main.IsVisible);
        if (show && !busy && (!IsVisible || (now - listed).TotalSeconds > 0.9)) { listed = now; Fill(); }
        if (show && !IsVisible) { Ui.Appear(this); Stand(); } else if (!show && IsVisible) Hide();
    }

    public void Fill()
    {
        BarWindow.Tell(clock, date);
        int count = main.Draw(windows, Ui.Still ? null : main.On(Place), (BarWindow.Upright ? Place.Height : Place.Width) * Point, ref shown, ref shownTitles);
        // Without a program its piece goes, and the line or the space after it. A bar over the whole width stays.
        var row = face.Child as StackPanel;
        if (row == null) return;
        for (int i = 0; i < 2 && i < row.Children.Count; i++) row.Children[i].Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
        face.Visibility = count > 0 || row.Children.Count > 1 ? Visibility.Visible : Visibility.Hidden;
    }
}
