# Unavailable customer database: preserve evidence first

Do not fix a failed upgrade connection by creating a blank database, replacing an existing one, detaching files or restoring an old test backup. SQL error 5120 with operating-system error 2 identifies a missing expected file; it is different from access denied. Confirm the original SQL instance and its database/file state before deciding on recovery.

Through 14.1.5.18, the app's Create/Blank DB replacement confirmation could DROP an existing database before creating another, and failed provisioning could drop the partial replacement. If the operator confirmed replacement, treat missing records/files as possible data loss. Version 14.1.5.19 removes that path but does not undo an earlier deletion. Do not promise that records are intact without evidence.

## Standalone inspection

`build/diagnostics/DatabaseReadOnlyCheck.cs` builds a standalone x86 .NET Framework executable without vendor dependencies. It does not start the POS, load its settings or run schema migrations. It opens master, reads SQL instance identity, login visibility permissions, database state and expected physical files. It inspects locally visible files only when SQL reports the same machine. Access denied is reported separately from missing files. A Windows login may not see a database, especially when offline; obtain an authorized sysadmin check before treating absence as established. Do not send passwords in chat or include them in reports.

The optional **Inspect backup (no restore)** button accepts a file path on the SQL server. It:

1. Lists all backup sets and their database, type, internal start/finish dates, size and SQL version using HEADERONLY.
2. Selects the newest completed full backup matching the requested database, using the later backup position to break tied timestamps. Differential/log sets are listed, not silently treated as independent full backups.
3. Reads that set's logical/physical file metadata using FILELISTONLY and checks completeness/readability using VERIFYONLY. It does not add LOADHISTORY or any restore destination/options.

A successful VERIFYONLY does not establish that the backup includes the newest sales or validate every data structure. Inspect any newer differential/log backup chain and remaining source files before recovery. A file named `latest.bak` or a recent Windows modification date alone is not sufficient evidence.

The tool prints/copies the report and attempts to save a uniquely named text report to the current user's Desktop. SQL credentials remain local and are not included. If deleted-file recovery might be necessary, avoid additional writes to the affected volume; have the customer/technician run the tool from suitable external storage and preserve evidence first. Do not install the product update while disk recovery remains under consideration.

There is no RESTORE DATABASE, BACKUP, CREATE/ALTER/DROP DATABASE, attach/detach, DBCC repair, migration or history import in the inspection utility. Its companion smoke test uses explicitly generated disposable databases and backup files on the development machine; never run mutation tests against a customer database.

Build from the repository root:

```powershell
$compiler = "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319\csc.exe"
New-Item -ItemType Directory -Force output\database-check | Out-Null
& $compiler /nologo /target:winexe /platform:x86 /optimize+ `
  /out:output\database-check\RestaurantPOS_DatabaseCheck.exe `
  /reference:System.dll,System.Core.dll,System.Data.dll,System.Drawing.dll,System.Windows.Forms.dll `
  build\diagnostics\DatabaseReadOnlyCheck.cs
$check = Start-Process output\database-check\RestaurantPOS_DatabaseCheck.exe `
  -ArgumentList '--self-test' -WindowStyle Hidden -Wait -PassThru
if ($check.ExitCode -ne 0) { throw 'Diagnostic query self-test failed.' }
```

## Recovery boundary

Obtain the complete admin-level database report and internal backup timestamps first. Preserve the freshest backup and any remaining data/log files on separate storage. Do not overwrite the only backup. If restoration is appropriate, first agree on the exact backup set and a separate new database/file destination, then validate the restored copy and its latest transactions before changing the POS connection. Restoring an old backup over newer sales is not an upgrade procedure.

Microsoft references: [SQL error 5120](https://learn.microsoft.com/en-us/sql/relational-databases/errors-events/mssqlserver-5120-database-engine-error), [HEADERONLY](https://learn.microsoft.com/en-us/sql/t-sql/statements/restore-statements-headeronly-transact-sql), [VERIFYONLY and its limits](https://learn.microsoft.com/en-us/sql/t-sql/statements/restore-statements-verifyonly-transact-sql).
