# SQL Server 2008 R2 PowerShell prerequisite repair

This is an explicit legacy deployment helper for the user's `SQLEXPRWT_x64_ENU.exe` (10.50.1600.1) on x64 Windows 11. It does not make SQL Server 2008 R2 a supported Windows 11 product. Microsoft lists it as unsupported; prefer a separately tested migration to a supported SQL/Windows combination for long-term deployment.

Microsoft removed PowerShell 2.0 from recent Windows 11 releases and published `ps2DLC.zip` as a temporary mitigation. This helper embeds that exact archive, verifies its SHA-256 and installs its real legacy assemblies into the GAC. It registers the legacy engine only after assembly verification. It intentionally does not execute `loadGAC.ps1` or import its `.reg` files because those files also set machine-wide PowerShell execution policies to Bypass/Unrestricted. Existing execution policies and modern PowerShell registrations remain unchanged.

## Use on the new PC

1. Copy `Fix-SQL2008R2-Windows11.exe` beside the original SQL installer.
2. Run the repair tool and approve Windows administrator elevation. If .NET 3.5 is missing, Windows servicing enables it using Windows Update; matching Windows installation media may be needed on an offline PC. No automatic restart is performed.
3. If the tool requests a restart, restart and rerun it.
4. On successful repair, run the original `SQLEXPRWT_x64_ENU.exe` and complete the SQL installation normally.

The repair tool itself does not start SQL setup, uninstall/upgrade any SQL instance, stop SQL services, open a database connection or restore/delete/update customer records. A PC already running a customer SQL instance should retain that instance.

## Combined POS setup (14.1.5.14)

At the user's explicit request, the combined POS installer now embeds this repair and the original signed SQL installer. `SqlExpressBootstrap.exe` checks both registry views, SQL services (including stopped services), standard SQL data directories and existing POS connection/settings markers. Finding any of these returns `PRESERVE_EXISTING` before running either payload or opening any database connection. This also preserves configured remote-server deployments.

Only a fresh x64 deployment runs the repair with `--apply-quiet`, followed by the original SQL installer for a new local `SQLEXPRESS` engine and management tools. It uses Windows authentication and the installing Windows account as SQL administrator; it embeds no SQL password. TCP and named pipes are disabled for this local deployment. There is no upgrade, repair, uninstall or backup-restore action. A successful fresh installation is checked through a read-only server-version query against `master`.

Exit code 3010 stops preparation for a restart before the old POS is removed. Restart and rerun the same setup. Customer backup selection/restoration remains an explicit step in the application's Database Setup. Always use the latest customer backup, not an older development fixture.

Logs, the original legacy-registration backup and the verified payload are retained under `%ProgramData%\Hitech Computers\Sql2008R2Compat\<timestamp>`.

## Validation and build

```powershell
.\installer\legacy-sql\Build-LegacySqlFix.ps1
.\output\sql2008-win11-fix\Fix-SQL2008R2-Windows11.exe --check
.\output\sql2008-win11-fix\Fix-SQL2008R2-Windows11.exe --self-test
.\output\sql2008-win11-fix\Fix-SQL2008R2-Windows11.exe --verify-runtime
```

The build PC needs .NET 3.5's CLR 2 compilers and the .NET 4.x compiler. The output is a self-contained x64 helper containing the Microsoft archive and two tiny CLR 2 probes, one x64 and one x86. Each probe creates a real PowerShell runspace and evaluates only `$PSVersionTable.PSVersion.ToString()`; success requires PowerShell 2.0 on CLR 2, rather than trusting registry values alone. Both legacy registry views are backed up and registered without changing execution policies.

On Windows 11 Pro build 26200, the repair was applied with administrator elevation in quiet mode and verified: all nine legacy assemblies resolved, both engine registrations became 2.0, and both real runspaces reported `LegacyPowerShell=2.0`, `CLR=2.0.50727.9188`. Execution policy values before/after were identical. The existing SQLEXPRESS service stayed running. The bootstrap's 32-case preservation decision matrix passed. An actual `--ensure` run on this workstation with deliberately nonexistent SQL/repair executable paths returned success with `PRESERVE_EXISTING`, confirming neither payload was invoked. SQL setup itself was not run over the active customer instance. A clean-PC SQL installation has not been performed, so no claim is made that every subsequent SQL setup rule or Windows 11 behavior is supported.

The original SQL installer was verified as Microsoft-signed and left unchanged. The reconnected drive is F: on this workstation; a repair helper and its checksum were placed beside the original installer there for transfer. The exact 259,545,952-byte SQL payload is pinned to SHA-256 `C2210394515A96DBA37B88EA3B1E87659AA5984026AB97D0EAA63E7AE42F6F1B`. Current PowerShell 5.1/7 hosts can still report a fallback when invoked with `-Version 2`; the separate CLR 2 probes verify the restored legacy hosting components used by old software.

## Official sources

- [Microsoft KB5065506: PowerShell 2.0 removal and temporary mitigation](https://support.microsoft.com/en-gb/servicing/os/windows/docs/2025/08/powershell-2-0-removal-from-windows)
- [Microsoft SQL Server/Windows compatibility matrix](https://learn.microsoft.com/en-us/troubleshoot/sql/database-engine/install/windows/use-sql-server-in-windows)
- [Official mitigation archive](https://download.microsoft.com/download/2b37839b-e146-465a-a78c-c9066609c553/ps2DLC.zip), SHA-256 `D9812E7BE1F72FF49D73F3179E207AA0000852D9D0EFD92455AD376FAD5D9B7C`
