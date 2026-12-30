using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

/// Portable Windows builds contain a single executable plus the standard .NET runtime config.
sealed class ReleaseFeed
{
    const string Repo = "l-limon-l/cat-cursor";
    const string Endpoint = "https://api.github.com/repos/" + Repo + "/releases/latest";
    const string Archive = "Cat-Cursor-Windows.zip";
    const int Limit = 16 * 1024 * 1024;
    public static readonly Version Current = Assembly.GetExecutingAssembly().GetName().Version;
    public readonly Version Version;
    public readonly byte[] Exe;
    ReleaseFeed(Version version, byte[] exe) { Version = version; Exe = exe; }

    sealed class Release
    {
        public string tag_name { get; set; }
        public bool? draft { get; set; }
        public bool? prerelease { get; set; }
        public Asset[] assets { get; set; }
    }
    sealed class Asset
    {
        public string name { get; set; }
        public string browser_download_url { get; set; }
        public string digest { get; set; }
        public int size { get; set; }
    }

    public static ReleaseFeed Latest() => Check(Current, Download);

    internal static ReleaseFeed Check(Version current, Func<string, int, byte[]> get)
    {
        var json = Encoding.UTF8.GetString(get(Endpoint, 512 * 1024));
        var release = new JavaScriptSerializer { RecursionLimit = 24 }.Deserialize<Release>(json);
        if (release?.draft != false || release.prerelease != false) return null;
        var tag = release.tag_name;
        if (!Regex.IsMatch(tag ?? "", @"\Av[0-9]+(?:\.[0-9]+){1,3}\z") || !Version.TryParse(tag.Substring(1), out var v)) return null;
        var version = new Version(v.Major, v.Minor, Math.Max(v.Build, 0), Math.Max(v.Revision, 0));
        if (version <= current) return null;

        var asset = release.assets?.SingleOrDefault(a => a.name == Archive);
        string url = "https://github.com/" + Repo + "/releases/download/" + tag + "/" + Archive;
        if (asset == null || asset.browser_download_url != url || asset.size < 1 || asset.size > Limit ||
            !Regex.IsMatch(asset.digest ?? "", @"\Asha256:[0-9a-fA-F]{64}\z")) throw new InvalidDataException();
        byte[] bytes = get(url, asset.size);
        using (var sha = SHA256.Create())
        {
            var hash = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");
            if (bytes.Length != asset.size || !hash.Equals(asset.digest.Substring(7), StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The Windows download did not match its GitHub digest.");
        }
        using (var zip = new ZipArchive(new MemoryStream(bytes, false), ZipArchiveMode.Read))
        {
            // Read just this entry into memory. Never extract paths supplied by an archive.
            if (zip.Entries.Any(e => e.FullName != "Cat Cursor.exe" && e.FullName != "Cat Cursor.exe.config"))
                throw new InvalidDataException();
            var app = zip.Entries.Single(e => e.FullName == "Cat Cursor.exe");
            if (app.Length <= 0 || app.Length > Limit) throw new InvalidDataException();
            using (var stream = app.Open())
            {
                byte[] exe = Read(stream, (int)app.Length);
                if (exe.Length != app.Length) throw new InvalidDataException();
                return new ReleaseFeed(version, exe);
            }
        }
    }

    static byte[] Read(Stream input, int limit)
    {
        var buffer = new byte[32768];
        using (var result = new MemoryStream())
        {
            int n;
            while ((n = input.Read(buffer, 0, buffer.Length)) > 0)
            {
                if (result.Length + n > limit) throw new InvalidDataException();
                result.Write(buffer, 0, n);
            }
            return result.ToArray();
        }
    }

    static byte[] Download(string url, int limit)
    {
        var uri = new Uri(url);
        for (int hop = 0; hop < 4; hop++)
        {
            var req = WebRequest.CreateHttp(uri);
            req.UserAgent = "Cat-Cursor/" + Current.ToString(3);
            req.AllowAutoRedirect = false;
            req.Timeout = req.ReadWriteTimeout = 15000;
            using (var response = (HttpWebResponse)req.GetResponse())
            {
                if (response.StatusCode == HttpStatusCode.OK)
                {
                    if (response.ContentLength > limit) throw new InvalidDataException();
                    using (var stream = response.GetResponseStream()) return Read(stream, limit);
                }
                // The API endpoint must stay fixed. Only release assets redirect to GitHub's CDN.
                if (url == Endpoint || !Uri.TryCreate(uri, response.Headers["Location"], out var next) ||
                    next.Scheme != Uri.UriSchemeHttps || !next.IsDefaultPort || next.UserInfo != "" ||
                    (next.Host != "release-assets.githubusercontent.com" && next.Host != "objects.githubusercontent.com"))
                    throw new InvalidDataException();
                uri = next;
            }
        }
        throw new InvalidDataException();
    }
}
