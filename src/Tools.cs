using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace Fileshrd {
    // The public build contains no third-party executables. Pin downloads and the
    // extracted files separately so a partial install can be resumed safely.
    static class Tools {
        internal static string Home = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "fileshrd");
        internal static string Bin { get { return Path.Combine(Home, "tools-2"); } }
        internal static string PreviousHome { get { return Path.Combine(Path.GetDirectoryName(Home), "Wavekeep"); } }
        internal static bool Ready {
            get {
                return new[] {"yt-dlp.exe","ffprobe.exe","ffmpeg.exe","deno.exe"}
                    .All(file => File.Exists(Path.Combine(Bin, file)));
            }
        }

        const string GitHub = "https://github.com/";
        const string Yt = "yt-dlp/yt-dlp/releases/download/2026.12.12/yt-dlp.exe";
        const string Deno = "denoland/deno/releases/download/v2.9.10/deno-x86_64-pc-windows-msvc.zip";
        const string Media = "GyanD/codexffmpeg/releases/download/9.1/ffmpeg-9.1-essentials_build.7z";
        const string YtHash = "4ecf269cf8d492df9a1e5c8b52658a2b531bb18cb7739045229707fa3d8c76b6";
        const string DenoHash = "a450f28de01bcad49005eb4a1963883e871c19a0a1f642292882e5d079f3482d";
        const string MediaHash = "835b9a733445ba7a56a37a26cf7bde84e2f3ce7da2a8ec984276bb2abb1b922c";
        const string DenoExe = "428008ea031e5de664a50d321e1f628bde45d6d40d333e861868b1af412340b2";
        const string FfmpegExe = "ed8f66cb877087a96f5bbb40a2944f0e764f2ad8870d5cb647360d912e62bc07";
        const string FfprobeExe = "df0199f606faa88e9ad192732a7c3987acfb647663534c297772e17730611a08";

        internal static bool Matches(string path, string expected) {
            if (!File.Exists(path)) return false;
            using (var stream = File.OpenRead(path))
            using (var sha = SHA256.Create()) {
                string digest = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
                return String.Equals(digest, expected, StringComparison.OrdinalIgnoreCase);
            }
        }

        static void FetchPart(string stage, string asset, int start, int length, string path, CancellationToken token) {
            string curl = Path.Combine(Environment.SystemDirectory, "curl.exe");
            // Keep completed bytes if the connection drops and ask only for the rest.
            for (int attempt = 1; attempt <= 4; attempt++) {
                token.ThrowIfCancellationRequested();
                int received = File.Exists(path) ? checked((int)new FileInfo(path).Length) : 0;
                if (received == length) return;
                if (received > length) throw new InvalidDataException("Unexpected download size.");
                string segment = path + ".segment";
                try {
                    Runner.Run(curl, new[] { "--disable", "--fail", "--silent", "--show-error",
                        "--location", "--proto", "=https", "--proto-redir", "=https", "--max-filesize", length.ToString(),
                        "--connect-timeout", "20", "--max-time", "180", "--speed-limit", "1024", "--speed-time", "30",
                        "--range", (start+received)+"-"+(start+length-1), "--output", segment, GitHub + asset },
                        stage, token, null, 190);
                } catch (InvalidOperationException) {
                    if (attempt == 4) throw;
                    token.WaitHandle.WaitOne(1000 * attempt);
                }
                if (File.Exists(segment)) {
                    using (var src = File.OpenRead(segment))
                    using (var dst = new FileStream(path, FileMode.Append, FileAccess.Write)) src.CopyTo(dst);
                    File.Delete(segment);
                }
                if (File.Exists(path) && new FileInfo(path).Length == length) return;
            }
            throw new IOException("Incomplete download. Check the connection and retry.");
        }
        static string Get(string stage, string asset, string hash, int size, string label,
                Action<string> report, CancellationToken token) {
            token.ThrowIfCancellationRequested();
            string path = Path.Combine(stage, Path.GetFileName(asset));
            const int chunk = 2 * 1024 * 1024;
            int parts = (size + chunk - 1) / chunk;
            int downloaded = 0;
            report("Downloading " + label + "…");
            var options = new ParallelOptions { MaxDegreeOfParallelism = 5, CancellationToken = token };
            try {
                Parallel.For(0, parts, options, i => {
                    int start = i * chunk;
                    int count = Math.Min(chunk, size - start);
                    FetchPart(stage,asset,start,count,path+"."+i,token);
                    int bytes = Interlocked.Add(ref downloaded, count);
                    report("Downloading " + label + "  " + (int)(100.0 * bytes / size) + "%");
                });
            } catch (AggregateException ex) {
                token.ThrowIfCancellationRequested();
                throw new IOException("Could not fetch " + label + ". " + ex.GetBaseException().Message, ex);
            }
            using (var dest = File.Create(path)) {
                for (int i = 0; i < parts; ++i) {
                    token.ThrowIfCancellationRequested();
                    using (var input = File.OpenRead(path+"."+i)) input.CopyTo(dest);
                    File.Delete(path+"."+i);
                }
            }
            if (!Matches(path, hash)) throw new InvalidDataException(
                "Integrity check failed for " + Path.GetFileName(path) + ". No files from this download were installed.");
            return path;
        }

        static void ReuseVerified(string stage, string name, string hash) {
            if (File.Exists(Path.Combine(Bin, name))) return;
            foreach (var root in new[] { Home, PreviousHome }) {
                foreach (var version in new[] { "tools-2", "tools-1.0" }) {
                    string old = Path.Combine(root, version, name);
                    if (!Matches(old, hash)) continue;
                    File.Copy(old, Path.Combine(stage, name));
                    Install(stage, name, hash);
                    return;
                }
            }
        }
        static void Install(string stage, string name, string hash) {
            string from = Path.Combine(stage, name), to = Path.Combine(Bin, name);
            if (!Matches(from, hash)) throw new InvalidDataException("Unexpected content in " + name);
            if (!File.Exists(to)) File.Move(from, to);
        }

        internal static void Prepare(CancellationToken token, Action<string> report) {
            if (Ready) return;
            using (var gate = new Mutex(false, @"Local\fileshrd-Setup-v2")) {
                try {
                    while (!gate.WaitOne(150)) token.ThrowIfCancellationRequested();
                } catch (AbandonedMutexException) { }
                try {
                    if (Ready) return;
                    Directory.CreateDirectory(Bin);
                    string stage = Path.Combine(Bin, "setup-" + Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(stage);
                    try {
                        report("Checking for previously installed tools…");
                        ReuseVerified(stage, "yt-dlp.exe", YtHash);
                        ReuseVerified(stage, "deno.exe", DenoExe);
                        ReuseVerified(stage, "ffmpeg.exe", FfmpegExe);
                        ReuseVerified(stage, "ffprobe.exe", FfprobeExe);
                        if (!File.Exists(Path.Combine(Bin,"yt-dlp.exe"))) {
                            report("Setting up yt-dlp (1/3)…");
                            Get(stage, Yt, YtHash, 23676803, "yt-dlp", report, token);
                            Install(stage, "yt-dlp.exe", YtHash);
                        }
                        if (!File.Exists(Path.Combine(Bin,"deno.exe"))) {
                            report("Setting up Deno (2/3)…");
                            string zip = Get(stage, Deno, DenoHash, 44231544, "Deno", report, token);
                            using (var archive = ZipFile.OpenRead(zip)) {
                                var exe = archive.GetEntry("deno.exe");
                                if (exe == null) throw new InvalidDataException("Missing Deno executable.");
                                exe.ExtractToFile(Path.Combine(stage,"deno.exe"));
                            }
                            Install(stage, "deno.exe", DenoExe);
                        }
                        if (!Ready) {
                            report("Setting up FFmpeg (3/3)…");
                            string archive = Get(stage, Media, MediaHash, 36671021, "FFmpeg", report, token);
                            const string prefix = "ffmpeg-9.1-essentials_build/bin/";
                            Runner.Run(Path.Combine(Environment.SystemDirectory, "tar.exe"),
                                new[] { "-xf", archive, "--strip-components", "2",
                                    prefix+"ffmpeg.exe", prefix+"ffprobe.exe" }, stage, token, null, 180);
                            Install(stage, "ffmpeg.exe", FfmpegExe);
                            Install(stage, "ffprobe.exe", FfprobeExe);
                        }
                        if (!Ready) throw new IOException("The audio tools could not be installed.");
                    } finally {
                        try { Directory.Delete(stage, true); } catch(IOException) { }
                    }
                } finally { gate.ReleaseMutex(); }
            }
        }

        internal static string Update() {
            if (!Ready) throw new InvalidOperationException("Set up the audio tools before updating.");
            string text = Runner.Run(Path.Combine(Bin,"yt-dlp.exe"),
                new[] { "--ignore-config", "--no-plugin-dirs", "--no-cache-dir", "--encoding", "utf-8",
                    "--socket-timeout", "20", "-U" }, Bin, CancellationToken.None, null, 360);
            return text.Split(new[]{'\n','\r'},StringSplitOptions.RemoveEmptyEntries)
                .LastOrDefault() ?? "Update check complete.";
        }
    }
}
