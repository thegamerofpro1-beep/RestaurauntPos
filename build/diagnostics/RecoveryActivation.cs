using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed class ActivationPlan
{
    internal string Machine, Instance, Source, Target, BackupFinished, Snapshot, SourceCreated, ConnectionString;
    internal Dictionary<string, long> ExpectedRows;
    internal string Describe()
    {
        return "REVIEWED RECOVERY ACTIVATION\r\nSQL machine: " + Machine + "; instance: " + (Instance.Length == 0 ? "MSSQLSERVER (default)" : Instance) +
            "\r\nRecovered copy: " + Source + "\r\nBackup finished: " + BackupFinished + "\r\nActive POS name: " + Target +
            "\r\n\r\nThis renames only the checked recovery copy. Its new physical filenames stay unchanged.\r\nAn existing target database is never replaced. No original MDF/LDF or backup is moved/deleted.\r\nNo forced disconnection, rollback, repair or record edits are performed. Keep the POS closed.\r\nThe POS connection setting is not changed by this utility.\r\n";
    }
}

internal static class RecoveryActivationEngine
{
    internal static ActivationPlan Prepare(string machine, string instance, string source, string target, string backupFinished, Dictionary<string, long> expectedRows)
    {
        if (!String.Equals(machine, Environment.MachineName, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Run this activation on the intended customer SQL PC: " + machine);
        bool synthetic = Regex.IsMatch(source, "^CodexRecoveryCopy_[a-f0-9]{32}$") && Regex.IsMatch(target, "^CodexActivation_[a-f0-9]{32}$");
        if (!synthetic && !(Regex.IsMatch(source, "^RPOS_DB_Recovery_[0-9]{8}_[a-f0-9]{32}$") && target == "RPOS_DB")) throw new InvalidOperationException("Only the reviewed recovery copy can be activated.");
        var builder = new SqlConnectionStringBuilder { DataSource = machine + (instance.Length == 0 ? "" : "\\" + instance), InitialCatalog = "master", IntegratedSecurity = true, Pooling = false, ConnectTimeout = 10, ApplicationName = "RestaurantPOSReviewedRecoveryActivation" };
        var plan = new ActivationPlan { Machine = machine, Instance = instance, Source = source, Target = target, BackupFinished = backupFinished, ExpectedRows = new Dictionary<string,long>(expectedRows), ConnectionString = builder.ConnectionString };
        using (var connection = new SqlConnection(plan.ConnectionString))
        {
            connection.Open();
            AssertIdentity(connection, plan);
            RefuseTarget(connection, target);
            plan.Snapshot = Snapshot(connection, source, plan, true);
        }
        return plan;
    }

    internal static string Execute(ActivationPlan plan)
    {
        // Repeat the plan checks immediately before the only write operation.
        var current = Prepare(plan.Machine, plan.Instance, plan.Source, plan.Target, plan.BackupFinished, plan.ExpectedRows);
        if (current.Snapshot != plan.Snapshot || current.SourceCreated != plan.SourceCreated) throw new InvalidOperationException("The recovered copy changed since review. Nothing was renamed; prepare a new plan.");
        using (var connection = new SqlConnection(plan.ConnectionString))
        {
            connection.Open();
            AssertIdentity(connection, plan);
            RefuseTarget(connection, plan.Target);
            // No SINGLE_USER / ROLLBACK IMMEDIATE: another connection must close normally.
            using (var command = new SqlCommand("SET LOCK_TIMEOUT 5000; ALTER DATABASE " + Quote(plan.Source) + " MODIFY NAME = " + Quote(plan.Target), connection) { CommandTimeout = 30 }) command.ExecuteNonQuery();
            if (Snapshot(connection, plan.Target, plan, false) != plan.Snapshot) throw new InvalidOperationException("The rename completed, but post-checks did not match. Keep the POS closed and send the report; no cleanup or rollback was attempted.");
        }
        var report = new StringBuilder(plan.Describe());
        report.AppendLine("ACTIVATION COMPLETE").AppendLine("Active database: " + plan.Target);
        report.AppendLine("Database identity, physical files and table row counts match the reviewed recovery copy.");
        foreach (var row in plan.ExpectedRows) report.AppendLine(row.Key + ": " + row.Value + " rows");
        report.AppendLine("No original files, backup or other database were replaced or deleted. The POS connection still needs the existing database on this SQL instance.");
        return report.ToString();
    }

    private static void AssertIdentity(SqlConnection connection, ActivationPlan plan)
    {
        using (var command = new SqlCommand("SELECT CONVERT(nvarchar(128),SERVERPROPERTY('MachineName')),CONVERT(nvarchar(128),SERVERPROPERTY('InstanceName')),IS_SRVROLEMEMBER('sysadmin')", connection))
        using (var reader = command.ExecuteReader())
        {
            reader.Read();
            if (!String.Equals(Convert.ToString(reader[0]), plan.Machine, StringComparison.OrdinalIgnoreCase) || !String.Equals(Convert.ToString(reader[1]), plan.Instance, StringComparison.OrdinalIgnoreCase) || Convert.ToInt32(reader[2]) != 1) throw new InvalidOperationException("Unexpected SQL machine/instance or insufficient metadata visibility. No rename was attempted.");
        }
    }

    private static void RefuseTarget(SqlConnection connection, string target)
    {
        using (var command = new SqlCommand("SELECT COUNT(*) FROM sys.databases WHERE name=@name", connection))
        {
            command.Parameters.AddWithValue("@name", target);
            if (Convert.ToInt32(command.ExecuteScalar()) != 0) throw new InvalidOperationException("The active database name already exists. It will not be replaced. Send a database-check report for review.");
        }
    }

    private static string Snapshot(SqlConnection master, string name, ActivationPlan plan, bool verifyRestoreHistory)
    {
        var snapshot = new StringBuilder();
        int databaseId;
        using (var command = new SqlCommand("SELECT database_id,create_date,state_desc,user_access_desc,is_read_only FROM sys.databases WHERE name=@name", master))
        {
            command.Parameters.AddWithValue("@name", name);
            using (var reader = command.ExecuteReader())
            {
                if (!reader.Read() || Convert.ToString(reader[2]) != "ONLINE" || Convert.ToString(reader[3]) != "MULTI_USER" || Convert.ToBoolean(reader[4])) throw new InvalidOperationException("The expected recovered copy is absent or is not ONLINE, MULTI_USER and writable. No state changes were attempted.");
                databaseId = Convert.ToInt32(reader[0]);
                // SQL Server updates create_date during a rename. Check it before the write,
                // then compare only stable identity/file/row metadata after the rename.
                if (verifyRestoreHistory) plan.SourceCreated = Convert.ToDateTime(reader[1]).ToString("O");
                snapshot.Append(databaseId);
            }
        }
        if (verifyRestoreHistory)
        {
            using (var command = new SqlCommand("SELECT TOP (1) b.database_name,b.backup_finish_date FROM msdb.dbo.restorehistory r JOIN msdb.dbo.backupset b ON b.backup_set_id=r.backup_set_id WHERE r.destination_database_name=@name AND r.restore_type='D' ORDER BY r.restore_history_id DESC", master))
            {
                command.Parameters.AddWithValue("@name", name);
                using (var reader = command.ExecuteReader())
                {
                    if (!reader.Read() || (!plan.Source.StartsWith("CodexRecoveryCopy_",StringComparison.Ordinal) && Convert.ToString(reader[0]) != "RPOS_DB") || Convert.ToDateTime(reader[1]).ToString("yyyy-MM-dd HH:mm:ss") != plan.BackupFinished) throw new InvalidOperationException("Restore history does not match the reviewed backup. Nothing was renamed.");
                }
            }
        }
        int fileCount = 0;
        using (var command = new SqlCommand("SELECT file_id,name,type_desc,physical_name,size FROM sys.master_files WHERE database_id=@id ORDER BY file_id", master))
        {
            command.Parameters.AddWithValue("@id", databaseId);
            using (var reader = command.ExecuteReader())
            {
                while (reader.Read())
                {
                    string path = Convert.ToString(reader[3]);
                    if (!Regex.IsMatch(Path.GetFileName(path), "^" + Regex.Escape(plan.Source) + "_[0-9]+\\.(mdf|ndf|ldf)$", RegexOptions.IgnoreCase)) throw new InvalidOperationException("The copy does not use the expected separate recovery files. Nothing else was renamed or moved.");
                    snapshot.Append('|').Append(reader[0]).Append('|').Append(reader[1]).Append('|').Append(reader[2]).Append('|').Append(path).Append('|').Append(reader[4]);
                    fileCount++;
                }
            }
        }
        if (fileCount < 2) throw new InvalidOperationException("Data/log file metadata is incomplete.");
        var builder = new SqlConnectionStringBuilder(plan.ConnectionString) { InitialCatalog = name, Pooling = false };
        using (var copy = new SqlConnection(builder.ConnectionString))
        {
            copy.Open();
            using (var command = new SqlCommand("SELECT s.name,t.name,t.object_id,SUM(CASE WHEN p.index_id IN(0,1) THEN p.rows ELSE 0 END) FROM sys.tables t JOIN sys.schemas s ON s.schema_id=t.schema_id LEFT JOIN sys.partitions p ON p.object_id=t.object_id GROUP BY s.name,t.name,t.object_id ORDER BY s.name,t.name", copy) { CommandTimeout = 60 })
            using (var reader = command.ExecuteReader())
                while (reader.Read()) snapshot.Append('|').Append(reader[0]).Append('.').Append(reader[1]).Append('|').Append(reader[2]).Append('|').Append(reader[3]);
            foreach (var expected in plan.ExpectedRows)
            {
                using (var command = new SqlCommand("SELECT COUNT_BIG(*) FROM dbo." + Quote(expected.Key), copy) { CommandTimeout = 120 })
                    if (Convert.ToInt64(command.ExecuteScalar()) != expected.Value) throw new InvalidOperationException("Record count differs from the reviewed report for " + expected.Key + ". Nothing was renamed unless this is a post-check; send the report.");
            }
        }
        return snapshot.ToString();
    }
    private static string Quote(string name) { using (var builder = new SqlCommandBuilder()) return builder.QuoteIdentifier(name); }
}

internal static class RecoveryActivationApp
{
    [STAThread]
    private static void Main()
    {
        Application.EnableVisualStyles();
        using (var form = new Form { Text = "Restaurant POS — activate reviewed recovery", Width = 900, Height = 650, MinimumSize = new System.Drawing.Size(900,650), StartPosition = FormStartPosition.CenterScreen })
        {
            var note = new Label { Left = 15, Top = 15, Width = 850, Height = 55, Text = "Keep the POS closed. This utility is prepared for the reviewed recovery report on this customer's SQL machine. It only renames that separate copy to RPOS_DB if the name is unused. Original files and backup remain unchanged." };
            var check = new Button { Left = 15, Top = 80, Width = 205, Height = 35, Text = "1. Check reviewed recovery" };
            var activate = new Button { Left = 240, Top = 80, Width = 205, Height = 35, Text = "2. Activate checked copy", Enabled = false };
            var output = new TextBox { Left = 15, Top = 130, Width = 850, Height = 400, Multiline = true, WordWrap = false, ReadOnly = true, ScrollBars = ScrollBars.Both, Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
            var status = new Label { Left = 15, Top = 545, Width = 705, Height = 50, Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
            var copy = new Button { Left = 750, Top = 545, Width = 115, Height = 32, Text = "Copy report", Anchor = AnchorStyles.Bottom | AnchorStyles.Right };
            ActivationPlan plan = null;
            bool busy = false;
            copy.Click += (sender,args) => { try { if (output.Text.Length > 0) Clipboard.SetText(output.Text); } catch (System.Runtime.InteropServices.ExternalException) { status.Text = "Clipboard busy; select and copy the report text manually."; } };
            form.FormClosing += (sender,args) => { if (busy) { args.Cancel = true; MessageBox.Show(form,"Wait for the current check/activation to finish."); } };
            check.Click += async (sender,args) =>
            {
                plan = null; check.Enabled = activate.Enabled = false; busy = true; status.Text = "Checking identity, restored backup, files and record counts. No rename yet.";
                try
                {
                    plan = await Task.Run(() => RecoveryActivationEngine.Prepare(RecoveryActivationTarget.Machine, RecoveryActivationTarget.Instance, RecoveryActivationTarget.Source, "RPOS_DB", RecoveryActivationTarget.BackupFinished, RecoveryActivationTarget.Rows()));
                    output.Text = plan.Describe(); status.Text = "Plan checked. Review it before activation.";
                }
                catch (Exception ex) { output.Text = "CHECK FAILED — NOTHING RENAMED\r\n" + ex.Message; status.Text = "Send this report. No replacement or cleanup was performed."; }
                finally { busy = false; check.Enabled = true; activate.Enabled = plan != null; }
            };
            activate.Click += async (sender,args) =>
            {
                var selected = plan;
                if (selected == null || MessageBox.Show(form, selected.Describe() + "\r\nActivate this checked recovery copy now?", "Activate reviewed recovery", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                busy = true; check.Enabled = activate.Enabled = false; status.Text = "Activating and verifying the checked copy...";
                try { output.Text = await Task.Run(() => RecoveryActivationEngine.Execute(selected)); status.Text = "Activation complete. Configure the POS to use the existing database on this server."; }
                catch (Exception ex) { output.Text += "\r\nACTIVATION STOPPED: " + ex.Message + "\r\nKeep the POS closed. A rename may have completed before a verification/connection error. Send this report; no database was deleted, replaced or rolled back automatically."; status.Text = "Send the report before proceeding."; }
                finally { busy = false; plan = null; check.Enabled = true; }
            };
            form.Controls.AddRange(new Control[] { note,check,activate,output,status,copy });
            Application.Run(form);
        }
    }
}
