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

## Separate recovery-copy utility

`build/diagnostics/RecoveryCopy.cs` is a separate tool from the read-only checker. **It writes a new database and new files when the operator confirms its plan.** It is not bundled into or automatically run by app setup. The application and installer remain version 14.1.5.19.

Use it only after the backup has been reviewed and the customer has selected its recovery point. In the October 31 case, the operator corrected the earlier response: there were no later sales needing preservation, so the verified morning full backup is the chosen source. The original MDF/LDF files remain present and must still be retained; the failed SQLEXPRESS connection does not establish their health or ownership.

The tool must run locally on the SQL machine with Windows authentication and SQL sysadmin visibility. Preparing a plan reads backup headers/file lists and destination metadata; it does not restore anything. It shows the backup date/set, original database name, generated recovery catalog and every new file path. It chooses the current SQL instance's master data directory and generates a unique `RPOS_DB_Recovery_YYYYMMDD_<guid>` catalog/file prefix. The operator confirms that concrete plan before creation. Windows elevation may be needed for destination-file checks; access denied aborts rather than being treated as an absent file.

Execution rereads the backup metadata to reject a changed backup, checks that the new catalog and every destination are unused, rejects any original-file destination, and checks local free space with headroom. It restores only into the generated new catalog with explicit MOVE entries for all ordinary data/log files. There is no REPLACE, DROP, attach, original-file move/delete, automatic cleanup or POS connection change. Missing-file, damaged/snapshot/partial/nonstandard backup cases stop for review. A failed restore/check retains the partial recovery copy.

The tool runs full CHECKDB with no repair option on the new copy, requires its English zero-allocation/zero-consistency-error summary, and checks core POS table presence. It reports table row counts without displaying customer row contents. A successful report says `RECOVERY COPY READY`. This is not automatic activation: review the report and confirm the recovered data before changing the app connection or renaming any catalog. Close the POS while making and reviewing the copy. Keep both original files and the backup unchanged.

Build separately:

```powershell
& "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319\csc.exe" `
  /nologo /target:winexe /platform:x86 /optimize+ `
  /out:output\database-check\RestaurantPOS_RecoveryCopy.exe `
  /reference:System.dll,System.Core.dll,System.Data.dll,System.Drawing.dll,System.Windows.Forms.dll `
  build\diagnostics\RecoveryCopy.cs
```

`RecoveryCopySmoke.cs` performs writes only against generated `CodexRecoverySource_*` and `CodexRecoveryCopy_*` development fixtures and its own temporary backup directory. It is not a customer recovery command. Never run its fixture setup/cleanup against a real customer's data.

## Activating a reviewed recovery copy

`RecoveryActivation.cs` is a distinct optional write-capable utility. It is only prepared after a customer report confirms `RECOVERY COPY READY` and a clean CHECKDB. The October 31 report now establishes a successful full restore with zero allocation/consistency errors and the expected POS tables/records. Activation and application launch still require customer-side confirmation; development tests do not establish them.

Compile a private `RecoveryActivationTarget.generated.cs` beside the generated output using `RecoveryActivationTarget.example.cs` as a template. Fill the exact machine, instance, generated recovery catalog, backup finish timestamp and reviewed core-table counts. Keep that target file and customer reports outside Git. Do not automatically select an arbitrary newest database or allow an existing active catalog to be replaced.

The customer-specific executable first checks the local machine/SQL instance and sysadmin visibility, confirms the active `RPOS_DB` name is absent, verifies restore history against the selected backup finish time, verifies ONLINE/MULTI_USER/writable state and separate recovery file names, and checks the reviewed record counts. Preparing the plan is read-only. The operator reviews and confirms the rename plan.

The only write is `ALTER DATABASE <reviewed-copy> MODIFY NAME = <active-name>`, with a bounded lock wait. There is no restore/replace/drop, forced single-user mode, rollback/disconnection, permission/service change, file move/delete or app-settings write. It refuses an active competing connection rather than terminating it. The database ID, physical file metadata and all-table row-count snapshot are compared before/after, with exact reviewed core-table counts rechecked. SQL Server legitimately updates `sys.databases.create_date` on rename: it is checked for changes before activation but excluded from the post-rename comparison. A post-check failure preserves current state and reports that the rename may already have completed; never auto-rename back or delete anything after such a failure.

After `ACTIVATION COMPLETE`, install/use 14.1.5.19 through its new desktop shortcut. If SQL Server Setting opens, choose **Use an existing database**, the verified original SQL instance and the already tested authentication method, then Save Setting and restart. Never use Create/Blank DB for this step. The normal schema compatibility migration runs only on the recovered active copy. Verify the customer's recent bills before returning to service; retain the original data/log files and backup.

Build the targeted utility separately (the generated target contains no credentials):

```powershell
& "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319\csc.exe" `
  /nologo /target:winexe /platform:x86 /optimize+ `
  /out:output\database-check\RestaurantPOS_ActivateRecovery.exe `
  /reference:System.dll,System.Core.dll,System.Data.dll,System.Drawing.dll,System.Windows.Forms.dll `
  build\diagnostics\RecoveryActivation.cs output\database-check\RecoveryActivationTarget.generated.cs
```

`RecoveryActivationSmoke.cs` uses only generated development source/recovery/activation catalogs and a temporary backup. Its tests are not customer commands. The app and installer are unchanged at 14.1.5.19; neither recovery utility is automatically run by setup.

Microsoft references: [renaming and physical filenames](https://learn.microsoft.com/en-us/sql/relational-databases/databases/rename-a-database), [creation-date behavior](https://learn.microsoft.com/en-us/sql/relational-databases/system-catalog-views/sys-databases-transact-sql).
