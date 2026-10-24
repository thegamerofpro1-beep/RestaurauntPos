using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.EnterpriseServices.Internal;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

internal static class FixSql2008PowerShell
{
    private const string PayloadHash = "D9812E7BE1F72FF49D73F3179E207AA0000852D9D0EFD92455AD376FAD5D9B7C";
    private const string Engine = @"SOFTWARE\Microsoft\PowerShell\1\PowerShellEngine";
    private const string LegacyRoot = @"SOFTWARE\Microsoft\PowerShell\1";
    private static readonly string[] Libraries = {
        "System.Management.Automation", "Microsoft.PowerShell.Commands.Diagnostics",
        "Microsoft.PowerShell.Commands.Management", "Microsoft.PowerShell.Commands.Utility",
        "Microsoft.PowerShell.ConsoleHost", "Microsoft.PowerShell.Security",
        "Microsoft.WSMan.Management", "Microsoft.WSMan.Runtime", "pspluginwkr" };
    private static string logPath;
    private static bool quiet;
    private sealed class RestartRequiredException : Exception
    {
        internal RestartRequiredException(string message) : base(message) { }
    }

    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            quiet = args.Length == 1 && args[0] == "--apply-quiet";
            if (args.Length == 1 && args[0] == "--check") { Check(); return 0; }
            if (args.Length == 1 && args[0] == "--verify-runtime")
            {
                string temporary = Path.Combine(Path.GetTempPath(), "Hitech-Ps2Probe-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(temporary);
                try { RunProbe(temporary); }
                finally { File.Delete(Path.Combine(temporary, "LegacyPowerShellProbe.exe")); File.Delete(Path.Combine(temporary, "LegacyPowerShellProbeX86.exe")); Directory.Delete(temporary); }
                return 0;
            }
            if (args.Length == 1 && args[0] == "--self-test") { VerifyPayload(); Console.WriteLine("PASS|OfficialPayloadHash|SafeArchivePaths|NoScriptsExecuted"); return 0; }
            if (args.Length > 1 || (args.Length == 1 && args[0] != "--apply" && !quiet)) throw new ArgumentException("Supported options: --check, --self-test, --verify-runtime, --apply, --apply-quiet.");
            if (!Environment.Is64BitOperatingSystem || !Environment.Is64BitProcess) throw new InvalidOperationException("Use this helper on x64 Windows for the x64 SQL Server installer.");
            if (!IsAdmin())
            {
                if (quiet) throw new UnauthorizedAccessException("The unattended dependency repair must be started by an elevated installer.");
                var info = new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, "--apply") {
                    UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden };
                using (var elevated = Process.Start(info)) { elevated.WaitForExit(); return elevated.ExitCode; }
            }
            Apply();
            if (!quiet) MessageBox.Show("The SQL Server 2008 R2 PowerShell dependency repair is complete.\n\nRetry your original SQLEXPRWT_x64_ENU.exe on the new PC. No SQL instance or database was changed.\n\nThis is a temporary workaround. SQL Server 2008 R2 is not supported on Windows 11.\n\nLog: " + logPath,
                "SQL Server legacy dependency repair", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return 0;
        }
        catch (RestartRequiredException ex)
        {
            Log(ex.Message);
            Console.Error.WriteLine(ex.Message);
            if (!quiet) MessageBox.Show(ex.Message, "Restart needed", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return 3010;
        }
        catch (Exception ex)
        {
            Log("FAILED: " + ex);
            Console.Error.WriteLine(ex.Message);
            if (!quiet && !(args.Length == 1 && (args[0] == "--check" || args[0] == "--self-test" || args[0] == "--verify-runtime")))
                MessageBox.Show(ex.Message + "\n\nLog: " + (logPath ?? "No system changes made."), "SQL dependency repair", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }

    private static bool IsAdmin()
    {
        return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
    }

    private static bool Net35Installed()
    {
        using (var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\NET Framework Setup\NDP\v3.5"))
            return key != null && Convert.ToInt32(key.GetValue("Install", 0), CultureInfo.InvariantCulture) == 1;
    }

    private static bool AssembliesInstalled()
    {
        foreach (var name in Libraries)
        {
            try { Assembly.ReflectionOnlyLoad(name + ", Version=1.0.0.0, Culture=neutral, PublicKeyToken=31bf3856ad364e35"); }
            catch { return false; }
        }
        return true;
    }

    private static string ReadPolicy(RegistryView view, string branch)
    {
        using (var hive = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
        using (var key = hive.OpenSubKey(@"SOFTWARE\Microsoft\PowerShell\" + branch + @"\ShellIds\Microsoft.PowerShell"))
            return key == null ? "<missing>" : Convert.ToString(key.GetValue("ExecutionPolicy", "<missing>"), CultureInfo.InvariantCulture);
    }

    private static string Policies()
    {
        return String.Join("|", new[] { ReadPolicy(RegistryView.Registry64, "1"), ReadPolicy(RegistryView.Registry64, "3"),
            ReadPolicy(RegistryView.Registry32, "1"), ReadPolicy(RegistryView.Registry32, "3") });
    }

    private static void Check()
    {
        string version;
        using (var key = Registry.LocalMachine.OpenSubKey(Engine)) version = key == null ? "<missing>" : Convert.ToString(key.GetValue("PowerShellVersion", "<missing>"));
        Console.WriteLine("Admin=" + IsAdmin());
        Console.WriteLine("OS64=" + Environment.Is64BitOperatingSystem);
        Console.WriteLine("Net35=" + Net35Installed());
        Console.WriteLine("LegacyAssemblies=" + AssembliesInstalled());
        Console.WriteLine("LegacyEngineRegistration=" + version);
        Console.WriteLine("ExecutionPolicies=" + Policies());
        Console.WriteLine("SQLInstancesModified=False");
    }

    private static byte[] VerifyPayload()
    {
        byte[] bytes;
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("OfficialPs2Payload"))
        using (var output = new MemoryStream()) { stream.CopyTo(output); bytes = output.ToArray(); }
        using (var sha = SHA256.Create())
            if (BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "") != PayloadHash) throw new InvalidDataException("The official Microsoft compatibility payload checksum does not match.");
        using (var memory = new MemoryStream(bytes))
        using (var archive = new ZipArchive(memory, ZipArchiveMode.Read))
        {
            foreach (var entry in archive.Entries)
            {
                string name = entry.FullName.Replace('\\', '/');
                if (name.StartsWith("/") || name.Contains(":") || name.Split('/').Contains("..")) throw new InvalidDataException("Unsafe archive path.");
            }
        }
        return bytes;
    }

    private static void Apply()
    {
        var payload = VerifyPayload(); // Authenticate the complete official archive before changing the machine.
        string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Hitech Computers", "Sql2008R2Compat", DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 6));
        Directory.CreateDirectory(folder);
        logPath = Path.Combine(folder, "repair.log");
        Log("Official Microsoft KB5065506 temporary mitigation, with execution policies preserved.");
        Log("No SQL setup, instance changes, database restore or database command is executed by this tool.");
        string policyBefore = Policies();
        Log("Execution policies before: " + policyBefore);
        BackupRegistry(folder);
        if (!Net35Installed())
        {
            Log("Enabling .NET Framework 3.5 using Windows servicing.");
            var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "dism.exe"), "/Online /Enable-Feature /FeatureName:NetFx3 /All /NoRestart") {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            using (var process = Process.Start(info))
            {
                var output = process.StandardOutput.ReadToEndAsync(); var errors = process.StandardError.ReadToEndAsync();
                process.WaitForExit(); Log(output.Result); Log(errors.Result);
                if (process.ExitCode == 3010) throw new RestartRequiredException("Windows enabled .NET 3.5 and needs a restart. Restart Windows, then run setup again.");
                if (process.ExitCode != 0 || !Net35Installed()) throw new InvalidOperationException("Windows could not enable .NET 3.5. Check Windows Update or provide matching Windows installation media. See the repair log.");
            }
        }
        string zip = Path.Combine(folder, "ps2DLC.zip"); File.WriteAllBytes(zip, payload);
        string extracted = Path.Combine(folder, "official-package"); ZipFile.ExtractToDirectory(zip, extracted);
        string package = Path.Combine(extracted, "ps2DLC");
        var publish = new Publish();
        foreach (var name in Libraries)
        {
            string path = Path.Combine(package, "Binaries", "amd64", name + ".dll");
            var identity = AssemblyName.GetAssemblyName(path);
            if (identity.Version != new Version(1, 0, 0, 0) || BitConverter.ToString(identity.GetPublicKeyToken()).Replace("-", "").ToLowerInvariant() != "31bf3856ad364e35")
                throw new InvalidDataException("Unexpected Microsoft assembly identity: " + name);
            publish.GacInstall(path); Log("Registered assembly: " + identity.FullName);
        }
        string culture = CultureInfo.InstalledUICulture.Name;
        string resources = Path.Combine(package, "ResourceBinaries", "amd64", culture);
        if (!Directory.Exists(resources)) resources = Path.Combine(package, "ResourceBinaries", "amd64", "en-US");
        foreach (string path in Directory.GetFiles(resources, "*.dll")) { publish.GacInstall(path); Log("Registered resource: " + Path.GetFileName(path)); }
        if (!AssembliesInstalled()) throw new InvalidOperationException("Compatibility assemblies did not verify. No successful legacy-engine marker was written.");
        RegisterEngine();
        if (Policies() != policyBefore) throw new InvalidOperationException("Execution-policy verification failed. Check the registry backup before continuing.");
        RunProbe(folder);
        Log("PASS: Compatibility assemblies and legacy setup registration installed; execution policies unchanged.");
        File.WriteAllText(Path.Combine(folder, "SUCCESS.txt"), "SQL Server PowerShell prerequisite repaired. SQL instances/databases untouched.\r\n", Encoding.UTF8);
    }

    private static void RegisterEngine()
    {
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        using (var hive = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
        using (var previous = hive.OpenSubKey(Engine))
        {
            Version version;
            if (previous != null && Version.TryParse(Convert.ToString(previous.GetValue("PowerShellVersion")), out version) && version > new Version(2, 0))
                throw new InvalidOperationException("A newer legacy-engine registration exists; refusing to replace it.");
        }
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        using (var hive = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
        {
            string system = view == RegistryView.Registry64 ? Environment.SystemDirectory : Environment.GetFolderPath(Environment.SpecialFolder.SystemX86);
            string basePath = Path.Combine(system, "WindowsPowerShell", "v1.0");
            using (var root = hive.CreateSubKey(LegacyRoot)) root.SetValue("Install", 1, RegistryValueKind.DWord);
            using (var engine = hive.CreateSubKey(Engine))
            {
                engine.SetValue("ApplicationBase", basePath);
                engine.SetValue("ConsoleHostAssemblyName", "Microsoft.PowerShell.ConsoleHost, Version=1.0.0.0, Culture=neutral, PublicKeyToken=31bf3856ad364e35, ProcessorArchitecture=msil");
                engine.SetValue("ConsoleHostModuleName", Path.Combine(basePath, "Microsoft.PowerShell.ConsoleHost.dll"));
                engine.SetValue("PowerShellVersion", "2.0");
                engine.SetValue("PSCompatibleVersion", "1.0, 2.0");
                engine.SetValue("RuntimeVersion", "v2.0.50727");
            }
        }
        // No execution-policy, modern PowerShell or SQL Server key is written.
    }

    private static void RunProbe(string folder)
    {
        foreach (string name in new[] { "LegacyPowerShellProbe", "LegacyPowerShellProbeX86" })
        {
            string path = Path.Combine(folder, name + ".exe");
            using (var input = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            using (var output = File.Create(path)) { input.CopyTo(output); }
            var info = new ProcessStartInfo(path) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            using (var process = Process.Start(info))
            {
                var output = process.StandardOutput.ReadToEndAsync(); var errors = process.StandardError.ReadToEndAsync();
                process.WaitForExit(); Console.WriteLine("Probe=" + name); Console.Write(output.Result); Log(output.Result); Log(errors.Result);
                if (process.ExitCode != 0) throw new InvalidOperationException("The genuine PowerShell 2.0/CLR 2 runtime check failed: " + name + ". " + errors.Result);
            }
        }
    }

    private static void BackupRegistry(string folder)
    {
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            using (var hive = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
            using (var key = hive.OpenSubKey(LegacyRoot))
            {
                if (key == null) { File.WriteAllText(Path.Combine(folder, "legacy-key-was-absent-" + view + ".txt"), LegacyRoot); continue; }
            }
            string target = Path.Combine(folder, "PowerShell1-before-" + view + ".reg");
            string parameters = @"export HKLM\SOFTWARE\Microsoft\PowerShell\1 " + (char)34 + target + (char)34 + " /y /reg:" + (view == RegistryView.Registry64 ? "64" : "32");
            var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "reg.exe"), parameters) {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            using (var process = Process.Start(info)) { process.WaitForExit(); if (process.ExitCode != 0) throw new IOException("Could not back up the legacy PowerShell registration: " + view); }
        }
    }

    private static void Log(string message)
    {
        try { if (logPath != null) File.AppendAllText(logPath, DateTime.UtcNow.ToString("O") + " " + message + Environment.NewLine); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
