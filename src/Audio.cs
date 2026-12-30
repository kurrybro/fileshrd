using System;
using System.Text.RegularExpressions;
using System.Linq;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Collections.Generic;
using System.Web.Script.Serialization;

namespace Fileshrd {
    enum Format { Original, MP3, FLAC, WAV }

    sealed class SoundCloudFileRequired : Exception {
        public SoundCloudFileRequired(Exception cause) : base("Use Download file on SoundCloud.", cause) { }
    }

    sealed class Track {
        public string Id, Title, Artist, FileName, Codec;
        public Format Format;
        public double Duration, Expected;
        public long Bytes;
        public string LocalSource;
        public bool IsSoundCloud { get { return Links.IsSoundCloud(Id); } }
        public Track(string id, Format f) {
            Id = id; Format = f; Artist = "";
            Title = IsSoundCloud ? "SoundCloud · " + new Uri(id).AbsolutePath.Trim('/') : "YouTube · " + id;
        }
    }

    sealed class Audio {
        readonly string bin;
        readonly CancellationToken cancel;
        readonly Action<string, double> report;
        readonly JavaScriptSerializer json = new JavaScriptSerializer();
        public Audio(string tools, CancellationToken token, Action<string, double> feedback) {
            bin = tools; cancel = token; report = feedback;
        }
        static double Number(string s) {
            double n;
            return Double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out n) &&
                !Double.IsNaN(n) && !Double.IsInfinity(n) ? n : 0;
        }
        static string Clean(string s) {
            return Regex.Replace(s ?? "", @"[\p{Cc}\u202A-\u202E\u2066-\u2069]+", " ").Trim();
        }
        static string Shorten(string s, int n) {
            if (s.Length <= n) return s;
            return s.Substring(0, Char.IsHighSurrogate(s[n-1]) ? n-1 : n);
        }
        public static string SafeName(string title, int max) {
            string safe = Clean(title);
            foreach (char c in Path.GetInvalidFileNameChars()) safe = safe.Replace(c, '_');
            safe = Shorten(Regex.Replace(safe, @"\s+", " "), max).Trim(' ', '.');
            if (safe == "") safe = "Audio";
            if (Regex.IsMatch(safe, @"^(CON|PRN|AUX|NUL|COM[0-9¹²³]|LPT[0-9¹²³]) *(\.|$)", RegexOptions.IgnoreCase))
                safe = "_" + safe;
            return safe;
        }
        static string SourceExt(string codec) {
            switch (codec) {
                case "opus": return "opus";
                case "aac": case "alac": return "m4a";
                case "vorbis": return "ogg";
                case "flac": case "mp3": return codec;
                default: return "mka";
            }
        }
        string Run(string exe, IEnumerable<string> args, string dir, Action<string> onLine, int seconds) {
            return Runner.Run(Path.Combine(bin, exe + ".exe"), args, dir, cancel, onLine, seconds);
        }
        string ShareRedirect(string url) {
            return Runner.Run(Path.Combine(Environment.SystemDirectory, "curl.exe"),
                new [] { "--disable", "--silent", "--show-error", "--max-time", "15", "--proto", "=https",
                    "--output", "NUL", "--write-out", "%{redirect_url}", "--", url },
                bin, cancel, null, 20);
        }

        internal string[] DownloadArguments(Track track) {
            if (!track.IsSoundCloud && !Regex.IsMatch(track.Id, @"\A[a-zA-Z0-9_-]{11}\z"))
                throw new FormatException("Invalid video ID.");
            string url = track.IsSoundCloud ? Links.TrackUrl(track.Id, ShareRedirect) : "https://www.youtube.com/watch?v=" + track.Id;
            var args = new List<string> {
                "--ignore-config", "--no-plugin-dirs", "--no-cache-dir", "--no-playlist", "--no-remote-components",
                "--no-js-runtimes", "--js-runtimes", "deno:" + Path.Combine(bin, "deno.exe"),
                "--ffmpeg-location", bin, "--no-simulate", "--encoding", "utf-8", "--no-color",
                "--socket-timeout", "20", "--retries", "3", "--fragment-retries", "3", "--extractor-retries", "2",
                "--abort-on-unavailable-fragments", "--match-filters", "!is_live & !is_upcoming",
                "-f", track.IsSoundCloud ? "download" : "bestaudio/best", "--no-mtime", "--newline", "--progress", "--progress-delta", "0.3",
                "--progress-template", "download:WKPC%(progress._percent_str)s",
                "--print", "before_dl:WKTI%(title)j", "--print", "before_dl:WKAR%(uploader)j",
                "--print", "before_dl:WKDU%(duration)s", "-o", "input.%(ext)s",
            };
            // SoundCloud's "download" format is the creator-enabled original. Never fall back to streams.
            if (track.IsSoundCloud) args.AddRange(new [] { "--use-extractors", "soundcloud", "--fixup", "never" });
            args.AddRange(new [] { "--", url });
            return args.ToArray();
        }

