using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web;

namespace Fileshrd {
    static class Links {
        public static string Id(string input) {
            string s = input.Trim();
            if (s.Length == 0 || s.Length > 4096 || Regex.IsMatch(s, @"[\s\\]")) return null;
            if (!s.Contains("://")) s = "https://" + s;
            Uri u;
            if (!Uri.TryCreate(s, UriKind.Absolute, out u) || !u.IsDefaultPort ||
                u.UserInfo != "" || (u.Scheme != "https" && u.Scheme != "http")) return null;
            string host = u.DnsSafeHost.ToLowerInvariant();
            string path = u.AbsolutePath.TrimEnd('/');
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
                if (id == null) throw new FormatException("Check line " + line + ". Use one YouTube video link per line.");
                if (!ids.Contains(id)) ids.Add(id);
            }
            if (ids.Count == 0) throw new FormatException("Paste a YouTube video link to get started.");
            return ids;
        }
    }
}
