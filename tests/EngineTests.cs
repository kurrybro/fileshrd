using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Collections.Generic;
namespace Wavekeep {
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
        public static void Main(string[] args) {
            string id = "DTi8wZ1a1TA";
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
