using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

// A short message above the other windows, for when the home screen is not in front. It never takes the keyboard and goes by itself.
static class Plate
{
    static Window window;
    static readonly TextBlock words = new TextBlock { FontSize = 17, TextWrapping = TextWrapping.Wrap, MaxWidth = 520 };
    static readonly DispatcherTimer timer = new DispatcherTimer();

    static Plate() { timer.Tick += delegate { Hide(); }; }

    // `near` is a window on the screen where it should be. The main screen is meant when it is left out.
    public static void Show(string text, int seconds, IntPtr near = default(IntPtr))
    {
        if (Ui.Still) return;
        Hide();
        words.Text = text;
        window = new Window { Title = "KB.Home", SizeToContent = SizeToContent.WidthAndHeight };
        BarWindow.Flat(window);
        Border plate = Ui.Round(new Border { Padding = new Thickness(22, 14, 22, 15), BorderThickness = new Thickness(1), BorderBrush = Ui.Fill(40), Background = Ui.Panel, Child = words }, 20);
        System.Windows.Documents.TextElement.SetForeground(plate, Ui.Fore);
        plate.MouseLeftButtonUp += delegate { Hide(); };
        window.Content = plate;
        // In the middle, a little above the bottom, where the bar does not cover it.
        plate.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        System.Drawing.Rectangle on = near == IntPtr.Zero ? System.Windows.Forms.Screen.PrimaryScreen.Bounds : System.Windows.Forms.Screen.FromHandle(near).Bounds;
        window.Left = on.Left * SecondBar.Point + (on.Width * SecondBar.Point - plate.DesiredSize.Width) / 2;
        window.Top = on.Bottom * SecondBar.Point - plate.DesiredSize.Height - 120;
        window.Show();
        timer.Interval = TimeSpan.FromSeconds(seconds); timer.Start();
    }

    public static void Hide()
    {
        timer.Stop();
        if (window == null) return;
        ((Border)window.Content).Child = null;   // the words are used again
        window.Close(); window = null;
    }
}
