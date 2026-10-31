using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.IO;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;

internal static class RecoveryActivationSmoke
{
    private static int checks;
    private static void Main()
    {
        string source = "CodexRecoverySource_" + Guid.NewGuid().ToString("N");
        string target = "CodexActivation_" + Guid.NewGuid().ToString("N");
        string directory = Path.Combine(Path.GetTempPath(), source);
        Directory.CreateDirectory(directory);
        var acl = Directory.GetAccessControl(directory);
        acl.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkServiceSid,null),FileSystemRights.Modify,InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,PropagationFlags.None,AccessControlType.Allow));
        Directory.SetAccessControl(directory,acl);
        string backup = Path.Combine(directory,"customer-backup.bak");
        string cs = @"Data Source=.\SQLEXPRESS;Initial Catalog=master;Integrated Security=True;Pooling=False";
        RecoveryPlan recovery = null;
        using (var master = new SqlConnection(cs))
        {
            master.Open();
            try
            {
                Execute(master,"CREATE DATABASE [" + source + "]");
                Execute(master,"CREATE TABLE [" + source + "].dbo.History(ID int PRIMARY KEY,Note nvarchar(100)); INSERT [" + source + "].dbo.History VALUES(1,N'Preserved source row')");
                using (var command = new SqlCommand("BACKUP DATABASE [" + source + "] TO DISK=@path WITH COPY_ONLY,INIT",master)) { command.Parameters.AddWithValue("@path",backup); command.ExecuteNonQuery(); }
                string backupHash = Hash(backup), original = History(master,source);
                recovery = RecoveryCopyEngine.Prepare(cs,backup,source,1,directory);
                Assert(RecoveryCopyEngine.Execute(recovery,null).Contains("RECOVERY COPY READY"),"Test recovery fixture failed");
                var rows = new Dictionary<string,long> { {"History",1} };
                string date = recovery.Finished.ToString("yyyy-MM-dd HH:mm:ss");
                string machine = Environment.MachineName, instance = "SQLEXPRESS";
                Refuses(() => RecoveryActivationEngine.Prepare("DefinitelyAnotherMachine",instance,recovery.TargetDatabase,target,date,rows),"intended customer SQL PC");
                Refuses(() => RecoveryActivationEngine.Prepare(machine,instance,source,target,date,rows),"reviewed recovery copy");
                Refuses(() => RecoveryActivationEngine.Prepare(machine,instance,recovery.TargetDatabase,"RPOS_DB",date,rows),"reviewed recovery copy");
                Refuses(() => RecoveryActivationEngine.Prepare(machine,instance,recovery.TargetDatabase,target,"2000-01-01 00:00:00",rows),"Restore history");
                Refuses(() => RecoveryActivationEngine.Prepare(machine,instance,recovery.TargetDatabase,target,date,new Dictionary<string,long> { {"History",99} }),"Record count differs");

                Execute(master,"ALTER DATABASE [" + recovery.TargetDatabase + "] SET OFFLINE WITH ROLLBACK IMMEDIATE");
                Refuses(() => RecoveryActivationEngine.Prepare(machine,instance,recovery.TargetDatabase,target,date,rows),"ONLINE, MULTI_USER");
                Assert(Convert.ToString(Scalar(master,"SELECT state_desc FROM sys.databases WHERE name='" + recovery.TargetDatabase + "'")) == "OFFLINE","Guard changed offline state");
                Execute(master,"ALTER DATABASE [" + recovery.TargetDatabase + "] SET ONLINE");

                Execute(master,"CREATE DATABASE [" + target + "]");
                Execute(master,"CREATE TABLE [" + target + "].dbo.Keep(ID int); INSERT [" + target + "].dbo.Keep VALUES(43)");
                Refuses(() => RecoveryActivationEngine.Prepare(machine,instance,recovery.TargetDatabase,target,date,rows),"already exists");
                Assert(Convert.ToInt32(Scalar(master,"SELECT ID FROM [" + target + "].dbo.Keep")) == 43,"Existing target records changed");
                Drop(master,target,"^CodexActivation_[a-f0-9]{32}$");

                var plan = RecoveryActivationEngine.Prepare(machine,instance,recovery.TargetDatabase,target,date,rows);
                Assert(Convert.ToInt32(Scalar(master,"SELECT COUNT(*) FROM sys.databases WHERE name='" + target + "'")) == 0,"Planning renamed a catalog");
                string before = History(master,recovery.TargetDatabase);
                var busyBuilder = new SqlConnectionStringBuilder(cs) { InitialCatalog = recovery.TargetDatabase, Pooling = false };
                using (var busy = new SqlConnection(busyBuilder.ConnectionString))
                {
                    busy.Open();
                    bool refusedBusy = false;
                    try { RecoveryActivationEngine.Execute(plan); } catch (SqlException) { refusedBusy = true; }
                    Assert(refusedBusy,"Activation failed to refuse an active connection");
                    Assert(Convert.ToInt32(Scalar(busy,"SELECT COUNT(*) FROM dbo.History")) == 1,"Other connection was killed or rolled back");
                }
                Assert(History(master,recovery.TargetDatabase) == before,"Busy activation changed recovery rows");

                Execute(master,"INSERT [" + recovery.TargetDatabase + "].dbo.History VALUES(2,N'Changed since review')");
                Refuses(() => RecoveryActivationEngine.Execute(plan),"Record count differs");
                Execute(master,"DELETE [" + recovery.TargetDatabase + "].dbo.History WHERE ID=2");
                plan = RecoveryActivationEngine.Prepare(machine,instance,recovery.TargetDatabase,target,date,rows);
                int identity = Convert.ToInt32(Scalar(master,"SELECT database_id FROM sys.databases WHERE name='" + recovery.TargetDatabase + "'"));
                string files = Files(master,identity);
                string report = RecoveryActivationEngine.Execute(plan);
                Assert(report.Contains("ACTIVATION COMPLETE"),"Rename/verification failed");
                Assert(Convert.ToInt32(Scalar(master,"SELECT COUNT(*) FROM sys.databases WHERE name='" + recovery.TargetDatabase + "'")) == 0,"Old name remains registered");
                Assert(Convert.ToInt32(Scalar(master,"SELECT database_id FROM sys.databases WHERE name='" + target + "'")) == identity,"Database identity changed");
                Assert(Files(master,identity) == files,"Physical file metadata changed");
                Assert(History(master,target) == before,"Activated row contents changed");
                Assert(History(master,source) == original && Hash(backup) == backupHash,"Original database/backup changed");
                Refuses(() => RecoveryActivationEngine.Execute(plan),"already exists");
                Console.WriteLine("PASS|ReviewedRecoveryActivation|Checks=" + checks + "|SQL2008R2|PlanReadOnly|WrongMachineAndIdentityRefused|ExistingTargetPreserved|BusyConnectionNotTerminated|ChangedRowsRefused|RenamePreservesIdentityFilesAndRecords|OriginalAndBackupUnchanged");
            }
            finally
            {
                Drop(master,target,"^CodexActivation_[a-f0-9]{32}$");
                if (recovery != null) Drop(master,recovery.TargetDatabase,"^CodexRecoveryCopy_[a-f0-9]{32}$");
                Drop(master,source,"^CodexRecoverySource_[a-f0-9]{32}$");
                if (Path.GetFileName(directory) != source || Path.GetDirectoryName(directory).TrimEnd('\\') != Path.GetTempPath().TrimEnd('\\')) throw new InvalidOperationException("Invalid test cleanup directory");
                File.Delete(backup); Directory.Delete(directory,false);
            }
        }
    }
    private static string History(SqlConnection connection,string name) { return Convert.ToString(Scalar(connection,"SELECT * FROM [" + name + "].dbo.History ORDER BY ID FOR XML PATH('row')")); }
    private static string Files(SqlConnection connection,int id) { return Convert.ToString(Scalar(connection,"SELECT file_id,name,type_desc,physical_name,size FROM sys.master_files WHERE database_id=" + id + " ORDER BY file_id FOR XML PATH('file')")); }
    private static string Hash(string path) { using (var hash = SHA256.Create()) using (var stream = File.OpenRead(path)) return Convert.ToBase64String(hash.ComputeHash(stream)); }
    private static object Scalar(SqlConnection connection,string sql) { using (var command = new SqlCommand(sql,connection) { CommandTimeout = 60 }) return command.ExecuteScalar(); }
    private static void Execute(SqlConnection connection,string sql) { using (var command = new SqlCommand(sql,connection) { CommandTimeout = 60 }) command.ExecuteNonQuery(); }
    private static void Assert(bool value,string message) { checks++; if (!value) throw new InvalidOperationException(message); }
    private static void Refuses(Action action,string reason) { bool refused = false; try { action(); } catch (InvalidOperationException ex) { refused = ex.Message.IndexOf(reason,StringComparison.OrdinalIgnoreCase) >= 0; } Assert(refused,"Missing guard: " + reason); }
    private static void Drop(SqlConnection connection,string name,string pattern) { if (!System.Text.RegularExpressions.Regex.IsMatch(name,pattern)) throw new InvalidOperationException("Refusing cleanup outside synthetic fixture"); Execute(connection,"IF DB_ID('" + name + "') IS NOT NULL BEGIN ALTER DATABASE [" + name + "] SET ONLINE; ALTER DATABASE [" + name + "] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [" + name + "] END"); }
}
