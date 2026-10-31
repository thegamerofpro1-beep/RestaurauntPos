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

internal sealed class RecoveryPlan
{
    internal string ConnectionString, BackupPath, SourceDatabase, TargetDatabase, Directory, Fingerprint;
    internal int Position;
    internal DateTime Finished;
    internal readonly List<RecoveryFile> Files = new List<RecoveryFile>();
    internal long RequiredBytes;
    internal string Describe()
    {
        var text = new StringBuilder("RECOVERY COPY PLAN — NOT EXECUTED\r\n");
        text.AppendLine("SQL server: " + new SqlConnectionStringBuilder(ConnectionString).DataSource);
        text.AppendLine("Backup: " + BackupPath).AppendLine("Source database: " + SourceDatabase);
        text.AppendLine("Backup set: " + Position + "; finished: " + Finished.ToString("yyyy-MM-dd HH:mm:ss"));
        text.AppendLine("New recovery database: " + TargetDatabase);
        foreach (var file in Files) text.AppendLine("New file: " + file.Destination + "; bytes: " + file.Size);
        text.AppendLine("Only this new database and these new files will be created. Existing databases, original data/log files and the backup are retained.");
        text.AppendLine("The POS connection is not changed. A full CHECKDB without repair runs on the new copy. Send its report before activation.");
        return text.ToString();
    }
}

internal sealed class RecoveryFile
{
    internal string LogicalName, Original, Destination, Type;
    internal long Size;
}

internal static class RecoveryCopyEngine
{
    internal static RecoveryPlan Prepare(string connectionString, string backupPath, string expectedDatabase, int position, string testDirectory = null)
    {
        if (String.IsNullOrWhiteSpace(backupPath) || position < 1) throw new ArgumentException("Enter the full backup path and a valid backup set.");
        if (!String.Equals(expectedDatabase, "RPOS_DB", StringComparison.Ordinal) && !Regex.IsMatch(expectedDatabase, "^CodexRecoverySource_[a-f0-9]{32}$")) throw new InvalidOperationException("Unexpected source database.");
        var builder = new SqlConnectionStringBuilder(connectionString) { InitialCatalog = "master", Pooling = false, ConnectTimeout = 10 };
        var plan = new RecoveryPlan { ConnectionString = builder.ConnectionString, BackupPath = backupPath, SourceDatabase = expectedDatabase, Position = position,
            TargetDatabase = (expectedDatabase == "RPOS_DB" ? "RPOS_DB_Recovery_" + DateTime.Now.ToString("yyyyMMdd") : "CodexRecoveryCopy") + "_" + Guid.NewGuid().ToString("N") };
        using (var connection = new SqlConnection(plan.ConnectionString))
        {
            connection.Open();
            AssertLocalAdministrator(connection);
            ReadBackup(connection, plan, true);
            if (testDirectory != null && !Regex.IsMatch(expectedDatabase, "^CodexRecoverySource_[a-f0-9]{32}$")) throw new InvalidOperationException("Directory overrides are limited to synthetic tests.");
            plan.Directory = testDirectory ?? Path.GetDirectoryName(Convert.ToString(Scalar(connection, "SELECT physical_name FROM sys.master_files WHERE database_id=1 AND file_id=1")));
            if (String.IsNullOrWhiteSpace(plan.Directory) || !Path.IsPathRooted(plan.Directory) || plan.Directory.StartsWith(@"\\", StringComparison.Ordinal)) throw new InvalidOperationException("A local SQL data directory is required.");
            plan.Directory = Path.GetFullPath(plan.Directory);
            if ((File.GetAttributes(plan.Directory) & FileAttributes.Directory) == 0) throw new InvalidOperationException("SQL data directory is unavailable.");
            for (int index = 0; index < plan.Files.Count; index++)
            {
                var file = plan.Files[index];
                string extension = file.Type == "L" ? ".ldf" : (index == 0 ? ".mdf" : ".ndf");
                file.Destination = Path.Combine(plan.Directory, plan.TargetDatabase + "_" + (index + 1) + extension);
                if (file.Destination.Length > 250) throw new InvalidOperationException("The proposed data path is too long for this SQL version.");
            }
            ValidateDestination(connection, plan);
        }
        return plan;
    }

