using System;
using System.IO;
using System.Threading;

// Harmless process-name fixture for the read-only installer test; never runs POS/SQL code.
internal static class InstallerProcessFixture
{
    private static void Main(string[] args)
    {
        if (args.Length != 2) throw new ArgumentException("Expected ready and stop marker paths.");
        File.WriteAllText(args[0], System.Diagnostics.Process.GetCurrentProcess().Id.ToString());
        for (int i = 0; i < 300 && !File.Exists(args[1]); i++) Thread.Sleep(100);
    }
}
