using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Collections.Generic;
namespace Fileshrd {
    class EngineTests {
        static string Ffmpeg(string bin, string root, params string[] args) {
            return Runner.Run(Path.Combine(bin,"ffmpeg.exe"), new []{"-nostdin","-hide_banner","-v","error"}.Concat(args),
                root,CancellationToken.None,null,60);
        }
        static string AudioHash(string bin, string root, string input, bool decoded) {
            return Ffmpeg(bin,root,"-i",input,"-map","0:a:0","-c:a",decoded?"pcm_s24le":"copy","-f","hash","-hash","sha256","-");
        }
        static void Check(bool ok, string name) {
            if (!ok) throw new Exception("Failed " + name);
            Console.WriteLine("Passed " + name);
        }
        const string TrackLink = "https://soundcloud.com/test-artist/silent_track";
        static void TestLinks(string video) {
            string shortUrl="https://on.soundcloud.com/K8abC";
            var ids=Links.Parse("youtu.be/"+video+"\nm.soundcloud.com/test-artist/silent_track?si=abc\n"+
                "https://www.soundcloud.com/Test-Artist/silent_track/#t=40\n"+shortUrl+"?ref=share");
            Check(ids.SequenceEqual(new[]{video,TrackLink,shortUrl}), "mixed batch, SoundCloud normalization and share token case");
            Check(Links.TrackUrl(shortUrl, link=>TrackLink+"?utm_source=copy")==TrackLink, "short link resolves to a track");
            foreach(var other in new[]{"https://example.org/a/b", "https://youtu.be/"+video, shortUrl, "https://soundcloud.com/a/sets/list"}) {
                bool rejected=false;
                try { Links.TrackUrl(shortUrl,link=>other); } catch(FormatException) { rejected=true; }
                Check(rejected,"rejected non-track redirect or loop");
            }
            Check(new[]{"https://soundcloud.com@example.com/a/b","https://soundcloud.com.evil.test/a/b",
                "soundcloud.com/artist", "soundcloud.com/artist/sets/album", "soundcloud.com/artist/likes",
                "soundcloud.com/discover/sets", "soundcloud.com/artist/song/s-private", "on.soundcloud.com/a/b",
                "soundcloud.com/a/b%0a", "soundcloud.com/a/b --exec", "soundcloud.com:9000/a/b"}.All(x=>Links.Id(x)==null),
                "rejected SoundCloud profiles, playlists, private links and malformed URLs");
            var engine = new Audio(".",CancellationToken.None,(msg,p)=>{});
            foreach(Format format in Enum.GetValues(typeof(Format))) {
                var sc = engine.DownloadArguments(new Track(TrackLink,format));
                Check(sc.Last()==TrackLink && sc[Array.IndexOf(sc,"-f")+1]=="download" &&
                    sc.Contains("--no-playlist") && !sc.Contains("bestaudio/best"), "creator download only for "+format);
            }
            var yt=engine.DownloadArguments(new Track(video,Format.Original));
            Check(yt.Last()=="https://www.youtube.com/watch?v="+video && yt.Contains("bestaudio/best"),"YouTube source");
            Check(Audio.NeedsBrowser("ERROR: Requested format is not available") &&
                Audio.NeedsBrowser("Original download format is only available for registered users") &&
                !Audio.NeedsBrowser("HTTP error 429"),"browser handoff");
        }

        static void SoundCloudMedia(Audio engine, string root, string bin) {
            var folder=Directory.CreateDirectory(Path.Combine(root,"soundcloud")).FullName;
            var input=Path.Combine(folder,"Test original.wav");
            Ffmpeg(bin,folder,"-f","lavfi","-i","anullsrc=r=44100:cl=stereo:d=2","-metadata","title=Silent fixture","-c:a","pcm_s24le",input);
            var original=File.ReadAllBytes(input);
            // Run the real selector on local metadata. File URLs are enabled only in this fixture.
            var fixture=new { id="1", title="Silent fixture", extractor="soundcloud", extractor_key="Soundcloud",
                webpage_url=TrackLink, formats=new[] {
                    new {format_id="download",url=new Uri(input).AbsoluteUri,ext="wav",vcodec="none",acodec="pcm_s24le"},
                    new {format_id="http_mp3",url=new Uri(input+".missing").AbsoluteUri,ext="mp3",vcodec="none",acodec="mp3"}
                }};
            string info=Path.Combine(folder,"test.info.json");
            File.WriteAllText(info,new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(fixture));
            var sc=engine.DownloadArguments(new Track(TrackLink,Format.Original));
            Runner.Run(Path.Combine(bin,"yt-dlp.exe"),sc.Take(sc.Length-2).Concat(new[]{"--enable-file-urls","--load-info-json",info}),
                folder,CancellationToken.None,null,60);
            Check(File.ReadAllBytes(Path.Combine(folder,"input.wav")).SequenceEqual(original),"original selected from offline SoundCloud metadata");
            foreach(Format format in Enum.GetValues(typeof(Format))) {
                var track=new Track(TrackLink,format) { LocalSource=input };
                engine.Save(track,folder);
                Check(track.Duration>1.9 && track.Bytes>0 && track.FileName!=input && File.Exists(input), "SoundCloud file import "+format);
                if (format==Format.Original)
                    Check(Path.GetExtension(track.FileName)==".wav" && original.SequenceEqual(File.ReadAllBytes(track.FileName)),
                        "SoundCloud original is byte-for-byte identical");
            }
        }

