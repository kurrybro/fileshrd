using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;

#if NEW
[assembly:AssemblyVersion("1.1.0.0")]
#else
[assembly:AssemblyVersion("1.0.0.0")]
#endif

namespace Fileshrd {
    // The updater sees ordinary .NET executables. All tests run under build/.
    class UpdateFixture {
        static void Require(bool ok, string description) {
            if (!ok) throw new Exception("Update test failed: " + description);
            Console.WriteLine("Passed " + description);
        }
        static bool Invalid(Action work) {
            try { work(); return false; }
            catch (InvalidDataException) { return true; }
        }
        static void Validate() {
            string repo = "{\"full_name\":\"kurrybro/fileshrd\",\"owner\":{\"id\":372984936}}";
            string data = "{\"tag_name\":\"v1.10.0\",\"draft\":false,\"prerelease\":false,\"assets\":[{" +
                "\"name\":\"fileshrd.exe\",\"state\":\"uploaded\",\"size\":14000,\"digest\":\"sha256:" +
                new string('f',64) + "\",\"browser_download_url\":\"https://github.com/kurrybro/fileshrd/releases/download/v1.10.0/fileshrd.exe\"}]}";
            var version = new Version(1,9,0,0);
            Require(Release.Parse(repo,data,version).Version == new Version(1,10,0,0), "numeric version comparison");
            Require(Release.Parse(repo,data,new Version(1,10,0,0)) == null, "already current");
            Require(Release.Parse(repo,data,new Version(2,0,0,0)) == null, "never downgrade");
            Require(Invalid(()=>Release.Parse(repo.Replace("372984936","1000"),data,version)), "owner check");
            Require(Invalid(()=>Release.Parse(repo,data.Replace("false","true"),version)), "unstable release");
            Require(Invalid(()=>Release.Parse(repo,data.Replace("v1.10.0","v1.10.0-rc"),version)), "invalid tag");
            Require(Invalid(()=>Release.Parse(repo,data.Replace("sha256:","bad:"),version)), "missing digest");
            Require(Invalid(()=>Release.Parse(repo,data.Replace("github.com","example.com"),version)), "off-site asset");
            Require(Invalid(()=>Release.Parse(repo,data.Replace("fileshrd.exe","wrong.exe"),version)), "wrong asset");
            Require(Invalid(()=>Release.Parse(repo,data.Replace("14000","999999999"),version)), "oversized download");
            Require(!Release.AssetHost(new Uri("https://github.com.example.com/")) &&
                    !Release.AssetHost(new Uri("http://github.com/")) &&
                    Release.AssetHost(new Uri("https://release-assets.githubusercontent.com/")), "redirect restrictions");
        }

        public static int Main(string[] args) {
            try {
                string dir = AppDomain.CurrentDomain.BaseDirectory;
                Tools.Home = Path.Combine(dir,"profile");
                if (args.Length == 0) {
                    File.WriteAllText(Path.Combine(dir,"restored"),Release.Current.ToString());
                    return 0;
                }
                if (args[0]=="--updated") {
#if BROKEN
                    return 33;
#else
                    File.WriteAllText(Path.Combine(dir,"opened"),Release.Current.ToString());
                    Release.SignalLaunch(args);
                    Thread.Sleep(400);
                    return 0;
#endif
                }
                if (args[0]=="validate") { Validate(); return 0; }
                var file = Path.Combine(dir,"incoming.exe");
                var data = File.ReadAllBytes(file);
                string hash;
                using(var sha = SHA256.Create()) hash = BitConverter.ToString(sha.ComputeHash(data)).Replace("-","");
                var next = new Release(new Version(1,1,0,0),hash,data.Length);
                Require(Invalid(()=>new Release(next.Version,new string('0',64),data.Length).Verify(file)), "tamper rejection");
                Require(Invalid(()=>new Release(new Version(1,2,0,0),hash,data.Length).Verify(file)), "tag mismatch");
                next.StartInstall(data);
                return 0;
            } catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        }
    }
}