    internal static string Execute(RecoveryPlan plan, Action<string> progress)
    {
        var report = new StringBuilder(plan.Describe().Replace("NOT EXECUTED", "EXECUTION REQUESTED"));
        using (var connection = new SqlConnection(plan.ConnectionString))
        {
            connection.Open();
            AssertLocalAdministrator(connection);
            ReadBackup(connection, plan, false);
            ValidateDestination(connection, plan);
            var restore = new StringBuilder("RESTORE DATABASE " + Quote(plan.TargetDatabase) + " FROM DISK=@path WITH FILE=@position");
            for (int index = 0; index < plan.Files.Count; index++) restore.Append(", MOVE @logical" + index + " TO @destination" + index);
            restore.Append(", RECOVERY, STATS=10");
            connection.InfoMessage += (sender, args) => { if (progress != null) progress(args.Message); };
            using (var command = new SqlCommand(restore.ToString(), connection))
            {
                command.CommandTimeout = 3600;
                command.Parameters.Add("@path", SqlDbType.NVarChar, 4000).Value = plan.BackupPath;
                command.Parameters.Add("@position", SqlDbType.Int).Value = plan.Position;
                for (int index = 0; index < plan.Files.Count; index++)
                {
                    command.Parameters.Add("@logical" + index, SqlDbType.NVarChar, 128).Value = plan.Files[index].LogicalName;
                    command.Parameters.Add("@destination" + index, SqlDbType.NVarChar, 4000).Value = plan.Files[index].Destination;
                }
                command.ExecuteNonQuery();
            }
            report.AppendLine("Recovery copy restored. Checking its integrity without repair...");
            var checkMessages = new StringBuilder();
            SqlInfoMessageEventHandler collect = (sender, args) => checkMessages.AppendLine(args.Message);
            connection.InfoMessage += collect;
            try
            {
                using (var command = new SqlCommand("SET LANGUAGE us_english; DBCC CHECKDB (" + Quote(plan.TargetDatabase) + ") WITH ALL_ERRORMSGS", connection) { CommandTimeout = 3600 }) command.ExecuteNonQuery();
            }
            finally { connection.InfoMessage -= collect; }
            report.AppendLine(checkMessages.ToString());
            if (!checkMessages.ToString().Contains("CHECKDB found 0 allocation errors and 0 consistency errors")) throw new InvalidOperationException("The new copy was retained, but a clean CHECKDB summary was not confirmed. Do not activate it. Messages: " + checkMessages);
            var databaseBuilder = new SqlConnectionStringBuilder(plan.ConnectionString) { InitialCatalog = plan.TargetDatabase };
            using (var copy = new SqlConnection(databaseBuilder.ConnectionString))
            {
                copy.Open();
                if (plan.SourceDatabase == "RPOS_DB")
                    foreach (string table in new[] { "Dish", "OtherSetting", "RestaurantPOS_OrderInfoKOT", "RestaurantPOS_BillingInfoKOT", "RestaurantPOS_OrderedProductBillKOT" })
                        using (var command = new SqlCommand("SELECT OBJECT_ID(@table,'U')", copy))
                        {
                            command.Parameters.AddWithValue("@table", "dbo." + table);
                            if (command.ExecuteScalar() == DBNull.Value) throw new InvalidOperationException("The copy is missing a required POS table: " + table + ". It was retained without activation.");
                        }
                using (var command = new SqlCommand("SELECT t.name, SUM(CASE WHEN p.index_id IN (0,1) THEN p.rows ELSE 0 END) AS Rows FROM sys.tables t LEFT JOIN sys.partitions p ON p.object_id=t.object_id GROUP BY t.name ORDER BY t.name", copy))
                using (var reader = command.ExecuteReader())
                    while (reader.Read()) report.AppendLine("Table " + reader[0] + ": " + reader[1] + " rows");
            }
            report.AppendLine("RECOVERY COPY READY — clean CHECKDB confirmed. No POS connection was changed.");
            report.AppendLine("New database: " + plan.TargetDatabase);
            report.AppendLine("Original databases/files and the backup were not replaced or deleted. Send this report before activation. Do not delete either original MDF/LDF.");
        }
        return report.ToString();
    }

