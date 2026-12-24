using System;
using System.Text;
using System.IO;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace Wavekeep {
    // Launch programs directly and quote Windows command line arguments, including metadata.
    static class Runner {
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode)] static extern IntPtr CreateJobObject(IntPtr attr, string name);
        [DllImport("kernel32.dll")] static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
        [DllImport("kernel32.dll")] static extern bool TerminateJobObject(IntPtr job, uint code);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
        static string Quote(string s) {
            var b = new StringBuilder("\""); int slashes = 0;
            foreach (char ch in s) {
                if (ch == '\\') { slashes++; continue; }
                if (ch == '"') b.Append('\\', 2 * slashes + 1);
                else b.Append('\\', slashes);
                b.Append(ch);
                slashes = 0;
            }
            return b.Append('\\', slashes * 2).Append('"').ToString();
        }

        public static string Run(string program, IEnumerable<string> args, string cwd,
                CancellationToken token, Action<string> onLine, int timeoutSeconds) {
            token.ThrowIfCancellationRequested();
            using (var proc = new Process()) {
                var info = new ProcessStartInfo(program, String.Join(" ", args.Select(Quote))) {
                    WorkingDirectory = cwd, UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardOutput = true, RedirectStandardError = true,
                    StandardOutputEncoding = new UTF8Encoding(false), StandardErrorEncoding = new UTF8Encoding(false)
                };
                info.EnvironmentVariables["DENO_NO_UPDATE_CHECK"] = "1";
                info.EnvironmentVariables["NO_COLOR"] = "1";
                proc.StartInfo = info;
                var output = new StringBuilder();
                var errors = new StringBuilder();
                var sync = new object();
                Exception readError = null;
                Action<string,bool> read = (line, err) => {
                    if (line == null) return;
                    lock (sync) {
                        var buf = err ? errors : output;
                        if (buf.Length > 16384) buf.Remove(0, 8192);
                        buf.AppendLine(line);
                        try { if (onLine != null) onLine(line); }
                        catch (Exception ex) { readError = ex; }
                    }
                };
                proc.OutputDataReceived += (s, e) => read(e.Data, false);
                proc.ErrorDataReceived += (s, e) => read(e.Data, true);
                IntPtr job = CreateJobObject(IntPtr.Zero, null);
                bool attached = false;
                Action stop = () => {
                    if (attached) TerminateJobObject(job, 1);
                    try { if (!proc.HasExited) proc.Kill(); } catch { }
                };
                try {
                    proc.Start();
                    attached = job != IntPtr.Zero && AssignProcessToJobObject(job, proc.Handle);
                    proc.BeginOutputReadLine();
                    proc.BeginErrorReadLine();
                    using (token.Register(stop)) {
                        bool timedOut = !proc.WaitForExit(1000 * timeoutSeconds);
                        if (timedOut) stop();
                        proc.WaitForExit();
                        token.ThrowIfCancellationRequested();
                        if (timedOut) throw new TimeoutException("The operation timed out. Check your connection and try again.");
                    }
                    if (proc.ExitCode != 0) {
                        string detail = (errors.Length > 0 ? errors : output).ToString().Trim();
                        throw new InvalidOperationException(detail.Length == 0 ?
                            Path.GetFileName(program) + " stopped with code " + proc.ExitCode : detail);
                    }
                    if (readError != null) throw readError;
                    return output.ToString().Trim();
                } finally { if (job != IntPtr.Zero) CloseHandle(job); }
            }
        }
    }
}
