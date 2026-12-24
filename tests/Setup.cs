using System;
using System.IO;
using System.Threading;
namespace Fileshrd {
    class Setup {
        static int Main(string[] args) {
            try {
                Tools.Home = Path.GetFullPath(args[0]);
                Tools.Prepare(CancellationToken.None, Console.WriteLine);
                if (!Tools.Ready || Tools.Matches(Path.Combine(Tools.Bin, "ffmpeg.exe"), "0000"))
                    throw new InvalidDataException("Installation check failed");
                Console.WriteLine("Tool setup passed.");
                return 0;
            } catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }
    }
}