    private static void AssertLocalAdministrator(SqlConnection connection)
    {
        if (!String.Equals(Convert.ToString(Scalar(connection, "SELECT CONVERT(nvarchar(128),SERVERPROPERTY('MachineName'))")), Environment.MachineName, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Run this utility on the SQL Server PC itself.");
        if (Convert.ToInt32(Scalar(connection, "SELECT ISNULL(IS_SRVROLEMEMBER('sysadmin'),0)")) != 1) throw new InvalidOperationException("A SQL sysadmin connection is required to verify that destinations are unused.");
    }

    private static void ReadBackup(SqlConnection connection, RecoveryPlan plan, bool firstRead)
    {
        var headers = ReadTable(connection, "RESTORE HEADERONLY FROM DISK=@path", plan);
        DataRow selected = null;
        foreach (DataRow row in headers.Rows) if (Convert.ToInt32(row["Position"]) == plan.Position) selected = row;
        if (selected == null || Convert.ToInt32(selected["BackupType"]) != 1 || !String.Equals(Convert.ToString(selected["DatabaseName"]), plan.SourceDatabase, StringComparison.OrdinalIgnoreCase) || selected["BackupFinishDate"] == DBNull.Value) throw new InvalidOperationException("The selected set is not a completed full backup of the expected database.");
        if ((headers.Columns.Contains("IsDamaged") && Convert.ToBoolean(selected["IsDamaged"])) || (headers.Columns.Contains("IsSnapshot") && Convert.ToBoolean(selected["IsSnapshot"]))) throw new InvalidOperationException("Damaged or snapshot backups require separate review.");
        string fingerprint = Convert.ToString(selected["BackupSetGUID"]) + "|" + Convert.ToString(selected["FirstLSN"]) + "|" + Convert.ToString(selected["LastLSN"]) + "|" + Convert.ToDateTime(selected["BackupFinishDate"]).ToString("O") + "|" + selected["BackupSize"];
        var files = ReadTable(connection, "RESTORE FILELISTONLY FROM DISK=@path WITH FILE=@position", plan);
        if (files.Rows.Count < 2 || files.Rows.Count > 32) throw new InvalidOperationException("Unexpected backup file count; stop for review.");
        int data = 0, log = 0;
        foreach (DataRow row in files.Rows)
        {
            if (files.Columns.Contains("IsPresent") && row["IsPresent"] != DBNull.Value && !Convert.ToBoolean(row["IsPresent"])) throw new InvalidOperationException("A file is absent from this backup set; stop for review.");
            string type = Convert.ToString(row["Type"]);
            if (type != "D" && type != "L") throw new InvalidOperationException("This utility supports ordinary data/log files only.");
            if (type == "D") data++; else log++;
            string logical = Convert.ToString(row["LogicalName"]), original = Convert.ToString(row["PhysicalName"]);
            long size = Convert.ToInt64(row["Size"]);
            fingerprint += "|" + logical.Length + ":" + logical + "|" + original.Length + ":" + original + "|" + size + "|" + type;
            if (firstRead) { plan.Files.Add(new RecoveryFile { LogicalName = logical, Original = original, Type = type, Size = size }); plan.RequiredBytes = checked(plan.RequiredBytes + size); }
        }
        if (data < 1 || log < 1) throw new InvalidOperationException("Both data and log files must be present in the backup.");
        if (firstRead) { plan.Fingerprint = fingerprint; plan.Finished = Convert.ToDateTime(selected["BackupFinishDate"]); }
        else if (plan.Fingerprint != fingerprint) throw new InvalidOperationException("The backup changed since the plan was prepared. Prepare a new plan; nothing was restored.");
    }

    private static DataTable ReadTable(SqlConnection connection, string sql, RecoveryPlan plan)
    {
        var table = new DataTable();
        using (var command = new SqlCommand(sql, connection) { CommandTimeout = 120 })
        {
            command.Parameters.Add("@path", SqlDbType.NVarChar, 4000).Value = plan.BackupPath;
            command.Parameters.Add("@position", SqlDbType.Int).Value = plan.Position;
            using (var reader = command.ExecuteReader()) table.Load(reader);
        }
        return table;
    }

    private static void ValidateDestination(SqlConnection connection, RecoveryPlan plan)
    {
        string pattern = plan.SourceDatabase == "RPOS_DB" ? "^RPOS_DB_Recovery_[0-9]{8}_[a-f0-9]{32}$" : "^CodexRecoveryCopy_[a-f0-9]{32}$";
        if (!Regex.IsMatch(plan.TargetDatabase, pattern)) throw new InvalidOperationException("Destination must be a generated recovery-copy name.");
        using (var command = new SqlCommand("SELECT COUNT(*) FROM sys.databases WHERE name=@name", connection))
        {
            command.Parameters.AddWithValue("@name", plan.TargetDatabase);
            if (Convert.ToInt32(command.ExecuteScalar()) != 0) throw new InvalidOperationException("The recovery database already exists. It will not be replaced.");
        }
        var originals = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in plan.Files) originals.Add(Path.GetFullPath(file.Original));
        for (int index = 0; index < plan.Files.Count; index++)
        {
            var file = plan.Files[index];
            string extension = file.Type == "L" ? ".ldf" : (index == 0 ? ".mdf" : ".ndf");
            if (!String.Equals(file.Destination, Path.Combine(plan.Directory, plan.TargetDatabase + "_" + (index + 1) + extension), StringComparison.OrdinalIgnoreCase) || originals.Contains(Path.GetFullPath(file.Destination))) throw new InvalidOperationException("Destination mapping is not an isolated recovery copy.");
            try { File.GetAttributes(file.Destination); throw new InvalidOperationException("A destination file already exists. It will not be overwritten: " + file.Destination); }
            catch (FileNotFoundException) { }
            using (var command = new SqlCommand("SELECT COUNT(*) FROM sys.master_files WHERE physical_name=@path", connection))
            {
                command.Parameters.AddWithValue("@path", file.Destination);
                if (Convert.ToInt32(command.ExecuteScalar()) != 0) throw new InvalidOperationException("A destination file is already registered to SQL Server.");
            }
        }
        long free = new DriveInfo(Path.GetPathRoot(plan.Directory)).AvailableFreeSpace;
        if (free < checked(plan.RequiredBytes + Math.Max(plan.RequiredBytes, 1073741824L))) throw new InvalidOperationException("Insufficient free space for the new database plus integrity-check headroom. No restore was attempted.");
    }

    private static object Scalar(SqlConnection connection, string sql) { using (var command = new SqlCommand(sql, connection) { CommandTimeout = 30 }) return command.ExecuteScalar(); }
    private static string Quote(string name) { using (var builder = new SqlCommandBuilder()) return builder.QuoteIdentifier(name); }
}

internal static class RecoveryCopyApp
{
    [STAThread]
    private static void Main()
    {
        Application.EnableVisualStyles();
        using (var form = new Form { Text = "Restaurant POS — separate recovery copy", Width = 900, Height = 700, MinimumSize = new System.Drawing.Size(900,700), StartPosition = FormStartPosition.CenterScreen })
        {
            var server = new TextBox { Left = 140, Top = 15, Width = 500, Text = Environment.MachineName };
            var path = new TextBox { Left = 140, Top = 48, Width = 500, MaxLength = 4000 };
            var set = new NumericUpDown { Left = 750, Top = 48, Width = 80, Minimum = 1, Maximum = 10000, Value = 1 };
            var prepare = new Button { Left = 15, Top = 90, Width = 180, Height = 32, Text = "1. Prepare recovery plan" };
            var create = new Button { Left = 210, Top = 90, Width = 200, Height = 32, Text = "2. Create recovery copy", Enabled = false };
            var note = new Label { Left = 15, Top = 133, Width = 850, Height = 50, Text = "Run on the customer SQL PC with the POS closed. Uses Windows authentication. Creates a separate database and new files; retains originals and backup. Does not change the POS connection. Send the completed report before activation." };
            var output = new TextBox { Left = 15, Top = 185, Width = 850, Height = 405, Multiline = true, ReadOnly = true, WordWrap = false, ScrollBars = ScrollBars.Both, Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
            var status = new Label { Left = 15, Top = 605, Width = 705, Height = 40, Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
            var copy = new Button { Left = 750, Top = 605, Width = 115, Height = 30, Text = "Copy report", Anchor = AnchorStyles.Bottom | AnchorStyles.Right };
            RecoveryPlan plan = null;
            bool busy = false;
            EventHandler invalidate = (sender, args) => { plan = null; create.Enabled = false; };
            server.TextChanged += invalidate; path.TextChanged += invalidate; set.ValueChanged += invalidate;
            copy.Click += (sender, args) => { try { if (output.Text.Length > 0) Clipboard.SetText(output.Text); } catch (System.Runtime.InteropServices.ExternalException) { status.Text = "Clipboard is busy. Select/copy the report text manually."; } };
            form.FormClosing += (sender, args) => { if (busy) { args.Cancel = true; MessageBox.Show(form, "A recovery operation is running. Wait for completion; do not interrupt SQL Server."); } };
            prepare.Click += async (sender, args) =>
            {
                plan = null; create.Enabled = false; prepare.Enabled = server.Enabled = path.Enabled = set.Enabled = false; busy = true;
                string sqlServer = server.Text.Trim(), backup = path.Text.Trim().Trim('"'); int position = (int)set.Value;
                output.Text = "Preparing a plan from backup metadata. No restore has started.";
                try
                {
                    var builder = new SqlConnectionStringBuilder { DataSource = sqlServer, InitialCatalog = "master", IntegratedSecurity = true, ApplicationName = "RestaurantPOSSeparateRecoveryCopy" };
                    plan = await Task.Run(() => RecoveryCopyEngine.Prepare(builder.ConnectionString, backup, "RPOS_DB", position));
                    output.Text = plan.Describe(); status.Text = "Review the source backup date and new destinations before creating the copy.";
                }
                catch (Exception ex) { output.Text = "PLAN FAILED — NO RESTORE STARTED\r\n" + ex.Message; status.Text = "No database was changed. Send this report."; }
                finally { busy = false; prepare.Enabled = server.Enabled = path.Enabled = set.Enabled = true; create.Enabled = plan != null; }
            };
            create.Click += async (sender, args) =>
            {
                var selected = plan;
                if (selected == null) return;
                if (MessageBox.Show(form, selected.Describe() + "\r\nCreate only this separate recovery copy now?", "Create separate recovery copy", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                busy = true; prepare.Enabled = create.Enabled = server.Enabled = path.Enabled = set.Enabled = false;
                output.Text = selected.Describe(); status.Text = "Restoring and checking the new copy. This may take several minutes.";
                try
                {
                    string report = await Task.Run(() => RecoveryCopyEngine.Execute(selected, message => { if (!form.IsDisposed) form.BeginInvoke(new Action(() => { status.Text = message.Length > 200 ? message.Substring(0,200) : message; })); }));
                    output.Text = report; status.Text = "Copy and integrity check finished. Send this report before activation.";
                }
                catch (Exception ex) { output.Text += "\r\nRECOVERY STOPPED: " + ex.Message + "\r\nAny partial recovery copy is retained for review. No automatic cleanup or activation is performed."; status.Text = "Send this report. Do not delete original files or retry using a replacement option."; }
                finally { busy = false; plan = null; prepare.Enabled = server.Enabled = path.Enabled = set.Enabled = true; }
            };
            form.Controls.AddRange(new Control[] { new Label { Left = 15, Top = 18, Width = 120, Text = "SQL server" }, server, new Label { Left = 15, Top = 51, Width = 120, Text = "Backup path" }, path, new Label { Left = 665, Top = 51, Width = 80, Text = "Backup set" }, set, prepare, create, note, output, status, copy });
            Application.Run(form);
        }
    }
}
