using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web;

namespace Fileshrd {
    static class Links {
        const string TrackRoot = "https://soundcloud.com/";
        const string ShareRoot = "https://on.soundcloud.com/";

        // A queue key is either a YouTube video ID or a normalized SoundCloud URL.
        public static bool IsSoundCloud(string id) {
            return id != null && (id.StartsWith(TrackRoot, StringComparison.Ordinal) ||
                id.StartsWith(ShareRoot, StringComparison.Ordinal));
        }
        public static string TrackUrl(string id, Func<string,string> redirect) {
            if (!IsSoundCloud(id) || Id(id) != id) throw new FormatException("Invalid SoundCloud link.");
            if (id.StartsWith(TrackRoot, StringComparison.Ordinal)) return id;
            // Resolve share links one hop at a time. Never follow a redirect off the allowlist.
            for (int i=0; i<3; i++) {
                string next = Id(redirect(id));
                if (!IsSoundCloud(next) || next == id) break;
                if (next.StartsWith(TrackRoot, StringComparison.Ordinal)) return next;
                id = next;
            }
            throw new FormatException("Paste the full soundcloud.com/artist/track link.");
        }

        public static string Id(string input) {
            string s = (input ?? "").Trim();
            if (s.Length == 0 || s.Length > 4096 || Regex.IsMatch(s, @"[\s\\]")) return null;
            if (!s.Contains("://")) s = "https://" + s;
            Uri u;
            if (!Uri.TryCreate(s, UriKind.Absolute, out u) || !u.IsDefaultPort ||
                u.UserInfo != "" || (u.Scheme != "https" && u.Scheme != "http")) return null;
            string host = u.DnsSafeHost.ToLowerInvariant();
            string path = u.AbsolutePath.TrimEnd('/');
            if (host == "on.soundcloud.com" && Regex.IsMatch(path, @"^/[A-Za-z0-9_-]{3,128}$"))
                return ShareRoot + path.Substring(1);
            if (host == "soundcloud.com" || host == "www.soundcloud.com" || host == "m.soundcloud.com") {
                path = path.ToLowerInvariant();
                if (!Regex.IsMatch(path, @"^/[a-z0-9_-]+/[a-z0-9_-]+$") ||
                    Regex.IsMatch(path, @"^/(discover|stream|you|search|charts|stations|settings|upload|pages|terms|jobs|messages|people|groups)/") ||
                    Regex.IsMatch(path, @"/(sets|albums|likes|reposts|tracks|followers|following|popular-tracks|comments|spotlight|playlists)$"))
                    return null;
                return TrackRoot + path.Substring(1);
            }
            string id = null;
            if (host == "youtu.be" || host == "www.youtu.be") id = path.TrimStart('/');
            else if (new [] { "youtube.com", "www.youtube.com", "m.youtube.com", "music.youtube.com",
                "www.youtube-nocookie.com", "youtube-nocookie.com" }.Contains(host)) {
                if (path == "/watch") id = HttpUtility.ParseQueryString(u.Query)["v"];
                else {
                    var match = Regex.Match(path, @"^/(shorts|embed|live|v)/([^/]+)$");
                    if (match.Success) id = match.Groups[2].Value;
                }
            }
            return id != null && Regex.IsMatch(id, @"\A[a-zA-Z0-9_-]{11}\z") ? id : null;
        }
        public static List<string> Parse(string raw) {
            var ids = new List<string>();
            int line = 0;
            foreach (string text in Regex.Split(raw, @"\r\n|\r|\n")) {
                line++;
                if (String.IsNullOrWhiteSpace(text)) continue;
                string id = Id(text);
                if (id == null) throw new FormatException("Check line " + line + ". Use a YouTube video or SoundCloud track link.");
                if (!ids.Contains(id)) ids.Add(id);
            }
            if (ids.Count == 0) throw new FormatException("Paste a YouTube video or SoundCloud track link.");
            return ids;
        }
    }
}
