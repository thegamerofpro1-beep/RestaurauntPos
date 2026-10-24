# SQL Server 2008 R2 PowerShell prerequisite repair

This is an explicit legacy deployment helper for the user's `SQLEXPRWT_x64_ENU.exe` (10.50.1600.1) on x64 Windows 11. It does not make SQL Server 2008 R2 a supported Windows 11 product. Microsoft lists it as unsupported; prefer a separately tested migration to a supported SQL/Windows combination for long-term deployment.

Microsoft removed PowerShell 2.0 from recent Windows 11 releases and published `ps2DLC.zip` as a temporary mitigation. This helper embeds that exact archive, verifies its SHA-256 and installs its real legacy assemblies into the GAC. It registers the legacy engine only after assembly verification. It intentionally does not execute `loadGAC.ps1` or import its `.reg` files because those files also set machine-wide PowerShell execution policies to Bypass/Unrestricted. Existing execution policies and modern PowerShell registrations remain unchanged.

## Use on the new PC

1. Copy `Fix-SQL2008R2-Windows11.exe` beside the original SQL installer.
2. Run the repair tool and approve Windows administrator elevation. If .NET 3.5 is missing, Windows servicing enables it using Windows Update; matching Windows installation media may be needed on an offline PC. No automatic restart is performed.
3. If the tool requests a restart, restart and rerun it.
4. On successful repair, run the original `SQLEXPRWT_x64_ENU.exe` and complete the SQL installation normally.

The tool does not start SQL setup, uninstall/upgrade any SQL instance, stop SQL services, open a database connection or restore/delete/update customer records. A PC already running a customer SQL instance should retain that instance. This prerequisite repair is separate from the POS installer and is not silently applied to every till.

Logs, the original legacy-registration backup and the verified payload are retained under `%ProgramData%\Hitech Computers\Sql2008R2Compat\<timestamp>`.

## Validation and build

```powershell
.\installer\legacy-sql\Build-LegacySqlFix.ps1
.\output\sql2008-win11-fix\Fix-SQL2008R2-Windows11.exe --check
.\output\sql2008-win11-fix\Fix-SQL2008R2-Windows11.exe --self-test
.\output\sql2008-win11-fix\Fix-SQL2008R2-Windows11.exe --verify-runtime
```

The build PC needs .NET 3.5's CLR 2 compiler and the .NET 4.x compiler. The output is a self-contained x64 helper containing the Microsoft archive and a tiny CLR 2 probe. The probe creates a real PowerShell runspace and evaluates only `$PSVersionTable.PSVersion.ToString()`; success requires PowerShell 2.0 on CLR 2, rather than trusting registry values alone.

On Windows 11 Pro build 26200, the repair was applied with administrator elevation and verified: all nine legacy assemblies resolved, the engine registration became 2.0, and the real runspace reported `LegacyPowerShell=2.0`, `CLR=2.0.50727.9188`. Execution policy values before/after were identical. The existing SQLEXPRESS service stayed running. SQL setup itself was not run over the active customer instance, so no claim is made that every subsequent SQL setup rule or Windows 11 behavior is supported.

The original SQL installer was verified as Microsoft-signed and left unchanged. A repair helper and its checksum were placed beside it on E: for transfer to the new PC. Current PowerShell 5.1/7 hosts can still report a fallback when invoked with `-Version 2`; the separate CLR 2 probe verifies the restored legacy hosting components used by old software.

## Official sources

- [Microsoft KB5065506: PowerShell 2.0 removal and temporary mitigation](https://support.microsoft.com/en-gb/servicing/os/windows/docs/2025/08/powershell-2-0-removal-from-windows)
- [Microsoft SQL Server/Windows compatibility matrix](https://learn.microsoft.com/en-us/troubleshoot/sql/database-engine/install/windows/use-sql-server-in-windows)
- [Official mitigation archive](https://download.microsoft.com/download/2b37839b-e146-465a-a78c-c9066609c553/ps2DLC.zip), SHA-256 `D9812E7BE1F72FF49D73F3179E207AA0000852D9D0EFD92455AD376FAD5D9B7C`
