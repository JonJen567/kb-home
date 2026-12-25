using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Windows.ApplicationModel;
using Windows.Foundation;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;
using Path = System.IO.Path;

class Notice
{
    public uint Id;
    public string App = "", AppId = "", Title = "", Text = "";
    public DateTime Time;
}

// The newest notifications from Windows' own list: Discord and all other apps that are allowed to notify.
// They are only read and shown, never stored.
class Notices
{
    const int Most = 30;
    readonly string marker;
    readonly Dictionary<uint, Notice> known = new Dictionary<uint, Notice>();
    public List<Notice> Items = new List<Notice>();
    public event Action Changed = delegate { };
    public bool Blocked;   // switched off in Windows' privacy settings
    bool busy;
    string shown;

    public Notices(string folder) { marker = Path.Combine(folder, "notifications-off"); }

    public bool Enabled
    {
        get { return !File.Exists(marker); }
        set
        {
            if (value) File.Delete(marker); else File.WriteAllText(marker, "");
            Refresh();
        }
    }

    public async void Refresh()
    {
        if (busy) return;
        busy = true;
        try { Show(Enabled ? await Read() : new List<Notice>()); }
        catch (Exception) { }   // Windows' notification service is restarting: the next round gets them
        busy = false;
    }

    void Show(List<Notice> now)
    {
        string state = Enabled + " " + Blocked;   // an empty list says why it is empty
        if (state == shown && now.Select(n => n.Id).SequenceEqual(Items.Select(n => n.Id))) return;
        Items = now; shown = state;
        Changed();
    }

    async Task<List<Notice>> Read()
    {
        UserNotificationListener listener = UserNotificationListener.Current;
        UserNotificationListenerAccessStatus access = listener.GetAccessStatus();
        if (access == UserNotificationListenerAccessStatus.Unspecified) access = await Music.Wait(listener.RequestAccessAsync(), Music.Asking);
        Blocked = access != UserNotificationListenerAccessStatus.Allowed;
        if (Blocked) return new List<Notice>();
        var all = await Music.Wait(listener.GetNotificationsAsync(NotificationKinds.Toast));
        foreach (uint old in known.Keys.Except(all.Select(n => n.Id)).ToList()) known.Remove(old);
        var list = new List<Notice>();
        foreach (UserNotification n in all.Where(n => (DateTimeOffset.Now - n.CreationTime).TotalHours < 24).OrderByDescending(n => n.CreationTime))
        {
            Notice notice;
            if (!known.TryGetValue(n.Id, out notice)) known[n.Id] = notice = Make(n);
            if (notice.Title != "" && list.Count < Most) list.Add(notice);   // the rest is known too, for when all from one program are removed
        }
        return list;
    }

    static Notice Make(UserNotification n)
    {
        var notice = new Notice { Id = n.Id, Time = n.CreationTime.LocalDateTime };
        try { AppInfo app = n.AppInfo; notice.AppId = app.AppUserModelId; notice.App = app.DisplayInfo.DisplayName; }
        catch (Exception) { }   // the app was removed
        NotificationBinding content = n.Notification.Visual.GetBinding(KnownNotificationBindings.ToastGeneric);
        if (content == null) return notice;
        var lines = content.GetTextElements().Select(t => t.Text.Trim()).Where(t => t != "").ToList();
        notice.Title = lines.FirstOrDefault() ?? notice.App;
        notice.Text = string.Join("  ", lines.Skip(1)).Replace("\r", "").Replace("\n", " ");
        return notice;
    }

    // These also take them out of Windows' notification centre.
    public void Clear()
    {
        try { UserNotificationListener.Current.ClearNotifications(); } catch (Exception) { }   // blocked in Windows
        Items = new List<Notice>();
        Changed();
    }
    public void Remove(Notice notice) { Remove(n => n == notice); }
    // All from the same program.
    public void RemoveLike(Notice notice) { Remove(n => Same(n, notice)); }
    public static bool Same(Notice a, Notice b) { return a.AppId == b.AppId && a.App == b.App; }
    void Remove(Predicate<Notice> which)
    {
        // Also the ones there was no room for in the list.
        foreach (uint id in known.Values.Concat(Items).Where(n => which(n)).Select(n => n.Id).Distinct().ToList())
            try { UserNotificationListener.Current.RemoveNotification(id); } catch (Exception) { }   // already gone
        Items = Items.Where(n => !which(n)).ToList();
        Changed();
        Refresh();
    }
}

