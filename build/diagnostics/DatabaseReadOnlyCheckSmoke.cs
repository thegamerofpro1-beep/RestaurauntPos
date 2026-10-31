using System;
using System.Data.SqlClient;
using System.IO;
using System.Security.Cryptography;
using System.Security.AccessControl;
using System.Security.Principal;

internal static class DatabaseReadOnlyCheckSmoke
{
    private static int checks;
    private static void Main()
    {
        string name = "CodexBackupCheck_" + Guid.NewGuid().ToString("N");
        string path = null;
        string cs = @"Data Source=.\SQLEXPRESS;Initial Catalog=master;Integrated Security=True;Pooling=False;Connect Timeout=10";
        using (var connection = new SqlConnection(cs))
        {
            connection.Open();
            try
            {
                Execute(connection, "CREATE DATABASE [" + name + "]");
                Execute(connection, "CREATE TABLE [" + name + "].dbo.History(ID int,Note nvarchar(100)); INSERT [" + name + "].dbo.History VALUES(7,N'Customer marker')");
                // Development SQL service is NetworkService. Grant it access only to this new test folder.
                string directory = Path.Combine(Path.GetTempPath(), name);
                Directory.CreateDirectory(directory);
                var access = Directory.GetAccessControl(directory);
                access.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkServiceSid, null), FileSystemRights.Modify, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
                Directory.SetAccessControl(directory, access);
                path = Path.Combine(directory, name + "_quote's.bak");
                foreach (string mode in new[] { "INIT", "NOINIT" })
                using (var command = new SqlCommand("BACKUP DATABASE [" + name + "] TO DISK=@path WITH COPY_ONLY," + mode, connection))
                {
                    command.Parameters.AddWithValue("@path", path);
                    command.CommandTimeout = 120;
                    command.ExecuteNonQuery();
                }
                string before = Snapshot(connection, name);
                string hash = Digest(path);
                string report = DatabaseReadOnlyCheck.Inspect(cs, name);
                Assert(report.Contains("Database state: ONLINE"), "Metadata report failed");
                Assert(report.Contains("SQL sysadmin: 1"), "SQL visibility flags missing");
                string backup = DatabaseReadOnlyCheck.InspectBackup(cs, name, path);
                Assert(backup.Contains("Set 1:") && backup.Contains("Set 2:"), "Appended backup set omitted");
                Assert(backup.Contains("Inspecting newest completed full backup for requested database: set 2"), "Newest full backup selection failed");
                Assert(backup.Contains("VERIFYONLY succeeded for set 2"), "2008 R2 backup verification failed");
                Assert(backup.Contains("original location="), "Backup file list missing");
                Assert(DatabaseReadOnlyCheck.InspectBackup(cs, name + "_mismatch", path).Contains("No completed full backup"), "Mismatched database was accepted");
                Assert(DatabaseReadOnlyCheck.InspectBackup(cs, name, path + ".missing").Contains("Backup inspection SQL error"), "Missing backup error was hidden");
                Execute(connection, "ALTER DATABASE [" + name + "] SET OFFLINE WITH ROLLBACK IMMEDIATE");
                Assert(DatabaseReadOnlyCheck.Inspect(cs, name).Contains("Database state: OFFLINE"), "Offline metadata check failed");
                Assert(Convert.ToString(Scalar(connection, "SELECT state_desc FROM sys.databases WHERE name='" + name + "'")) == "OFFLINE", "Diagnostic changed offline state");
                Execute(connection, "ALTER DATABASE [" + name + "] SET ONLINE");
                Assert(before == Snapshot(connection, name), "Database records/identity changed");
                Assert(hash == Digest(path), "Backup bytes changed");
                Console.WriteLine("PASS|DatabaseAndBackupReadOnlyCheck|Checks=" + checks + "|SQL2008R2|MultipleBackupSets|QuotedPath|MissingAndMismatchedBackup|OnlineOfflineMetadata|DatabaseAndBackupUnchanged");
            }
            finally
            {
                if (!System.Text.RegularExpressions.Regex.IsMatch(name, "^CodexBackupCheck_[a-f0-9]{32}$")) throw new InvalidOperationException("Invalid cleanup prefix");
                Execute(connection, "IF DB_ID('" + name + "') IS NOT NULL BEGIN ALTER DATABASE [" + name + "] SET ONLINE; ALTER DATABASE [" + name + "] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [" + name + "] END");
                if (path != null && Path.GetFileName(path) == name + "_quote's.bak" && Path.GetDirectoryName(path) == Path.Combine(Path.GetTempPath(), name))
                {
                    File.Delete(path);
                    Directory.Delete(Path.GetDirectoryName(path), false);
                }
            }
        }
    }
    private static string Snapshot(SqlConnection connection, string name)
    {
        return Convert.ToString(Scalar(connection, "SELECT database_id,create_date,state_desc,user_access_desc FROM sys.databases WHERE name='" + name + "' FOR XML PATH('db')")) +
            Convert.ToString(Scalar(connection, "SELECT * FROM [" + name + "].dbo.History ORDER BY ID FOR XML PATH('row')"));
    }
    private static string Digest(string path) { using (var hash = SHA256.Create()) using (var stream = File.OpenRead(path)) return Convert.ToBase64String(hash.ComputeHash(stream)); }
    private static object Scalar(SqlConnection connection, string sql) { using (var command = new SqlCommand(sql, connection)) return command.ExecuteScalar(); }
    private static void Execute(SqlConnection connection, string sql) { using (var command = new SqlCommand(sql, connection) { CommandTimeout = 60 }) command.ExecuteNonQuery(); }
    private static void Assert(bool condition, string message) { checks++; if (!condition) throw new InvalidOperationException(message); }
}
