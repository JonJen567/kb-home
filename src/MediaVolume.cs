using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;

// The sliders inside Spotify and YouTube, which KB.Setup can move once they are connected on its Sound page.
static class PlayerVolume
{
    // Program to volume, 0 to 1, for those that can be moved now.
    public static Dictionary<string, float> Levels = Empty();
    static readonly JavaScriptSerializer json = new JavaScriptSerializer();
    static float wanted = -1;
    static bool sending, reading;
    public static bool Busy { get { return sending; } }

    static Dictionary<string, float> Empty() { return new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase); }

    static WebClient Client() { return new WebClient { Proxy = null, Encoding = Encoding.UTF8 }; }

    static List<string> Take(string reply)
    {
        var all = (Dictionary<string, object>)json.DeserializeObject(reply);
        var now = Empty();
        foreach (var p in (Dictionary<string, object>)all["levels"]) now[p.Key] = Convert.ToInt32(p.Value) / 100f;
        Levels = now;
        var done = new List<string>();
        object names;
        if (all.TryGetValue("done", out names)) foreach (object name in (object[])names) done.Add((string)name);
        return done;
    }

    public static async void Read(bool playing)
    {
        if (reading || sending) return;
        reading = true;
        try
        {
            using (WebClient web = Client())
            {
                string reply = await Web.Within(web, web.DownloadStringTaskAsync(Lights.App + "/api/media" + (playing ? "?playing" : "")));
                if (!sending) Take(reply);
            }
        }
        catch (Exception) { if (!sending) Levels = Empty(); }   // KB.Setup is not running, or the answer is not from it
        reading = false;
    }

    // Only the newest volume is sent while the slider moves. finished gets the programs that followed and those that did not.
    public static async void Set(float level, Action<float, List<string>, List<string>> finished)
    {
        wanted = level;
        if (sending) return;
        sending = true;
        while (wanted >= 0)
        {
            float now = wanted;
            wanted = -1;
            var asked = new List<string>(Levels.Keys);
            List<string> done;
            try
            {
                using (WebClient web = Client())
                {
                    web.Headers["Content-Type"] = "application/json";
                    web.Headers["Origin"] = Lights.App;
                    done = Take(await Web.Within(web, web.UploadStringTaskAsync(Lights.App + "/api/media", "{\"level\":" + (int)Math.Round(now * 100) + "}")));
                }
            }
            catch (Exception) { done = new List<string>(); Levels = Empty(); }
            asked.RemoveAll(delegate(string name) { return done.Contains(name); });
            finished(now, done, asked);
        }
        sending = false;
    }
}

