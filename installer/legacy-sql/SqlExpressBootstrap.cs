using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Security.Principal;
using System.ServiceProcess;
using Microsoft.Win32;

internal static class SqlExpressBootstrap
{
    private const string SqlHash = "C2210394515A96DBA37B88EA3B1E87659AA5984026AB97D0EAA63E7AE42F6F1B";
    private static string log;
    private sealed class Facts
    {
        internal bool X64, Engine, Service, Data, Settings;
        internal readonly List<string> Reasons = new List<string>();
    }

    private static string Decide(Facts facts)
    {
        if (facts.Engine || facts.Service || facts.Data || facts.Settings) return "PRESERVE_EXISTING";
        return facts.X64 ? "INSTALL_FRESH" : "X64_REQUIRED";
    }

    private static int Main(string[] args)
    {
        try
        {
            if (args.Length == 1 && args[0] == "--self-test") { SelfTest(); return 0; }
            if (args.Length == 3 && args[0] == "--plan")
            {
                var facts = Inspect(args[1], args[2]);
                Console.WriteLine("PLAN=" + Decide(facts));
                Console.WriteLine(String.Join(Environment.NewLine, facts.Reasons));
                return 0;
            }
            if (args.Length != 6 || args[0] != "--ensure") throw new ArgumentException("Use --plan <app-dir> <legacy-dir>, --self-test, or --ensure <sql-exe> <repair-exe> <app-dir> <legacy-dir> <log-file>.");
            log = Path.GetFullPath(args[5]); Directory.CreateDirectory(Path.GetDirectoryName(log));
            var state = Inspect(args[3], args[4]);
            string decision = Decide(state);
            Write("PLAN=" + decision + "; " + String.Join("; ", state.Reasons));
            if (decision == "PRESERVE_EXISTING")
            {
                Write("Existing deployment preserved. No PowerShell repair, SQL setup, service action or database connection was attempted.");
                return 0;
            }
            if (decision != "INSTALL_FRESH") throw new InvalidOperationException("The bundled SQL installer requires x64 Windows. No existing SQL installation was changed.");
            if (!new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator)) throw new UnauthorizedAccessException("Administrator installation is required.");
            CheckSqlPayload(args[1]);
            int repair = Run(args[2], "--apply-quiet");
            if (repair == 3010) { Write("RESTART_REQUIRED_BEFORE_SQL=True"); return 3010; }
            if (repair != 0) throw new InvalidOperationException("The legacy SQL PowerShell prerequisite failed. Review the SQL prerequisite log; no SQL setup was started.");
            // Recheck immediately before installation in case another setup/configuration appeared.
            if (Decide(Inspect(args[3], args[4])) != "INSTALL_FRESH") { Write("A deployment appeared during preparation; SQL setup skipped."); return 0; }
            string account = WindowsIdentity.GetCurrent().Name;
            string serviceAccount = new SecurityIdentifier(WellKnownSidType.NetworkServiceSid, null).Translate(typeof(NTAccount)).Value;
            string parameters = BuildArguments(account, serviceAccount);
            Write("Installing a NEW SQLEXPRESS engine and management tools with Windows authentication. No SQL password, restore, upgrade, repair or uninstall command is used.");
            int result = Run(args[1], parameters);
            CaptureSqlSummary();
            if (result != 0 && result != 3010) throw new InvalidOperationException("SQL Server setup failed with exit code " + result + ". See the SQL summary and setup logs. No automatic uninstall or database cleanup will be attempted.");
            if (!HasTargetInstance())
            {
                if (result == 3010) { Write("RESTART_REQUIRED_BEFORE_SQL=True"); return 3010; }
                throw new InvalidOperationException("SQL setup did not register SQLEXPRESS. Existing files are retained; setup cannot claim success.");
            }
            if (result == 3010) { Write("RESTART_REQUIRED_AFTER_SQL=True"); return 3010; }
            using (var connection = new SqlConnection("Data Source=.\\SQLEXPRESS;Initial Catalog=master;Integrated Security=True;Connect Timeout=30;Application Name=RestaurantPOS14NewSqlValidation"))
            {
                connection.Open();
                using (var command = new SqlCommand("SELECT SERVERPROPERTY('ProductVersion')", connection)) Write("New SQL engine verified: " + Convert.ToString(command.ExecuteScalar()));
            }
            Write("SUCCESS: Fresh SQL engine ready. Customer backups were not restored or modified. Select the latest backup through the app's database setup.");
            return 0;
        }
        catch (Exception ex) { Write("FAILED: " + ex.Message); Console.Error.WriteLine(ex.Message); return 1; }
    }

    private static string BuildArguments(string account, string serviceAccount)
    {
        if (account.IndexOf('"') >= 0 || serviceAccount.IndexOf('"') >= 0) throw new ArgumentException("Invalid Windows account name.");
        return "/Q /ACTION=Install /FEATURES=SQLENGINE,SSMS /INSTANCENAME=SQLEXPRESS " +
            "/SQLSVCACCOUNT=\"" + serviceAccount + "\" /SQLSVCSTARTUPTYPE=Automatic " +
            "/SQLSYSADMINACCOUNTS=\"" + account + "\" /ADDCURRENTUSERASSQLADMIN=True " +
            "/SQLCOLLATION=SQL_Latin1_General_CP1_CI_AS /TCPENABLED=0 /NPENABLED=0 /IACCEPTSQLSERVERLICENSETERMS";
    }

    private static Facts Inspect(string app, string legacy)
    {
        var facts = new Facts { X64 = Environment.Is64BitOperatingSystem };
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        using (var hive = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
        using (var key = hive.OpenSubKey(@"SOFTWARE\Microsoft\Microsoft SQL Server\Instance Names\SQL"))
        {
            if (key != null && key.GetValueNames().Length > 0) { facts.Engine = true; facts.Reasons.Add("Registered SQL engine found (" + view + ")."); }
        }
        foreach (var service in ServiceController.GetServices())
        using (service)
        {
            if (service.ServiceName.Equals("MSSQLSERVER", StringComparison.OrdinalIgnoreCase) || service.ServiceName.StartsWith("MSSQL$", StringComparison.OrdinalIgnoreCase))
            { facts.Service = true; facts.Reasons.Add("Existing SQL service retained: " + service.ServiceName); }
        }
        foreach (string programFiles in new[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) }.Distinct())
        {
            string sqlRoot = Path.Combine(programFiles, "Microsoft SQL Server");
            if (!Directory.Exists(sqlRoot)) continue;
            foreach (var directory in Directory.GetDirectories(sqlRoot, "MSSQL*", SearchOption.TopDirectoryOnly))
            {
                if (File.Exists(Path.Combine(directory, "MSSQL", "DATA", "master.mdf")) || File.Exists(Path.Combine(directory, "DATA", "master.mdf")))
                { facts.Data = true; facts.Reasons.Add("Existing SQL data directory retained."); }
            }
        }
        foreach (string path in ConnectionMarkers(app, legacy))
            if (File.Exists(path)) { facts.Settings = true; facts.Reasons.Add("Existing POS connection/settings retained: " + Path.GetFileName(path)); }
        return facts;
    }

    private static IEnumerable<string> ConnectionMarkers(string app, string legacy)
    {
        foreach (string folder in new[] { app, legacy })
        {
            yield return Path.Combine(folder, "SQLSettings.dat");
            yield return Path.Combine(folder, "RestaurantPOS14.exe.config.legacy");
            yield return Path.Combine(folder, "appsettings.json");
        }
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "RestaurantPOS14", "settings.json");
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RestaurantPOS14", "terminal.settings.json");
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RestaurantPOS14", "secrets.dpapi.json");
    }

    private static bool HasTargetInstance()
    {
        using (var hive = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
        using (var key = hive.OpenSubKey(@"SOFTWARE\Microsoft\Microsoft SQL Server\Instance Names\SQL")) return key != null && key.GetValue("SQLEXPRESS") != null;
    }

    private static void CheckSqlPayload(string path)
    {
        using (var input = File.OpenRead(path))
        using (var sha = SHA256.Create())
            if (BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "") != SqlHash) throw new InvalidDataException("The bundled original SQL Server installer checksum is invalid.");
    }

    private static int Run(string path, string args)
    {
        var info = new ProcessStartInfo(path, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        using (var process = Process.Start(info))
        {
            var output = process.StandardOutput.ReadToEndAsync(); var errors = process.StandardError.ReadToEndAsync();
            process.WaitForExit(); Write(output.Result); Write(errors.Result); Write("Process exit: " + Path.GetFileName(path) + "=" + process.ExitCode);
            return process.ExitCode;
        }
    }

    private static void CaptureSqlSummary()
    {
        foreach (var root in new[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) }.Distinct())
        {
            string summary = Path.Combine(root, "Microsoft SQL Server", "100", "Setup Bootstrap", "Log", "Summary.txt");
            if (File.Exists(summary) && log != null) File.Copy(summary, Path.Combine(Path.GetDirectoryName(log), "sql2008_setup_summary.txt"), true);
        }
    }

    private static void Write(string message)
    {
        if (String.IsNullOrEmpty(message)) return;
        Console.WriteLine(message);
        if (log != null) File.AppendAllText(log, DateTime.UtcNow.ToString("O") + " " + message + Environment.NewLine);
    }

    private static void SelfTest()
    {
        int count = 0;
        for (int bits = 0; bits < 32; bits++)
        {
            var facts = new Facts { X64 = (bits & 1) != 0, Engine = (bits & 2) != 0, Service = (bits & 4) != 0, Data = (bits & 8) != 0, Settings = (bits & 16) != 0 };
            string expected = (bits & 30) != 0 ? "PRESERVE_EXISTING" : ((bits & 1) != 0 ? "INSTALL_FRESH" : "X64_REQUIRED");
            if (Decide(facts) != expected) throw new InvalidOperationException("Preservation matrix failure.");
            count++;
        }
        string args = BuildArguments("TEST\\Cashier", "NT AUTHORITY\\NETWORK SERVICE");
        if (args.Contains("SAPWD") || args.Contains("SECURITYMODE=SQL") || args.Contains("SkipRules") || !args.Contains("/ACTION=Install") || !args.Contains("SQLENGINE,SSMS")) throw new InvalidOperationException("Unsafe SQL command plan.");
        Console.WriteLine("PASS|SqlDeploymentPolicy|Scenarios=" + count + "|WindowsAuthentication|NoUpgradeRepairRestoreUninstall");
    }
}
