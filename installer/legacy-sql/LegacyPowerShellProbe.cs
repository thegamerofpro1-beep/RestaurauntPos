using System;
using System.Management.Automation.Runspaces;

internal static class LegacyPowerShellProbe
{
    private static int Main()
    {
        try
        {
            using (Runspace runspace = RunspaceFactory.CreateRunspace())
            {
                runspace.Open();
                using (Pipeline pipeline = runspace.CreatePipeline("$PSVersionTable.PSVersion.ToString()"))
                {
                    System.Collections.ObjectModel.Collection<System.Management.Automation.PSObject> results = pipeline.Invoke();
                    string version = results.Count == 1 ? results[0].ToString() : String.Empty;
                    Console.WriteLine("LegacyPowerShell=" + version);
                    Console.WriteLine("CLR=" + Environment.Version);
                    if (version != "2.0" || Environment.Version.Major != 2) return 1;
                }
            }
            Console.WriteLine("PASS|RealPowerShell2Runspace|NoSQLCommands");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}