        internal static bool NeedsBrowser(string message) {
            return Regex.IsMatch(message, @"requested format is not available|no (video |audio )?formats|registered users|log[ -]?in|sign[ -]?in|\b(401|403)\b",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }
        string Download(Track track, string dir) {
            report(track.IsSoundCloud ? "Checking SoundCloud download…" : "Reading video details…", -1);
            var args = DownloadArguments(track);
            Action<string> progress = line => {
                if (line.StartsWith("WKTI")) {
                    var title = Clean(json.Deserialize<string>(line.Substring(4)));
                    if (title.Length > 0) track.Title = Shorten(title, 512);
                    report("Starting download…", 0);
                } else if (line.StartsWith("WKAR")) {
                    track.Artist = Shorten(Clean(json.Deserialize<string>(line.Substring(4))), 512);
                } else if (line.StartsWith("WKDU")) track.Expected = Number(line.Substring(4));
                else if (line.StartsWith("WKPC")) {
                    double pct = Math.Min(100, Math.Max(0, Number(line.Substring(4).Trim().TrimEnd('%'))));
                    report("Downloading  " + pct.ToString("0") + "%", pct * 0.72);
                }
            };
            try { Run("yt-dlp", args, dir, progress, 21600); }
            catch (InvalidOperationException ex) {
                if (track.IsSoundCloud && NeedsBrowser(ex.Message)) throw new SoundCloudFileRequired(ex);
                throw;
            }
            string file = Directory.GetFiles(dir, "input.*").FirstOrDefault(f => !f.EndsWith(".part") && !f.EndsWith(".ytdl"));
            if (file == null && track.IsSoundCloud) throw new InvalidOperationException("No SoundCloud file was downloaded.");
            if (file == null) throw new InvalidOperationException("No audio was downloaded. Use a finished video instead of a live or upcoming stream.");
            return file;
        }

        double Probe(string file, out string codec, out string container) {
            string raw = Run("ffprobe", new [] { "-v", "error", "-protocol_whitelist", "file",
                "-format_whitelist", "aac,aiff,alac,asf,flac,matroska,webm,mov,mp4,m4a,3gp,3g2,mj2,mp3,ogg,wav",
                "-select_streams", "a:0", "-show_entries", "stream=codec_name:format=duration,format_name",
                "-of", "default=nw=1", file }, Path.GetDirectoryName(file), null, 90);
            codec = Regex.Match(raw, @"codec_name=(\w+)").Groups[1].Value;
            container = Regex.Match(raw, @"format_name=(\w+)").Groups[1].Value;
            if (codec.Length == 0) throw new InvalidDataException("The file has no readable audio stream.");
            return Number(Regex.Match(raw, @"duration=([\d.]+)").Groups[1].Value);
        }

        // Only create audio filenames, even if the server sends a misleading extension.
        static string OriginalExtension(string container, string codec) {
            switch (container) {
                case "aac": case "aiff": case "flac": case "mp3": case "wav": return container;
                case "mov": return "m4a";
                case "ogg": return codec == "opus" ? "opus" : "ogg";
                case "asf": return "wma";
                default: return null;
            }
        }

        // Encode into a private working folder. Only commit an output that passes the checks.
        internal void Export(Track track, string input, string dir, string folder) {
            report("Checking source…", 73);
            string codec, container;
            double length = Probe(input, out codec, out container);
            if (track.Expected > 0 && length > 0 && length + Math.Max(3, track.Expected * 0.005) < track.Expected)
                throw new InvalidDataException("The download ended early. Try the link again.");
            bool copy = track.Format == Format.Original;
            string original = copy && track.IsSoundCloud ? OriginalExtension(container, codec) : null;
            string ext = original ?? (copy ? SourceExt(codec) : track.Format.ToString().ToLowerInvariant());
            string temp = original != null ? input : Path.Combine(dir, "audio." + ext);
            string stage = copy ? "Keeping original audio…" : "Converting to " + track.Format + "…";
            report(stage, 75);
            if (original == null) {
                var args = new List<string> { "-nostdin", "-hide_banner", "-loglevel", "error", "-xerror",
                    "-progress", "pipe:1", "-nostats", "-n", "-protocol_whitelist", "file", "-i", input,
                    "-map", "0:a:0", "-vn", "-sn", "-dn", "-map_metadata", "-1", "-map_chapters", "-1",
                    "-metadata", "title=" + track.Title, "-metadata", "artist=" + track.Artist };
                switch (track.Format) {
                    case Format.Original: args.AddRange(new [] { "-c:a", "copy" }); break;
                    case Format.MP3: args.AddRange(new [] { "-c:a", "libmp3lame", "-b:a", "320k", "-ac", "2", "-id3v2_version", "3" }); break;
                    case Format.FLAC: args.AddRange(new [] { "-c:a", "flac", "-sample_fmt", "s32", "-bits_per_raw_sample", "24", "-compression_level", "6" }); break;
                    case Format.WAV: args.AddRange(new [] { "-c:a", "pcm_s24le", "-rf64", "auto" }); break;
                }
                args.Add(temp);
                Run("ffmpeg", args, dir, line => {
                    if (line.StartsWith("out_time_us=") && length > 0) {
                        double ratio = Number(line.Substring(12)) / (1000000.0 * length);
                        report(stage, 75 + Math.Min(1, Math.Max(0, ratio)) * 21);
                    }
                }, 21600);
            }
            report("Verifying audio…", 97);
            track.Duration = Probe(temp, out track.Codec, out container);
            track.Bytes = new FileInfo(temp).Length;
            if (track.Bytes == 0 || (copy && codec != track.Codec) ||
                (length > 0 && (track.Duration <= 0 || Math.Abs(length - track.Duration) > Math.Max(2, length * 0.002))))
                throw new InvalidDataException("Audio verification failed. Try the download again.");
            report("Saving file…", 99);
            cancel.ThrowIfCancellationRequested();
            string title = SafeName(track.Title, Math.Min(140, 236-folder.Length));
            string pending = Path.Combine(folder, ".wk-" + Guid.NewGuid().ToString("N") + ".part");
            bool created = false;
            try {
                using (var src = File.OpenRead(temp))
                using (var dest = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None)) {
                    created = true;
                    byte[] buff = new byte[262144]; int count;
                    while ((count = src.Read(buff, 0, buff.Length)) > 0) {
                        cancel.ThrowIfCancellationRequested();
                        dest.Write(buff, 0, count);
                    }
                }
                for (int index = 1; ; ++index) {
                    cancel.ThrowIfCancellationRequested();
                    var path = Path.Combine(folder, title + (index == 1 ? "" : " (" + index + ")") + "." + ext);
                    try { File.Move(pending, path); track.FileName = path; break; }
                    catch (IOException) { if (!File.Exists(path) && !Directory.Exists(path)) throw; }
                }
            } finally { if (created && track.FileName == null) try { File.Delete(pending); } catch { } }
        }

        public void Save(Track track, string folder) {
            cancel.ThrowIfCancellationRequested();
            if (folder.Length > 200) throw new PathTooLongException("Choose a shorter destination folder.");
            Directory.CreateDirectory(folder);
            string dir = Path.Combine(Path.GetTempPath(), "fileshrd-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try {
                string file = track.LocalSource;
                if (file == null) file = Download(track, dir);
                else {
                    track.Title = Clean(Path.GetFileNameWithoutExtension(file));
                    track.Expected = 0;
                }
                Export(track, file, dir, folder);
            } finally {
                for (int i=0; i<3; i++) {
                    try { Directory.Delete(dir, true); break; } catch { Thread.Sleep(150); }
                }
            }
        }
    }
}
