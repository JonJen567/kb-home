using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Map = System.Collections.Generic.Dictionary<string, object>;

// New versions, for a copy that was installed with setup.ps1. tools\release.ps1 makes them and signs them with a key that only
// the maker has, so a version from anyone else is refused, wherever it comes from.
public class Updates
{
    public const string Version = "1.4.9";
    const int Largest = 30000000;
    public class Offer { public string Version, Notes, Sha256; public int Size; }

    readonly string folder, place = Encoding.UTF8.GetString(Inside("update-url.txt")).Trim('﻿', ' ', '\r', '\n');   // the web folder with update.json. Empty: no updates
    public Offer New;
    public bool Busy;

    public Updates(string folder) { this.folder = folder; }

    // Only an installed copy updates itself, not the folder KB.Home is made in.
    public bool Possible { get { return place != "" && File.Exists(Path.Combine(folder, "setup.ps1")); } }

    static byte[] Inside(string name)
    {
        using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
        using (var all = new MemoryStream()) { s.CopyTo(all); return all.ToArray(); }
    }

    static Version Number(string text)
    {
        Version v;
        return text != null && text.Split('.').Length == 3 && System.Version.TryParse(text, out v) ? v : null;
    }
    public static bool Newer(string one, string than) { Version a = Number(one), b = Number(than); return a != null && b != null && a > b; }

    // Reads update.json: {"signed": "<json with version, notes, size and sha256>", "signature": "<base64>"}.
    public static Offer Read(byte[] file, byte[] key)
    {
        var json = new JavaScriptSerializer();
        Map outer;
        byte[] signature;
        string signed;
        try
        {
            outer = (Map)json.DeserializeObject(Encoding.UTF8.GetString(file));
            signed = (string)outer["signed"]; signature = Convert.FromBase64String((string)outer["signature"]);
        }
        catch (Exception) { throw new Exception("The update information cannot be read"); }
        bool genuine;
        using (CngKey maker = CngKey.Import(key, CngKeyBlobFormat.EccPublicBlob))
        using (var check = new ECDsaCng(maker) { HashAlgorithm = CngAlgorithm.Sha256 }) genuine = check.VerifyData(Encoding.UTF8.GetBytes(signed), signature);
        if (!genuine) throw new Exception("The update is not signed by the maker of KB.Home, so it was refused");
        var v = (Map)json.DeserializeObject(signed);
        var offer = new Offer { Version = (string)v["version"], Notes = (string)v["notes"], Size = Convert.ToInt32(v["size"]), Sha256 = (string)v["sha256"] };
        if (Number(offer.Version) == null || offer.Size <= 0 || offer.Size > Largest) throw new Exception("The update information is not complete");
        return offer;
    }

    public static bool Whole(byte[] zip, Offer offer)
    {
        using (var sha = new SHA256Cng()) return zip.Length == offer.Size && string.Concat(sha.ComputeHash(zip).Select(b => b.ToString("x2"))) == offer.Sha256;
    }

    static Task<byte[]> Download(string address, double seconds)
    {
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        var web = new WebClient();
        web.Headers[HttpRequestHeader.UserAgent] = "KB.Home";
        web.DownloadProgressChanged += delegate(object s, DownloadProgressChangedEventArgs e) { if (e.BytesReceived > Largest) web.CancelAsync(); };   // no update is that large
        return Web.Within(web, web.DownloadDataTaskAsync(address), seconds);
    }

    public async Task Look()
    {
        Offer offer = Read(await Download(place + "update.json", 30), Inside("update-key.public"));
        New = Newer(offer.Version, Version) ? offer : null;
    }

    // Why the last update was taken back by setup.ps1, or null. Told once.
    public string Failed()
    {
        string file = Path.Combine(folder, "update", "error.txt");
        if (!File.Exists(file)) return null;
        string why = File.ReadAllText(file).Trim();
        File.Delete(file);
        return why;
    }

    // Fetches the new version and hands over to its setup.ps1, which closes this program, puts the files in place and starts it again.
    public async Task Install()
    {
        if (Busy) return;
        Busy = true;
        try
        {
            await Look();   // a newer one may have come since
            if (New == null) throw new Exception("This is the newest version");
            byte[] zip = await Download(place + "KB.Home.zip", 900);
            if (!Whole(zip, New)) throw new Exception("The download is damaged. Try again in a few minutes");
            string work = Path.Combine(folder, "update"), system = Environment.SystemDirectory;
            if (Directory.Exists(work)) Directory.Delete(work, true);
            Directory.CreateDirectory(work);
            File.WriteAllBytes(Path.Combine(work, "new.zip"), zip);
            using (Process p = Hidden(Path.Combine(system, "tar.exe"), "-xf new.zip", work)) await Task.Run(() => p.WaitForExit());
            string setup = Path.Combine(work, "KB.Home", "app", "setup.ps1");
            if (!File.Exists(setup)) throw new Exception("The update could not be unpacked");
            Hidden(Path.Combine(system, "WindowsPowerShell", "v1.0", "powershell.exe"), "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"" + setup + "\" -Target \"" + folder.TrimEnd('\\') + "\" -Update " + New.Version, folder).Dispose();
        }
        catch { Busy = false; throw; }
    }

    static Process Hidden(string program, string arguments, string where)
    {
        return Process.Start(new ProcessStartInfo(program, arguments) { WorkingDirectory = where, UseShellExecute = false, CreateNoWindow = true });
    }
}
