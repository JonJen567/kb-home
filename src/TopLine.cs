using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

// A thin line along the top of the main screen: the menu and the program in front to the left, the time and what belongs
// to it to the right. It goes away when something fills the screen.
class TopLine : Window
{
    public const double High = 32;
    readonly HomeWindow home;
    readonly KeptSpace space = new KeptSpace();
    readonly TextBlock program = new TextBlock { FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) }, time = new TextBlock { FontSize = 14, VerticalAlignment = VerticalAlignment.Center };
    readonly Dictionary<string, string> names = new Dictionary<string, string>();
    readonly Grid all = new Grid { Height = High };
    IntPtr front;

    public TopLine(HomeWindow owner, BarWindow bar)
    {
        home = owner;
        Title = "KB.Home line";
        BarWindow.Flat(this);
        var left = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left };
        var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        left.Children.Add(Part(Sign(""), "Menu", home.OpenMenu));
        left.Children.Add(program);
        right.Children.Add(Part(Sign(""), "Search and all apps", delegate { home.AppMenu.Toggle(); }));
        right.Children.Add(Part(Sign(""), "Windows taskbar, for hidden icons", bar.Peek));
        right.Children.Add(Part(Sign(""), "Network, sound and Bluetooth", delegate { BarWindow.Keys(0x41); }));   // Windows+A
        right.Children.Add(Part(time, "Notifications and calendar", delegate { BarWindow.Keys(0x4E); }));   // Windows+N
        all.Children.Add(left); all.Children.Add(right);
        Content = new Border { Background = Ui.Bar, BorderBrush = Ui.Fill(26), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(10, 0, 10, 0), Child = all };
        Write();
    }

    static TextBlock Sign(string glyph) { return Ui.Glyph(glyph, 14); }

    static Border Part(UIElement inside, string name, Action run)
    {
        var b = new Border { Height = 26, MinWidth = 34, Padding = new Thickness(9, 0, 9, 0), Margin = new Thickness(1, 0, 1, 0), CornerRadius = new CornerRadius(7), Background = Ui.Fill(1), Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center, Child = inside };
        b.ToolTip = BarWindow.Tip(name, true);
        System.Windows.Automation.AutomationProperties.SetName(b, name);
        b.MouseEnter += delegate { b.Background = Ui.Fill(34); };
        b.MouseLeave += delegate { b.Background = Ui.Fill(1); };
        b.MouseLeftButtonUp += delegate { run(); };
        return b;
    }

    // Scale: how many points of the screen one unit is.
    public void Place(double scale)
    {
        Left = 0; Top = 0; Width = SystemParameters.PrimaryScreenWidth; Height = Math.Round(High * Look.Size);
        ((FrameworkElement)Content).LayoutTransform = Look.Size == 1 ? Transform.Identity : new ScaleTransform(Look.Size, Look.Size);
        space.Take(new WindowInteropHelper(this).EnsureHandle(), true, 0, (int)Math.Round(Height * scale));
    }

    public void Show(bool wanted, IntPtr window)
    {
        if (wanted && !IsVisible) Show(); else if (!wanted && IsVisible) Hide();
        if (!IsVisible) return;
        Write();
        if (window == front) return;
        front = window;
        program.Text = NameOf(BarWindow.ProgramBehind(window));
    }
    void Write() { string now = Look.ShortDate(DateTime.Now) + "   " + Look.Time(DateTime.Now); if (time.Text != now) time.Text = now; }

    // What a program calls itself, such as "Google Chrome".
    string NameOf(string file)
    {
        string name;
        if (string.IsNullOrEmpty(file) || file == System.Reflection.Assembly.GetExecutingAssembly().Location) return "";
        if (names.TryGetValue(file, out name)) return name;
        try { name = FileVersionInfo.GetVersionInfo(file).FileDescription; } catch (Exception) { name = null; }   // no rights to read it
        if (string.IsNullOrEmpty(name) || name.Length > 40) name = System.IO.Path.GetFileNameWithoutExtension(file);
        return names[file] = name.Trim();
    }

    public void Check() { space.Check(); }
    public void Free() { space.Free(); }
    public void End() { space.Free(); Close(); }
    public void Example(string name) { program.Text = name; }   // for a test picture
}