// The volume of music players and web browsers only. Moves the slider inside the player where that is possible, and the
// program's volume in Windows otherwise. Games, calls and everything else keep theirs.
static class MediaVolume
{
    // Also in KB.Setup's games.rs, for the Music lights and the game modes.
    static readonly HashSet<string> Programs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "chrome", "msedge", "firefox", "opera", "opera_gx", "brave", "vivaldi", "zen", "arc", "librewolf", "waterfox", "floorp", "chromium", "thorium",
        "Spotify", "AppleMusic", "iTunes", "TIDAL", "Deezer", "Amazon Music", "Qobuz", "YouTube Music", "youtube-music", "foobar2000", "MusicBee", "AIMP", "winamp",
        "vlc", "wmplayer", "Microsoft.Media.Player", "Plexamp", "Cider"
    };
    public static bool IsPlayer(string program) { return Programs.Contains(program); }

    public static bool Playing;

    // The loudest program that is playing, or else the loudest that is open. -1 when there is none.
    public static float Get()
    {
        float playing = -1, open = -1;
        Each(Programs.Contains, delegate(string name, string file, ISession session, IProgramVolume volume)
        {
            int state; float level, inside;
            if (volume.GetMasterVolume(out level) != 0) return;
            if (PlayerVolume.Levels.TryGetValue(name, out inside)) level *= inside;   // what you hear is both together
            open = Math.Max(open, level);
            if (session.GetState(out state) == 0 && state == 1) playing = Math.Max(playing, level);
        });
        Playing = playing >= 0;
        return playing >= 0 ? playing : open;
    }

    public static void Set(float level)
    {
        var inside = new List<string>(PlayerVolume.Levels.Keys);
        InWindows(level, delegate(string name) { return !Has(inside, name); });
        if (inside.Count == 0) return;
        PlayerVolume.Set(level, delegate(float now, List<string> done, List<string> failed)
        {
            // Windows' own goes to full only after the slider inside has moved, so that it never gets loud in between.
            if (done.Count > 0) InWindows(1, delegate(string name) { return Has(done, name); });
            if (failed.Count > 0) InWindows(now, delegate(string name) { return Has(failed, name); });
        });
    }

    static bool Has(List<string> names, string name)
    {
        return names.Exists(delegate(string n) { return string.Equals(n, name, StringComparison.OrdinalIgnoreCase); });
    }

    static void InWindows(float level, Predicate<string> which)
    {
        Guid none = Guid.Empty;
        Each(name => Programs.Contains(name) && which(name), delegate(string name, string file, ISession session, IProgramVolume volume) { volume.SetMasterVolume(level, ref none); });
    }

    // Every sound stream of the programs that are wanted, on every speaker in use. Looked up each time, because programs and
    // speakers come and go, and let go of at once.
    public static void Each(Predicate<string> which, Action<string, string, ISession, IProgramVolume> action)
    {
        var used = new List<object>();
        try
        {
            object all = new Enumerator(); used.Add(all);
            IDevices devices; int count;
            if (((IEnumerator)all).EnumAudioEndpoints(0, 1, out devices) != 0) return;
            used.Add(devices);
            devices.GetCount(out count);
            for (int d = 0; d < count; d++)
            {
                IDevice device; object manager; ISessions sessions; int streams;
                Guid id = typeof(IManager).GUID;
                if (devices.Item(d, out device) != 0) continue;
                used.Add(device);
                if (device.Activate(ref id, 23, IntPtr.Zero, out manager) != 0) continue;
                used.Add(manager);
                if (((IManager)manager).GetSessionEnumerator(out sessions) != 0) continue;
                used.Add(sessions);
                if (sessions.GetCount(out streams) != 0) continue;
                for (int s = 0; s < streams; s++)
                {
                    ISession session; uint process;
                    if (sessions.GetSession(s, out session) != 0) continue;
                    used.Add(session);
                    if (session.GetProcessId(out process) != 0 || process == 0) continue;
                    string file = BarWindow.ProgramOf((int)process), name = Path.GetFileNameWithoutExtension(file);   // empty when it just closed, or belongs to Windows
                    if (which(name)) action(name, file, session, (IProgramVolume)session);
                }
            }
        }
        catch (COMException) { }   // a speaker was unplugged just now
        catch (InvalidCastException) { }
        finally { for (int i = used.Count - 1; i >= 0; i--) Marshal.ReleaseComObject(used[i]); }
    }

    // How loud it is right now on the loudest speaker, from 0 to 1, whatever plays it.
    public static float Loudest()
    {
        float most = 0;
        var used = new List<object>();
        try
        {
            object all = new Enumerator(); used.Add(all);
            IDevices devices; int count;
            if (((IEnumerator)all).EnumAudioEndpoints(0, 1, out devices) != 0) return 0;
            used.Add(devices);
            devices.GetCount(out count);
            for (int d = 0; d < count; d++)
            {
                IDevice device; object meter; float level;
                Guid id = typeof(IMeter).GUID;
                if (devices.Item(d, out device) != 0) continue;
                used.Add(device);
                if (device.Activate(ref id, 23, IntPtr.Zero, out meter) != 0) continue;
                used.Add(meter);
                if (((IMeter)meter).GetPeakValue(out level) == 0) most = Math.Max(most, level);
            }
        }
        catch (COMException) { }   // a speaker was unplugged just now
        catch (InvalidCastException) { }
        finally { for (int i = used.Count - 1; i >= 0; i--) Marshal.ReleaseComObject(used[i]); }
        return most;
    }

    [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMeter { [PreserveSig] int GetPeakValue(out float level); }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Enumerator { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IEnumerator { [PreserveSig] int EnumAudioEndpoints(int flow, int states, out IDevices devices); }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevices { [PreserveSig] int GetCount(out int count); [PreserveSig] int Item(int index, out IDevice device); }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevice { [PreserveSig] int Activate(ref Guid iid, int context, IntPtr options, [MarshalAs(UnmanagedType.IUnknown)] out object result); }

    // The methods that are not used are listed only to keep the order.
    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IManager { void GetAudioSessionControl(); void GetSimpleAudioVolume(); [PreserveSig] int GetSessionEnumerator(out ISessions sessions); }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISessions { [PreserveSig] int GetCount(out int count); [PreserveSig] int GetSession(int index, out ISession session); }

    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface ISession
    {
        [PreserveSig] int GetState(out int state);   // 1 = playing
        void GetDisplayName(); void SetDisplayName(); void GetIconPath(); void SetIconPath(); void GetGroupingParam(); void SetGroupingParam();
        void RegisterAudioSessionNotification(); void UnregisterAudioSessionNotification(); void GetSessionIdentifier(); void GetSessionInstanceIdentifier();
        [PreserveSig] int GetProcessId(out uint process);
    }

    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IProgramVolume
    {
        [PreserveSig] int SetMasterVolume(float level, ref Guid context); [PreserveSig] int GetMasterVolume(out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool muted, ref Guid context); [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool muted);
    }
}
