# RestaurantPOS14 installer

The generated setup installs RestaurantPOS14 to:

`%ProgramFiles(x86)%\Hitech Computers\RestaurantPOS14`

It includes and silently installs the core workstation prerequisites when the installed version is missing or older:

- Microsoft .NET Framework 4.8 (offline installer)
- Microsoft Visual C++ 2015-2022 Redistributable (x86), version 14.44.35211.0
- SAP Crystal Reports runtime for .NET Framework (x86), version 13.0.24.2970
- the IDAutomationHC39M barcode font
- the user's original Microsoft SQL Server 2008 R2 Express x64 with management tools (`SQLEXPRWT_x64_ENU.exe`, 10.50.1600.1), for a fresh local deployment
- the pinned official PowerShell compatibility payload with real x64/x86 CLR 2 runtime checks; Windows enables .NET 3.5 if needed

The SAP package removes older Crystal 13.x x86 products through its MSI upgrade table. The Microsoft redistributable upgrades the shared x86 runtime in place. Newer compatible Crystal, Visual C++, and .NET releases are retained rather than downgraded or removed.

The setup recognizes the former Inno Setup product and legacy location at `%ProgramFiles(x86)%\Hi Tech Computers\Rest Touch\RestaurantPOS14`. It backs up the licence file, legacy database/e-invoice configuration, menu images, exported PDFs, and secondary-display images before silently removing the former version. The preserved data is restored to the new installation. Future releases use a stable AppId so setup upgrades replace the previous release instead of creating a duplicate installation.

From 14.1.5.17, current-product/same-folder updates run in place without invoking the old uninstaller. Genuine legacy/different-folder uninstalls run after Windows checks/closes file users, rather than inside PrepareToInstall. EXE/DLL checks include old locations, and remaining POS processes are listed by PID before removal/replacement. Setup does not force-kill a till. See `docs/INSTALLER_UPGRADES.md` for blocked-setup recovery and validation.

From 14.1.5.18, a verified old POS folder containing the barcode font is backed up and retained instead of invoking its uninstaller. This avoids deleting a font Windows still has open. Verified different-folder missing-uninstaller cases can also be retained; existing files and registration are left intact and noted on the finish page. Launch the new shortcut, selected by default. Existing barcode fonts are reused; fresh installations put the font under `autofonts` rather than the POS folder. No font is forcibly unregistered/replaced, and no Windows/SQL service is stopped. Legacy command parsing supports unquoted paths with spaces and reports exact Windows launch errors.

The database is stored in SQL Server and is not deleted by setup or uninstall. Database schema upgrades are performed by the application at startup. Microsoft Office, printer/terminal drivers, and other hardware-specific drivers remain external services or licensed integrations.

## Automatic SQL preparation in 14.1.5.14

Before any SQL action, `SqlExpressBootstrap.exe` inspects both registry views, SQL service names, standard existing SQL data directories and POS connection/settings markers. Any existing engine, service, data or connection configuration causes SQL preparation to be skipped. That includes other SQL versions/instance names and deployments using a remote server. The bootstrapper never upgrades, repairs or uninstalls an existing SQL installation, starts/stops its service, changes its passwords, or opens its customer database.

For a clean x64 PC only, setup installs the verified PowerShell compatibility assemblies/registrations in both registry views and verifies real x64/x86 PowerShell 2.0 runspaces. It then invokes the original pinned SQL package in unattended Install mode with `SQLENGINE,SSMS`, creates `SQLEXPRESS`, grants the installing Windows account access and uses Windows authentication. Local shared-memory access is available; TCP/named-pipe network exposure is disabled by default. No SQL password is embedded. After successful fresh installation, the only SQL validation query reads the server version from `master`.

No backup is bundled or restored and no user database is created, overwritten or deleted by this step. Use the application's Database Setup to choose the customer's freshest backup and Windows authentication (`.\SQLEXPRESS`) on a new PC. Existing connection settings are retained.

Prerequisites are prepared before removal of the old POS application. On a failure or required restart, the old app remains in place. Windows may need internet access/matching Windows media to enable .NET 3.5. If setup requests a restart, restart and rerun the same combined installer; detection makes subsequent preparation idempotent.

SQL Server 2008 R2 remains unsupported on Windows 11. The package implements the requested legacy workaround; it does not make every Windows/hardware combination supported. A clean-PC installation check and an attended printer/device test remain necessary. See `legacy-sql/README.md` for Microsoft's guidance and the explicit mitigation implementation.

From 14.1.5.11, files preserved before removing an older installation are retained under `%ProgramData%\RestaurantPOS14\UpgradeBackups\<timestamp>-<version>`. Setup checks restoration results and reports an error if it cannot return preserved files to the new installation. These recovery copies remain after setup exits.

## Customer database upgrade

Keep using the customer's latest live database. Take a fresh SQL backup and copy the original Menu Items Image and Secondary Display Images folders before deployment. A SQL `.bak` contains the database; menu-image paths do not include the external files themselves.

Close the POS on every till sharing that database, install the update, then start one updated till first and allow the compatibility migration to finish. Update the remaining tills before opening them. Check terminal-specific printer/device settings and perform an attended receipt test.

Setup never restores the development/customer test backup or replaces SQL sales tables. Do not restore an older backup over a customer's newer live database to install this update. If moving to a replacement PC, restore the customer's freshest backup into the intended SQL instance and migrate external assets and local connection/device configuration.

## Build

From the repository root:

```powershell
.\installer\Build-Installer.ps1
```

Place the verified original SQL installer under `installer\prerequisites`, or stage it with:

```powershell
.\installer\Build-Installer.ps1 -SqlInstallerPath 'F:\Sql server 2008 r2 (64 bit)\SQLEXPRWT_x64_ENU.exe'
```

The build pins SQL SHA-256 `C2210394515A96DBA37B88EA3B1E87659AA5984026AB97D0EAA63E7AE42F6F1B` and validates its Microsoft signature. The legacy PowerShell repair and SQL bootstrapper are rebuilt and self-tested before Inno compilation. The SQL installer and generated tools remain excluded from Git.

Use `-SkipAppBuild` only when the current `Release|x86` output has already been rebuilt and verified.

The setup executable and its SHA-256 file are written to `output\installer`.

For unattended deployment:

```powershell
Hitech_RestaurantPOS14_Setup_14.1.5.18.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART
```

Prerequisite installation logs are kept under `%ProgramData%\RestaurantPOS14\InstallLogs`.
