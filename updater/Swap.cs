using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Windows.Forms;

// Small, standalone replacement worker embedded in fileshrd.exe. The destination
// comes only from the running fileshrd process, never from a URL or path argument.
static class Swap {
    static string Digest(string path) {
        using (var stream = File.OpenRead(path))
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
    }
    static bool Equal(string x, string y) { return String.Equals(x,y,StringComparison.OrdinalIgnoreCase); }
    static Process Start(string path, string args) {
        return Process.Start(new ProcessStartInfo(path,args) {
            // Do not attach the restarted process to a console that may be closing.
            WorkingDirectory = Path.GetDirectoryName(path), UseShellExecute = false,
            CreateNoWindow = true
        });
    }
    static void Replace(string source, string destination, string backup) {
        for (int i=0; ; i++) {
            try { File.Replace(source, destination, backup, true); return; }
            catch (IOException) { if (i >= 30) throw; }
            catch (UnauthorizedAccessException) { if (i >= 30) throw; }
            Thread.Sleep(150);
        }
    }
    static void Report(string text) {
#if TEST_WORKER
        File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "test-status"), text);
#else
        MessageBox.Show(text, "fileshrd update", MessageBoxButtons.OK, MessageBoxIcon.Warning);
#endif
    }

    [STAThread]
    static int Main(string[] args) {
        int pid; Guid job; Version version;
        if (args.Length != 4 || !Int32.TryParse(args[0], out pid) ||
            !Guid.TryParseExact(args[1],"N",out job) || !Version.TryParse(args[3], out version)) return 2;
        string key = job.ToString("N");
        string directory = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
        if (Path.GetFileName(directory) != key) return 2;
        string target=null, staged=null, backup=null, oldHash=null;
        bool copied=false, handoff=false, swapped=false;
        try {
            using (var parent = Process.GetProcessById(pid))
            using (var ready = EventWaitHandle.OpenExisting(@"Local\fileshrdReady-" + key)) {
                target = parent.MainModule.FileName;
                var oldName = AssemblyName.GetAssemblyName(target);
                if (oldName.Name != "fileshrd" || oldName.Version >= version ||
                    !Equal(Path.GetExtension(target),".exe")) return 3;
                oldHash = Digest(target);
                string basePath = Path.Combine(Path.GetDirectoryName(target), ".fileshrd-" + key);
                staged = basePath + ".new";
                backup = basePath + ".old";
                File.Copy(Path.Combine(directory, "candidate.bin"), staged, false);
                copied=true;
                if (!Equal(Digest(staged),args[2])) return 3;
                var next = AssemblyName.GetAssemblyName(staged);
                if (next.Name != oldName.Name || next.Version != version) return 3;
                ready.Set();
                handoff=true;
                if (!parent.WaitForExit(30000)) return 4;
            }
            if (!Equal(Digest(target),oldHash) || !Equal(Digest(staged), args[2]))
                throw new IOException("A file changed while the update was being prepared.");
            Replace(staged, target, backup);
            swapped=true;
            using (var started = new EventWaitHandle(false,EventResetMode.ManualReset,@"Local\fileshrdStarted-" + key))
            using (var app = Start(target,"--updated " + key)) {
                for (int attempt=0; attempt<300; ++attempt) {
                    if (started.WaitOne(100)) {
                        try { File.Delete(backup); } catch (Exception) { }
                        return 0;
                    }
                    if (app.HasExited) throw new IOException("The new version exited before its window opened.");
                }
                Report("Startup is taking longer than expected. The previous version is saved at\n" + backup);
                return 5;
            }
        } catch (Exception ex) {
            if (!handoff) return 6;
            string outcome = "The update could not be completed.\n" + ex.Message;
            if (swapped) {
                try {
                    if (!Equal(Digest(backup),oldHash) || !Equal(Digest(target),args[2]))
                        throw new IOException("An update file changed.");
                    Replace(backup, target, null);
                    outcome += "\nThe previous version was restored.";
                } catch (Exception) {
                    Report(outcome + "\nThe backup is at\n" + backup);
                    return 7;
                }
            }
            try {
                if (Equal(Digest(target),oldHash)) {
                    using (var restored = Start(target,"")) {
                        if (restored.WaitForExit(1000) && restored.ExitCode!=0)
                            outcome += "\nReopen the previous version manually.";
                    }
                } else outcome += "\nThe file changed. Reopen it manually.";
            } catch (Exception restart) { outcome += "\nCould not restart automatically. " + restart.Message; }
            Report(outcome);
            return 8;
        } finally {
            if (copied) try { File.Delete(staged); } catch (Exception) { }
        }
    }
}
