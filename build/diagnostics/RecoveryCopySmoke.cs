using System;
using System.Data.SqlClient;
using System.IO;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;

internal static class RecoveryCopySmoke
{
    private static int checks;
    private static void Main()
    {
        string source = "CodexRecoverySource_" + Guid.NewGuid().ToString("N");
        string directory = Path.Combine(Path.GetTempPath(), source);
        Directory.CreateDirectory(directory);
        var access = Directory.GetAccessControl(directory);
        access.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkServiceSid, null), FileSystemRights.Modify, InheritanceFlags.ObjectInherit | InheritanceFlags.ContainerInherit, PropagationFlags.None, AccessControlType.Allow));
        Directory.SetAccessControl(directory, access);
        string backup = Path.Combine(directory, "customer's backup.bak");
        string connectionString = @"Data Source=.\SQLEXPRESS;Initial Catalog=master;Integrated Security=True;Pooling=False;Connect Timeout=10";
        RecoveryPlan plan = null;
        using (var master = new SqlConnection(connectionString))
        {
            master.Open();
            try
            {
                Execute(master, "CREATE DATABASE [" + source + "]");
                Execute(master, "CREATE TABLE [" + source + "].dbo.History(ID int PRIMARY KEY,Note nvarchar(100)); INSERT [" + source + "].dbo.History VALUES(7,N'Customer record')");
                Backup(master, source, backup);
                string sourceBefore = Snapshot(master, source);
                string backupBefore = Hash(backup);
                plan = RecoveryCopyEngine.Prepare(connectionString, backup, source, 1, directory);
                Assert(Snapshot(master, source) == sourceBefore, "Planning changed source");
                Assert(Convert.ToInt32(Scalar(master, "SELECT COUNT(*) FROM sys.databases WHERE name='" + plan.TargetDatabase + "'")) == 0, "Plan created a database");
                foreach (var file in plan.Files) Assert(!File.Exists(file.Destination), "Plan created a destination file");
                Assert(plan.Describe().Contains("NOT EXECUTED"), "Plan does not distinguish writes");

                string destination = plan.Files[0].Destination;
                File.WriteAllText(destination, "preserve existing file");
                string sentinel = Hash(destination);
                Refuses(() => RecoveryCopyEngine.Execute(plan, null), "destination file already exists");
                Assert(Hash(destination) == sentinel, "Existing destination bytes changed");
                File.Delete(destination);

                string target = plan.TargetDatabase;
                plan.TargetDatabase = source;
                Refuses(() => RecoveryCopyEngine.Execute(plan, null), "generated recovery-copy name");
                plan.TargetDatabase = target;
                string originalDestination = plan.Files[0].Destination;
                plan.Files[0].Destination = plan.Files[0].Original;
                Refuses(() => RecoveryCopyEngine.Execute(plan, null), "isolated recovery copy");
                plan.Files[0].Destination = originalDestination;

                string report = RecoveryCopyEngine.Execute(plan, null);
                Assert(report.Contains("RECOVERY COPY READY"), "Recovery/integrity validation failed");
                Assert(report.Contains("CHECKDB found 0 allocation errors and 0 consistency errors"), "Clean CHECKDB not captured");
                Assert(Convert.ToString(Scalar(master, "SELECT Note FROM [" + plan.TargetDatabase + "].dbo.History WHERE ID=7")) == "Customer record", "Restored rows differ");
                Assert(sourceBefore == Snapshot(master, source), "Original database metadata/records changed");
                Assert(backupBefore == Hash(backup), "Backup bytes changed");
                Refuses(() => RecoveryCopyEngine.Execute(plan, null), "recovery database already exists");

                var changed = RecoveryCopyEngine.Prepare(connectionString, backup, source, 1, directory);
                Execute(master, "INSERT [" + source + "].dbo.History VALUES(8,N'New source row')");
                Backup(master, source, backup);
                Refuses(() => RecoveryCopyEngine.Execute(changed, null), "backup changed");
                Assert(Convert.ToInt32(Scalar(master, "SELECT COUNT(*) FROM sys.databases WHERE name='" + changed.TargetDatabase + "'")) == 0, "Changed backup created target");
                Assert(Convert.ToInt32(Scalar(master, "SELECT COUNT(*) FROM [" + plan.TargetDatabase + "].dbo.History")) == 1, "Repeat/changed backup altered existing recovery copy");
                Console.WriteLine("PASS|SeparateRecoveryCopy|Checks=" + checks + "|SQL2008R2|PlanReadOnly|NoOverwrite|ChangedBackupRefused|OriginalRowsAndBackupPreserved|RestoreAndFullCheckDB|NoActivation");
            }
            finally
            {
                if (plan != null) Drop(master, plan.TargetDatabase, "^CodexRecoveryCopy_[a-f0-9]{32}$");
                Drop(master, source, "^CodexRecoverySource_[a-f0-9]{32}$");
                if (Directory.GetParent(directory).FullName.TrimEnd('\\') != Path.GetTempPath().TrimEnd('\\') || Path.GetFileName(directory) != source) throw new InvalidOperationException("Refusing test directory cleanup");
                File.Delete(backup);
                Directory.Delete(directory, false);
            }
        }
    }
    private static void Backup(SqlConnection connection, string source, string path)
    {
        using (var command = new SqlCommand("BACKUP DATABASE [" + source + "] TO DISK=@path WITH COPY_ONLY,INIT", connection) { CommandTimeout = 120 }) { command.Parameters.AddWithValue("@path", path); command.ExecuteNonQuery(); }
    }
    private static string Snapshot(SqlConnection connection, string name) { return Convert.ToString(Scalar(connection, "SELECT database_id,create_date,state_desc FROM sys.databases WHERE name='" + name + "' FOR XML PATH('db')")) + Convert.ToString(Scalar(connection, "SELECT * FROM [" + name + "].dbo.History ORDER BY ID FOR XML PATH('row')")); }
    private static string Hash(string path) { using (var hash = SHA256.Create()) using (var stream = File.OpenRead(path)) return Convert.ToBase64String(hash.ComputeHash(stream)); }
    private static object Scalar(SqlConnection connection, string sql) { using (var command = new SqlCommand(sql, connection) { CommandTimeout = 60 }) return command.ExecuteScalar(); }
    private static void Execute(SqlConnection connection, string sql) { using (var command = new SqlCommand(sql, connection) { CommandTimeout = 60 }) command.ExecuteNonQuery(); }
    private static void Refuses(Action action, string expected) { bool blocked = false; try { action(); } catch (InvalidOperationException ex) { blocked = ex.Message.IndexOf(expected,StringComparison.OrdinalIgnoreCase) >= 0; } Assert(blocked,"Missing protection: " + expected); }
    private static void Assert(bool condition, string message) { checks++; if (!condition) throw new InvalidOperationException(message); }
    private static void Drop(SqlConnection connection, string name, string pattern) { if (!System.Text.RegularExpressions.Regex.IsMatch(name,pattern)) throw new InvalidOperationException("Refusing non-fixture cleanup"); Execute(connection, "IF DB_ID('" + name + "') IS NOT NULL BEGIN ALTER DATABASE [" + name + "] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [" + name + "] END"); }
}
