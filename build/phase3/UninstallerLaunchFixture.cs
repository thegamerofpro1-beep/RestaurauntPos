using System;
using System.IO;

// Harmless executable for testing a real launch from an unquoted path containing spaces.
internal static class UninstallerLaunchFixture
{
    private static int Main(string[] args)
    {
        string directory = Path.GetDirectoryName(typeof(UninstallerLaunchFixture).Assembly.Location);
        if (args.Length != 1 || Path.GetFullPath(args[0]) != Path.Combine(directory, "launched.txt")) return 2;
        File.WriteAllText(args[0], "PASS: fixture launched; no uninstall or SQL action");
        return 0;
    }
}
