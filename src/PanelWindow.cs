using System;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

// A small window that opens from the bar: the notifications with a calendar, or the quick settings. What is in it is an ordinary
// board, so its widgets can be moved, taken away and added. It is made when it is opened and thrown away when it closes, so
// it costs nothing the rest of the time.
class PanelWindow : Window
{
    public const string Notices = "panel-notices", Quick = "panel-quick";
    const int Across = 4, Most = 6;
    const double Scale = 0.72, Edge = 20, Top1 = 54;   // Top1: the line with the name, and the room under it

    readonly HomeWindow home;
    readonly FrameworkElement by;   // the button it was opened with
    bool line;                      // which is in the line at the top
    readonly TextBlock nothing = Ui.Text("Nothing here. Press the pencil to add something.", 15, Ui.Soft);
    public readonly Board Board;
    bool closing;
    double middle = SystemParameters.PrimaryScreenWidth, level = SystemParameters.PrimaryScreenHeight;   // of that button, across and down. The bar makes new buttons when something is changed, and the old one is nowhere then
    public IntPtr Handle { get; private set; }

    public PanelWindow(HomeWindow owner, string surface, FrameworkElement button)
    {
        home = owner; by = button;
        bool notices = surface == Notices;
        Title = notices ? "Notifications and calendar" : "Quick settings";
        Ui.Own(this);

        var top = new DockPanel { Height = 40, Margin = new Thickness(4, 0, 0, Top1 - 40), LastChildFill = true };
        Func<string, string, Action, Border> add = delegate(string glyph, string name, Action run)
        {
            Border b = HomeWindow.Click(HomeWindow.RoundButton(new TextBlock { Text = glyph }, 40), name, run);
            b.Margin = new Thickness(6, 0, 0, 0);
            DockPanel.SetDock(b, Dock.Right); top.Children.Add(b);
            return b;
        };
        if (!notices)
        {
            add("\uE7E8", "Power", delegate { home.Menu.Open("Power"); });
            add("\uE713", "All settings of Windows", delegate { Ui.Start("ms-settings:"); });
        }
        add("\uE8A7", notices ? "The one from Windows" : "The ones from Windows", delegate { Close(); BarWindow.Keys(Key(surface)); });
        add("\uE70F", "Change what is here", delegate { Board.Editing = !Board.Editing; });
        TextBlock title = Ui.Bold(notices ? "Notifications" : "Quick settings", 20);
        if (notices)
        {
            // Nobody can bring them back, so it takes a second press.
            var calm = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
            Action settle = delegate { calm.Stop(); title.Text = "Notifications"; };
            calm.Tick += delegate { settle(); };
            Closed += delegate { calm.Stop(); };
            add("\uE74D", "Clear all notifications", delegate
            {
                if (calm.IsEnabled) { settle(); home.Notices.Clear(); }
                else if (home.Notices.Items.Count > 0) { title.Text = "Press again to clear all"; calm.Start(); }
            });
        }
        title.VerticalAlignment = VerticalAlignment.Center;
        top.Children.Add(title);

        Board = new Board(home, surface);
        nothing.Margin = new Thickness(4, 4, 4, 0); nothing.TextWrapping = TextWrapping.Wrap;
        var body = new Grid(); body.Children.Add(nothing); body.Children.Add(Board);
        var all = new DockPanel();
        DockPanel.SetDock(top, Dock.Top);
        all.Children.Add(top); all.Children.Add(body);
        Content = Ui.Round(new Border { Padding = new Thickness(Edge), BorderThickness = new Thickness(1), BorderBrush = Ui.Fill(40), Background = Ui.Panel, Child = all }, 30);

        // As many rows as the screen has room for. Only those in use show, until it is changed.
        double room = (SystemParameters.PrimaryScreenHeight - home.Bar.Clear - home.Bar.ClearTop) / Look.Size - 2 * Edge - Top1 - 2;
        Board.Take(Across, Math.Max(2, Math.Min(Most, (int)((room / Scale + Cells.Gap) / (Cells.High + Cells.Gap)))), Scale);
        Board.Edited += Place;
        Board.EditingChanged += delegate { Place(); if (!Board.Editing && !closing) Activate(); };
        var reach = new Reach((FrameworkElement)Content);
        PreviewKeyDown += delegate(object s, KeyEventArgs e)
        {
            if (Board.Editing) return;
            Key k = e.Key;
            if (k == System.Windows.Input.Key.Escape) { e.Handled = true; Close(); }
            if (e.OriginalSource is TextBox) return;
            int x = k == System.Windows.Input.Key.Right ? 1 : k == System.Windows.Input.Key.Left ? -1 : 0, y = k == System.Windows.Input.Key.Down ? 1 : k == System.Windows.Input.Key.Up ? -1 : 0;
            if (x != 0 || y != 0) { e.Handled = true; if (reach.Move(x, y)) Sounds.Play("move"); }
            else if ((k == System.Windows.Input.Key.Enter || k == System.Windows.Input.Key.Space) && !e.IsRepeat && reach.Marked) { e.Handled = true; Sounds.Play("open"); reach.Press(); }
        };
        Board.EditingChanged += reach.Clear;
        Deactivated += delegate { if (!closing && !Board.Editing) Close(); };
        Closing += delegate(object s, CancelEventArgs e) { closing = true; };
        Closed += delegate { Board.Close(); };
        Place();
    }

    // The key that, with the Windows key, opens the one from Windows.
    public static byte Key(string surface) { return (byte)(surface == Notices ? 'N' : 'A'); }

    // As high as what is in it, at the button it belongs to and beside the bar.
    void Place()
    {
        int rows = Board.Editing ? Board.Rows : Board.Used;
        nothing.Visibility = rows == 0 ? Visibility.Visible : Visibility.Collapsed;
        Board.Height = rows == 0 ? 0 : Cells.Height(rows);
        Ui.Fit(this, Math.Ceiling(Cells.Width(Across) * Scale) + 2 * Edge + 2, Math.Ceiling(Board.Height * Scale) + (rows == 0 ? 40 : 0) + Top1 + 2 * Edge + 2);
        double wide = SystemParameters.PrimaryScreenWidth, high = SystemParameters.PrimaryScreenHeight;
        PresentationSource screen = by == null ? null : PresentationSource.FromVisual(by);
        if (screen != null) line = GetWindow(by) is TopLine;
        if (screen != null) { Point at = by.PointToScreen(new Point(by.ActualWidth / 2, by.ActualHeight / 2)); middle = at.X / screen.CompositionTarget.TransformToDevice.M11; level = at.Y / screen.CompositionTarget.TransformToDevice.M22; }
        BarWindow bar = home.Bar;
        Left = Math.Max(bar.ClearLeft, Math.Min(wide - Width - bar.ClearRight, middle - Width / 2));
        Top = Math.Max(0, line || bar.Above ? bar.ClearTop : high - Height - bar.Clear);
        if (bar.Beside && !line) Top = Math.Max(bar.ClearTop, Math.Min(Top, level - Height / 2));   // the clamp to the left or right has put it beside the button
    }

    public void Open()
    {
        Board.Running = true;
        Ui.Appear(this); home.Bar.Raise(); Activate();
        Handle = new WindowInteropHelper(this).Handle;
        Native.ToFront(Handle);
        Focusable = true; Focus();
    }
}