        public static void Main(string[] args) {
            string id = "DTi8wZ1a1TA";
            TestLinks(id);
            Check(Links.Parse("https://youtu.be/" + id + "?si=abc\r\nmusic.youtube.com/watch?list=ABC&v=" + id +
                "\r\nhttps://m.youtube.com/shorts/" + id + "?t=30\nhttps://www.youtube-nocookie.com/embed/"+id).SequenceEqual(new[]{id}), "batch and duplicate handling");
            Check(new[]{"file:///c:/stuff", "https://www.youtube.com.example.com/watch?v="+id,"https://youtube.com@evil.com/"+id,
                "youtu.be/abc","https://youtube.com/playlist?list=abc","youtube.com/watch?v=12345678901%0A","https://youtu.be/"+id+" --help"}.All(s=>Links.Id(s)==null),"rejected URLs");
            Check(Audio.SafeName("  CON.aaa", 100)=="_CON.aaa" && Audio.SafeName("a:b/x?*",100)=="a_b_x__","Windows safe names");
            if (args.Length == 1 && args[0] == "unit") return;
            var root = Path.GetFullPath(args[0]);
            var bin = Path.GetFullPath(args[1]);
            Directory.CreateDirectory(root);
            var engine = new Audio(bin, CancellationToken.None, (s,p)=>Console.WriteLine("{0} {1:F0}", s,p));
            SoundCloudMedia(engine,root,bin);
            string input = Path.Combine(root,"clip.webm");
            if (!File.Exists(input)) Ffmpeg(bin,root,"-f","lavfi","-i","anullsrc=r=48000:cl=stereo:d=4","-ac","2","-c:a","libopus",input);
            var expected=AudioHash(bin,root,input,false);
            string lossless=null;
            foreach (var f in new[] {Format.Original, Format.MP3, Format.FLAC, Format.WAV, Format.Original}) {
                string dir = Directory.CreateDirectory(Path.Combine(root, Guid.NewGuid().ToString("N"))).FullName;
                var t = new Track(id, f){ Title = "Test / \"Stereo\" ♬ & 100% 日本語", Artist = "Sample test" };
                engine.Export(t, input, dir, root);
                Check(t.Bytes>0 && t.Duration>0 && File.Exists(t.FileName), f+" "+t.FileName+" "+t.Codec);
                string probe = Runner.Run(Path.Combine(bin, "ffprobe.exe"),
                    new[] {"-v","error","-select_streams","a:0","-show_entries","stream=bit_rate,bits_per_raw_sample,sample_rate",
                        "-of","default=nw=1",t.FileName},root,CancellationToken.None,null,20);
                Check(probe.Contains("sample_rate=48000"), "sample rate");
                if(f==Format.MP3) Check(probe.Contains("bit_rate=320000"), "320 kbps");
                if(f==Format.WAV || f==Format.FLAC) Check(probe.Contains("bits_per_raw_sample=24"), "24-bit output");
                if(f==Format.Original) Check(AudioHash(bin,root,t.FileName,false)==expected,"original packets match");
                if(f==Format.FLAC) lossless=AudioHash(bin,root,t.FileName,true);
                if(f==Format.WAV) Check(AudioHash(bin,root,t.FileName,true)==lossless,"FLAC and WAV samples match");
                Directory.Delete(dir, true);
            }
            {
                string dir = Directory.CreateDirectory(Path.Combine(root, Guid.NewGuid().ToString("N"))).FullName;
                var t = new Track(id,Format.Original){Title="AAC test"};
                var aac=Path.Combine(dir,"source.m4a");
                Ffmpeg(bin,dir,"-f","lavfi","-i","anullsrc=r=48000:cl=stereo:d=5","-c:a","aac",aac);
                engine.Export(t,aac,dir,root);
                Check(Path.GetExtension(t.FileName)==".m4a" && AudioHash(bin,root,t.FileName,false)==AudioHash(bin,root,aac,false),"AAC copy to M4A");
                Directory.Delete(dir,true);
            }
            using(var cancel = new CancellationTokenSource()) {
                cancel.CancelAfter(450);
                bool canceled=false;
                try {
                    Runner.Run(Path.Combine(bin,"ffmpeg.exe"),new[]{"-nostdin","-loglevel","error","-re","-f","lavfi","-i","anullsrc=r=48000:cl=stereo:d=10","-f","null","-"},root,cancel.Token,null,8);
                } catch(OperationCanceledException){canceled=true;}
                Check(canceled,"process cancellation");
            }
        }
    }
}