// The notifications on the second screen. A click opens the app, the cross removes the notification.
class NoticeList : StackPanel
{
    static readonly Dictionary<string, ImageSource> icons = new Dictionary<string, ImageSource>();
    readonly Notices notices;
    readonly int most;
    readonly bool words;

    // With words it says so when there is nothing to show.
    public NoticeList(Notices source, int room, bool say)
    {
        notices = source; most = Math.Max(1, room); words = say;
        notices.Changed += Fill;
        Fill();
    }

    void Fill()
    {
        Children.Clear();
        foreach (Notice n in notices.Items.Take(most)) Children.Add(Row(n));
        if (!words || Children.Count > 0) return;
        var none = new TextBlock { Text = notices.Blocked ? "Windows does not let KB.Home read notifications. Press here to change that." : notices.Enabled ? "No new notifications" : "Notifications are turned off in the menu, under Widgets.", FontSize = 19, Foreground = Ui.Soft, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Margin = new Thickness(20, 40, 20, 0) };
        if (notices.Blocked) { none.Cursor = Cursors.Hand; none.MouseLeftButtonUp += delegate { Ui.Start("ms-settings:privacy-notifications"); }; }
        Children.Add(none);
    }
    public void Stop() { notices.Changed -= Fill; }

    static ImageSource IconOf(string app)
    {
        ImageSource icon;
        if (app == "") return null;
        if (icons.TryGetValue(app, out icon)) return icon;
        var entry = new AppEntry { IconFile = "shell:AppsFolder\\" + app };
        try { entry.LoadIcon(); } catch (Exception) { }   // the row then shows a bell
        return icons[app] = entry.Icon;
    }

    Border Row(Notice n)
    {
        ImageSource icon = IconOf(n.AppId);
        FrameworkElement face;
        if (icon != null) face = new Image { Source = icon, Width = 34, Height = 34 };
        else face = new TextBlock { Text = "\uEA8F", FontFamily = Ui.Icons, FontSize = 26, Width = 34, VerticalAlignment = VerticalAlignment.Center };
        RenderOptions.SetBitmapScalingMode(face, BitmapScalingMode.HighQuality);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(18, 0, 18, 0) };
        words.Children.Add(new TextBlock { Text = n.Title, FontSize = 18, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        if (n.Text != "") words.Children.Add(new TextBlock { Text = n.Text, FontSize = 16, Opacity = 0.75, TextTrimming = TextTrimming.CharacterEllipsis });
        var time = new TextBlock { Text = Look.Time(n.Time), FontSize = 16, Opacity = 0.65, VerticalAlignment = VerticalAlignment.Center };
        var cross = new Border { Width = 44, Height = 44, Background = Brushes.Transparent, Margin = new Thickness(8, 0, 0, 0), Child = new TextBlock { Text = "\uE711", FontFamily = Ui.Icons, FontSize = 14, Opacity = 0.65, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
        bool more = n.App != "" && notices.Items.Count(i => Notices.Same(i, n)) > 1;
        cross.ToolTip = more ? "Remove. Right click: all from " + n.App : "Remove";
        if (more) cross.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; notices.RemoveLike(n); };
        System.Windows.Automation.AutomationProperties.SetName(cross, "Remove notification from " + n.App);
        cross.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; notices.Remove(n); };

        var line = new DockPanel();
        DockPanel.SetDock(face, Dock.Left); DockPanel.SetDock(cross, Dock.Right); DockPanel.SetDock(time, Dock.Right);
        line.Children.Add(face); line.Children.Add(cross); line.Children.Add(time); line.Children.Add(words);
        var row = new PressBox { Height = 66, Margin = new Thickness(0, 0, 0, 9), Padding = new Thickness(20, 0, 10, 0), Background = Ui.Card, BorderBrush = Ui.Edge, BorderThickness = new Thickness(1), Cursor = Cursors.Hand, Child = line };
        Ui.Round(row, 22);
        System.Windows.Documents.TextElement.SetForeground(row, Ui.Fore);
        HomeWindow.Click(row, "Open " + n.App, delegate
        {
            if (n.AppId == "") return;
            try { new AppEntry { Target = "shell:AppsFolder\\" + n.AppId }.Launch(); notices.Remove(n); } catch (Exception) { }   // the app was removed
        });
        row.ToolTip = new ToolTip { Content = new TextBlock { Text = n.App + "\n" + n.Title + (n.Text == "" ? "" : "\n" + n.Text), TextWrapping = TextWrapping.Wrap, MaxWidth = 600, FontSize = 15 } };
        return row;
    }
}
