using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace Fileshrd {
    // Only the public, stable release from this repository can supply an update.
    internal sealed class Release {
        internal const string Repo = "kurrybro/fileshrd";
        const long Owner = 372984936;
        const string Api = "https://api.github.com/repos/" + Repo;
        const string Web = "https://github.com/" + Repo;
        const int MaxBytes = 32 * 1024 * 1024;
        internal static readonly Version Current = Assembly.GetExecutingAssembly().GetName().Version;
        internal readonly Version Version;
        internal readonly string Hash;
        internal readonly int Size;
        internal string Tag { get { return "v" + Version.ToString(3); } }
        internal string Url { get { return Web + "/releases/download/" + Tag + "/fileshrd.exe"; } }
        internal static string Cache { get { return Path.Combine(Tools.Home, "updates"); } }

        public sealed class User { public long id { get; set; } }
        public sealed class Repository {
            public string full_name { get; set; }
            public User owner { get; set; }
        }
        public sealed class Asset {
            public string name { get; set; }
            public string state { get; set; }
            public string digest { get; set; }
            public string browser_download_url { get; set; }
            public int size { get; set; }
        }
        public sealed class Metadata {
            public string tag_name { get; set; }
            public bool? draft { get; set; }
            public bool? prerelease { get; set; }
            public Asset[] assets { get; set; }
        }
        internal Release(Version version, string hash, int length) {
            Version = version;
            Hash = hash;
            Size = length;
        }
        internal static Release Parse(string repoJson, string releaseJson, Version installed) {
            var json = new JavaScriptSerializer();
            var repo = json.Deserialize<Repository>(repoJson);
            if (repo == null || repo.owner == null || repo.owner.id != Owner || repo.full_name != Repo)
                throw new InvalidDataException("Unexpected GitHub repository.");
            var remote = json.Deserialize<Metadata>(releaseJson);
            if (remote == null || remote.draft != false || remote.prerelease != false)
                throw new InvalidDataException("No stable release is available.");
            var match = Regex.Match(remote.tag_name ?? "", @"\Av(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})\z");
            if (!match.Success) throw new InvalidDataException("The release tag must use vMAJOR.MINOR.PATCH.");
            var version = new Version(remote.tag_name.Substring(1) + ".0");
            if (version.Major > 65534 || version.Minor > 65534 || version.Build > 65534)
                throw new InvalidDataException("Unsupported release version.");
            if (version <= installed) return null;
            Asset found = null;
            foreach (var a in remote.assets ?? new Asset[0]) {
                if (a == null || a.name != "fileshrd.exe") continue;
                if (found != null) throw new InvalidDataException("Ambiguous release files.");
                found = a;
            }
            if (found == null || found.state != "uploaded")
                throw new InvalidDataException("The new release is waiting for fileshrd.exe.");
            if (!Regex.IsMatch(found.digest ?? "", @"\Asha256:[0-9a-fA-F]{64}\z") ||
                    found.size < 1024 || found.size > MaxBytes)
                throw new InvalidDataException("GitHub has not supplied a valid size and checksum.");
            var result = new Release(version, found.digest.Substring(7), found.size);
            if (result.Url != found.browser_download_url) throw new InvalidDataException("Unexpected asset URL.");
            return result;
        }
        // The API must never redirect. Only GitHub's own asset hosts may serve a binary.
        internal static bool AssetHost(Uri u) {
            return u.Scheme == "https" && u.IsDefaultPort && u.UserInfo.Length == 0 &&
                (u.Host == "github.com" || u.Host == "release-assets.githubusercontent.com" ||
                 u.Host == "objects.githubusercontent.com");
        }
        static byte[] Read(string address, bool asset, int limit) {
            var url = new Uri(address);
            for (int count = 0; count < 5; count++) {
                if (asset && !AssetHost(url)) throw new InvalidDataException("Unexpected download host.");
                var request = (HttpWebRequest)WebRequest.Create(url);
                request.UserAgent = "fileshrd/" + Current.ToString(3);
                request.Accept = asset ? "application/octet-stream" : "application/vnd.github+json";
                request.AllowAutoRedirect = false;
                request.Timeout = request.ReadWriteTimeout = asset ? 45000 : 12000;
                request.UseDefaultCredentials = false;
                using (var response = (HttpWebResponse)request.GetResponse()) {
                    int status = (int)response.StatusCode;
                    if (asset && status >= 300 && status < 400 && response.Headers["Location"] != null) {
                        url = new Uri(url, response.Headers["Location"]);
                        continue;
                    }
                    if (status != 200 || response.ContentLength > limit)
                        throw new InvalidDataException("Unexpected GitHub response.");
                    using (var input = response.GetResponseStream())
                    using (var data = new MemoryStream()) {
                        var buffer = new byte[32768];
                        int n;
                        while ((n = input.Read(buffer, 0, buffer.Length)) > 0) {
                            if (data.Length + n > limit) throw new InvalidDataException("Download exceeds expected size.");
                            data.Write(buffer, 0, n);
                        }
                        return data.ToArray();
                    }
                }
            }
            throw new InvalidDataException("Too many redirects.");
        }
        internal static Release Check() {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            string repo = Encoding.UTF8.GetString(Read(Api, false, 524288));
            string release = Encoding.UTF8.GetString(Read(Api + "/releases/latest", false, 1048576));
            return Parse(repo, release, Current);
        }
        internal byte[] Download() { return Read(Url, true, Size); }

        internal void Verify(string path) {
            if (new FileInfo(path).Length != Size || !Tools.Matches(path, Hash))
                throw new InvalidDataException("The download did not match GitHub’s checksum.");
            var identity = AssemblyName.GetAssemblyName(path);
            if (identity.Name != "fileshrd" || identity.Version != Version || Version <= Current)
                throw new InvalidDataException("The downloaded app does not match the release tag.");
        }

        internal static void PruneCache() {
            try {
                if (!Directory.Exists(Cache)) return;
                foreach (string dir in Directory.GetDirectories(Cache)) {
                    Guid job;
                    if (!Guid.TryParseExact(Path.GetFileName(dir), "N", out job) ||
                        (File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0 ||
                        Directory.GetCreationTimeUtc(dir) > DateTime.UtcNow.AddDays(-1)) continue;
                    File.Delete(Path.Combine(dir, "Swap.exe"));
                    File.Delete(Path.Combine(dir, "candidate.bin"));
                    if (Directory.GetFileSystemEntries(dir).Length == 0) Directory.Delete(dir);
                }
            } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        // The worker checks the staged copy again and must signal readiness before
        // the UI closes. Nothing from the release is used as a shell command.
        internal void StartInstall(byte[] bytes) {
            string key = Guid.NewGuid().ToString("N");
            string dir = Path.Combine(Cache, key);
            Directory.CreateDirectory(dir);
            string candidate = Path.Combine(dir,"candidate.bin");
            string helper = Path.Combine(dir,"Swap.exe");
            try {
                using (var file = new FileStream(candidate, FileMode.CreateNew, FileAccess.Write))
                    file.Write(bytes, 0, bytes.Length);
                Verify(candidate);
                using (var input = Assembly.GetExecutingAssembly().GetManifestResourceStream("Swap.exe"))
                using (var output = new FileStream(helper, FileMode.CreateNew, FileAccess.Write))
                    input.CopyTo(output);
                string args = Process.GetCurrentProcess().Id + " " + key + " " + Hash + " " + Version;
                using (var ready = new EventWaitHandle(false, EventResetMode.ManualReset, @"Local\fileshrdReady-" + key))
                using (var worker = Process.Start(new ProcessStartInfo(helper, args) {
                    UseShellExecute = false, WorkingDirectory = dir, CreateNoWindow = true })) {
                    for (int i = 0; i < 150; ++i) {
                        if (ready.WaitOne(100)) return;
                        if (worker.HasExited) break;
                    }
                    throw new IOException("The updater could not prepare the replacement. Move fileshrd to a writable folder and try again.");
                }
            } finally {
                try { File.Delete(candidate); } catch (IOException) { }
            }
        }
        internal static void SignalLaunch(string[] args) {
            Guid key;
            if (args.Length != 2 || args[0] != "--updated" || !Guid.TryParseExact(args[1], "N", out key)) return;
            try {
                using (var signal = EventWaitHandle.OpenExisting(@"Local\fileshrdStarted-" + key.ToString("N")))
                    signal.Set();
            } catch (WaitHandleCannotBeOpenedException) { } catch (UnauthorizedAccessException) { }
        }
    }
}
