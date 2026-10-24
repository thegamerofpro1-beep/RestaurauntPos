# RestaurantPOS14 installer

The generated setup installs RestaurantPOS14 to:

`%ProgramFiles(x86)%\Hitech Computers\RestaurantPOS14`

It includes and silently installs the core workstation prerequisites when the installed version is missing or older:

- Microsoft .NET Framework 4.8 (offline installer)
- Microsoft Visual C++ 2015-2022 Redistributable (x86), version 14.44.35211.0
- SAP Crystal Reports runtime for .NET Framework (x86), version 13.0.24.2970
- the IDAutomationHC39M barcode font

The SAP package removes older Crystal 13.x x86 products through its MSI upgrade table. The Microsoft redistributable upgrades the shared x86 runtime in place. Newer compatible Crystal, Visual C++, and .NET releases are retained rather than downgraded or removed.

The setup recognizes the former Inno Setup product and legacy location at `%ProgramFiles(x86)%\Hi Tech Computers\Rest Touch\RestaurantPOS14`. It backs up the licence file, legacy database/e-invoice configuration, menu images, exported PDFs, and secondary-display images before silently removing the former version. The preserved data is restored to the new installation. Future releases use a stable AppId so setup upgrades replace the previous release instead of creating a duplicate installation.

The database is stored in SQL Server and is not deleted by setup or uninstall. Database schema upgrades are performed by the application at startup. SQL Server itself, Microsoft Office, printer/terminal drivers, and other hardware-specific drivers are external services or licensed integrations and are not installed by this workstation package.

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

Use `-SkipAppBuild` only when the current `Release|x86` output has already been rebuilt and verified.

The setup executable and its SHA-256 file are written to `output\installer`.

For unattended deployment:

```powershell
Hitech_RestaurantPOS14_Setup_14.1.5.13.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART
```

Prerequisite installation logs are kept under `%ProgramData%\RestaurantPOS14\InstallLogs`.
