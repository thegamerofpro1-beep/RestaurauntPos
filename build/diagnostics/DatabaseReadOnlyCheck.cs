using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

internal static class DatabaseReadOnlyCheck
{
    private const string ServerQuery = "SELECT CONVERT(nvarchar(128),SERVERPROPERTY('MachineName')),CONVERT(nvarchar(128),SERVERPROPERTY('InstanceName')),CONVERT(nvarchar(128),SERVERPROPERTY('ProductVersion'))";
    private const string StateQuery = "SELECT name,state_desc,user_access_desc,is_read_only FROM sys.databases WHERE name=@catalog";
    private const string FilesQuery = "SELECT f.name,f.type_desc,f.physical_name,f.state_desc FROM sys.master_files f JOIN sys.databases d ON d.database_id=f.database_id WHERE d.name=@catalog ORDER BY f.file_id";
    private const string VisibilityQuery = "SELECT IS_SRVROLEMEMBER('sysadmin'),HAS_PERMS_BY_NAME(NULL,NULL,'VIEW ANY DATABASE'),HAS_PERMS_BY_NAME(NULL,NULL,'ALTER ANY DATABASE')";
    private const string HeaderQuery = "RESTORE HEADERONLY FROM DISK=@path";
    private const string BackupFilesQuery = "RESTORE FILELISTONLY FROM DISK=@path WITH FILE=@position";
    private const string VerifyQuery = "RESTORE VERIFYONLY FROM DISK=@path WITH FILE=@position";

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--self-test")
        {
            foreach (string sql in new[] { ServerQuery, StateQuery, FilesQuery, VisibilityQuery })
                if (!sql.StartsWith("SELECT ", StringComparison.Ordinal) || sql.Contains(";") || sql.Contains("--")) return 1;
            foreach (string sql in new[] { HeaderQuery, BackupFilesQuery, VerifyQuery })
                if (!(sql.StartsWith("RESTORE HEADERONLY FROM DISK=@path", StringComparison.Ordinal) || sql.StartsWith("RESTORE FILELISTONLY FROM DISK=@path", StringComparison.Ordinal) || sql.StartsWith("RESTORE VERIFYONLY FROM DISK=@path", StringComparison.Ordinal)) || sql.Contains(";") || sql.Contains("--")) return 1;
            return 0;
        }
        Application.EnableVisualStyles();
        using (var form = new Form { Text = "Restaurant POS database and backup check (no restore)", Width = 900, Height = 715, MinimumSize = new System.Drawing.Size(900, 715), StartPosition = FormStartPosition.CenterScreen })
        {
            var server = new ComboBox { Left = 150, Top = 15, Width = 400, DropDownStyle = ComboBoxStyle.DropDown };
            var instances = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                try
                {
                    using (var hive = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
                    using (var key = hive.OpenSubKey(@"SOFTWARE\Microsoft\Microsoft SQL Server\Instance Names\SQL"))
                        if (key != null) foreach (string name in key.GetValueNames()) instances.Add(name.Equals("MSSQLSERVER", StringComparison.OrdinalIgnoreCase) ? Environment.MachineName : Environment.MachineName + "\\" + name);
                }
                catch (System.Security.SecurityException) { }
                catch (UnauthorizedAccessException) { }
            }
            foreach (string instance in instances) server.Items.Add(instance);
            server.Text = instances.Count > 0 ? server.Items[0].ToString() : Environment.MachineName;
            var catalog = new TextBox { Left = 680, Top = 15, Width = 180, Text = "RPOS_DB", MaxLength = 128 };
            var windows = new CheckBox { Left = 150, Top = 47, Width = 260, Text = "Windows authentication", Checked = true };
            var login = new TextBox { Left = 150, Top = 78, Width = 180, Text = "sa", Enabled = false };
            var password = new TextBox { Left = 465, Top = 78, Width = 200, UseSystemPasswordChar = true, Enabled = false };
            windows.CheckedChanged += (s, e) => { login.Enabled = password.Enabled = !windows.Checked; };
            var check = new Button { Left = 680, Top = 76, Width = 180, Height = 30, Text = "Check (read only)" };
            var backup = new TextBox { Left = 150, Top = 118, Width = 515, MaxLength = 4000 };
            var inspectBackup = new Button { Left = 680, Top = 114, Width = 180, Height = 30, Text = "Inspect backup (no restore)" };
            var note = new Label { Left = 15, Top = 155, Width = 850, Height = 57, Text = "Choose the original SQL instance. Database check reads metadata only. Optional backup inspection reads the backup header, file list and verifies one full backup; it never restores a database or changes customer records. The backup path must be on the SQL server." };
            var output = new TextBox { Left = 15, Top = 215, Width = 850, Height = 385, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false, Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
            var status = new Label { Left = 15, Top = 610, Width = 710, Height = 52, Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
            var copy = new Button { Left = 750, Top = 612, Width = 115, Height = 30, Text = "Copy report", Anchor = AnchorStyles.Bottom | AnchorStyles.Right };
            copy.Click += (s, e) => { if (!String.IsNullOrEmpty(output.Text)) Clipboard.SetText(output.Text); };
            EventHandler checkHandler = async (s, e) =>
            {
                var builder = new SqlConnectionStringBuilder { DataSource = server.Text.Trim(), InitialCatalog = "master", IntegratedSecurity = windows.Checked, ConnectTimeout = 8, ApplicationName = "RestaurantPOS14ReadOnlyDatabaseCheck" };
                if (!windows.Checked) { builder.UserID = login.Text.Trim(); builder.Password = password.Text; }
                string name = catalog.Text.Trim();
                if (String.IsNullOrWhiteSpace(builder.DataSource) || String.IsNullOrWhiteSpace(name)) { MessageBox.Show("Enter the SQL server and database name."); return; }
                bool withBackup = Object.ReferenceEquals(s, inspectBackup);
                string path = backup.Text.Trim().Trim('"');
                if (withBackup && String.IsNullOrWhiteSpace(path)) { MessageBox.Show("Enter the backup's full path on the SQL server."); return; }
                check.Enabled = inspectBackup.Enabled = false; status.Text = withBackup ? "Inspecting backup without restoring. Verification may take several minutes..." : "Checking metadata only...";
                try
                {
                    string report = await Task.Run(() => Inspect(builder.ConnectionString, name) + (withBackup ? InspectBackup(builder.ConnectionString, name, path) : ""));
                    if (form.IsDisposed) return;
                    output.Text = report;
                    string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "RestaurantPOS_DatabaseCheck_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + "_" + Guid.NewGuid().ToString("N").Substring(0, 4) + ".txt");
                    try { File.WriteAllText(file, report, Encoding.UTF8); status.Text = "Report saved: " + file; }
                    catch (IOException) { status.Text = "Use Copy report and send the result. No report file could be saved."; }
                    catch (UnauthorizedAccessException) { status.Text = "Use Copy report and send the result. Desktop access was denied."; }
                }
                catch (Exception ex) { if (!form.IsDisposed) { output.Text = ex.GetType().Name + ": " + ex.Message; status.Text = "Check failed. No repair was attempted."; } }
                finally { if (!form.IsDisposed) check.Enabled = inspectBackup.Enabled = true; }
            };
            check.Click += checkHandler;
            inspectBackup.Click += checkHandler;
            form.Controls.AddRange(new Control[] { new Label { Left = 15, Top = 18, Text = "SQL server", Width = 130 }, server, new Label { Left = 570, Top = 18, Text = "Database", Width = 100 }, catalog, windows, new Label { Left = 15, Top = 81, Text = "SQL user", Width = 130 }, login, new Label { Left = 355, Top = 81, Text = "Password", Width = 100 }, password, check, new Label { Left = 15, Top = 121, Text = "Backup path (optional)", Width = 130 }, backup, inspectBackup, note, output, status, copy });
            Application.Run(form);
        }
        return 0;
    }

    internal static string Inspect(string connectionString, string catalog)
    {
        var report = new StringBuilder("Restaurant POS database check — READ ONLY\r\n");
        var builder = new SqlConnectionStringBuilder(connectionString) { InitialCatalog = "master" };
        report.AppendLine("Server selected: " + builder.DataSource).AppendLine("Database requested: " + catalog).AppendLine("No database changes or recovery actions are performed. Credentials are not included.");
        try
        {
            using (var connection = new SqlConnection(builder.ConnectionString))
            {
                connection.Open();
                bool local;
                using (var command = new SqlCommand(ServerQuery, connection))
                using (var reader = command.ExecuteReader())
                {
                    reader.Read(); string machine = Convert.ToString(reader[0]);
                    local = machine.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase);
                    report.AppendLine("SQL machine: " + machine).AppendLine("SQL instance: " + (reader.IsDBNull(1) ? "MSSQLSERVER (default)" : Convert.ToString(reader[1]))).AppendLine("SQL version: " + Convert.ToString(reader[2]));
                }
                using (var command = new SqlCommand(VisibilityQuery, connection))
                using (var reader = command.ExecuteReader())
                {
                    reader.Read();
                    report.AppendLine("Authentication: " + (builder.IntegratedSecurity ? "Windows" : "SQL") + "; SQL sysadmin: " + Convert.ToString(reader[0]) + "; VIEW ANY DATABASE: " + Convert.ToString(reader[1]) + "; ALTER ANY DATABASE: " + Convert.ToString(reader[2]));
                    report.AppendLine("A missing database can be hidden by permissions, especially when offline. A sysadmin check is needed to establish absence.");
                }
                using (var command = new SqlCommand(StateQuery, connection))
                {
                    command.Parameters.Add("@catalog", SqlDbType.NVarChar, 128).Value = catalog;
                    using (var reader = command.ExecuteReader())
                    {
                        if (!reader.Read()) report.AppendLine("Database is NOT registered on this selected instance, or is not visible to this login. Check the original SQL instance; do not create a replacement.");
                        else report.AppendLine("Database state: " + reader[1] + "; access: " + reader[2] + "; read-only: " + reader[3]);
                    }
                }
                using (var command = new SqlCommand(FilesQuery, connection))
                {
                    command.Parameters.Add("@catalog", SqlDbType.NVarChar, 128).Value = catalog;
                    using (var reader = command.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            string path = Convert.ToString(reader[2]);
                            report.AppendLine("File: " + reader[0] + " [" + reader[1] + ", " + reader[3] + "]").AppendLine("  SQL expects: " + path);
                            report.AppendLine("  " + (local ? FileVisibility(path) : "Remote SQL server: file visibility must be checked on that server."));
                        }
                    }
                }
            }
        }
        catch (SqlException ex) { foreach (SqlError error in ex.Errors) report.AppendLine("SQL error " + error.Number + ": " + error.Message); }
        report.AppendLine("STOP: Do not use Create/Blank DB, replace a database, detach files, or restore an older backup over newer sales. Send this report for review before recovery.");
        return report.ToString();
    }

    internal static string InspectBackup(string connectionString, string catalog, string path)
    {
        var report = new StringBuilder("\r\nBACKUP INSPECTION — NO DATABASE RESTORE\r\n");
        report.AppendLine("Backup path on SQL server: " + path);
        var builder = new SqlConnectionStringBuilder(connectionString) { InitialCatalog = "master" };
        try
        {
            using (var connection = new SqlConnection(builder.ConnectionString))
            {
                connection.Open();
                // All RESTORE commands here are metadata/readability checks. No LOADHISTORY or restore destination.
                var headers = new DataTable();
                using (var command = new SqlCommand(HeaderQuery, connection))
                {
                    command.CommandTimeout = 120;
                    command.Parameters.Add("@path", SqlDbType.NVarChar, 4000).Value = path;
                    using (var reader = command.ExecuteReader()) headers.Load(reader);
                }
                DataRow selected = null;
                foreach (DataRow row in headers.Rows)
                {
                    report.AppendLine("Set " + row["Position"] + ": database=" + row["DatabaseName"] + "; type=" + BackupType(Convert.ToInt32(row["BackupType"])) + "; started=" + FormatDate(row["BackupStartDate"]) + "; finished=" + FormatDate(row["BackupFinishDate"]) + "; bytes=" + row["BackupSize"] + "; SQL=" + row["SoftwareVersionMajor"] + "." + row["SoftwareVersionMinor"] + "." + row["SoftwareVersionBuild"]);
                    if (Convert.ToInt32(row["BackupType"]) == 1 && String.Equals(Convert.ToString(row["DatabaseName"]), catalog, StringComparison.OrdinalIgnoreCase) && row["BackupFinishDate"] != DBNull.Value &&
                        (selected == null || Convert.ToDateTime(row["BackupFinishDate"]) > Convert.ToDateTime(selected["BackupFinishDate"]) ||
                        (Convert.ToDateTime(row["BackupFinishDate"]) == Convert.ToDateTime(selected["BackupFinishDate"]) && Convert.ToInt32(row["Position"]) > Convert.ToInt32(selected["Position"])))) selected = row;
                }
                if (selected == null)
                {
                    report.AppendLine("STOP: No completed full backup for the requested database was found. Do not restore it blindly. Differential/log backups require the matching backup chain.");
                    return report.ToString();
                }
                int position = Convert.ToInt32(selected["Position"]);
                report.AppendLine("Inspecting newest completed full backup for requested database: set " + position + ". This does not prove it contains the customer's latest sales.");
                using (var command = BackupCommand(BackupFilesQuery, connection, path, position))
                using (var reader = command.ExecuteReader())
                    while (reader.Read()) report.AppendLine("Backup file: " + reader["LogicalName"] + " [" + reader["Type"] + "]; original location=" + reader["PhysicalName"] + "; size=" + reader["Size"]);
                using (var command = BackupCommand(VerifyQuery, connection, path, position)) command.ExecuteNonQuery();
                report.AppendLine("VERIFYONLY succeeded for set " + position + ". The backup is complete/readable to SQL Server. This does not verify all data structures or prove the latest sales are included.");
            }
        }
        catch (SqlException ex) { foreach (SqlError error in ex.Errors) report.AppendLine("Backup inspection SQL error " + error.Number + ": " + error.Message); }
        report.AppendLine("No database was restored, replaced, attached, repaired or deleted. Review dates and remaining files before choosing a separate recovery destination.");
        return report.ToString();
    }

    private static SqlCommand BackupCommand(string sql, SqlConnection connection, string path, int position)
    {
        var command = new SqlCommand(sql, connection) { CommandTimeout = 1800 };
        command.Parameters.Add("@path", SqlDbType.NVarChar, 4000).Value = path;
        command.Parameters.Add("@position", SqlDbType.Int).Value = position;
        return command;
    }

    private static string FormatDate(object value) { return value == DBNull.Value ? "not recorded" : Convert.ToDateTime(value).ToString("yyyy-MM-dd HH:mm:ss"); }
    private static string BackupType(int type) { return type == 1 ? "Full database" : type == 2 ? "Transaction log" : type == 5 ? "Differential" : "Other (" + type + ")"; }

    private static string FileVisibility(string path)
    {
        try { var attributes = File.GetAttributes(path); return "PRESENT to this Windows account (SQL service permissions are a separate check)."; }
        catch (FileNotFoundException) { return "MISSING at this exact path."; }
        catch (DirectoryNotFoundException) { return "DIRECTORY MISSING at this exact path."; }
        catch (UnauthorizedAccessException) { return "NOT CHECKED: this Windows account lacks access. This is not proof that the file is missing."; }
        catch (IOException ex) { return "NOT CHECKED: " + ex.Message; }
    }
}
