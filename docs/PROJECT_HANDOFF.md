# RestaurantPOS14 project handoff

- Last updated: 7 December 2026
- Repository: `https://github.com/thegamerofpro1-beep/RestaurauntPos`
- Default branch: `main`
- Application file version: `14.1.5.21`
- Assembly version: `14.1.5.0`
- Database schema version: `6`

## Purpose

**Latest source snapshot, 7 December 2026:** the user supplied further online-ordering changes before the GitHub push: redesigned website/assets, dish images/modifiers/notes, waiter PIN authentication and table features, e-receipts, improved hosting/address handling, cart lifecycle handling, and `OnlineAutoDispatcher`. `Hosting.AutoSendAndPrintKot` defaults to false; when explicitly enabled, validated incoming orders can create native KOT/take-away records and print kitchen slips automatically. This supersedes the earlier manual-only receiving description for that opt-in mode. Ten website tests and an isolated Online Release/x86 compilation passed for this snapshot. The automatic native dispatch/payment/hardware paths were not executed for the upload check. The file version is still 14.1.5.21; existing installer artifacts were built before these newer source changes and must be rebuilt for distribution. The user explicitly chose public GitHub publication; do not repeat the earlier private/public question.

14.1.5.21 integrates local Wi-Fi and ngrok public hosting into Online's Advanced Settings. Read [LOCAL_NGROK_HOSTING.md](LOCAL_NGROK_HOSTING.md) first. The email is an account label; ngrok still requires the user's protected token. Online setup includes the portable website runtime, supports app-wide receiving/auto-start, and preserves the user data directory across updates. A live public tunnel has not been tested without a user token; synthetic and local SQL tests do not establish destination internet reachability. The older no-hosting/domain decision below describes the standalone deployment; managed ngrok mode now avoids needing separate hosting.

Current release adds Standard and Online editions installed side by side, sharing an existing restaurant database. The user selected an owned internet website with table QR ordering and has no hosting/domain yet. Read [EDITIONS_ONLINE_ORDERING.md](EDITIONS_ONLINE_ORDERING.md) and the server README. Base schema stays 6; Online lazily adds its own inbox table. Customer production databases were not modified by these tests. Remote recovery activation/app launch remain unconfirmed; earlier 14.1.5.19 recovery notes below are historical, not proof of activation.

This document is the durable context for continuing the RestaurantPOS14 work in a new Codex task or on another PC. It summarizes the user's requests and the implementation decisions established during the original task. It is not a verbatim chat transcript and does not contain credentials, production database contents, temporary screenshots, printer data, or generated installers.

A new agent should read this document, `AGENTS.md`, `README.md`, `CHANGELOG.md`, `docs/BUILD.md`, `docs/CONFIGURATION.md`, `docs/DATABASE_UPGRADES.md`, and the relevant feature document before modifying the application.

## Product and deployment baseline

- Windows desktop restaurant POS recovered as VB.NET source.
- Target framework: .NET Framework 4.8.
- Build target: x86.
- Database: Microsoft SQL Server, including databases created by the first released version.
- Receipts: SAP Crystal Reports x86 runtime 13.0.24.
- Main solution: `src/RestaurantPOS14/RestaurantPOS14.sln`.
- Main project: `src/RestaurantPOS14/RestaurantPOS14.vbproj`.
- Installation directory: `%ProgramFiles(x86)%\Hitech Computers\RestaurantPOS14`.
- Repository visibility is public, explicitly selected by the user on 7 December 2026. Public publication does not make workstation credentials, customer databases or private runtime state part of the source project.
- Machine-specific credentials and runtime state must stay outside Git.

## User-visible requirements established in the original task

### SST and service charge

- Back Office > Other Settings provides a manually editable SST percentage beside Service Charge.
- The saved SST rate applies consistently to dine-in, takeaway, home-delivery, express and split-bill invoices.
- Exclusive SST is added to the total. Inclusive SST is extracted for display without increasing the total again.
- All customer receipts show numeric SST percentage and amount.
- Receipt order is currently **Sub Total first, SST below it**. This is intentional: the request to move SST above Sub Total was later explicitly undone.
- Service Charge is presented in the same style as SST, with percentage and amount aligned with the receipt Amount column.
- Receipt monetary values use `RM` and two decimal places.
- Receipt item quantities and the total quantity use whole numbers. The footer quantity is aligned with item quantities.
- The colored customer display shows the SST percentage and can optionally show an `SST Amt.` item column.
- Back Office > Other Settings controls whether the secondary-display SST column is visible.
- Secondary-display monetary values use the `RM` prefix and two decimal places.
- Large secondary-display totals must remain right-aligned and visible rather than extending beyond the screen.

### Final payable rounding

- New or recalculated final bills round to the nearest RM0.10.
- Midpoints use away-from-zero rounding: RM1.64 -> RM1.60; RM1.65 and RM1.67 -> RM1.70; RM121.85 -> RM121.90.
- Display currency retains two decimals, so the visible form is `RM 1.70`, not `RM 1.7`.
- Rounding occurs only after taxes, service/parcel/delivery charges, tips, gift-card deductions and loyalty redemption.
- Never apply 10-sen rounding to item prices, line totals, discounts, SST/service-charge amounts, cash tendered or change.
- The rounded payable value drives validation, persisted invoice GrandTotal, receipts, customer display, cash/card settlement, change and accounting entries.
- Historical paid receipt reprints keep their original stored total. There is no historical database backfill.
- The implementation boundary is `Configuration/MoneyMath.vb` plus `Billing/PayableTotal.vb`. Do not replace the general `RoundCurrency` behavior with final-total rounding.

### Printing and cash drawer

- A receipt must use the enabled printer selected for the current terminal in Terminal Settings.
- Microsoft Print to PDF exports to a PDF file; it must not silently replace a configured physical receipt printer.
- Crystal Reports printer settings must use the selected printer driver's page settings.
- Missing/unavailable printer errors must identify the printer problem instead of raising a generic null-reference exception.
- The Front Office drawer button, dine-in Save & Print and split-bill drawer paths share one guarded cash-drawer implementation.
- A disabled or unconfigured drawer is a no-op during settlement.
- Drawer failure is logged and reported as a Cash Drawer problem, but must not prevent receipt printing.
- Never call spooler functions with a null or invalid printer handle.

### Legacy database compatibility

- The current application must open and upgrade a database created by the very first version without manual SQL changes or missing-column errors.
- Startup performs transactional, idempotent migrations guarded by a cross-terminal application lock.
- Schema state and migration history are stored in the database and verified after migration.
- New database creation and existing database upgrade use the same compatibility migration path.
- The migration adds optional settings, terminal/display fields, multi-printer fields, MyInvois queue/status fields and safe unpaid-bill cancellation storage as needed.
- Forms must tolerate old optional columns while migration is in progress; one missing optional field must not disable printing.
- First-run database creation must use the authentication mode and credentials selected in SQL Server Setting for every provisioning connection.
- Configuration is saved only after the full schema succeeds and passes required-schema validation.
- A failed provision must expose useful SQL number/procedure/line details and must not claim success or leave the app pointed at a partial database.
- Existing SQL Server data is never deleted by app setup or uninstall.
- From 14.1.5.19, first-run Create/Blank DB also cannot replace an existing catalog, even when offline or unavailable. `DatabaseProvisioningSafety.CreateNewOnly` issues only a new CREATE DATABASE after checking metadata; SQL error 1801 covers concurrent/hidden existing catalogs. Failed provisioning retains the partial database. Never reintroduce the old replace prompt, DROP helper or failure cleanup that deleted a newly created catalog.
- SQL Server Setting defaults to the existing database and restores the saved instance/authentication choice. It validates the selected existing schema before saving; a connection error must not steer an upgrade toward a blank database. The test button only checks server/catalog metadata and must not claim that the underlying database files are healthy.
- Earlier versions through 14.1.5.18 had a destructive app-level Create/Blank DB replacement path despite installer preservation. A customer confirmed choosing Yes before reporting missing SQL files/database metadata. Treat that incident as possible data loss until the original instance, admin visibility, remaining files and newest backup are established. Do not imply that installer preservation means the app-level replacement was safe.
- `build/diagnostics/DatabaseReadOnlyCheck.cs` is a separate x86 .NET Framework utility with optional header/file-list/VERIFYONLY backup inspection. See `docs/DATABASE_RECOVERY.md`. Do not run migrations, restore/replace/detach/repair operations, or install onto a possibly affected recovery volume merely to diagnose missing records. The old September test backup must never replace newer customer sales.
- `build/diagnostics/RecoveryCopy.cs` is a distinct, optional write-capable tool: operator-reviewed plan, unique new catalog/files, full CHECKDB without repair, no replacement/deletion or automatic activation. It is not run by setup. The customer later corrected the later-sales answer to none needing preservation, selecting the verified morning full backup as the recovery point. Original MDF/LDF files remain present; preserve them. See `docs/DATABASE_RECOVERY.md` for the boundaries and fixture tests. App/installer version remains 14.1.5.19; a successful customer restore/activation has not been established by development tests.
- The subsequently supplied customer report establishes successful recovery-copy restore with zero allocation/consistency errors and populated historical POS tables. `RecoveryActivation.cs` is an optional targeted rename utility prepared from that reviewed report using ignored customer-specific target metadata. It refuses an existing active name or changed/wrong copy, preserves files/records and does not write app settings. Twenty-two synthetic tests passed. Customer activation/app launch remain unconfirmed. After success use 14.1.5.19 and the existing-database SQL setting, never Create/Blank DB. See the recovery document before continuing.

### Dine-in tables and unpaid bills

- In 14.1.5.16, `Tables/BillingTableButtons.vb` owns the Dine In Billing list query and captions. Never concatenate lifetime ODN history into a button caption: more than 32,000 characters reproduced the exact vendor DrawString GDI+ error. Show at most eight current order-number previews for the same table/operator and cap captions at 256 characters; preserve all source records and load all current items separately when selected.
- Billing buttons carry the full table identity in Tag. Never parse identity from a shortened/display-normalized caption. Keep the waiter filter and deleted-table billing access. Preserve Unicode/quote safety in the legacy IN-list selection query.

- Back Office table deletion works regardless of open/closed/reserved/previously used state, subject to the existing Tables delete permission and confirmation. `Tables/TableDeletion.vb` sets the original `R_Table.Status` to `Deleted` and writes the existing Logs audit in one serializable transaction. Never replace this with physical deletion: legacy foreign keys can cascade into reservations/layout/mappings or reject history references.
- Deleted table names remain reserved. Preserve parent keys, orders, invoice lines, reservations and layout/mapping records. Hide deleted tables from normal management, new-order selectors, layout editing and exports; permit their remaining open/served/prepared orders in Dine In Billing (including the existing waiter operator filter) until settled. Do not auto-cancel, mark paid or rewrite historical records. No new schema is needed.
- Keep `TableDeletion.VisibleStatusSql` and `BillingStatusSql` consistent across those screens. Stale Activate/Deactivate actions must not revive deleted tables. Mutation tests belong only in the automatically named `CodexTableDeletion_*` synthetic databases.

- Table numbers are business labels, not guaranteed integers. Valid examples include names, punctuation, Unicode text and merged-table sets.
- Never feed a table label into an integer parser or concatenate it into SQL.
- Existing unpaid-bill lookups use parameterized BillID queries and preserve text table names.
- The earlier error `Table number must be a non-negative whole number` was caused by incorrectly treating table labels as numeric IDs.
- If a normal unpaid bill already exists for a selected table, the operator should be guided to Dine In Billing rather than being left unable to proceed.
- `Cancel Unpaid Bill` is available to every signed-in user, not administrator-only.
- Cancellation requires a reason and confirmation and is limited to fully unpaid normal dine-in bills.
- It must reject paid/part-paid, split, account-linked, loyalty-linked and e-invoice-linked bills.
- Cancellation archives the complete bill/items/accounting snapshot and writes the existing cancellation audit in one serializable transaction.
- Kitchen-order history and stock are intentionally retained.
- Canceled bill IDs remain reserved to prevent number reuse.
- See `docs/UNPAID_BILL_CANCELLATION.md` and `Billing/UnpaidBillCancellation.vb` before changing this workflow.

### Advanced settings and MyInvois

- Enabling Checklist or MyInvois on an original database must not raise `Invalid column name` for `EnableChecklist`, `EnableMyInvoice`, `MyInvoiceBaseUrl`, `MyInvoiceClientId`, `MyInvoiceClientSecret`, or `MyInvoiceEnvironment`.
- The compatibility migration owns these fields; individual forms should not run competing ad-hoc schema patches.
- Missing MyInvois credentials keep an invoice queued with a retryable error. Never fabricate a successful approval response.
- Secrets are resolved from protected/local settings. Do not commit live client IDs, secrets, API keys or database passwords.

### Performance and defensive behavior

- Login PIN verification uses compatible salted PBKDF2 hashes through Windows native cryptography; legacy first-version PIN storage remains transparently readable and upgradable.
- Employee-record checks may run independently. Do not restore the old serial multi-second login scan.
- Do not eagerly construct Front Office during administrator login.
- Non-critical audit writes stay off the navigation path.
- User permissions are loaded into one per-user cache and invalidated after rights changes.
- Direct selected-row use requires empty/selection guards.
- Financial and quantity division requires zero-denominator guards.
- Dynamic SQL inputs must be parameterized or passed through the typed/escaped `Security/SqlInput.vb` boundary.
- External HTTP calls are bounded, use HTTPS except for explicitly allowed loopback gateways, and fail safely.
- Exceptions should reach `Diagnostics/ApplicationDiagnostics.vb`; avoid empty catch blocks.
- Graceful application shutdown replaces abrupt Visual Basic `End` behavior.
- See `docs/DEFENSIVE_CODE_AUDIT.md` for the completed broad audit and remaining architectural debt.

## Receipt reports

The four customer receipt resources are:

1. `src/RestaurantPOS14/RestaurantPOS14.rptRestaurantPOSFinalBillKOTInvoice.rpt`
2. `src/RestaurantPOS14/RestaurantPOS14.rptRestaurantPOSTAInvoice.rpt`
3. `src/RestaurantPOS14/RestaurantPOS14.rptRestaurantPOSHDInvoice.rpt`
4. `src/RestaurantPOS14/RestaurantPOS14.rptRestaurantPOSEBInvoice.rpt`

Their generated wrapper classes call `Reporting/ReceiptReportCompatibility.Apply`. That repair boundary exists because upgraded PCs may load Crystal formulas containing a stale `Restaurant_OrderedProduct.servicechargePer` field. The correct legacy fields are `VATPer` for Service Charge and `STPer` for SST. Do not remove the compatibility repair or perform blind text replacement inside database-field references.

Current layout invariants:

- Sub Total is above SST.
- SST and Service Charge amounts are right-aligned with the item Amount column.
- Percent fields are wide/small enough not to overlap Sub Total.
- Quantities contain no decimals.
- Total quantity aligns with the quantity column above it.
- Grand Total remains prominent and long values do not clip.

Receipt `.rpt` resources are binary. Use the existing Crystal updater/verification harnesses rather than attempting text edits.

## Secondary customer display

- Implemented in `frmSecondaryDisplay.vb`.
- `SecondaryDisplayOptions.vb` owns the optional SST-column setting.
- The summary labels are laid out from the right edge so increasing totals do not leave the display.
- An empty slideshow is valid and must not perform a modulo/division operation with zero images.
- Item rate, SST amount and total remain ordinary currency values; only the final payable total receives 10-sen rounding.

## Installer and upgrades

### SQL Server 2008 R2 on recent Windows 11

- The user supplies `SQLEXPRWT_x64_ENU.exe` 10.50.1600.1 (the removable drive moved from E: to F:). Recent Windows 11 removed PowerShell 2.0. `installer/legacy-sql` builds a prerequisite repair using Microsoft's pinned official temporary mitigation archive, with execution policies preserved and real x64/x86 CLR 2/PowerShell 2 runspace verification.
- See `installer/legacy-sql/README.md` and `installer/README.md` for sources, instructions and tested behavior. The fix was applied and verified on development Windows 11 build 26200 without touching the running SQL instance or database. The original SQL installer remains unchanged. SQL Server 2008 R2 is not supported on Windows 11.
- The user's later explicit request authorizes bundling SQL and the repair in the main 14.1.5.14 setup for a clean PC. `SqlExpressBootstrap` must preserve any existing registered SQL engine, service, standard data directory or POS connection configuration. Only a fresh deployment gets `SQLEXPRESS` plus management tools and the compatibility repair. It uses Windows authentication, no embedded SQL password, and no restore/upgrade/repair/uninstall/DML command. The fresh-server validation query reads only its `master` server version. Existing/remote deployments skip these actions entirely.
- Prepare all prerequisites before removing the previous POS app; stop on failure/restart. Never restore a stale bundled backup automatically. New-PC database restore requires selecting the customer's freshest backup in Database Setup. The combined installer must not reconfigure existing credentials/services/network protocols or create/overwrite customer databases.

### Image and customer-data safety in 14.1.5.11-14.1.5.13

- `Customization/ImageResources.vb` owns application-created bitmaps/fonts and releases input streams before images enter controls. Use its detached file/blob loaders and owned picture/background/font setters for runtime resources. Pass `takeOwnership:=False` for shared background resources.
- Table selectors and floor-layout/editor refreshes use the same disposal helper. Do not reintroduce historical button lists or Controls.Clear without disposal. `TableButtonLayout` supplies display-only defaults for absent/invalid saved geometry, fonts and shapes; it must not backfill customer records merely to display them. Front Office owns/disposes its three retained table dialogs.
- Dispose menu/category/table/search children through `ClearDynamicControls`. `Controls.Clear()` alone leaves resources undisposed. Do not reintroduce the old `UserBtn`/`UserButtons` retention lists.
- Font ownership must follow the instance actually retained by `control.Font`, not the instance requested by a setter. WinForms can ignore an equal-valued replacement. Disposing the old font in that case breaks the next CButton DrawString. Retain the actual owned font, release unused new fonts, and never take ownership of an inherited/shared font merely because an equal replacement was requested.
- Use `SaveJpeg` for file updates and `EncodeJpeg` for SQL blobs. The path resolver takes the legacy filename leaf inside the configured menu directory. Do not save over a file still owned by `Image.FromFile`.
- Missing external menu images display placeholders and do not abort billing. Startup must not edit Dish records to repair image paths.
- The September customer backup is a test fixture. Customers may have newer sales on the same old app. Upgrade their latest live database; never restore the older test backup over it.
- Installer recovery files remain under ProgramData RestaurantPOS14 UpgradeBackups. Mutation tests use a separately restored database named `CodexCustomerUpgrade_*`, never the active RPOS_DB.
- All dynamic list screens use owned-font/control-tree cleanup, including modifier/topping/pizza/note/waiter/wallet/printer lists. Runtime theme fonts and QR previews use the same ownership helper. Printing/drawing allocations and local Crystal reports are scoped for failure cleanup; preview sources detach when the modal viewer returns.
- Kitchen Display must bound live cards to 24 and retain paging access to every matching ticket. The legacy customer data contains thousands of old `Paid Directly` tickets; do not clean or mark those records to reduce UI resource use. The existing BUMP action remains an explicit operator action, disabled for an empty ticket. Hidden screens do not poll.

Build from the repository root:

```powershell
.\installer\Build-Installer.ps1
```

The generated setup is deliberately ignored by Git and is written under `output\installer`. It installs the app and the following workstation prerequisites:

- Microsoft .NET Framework 4.8.
- Microsoft Visual C++ 2015-2022 Redistributable x86, validated at 14.44.35211.0.
- SAP Crystal Reports runtime for .NET Framework x86, validated at 13.0.24.2970.
- IDAutomationHC39M barcode font.
- SQL Server 2008 R2 Express x64 with management tools and the PowerShell/.NET 3.5 compatibility preparation, only when the deployment guards identify a clean local PC.

The installer migrates the original `%ProgramFiles(x86)%\Hi Tech Computers\Rest Touch\RestaurantPOS14` installation to `%ProgramFiles(x86)%\Hitech Computers\RestaurantPOS14`. It preserves licence/configuration files, menu images, PDF exports and secondary-display images before removing the former installation. A stable Inno Setup AppId supports future in-place upgrades.

- From 14.1.5.17, a current-key/same-folder upgrade skips manual invocation of its own uninstaller. `installer/UpgradePolicy.iss` owns that decision, with an uninstaller-path fallback when InstallLocation is absent. Different-folder and malformed legacy-key migrations still use their old uninstallers after preservation.
- From 14.1.5.18, known POS folders containing the barcode font are instead preserved without legacy uninstall, including their existing files/registration. Windows can lock fonts registered from app folders across sessions. Verified different-folder missing-uninstaller cases may also be retained. Backup success and a retained-location record are required; do not bypass an executed uninstall failure, arbitrary product, unknown folder or OS access error. The finish page explains retained files; use the new desktop/Start-menu shortcut rather than launching the old copy. Do not delete the old font folder/registration manually.
- Existing barcode fonts are reused; fresh copies install under autofonts with onlyifdoesntexist/uninsneveruninstall. Do not force replacement, remove font resources, clear font caches or stop Windows services to unblock app setup. The desktop shortcut is selected by default from 14.1.5.18.
- Shared parsing handles quotes, unquoted Program Files paths and environment variables without truncating to C:\Program or selecting C:\Program.exe. Resolve the exact uninstaller filename, back up its actual folder and include Windows error code/message on Exec failures. Regression fixtures cover actual unquoted-path launch and upgrades with missing uninstallers or a locked font.
- Never invoke a legacy uninstaller from PrepareToInstall: that callback runs before Restart Manager checks/closes in-use files. Run those actions at ssInstall after the normal close-applications stage. Register old EXE/DLL resources as well as current files. Inno Setup 6 requires the DisableFsRedir argument on RegisterExtraCloseApplicationsResource.
- Setup lists any remaining RestaurantPOS14.exe PID before removal/replacement. It does not force-kill a process, stop SQL, or bypass a real legacy-uninstall failure. Optional WMI discovery can fall back to native Restart Manager if unavailable. Legacy failure logs are in ProgramData RestaurantPOS14 InstallLogs legacy_uninstall.log.
- `InstallerUpgradeSmoke.iss`, `InstallerProcessFixture.cs` and `InstallerInPlaceFixture.iss` test decisions, read-only background-process discovery and an actual synthetic in-place upgrade with a blocked old uninstaller. Never run full product setup over a customer deployment just to test setup code. See `docs/INSTALLER_UPGRADES.md`.

Do not commit the large prerequisite installers or generated setup executable. On a new build PC, obtain/verify the prerequisites through the installer build workflow. The supplied SQL package is now bundled for clean PCs; Microsoft Office and printer/payment-terminal drivers remain external dependencies. Windows may download .NET 3.5 through servicing and request a restart.

## Build and validation

Validated app build command:

```powershell
& 'C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\MSBuild.exe' `
  '.\src\RestaurantPOS14\RestaurantPOS14.vbproj' `
  /t:Rebuild /p:Configuration=Release /p:Platform=x86 /m /v:minimal
```

Important validation sources under `build/phase3`:

- `OperationalSmoke.vb`: read-only database/schema, integration seams and Crystal viewer/report checks.
- `LegacySettingsMigrationSmoke.vb`: migration from original settings/database shapes.
- `InvoicePrintSmoke.vb`: invoice print-path guards.
- `CashDrawerGuardSmoke.vb`: drawer configuration and failure behavior.
- `ReceiptUpgradeFormulaSmoke.vb`: stale Crystal percentage formula repair.
- `SstReportVerification.vb`: SST formulas and footer placement.
- `ServiceChargeReceiptLayoutVerification.vb`: service-charge layout and formula checks.
- `ReceiptCurrencyLayoutVerification.vb`: `RM` formatting and amount alignment.
- `ReceiptQuantityAndFooterLayoutVerification.vb`: whole quantities and footer alignment.
- `DineInTableNameSmoke.vb`: named, Unicode and merged-table compatibility.
- `TableDeletionSmoke.vb`: open/closed table removal, six legacy foreign keys, unchanged linked history, billing visibility, audit rollback and concurrent deletion in a disposable synthetic database.
- `BillingTableButtonsSmoke.vb`: long historical captions, bounded previews, preserved current-order counts, waiter/deleted-table filters, XML/Unicode identity and unchanged rows in an automatically named `CodexBillingButtons_*` fixture.
- `ButtonFontLifetimeSmoke.vb`: equal/different/same-reference/inherited font ownership, repeated themes and direct mouse-press button painting. It has no database dependency.
- `LoginPerformanceSmoke.vb`: PIN compatibility/performance and permission-cache behavior.
- `UnpaidBillCancellationSmoke.vb`: transactional cancellation guards, rollback and concurrency.
- `UnpaidBillCancellationUiSmoke.vb`: offscreen cashier-access dialog check; no live cancellation.
- `PayableRoundingSmoke.vb`: final-total boundaries, all billing modes, discounts, split billing, change and secondary display.
- `ImageResourceUpgradeSmoke.vb`: 32-bit safe same-file image saving, external-lock preservation, missing/corrupt image fallback, resource ownership, full row-hash preservation across migration, simulated newer records/unknown columns, and repeated real category/search handlers against an isolated restored customer backup.
- Compile that harness together with `TableResourceRegression.vb` using `/main:ImageResourceUpgradeSmoke`. `--tables-only` runs table/floor/editor refreshes, direct painting, handle-growth checks and read-only selection with full before/after database row hashes. `--tables-quick` runs only the table-handler diagnostics. Both refuse non-fixture database names and use the existing isolated settings injection. The table regression does not save orders or layouts.
- `--verify-table-snapshot` compares all current row signatures with an existing `customer-records-before.sha256.txt` in the scratch directory; use it after a handler-only run when that baseline was captured before testing. It also checks padded/mixed legacy table-label sorting.
- Include `AllScreenResourceRegression.vb` when compiling the shared harness. `--screens-only` wraps all-screen drawing, repeated list refreshes, kitchen paging, theme/QR, checklist/tab drawing and report-template checks in full before/after row hashing. `--screens-quick` runs handlers without hashing; `--receipts-only` exports the available DIB/TA/EB customer receipts without printing or changing data.
- The pizza handler test runs a separate process using an explicit `CodexResourceLists_*` synthetic lookup database because the legacy connection bridge is captured at process startup. It needs populated PizzaSize/PizzaMaster/PizzaTopping/PizzaModifier fixtures, never edits the customer database and never uses real sales. Keep the prefix guard and isolate settings in memory.
- `Audit-ResourceOwnership.ps1` scans all application VB files for unowned runtime fonts, retained dynamic-button lists, undisposed control clearing, file-locking image loads, unscoped report/drawing allocations and unowned UI timers.
- `AllReceiptRenderSmoke.vb` and `RoundingReceiptRenderSmoke.vb`: receipt PDF render checks. These query schema/data read-only and replace rounding fixtures in memory; they do not create sales.

Most harness executables are generated locally and excluded from Git. Build them from their checked-in `.vb` sources using x86 .NET Framework references and the Release application assembly, then copy `RestaurantPOS14.exe.config` beside harnesses that initialize application settings.

## Safety rules for future work

- Never run tests that create, update, settle, refund or cancel production bills unless the user explicitly requests a live transaction test and identifies a safe test database.
- Prefer synthetic in-memory datasets or uniquely named disposable SQL databases for mutation tests.
- Do not delete production SQL databases, backup folders, menu images, exports, licence files or user configuration.
- Treat the working tree as user-owned. Inspect `git status` and preserve unrelated changes.
- Do not alter existing receipt order/layout unless the latest user request explicitly supersedes the current invariants.
- Do not silently switch a terminal from a physical printer to PDF.
- Do not log secrets or include connection strings in diagnostics, screenshots, commits or test output.
- Preserve the user's explicit public repository choice. Do not publish customer databases, credentials, protected secrets or local runtime state.
- Bump `AssemblyFileVersion`, update `CHANGELOG.md`, rebuild, run risk-proportionate tests, regenerate the installer, verify its SHA-256 and then commit a release change.

## Machine-specific state intentionally absent from Git

- SQL Server names, database names and credentials.
- Email/SMS/e-invoice secrets and API credentials.
- Printer, cash-drawer, payment-terminal and COM-port selections.
- Licence files and workstation-specific legacy configuration.
- Installed runtimes and installer prerequisite packages.
- Generated setup executables and checksums.
- Compiled `bin`/`obj` output, smoke-test executables, logs and validation output.
- User-supplied error screenshots and temporary receipt/PDF renderings.
- The original Codex conversation transcript.

The new PC must configure these values locally or migrate them through the installer. Do not copy secrets into a prompt or commit merely to recreate the old workstation.

## Recommended startup prompt on another PC

After cloning and opening the repository, use a prompt similar to:

> Read `AGENTS.md`, `README.md`, `docs/PROJECT_HANDOFF.md`, `CHANGELOG.md`, and the relevant feature documents before making changes. Preserve first-version database compatibility, receipt layout invariants, printer selection behavior and final-total rounding. Inspect the current Git state, then continue with my new request. Do not run mutation tests against a production database.

## Known limits and next checks

- Physical receipt output, cash-drawer pulses, customer pole display, payment terminal and kitchen printers require tests on actual hardware after installing on each till.
- A first-version database upgrade should be tested on a backup/copy before production rollout even though automated migration coverage exists.
- Crystal report editing requires the compatible 32-bit Crystal runtime and should be visually verified from rendered PDFs plus a physical 80 mm receipt.
- The recovered application remains a large legacy WinForms codebase with shared form state and some inherited dynamic SQL. The defensive layer reduces risk but does not replace a future staged data-access refactor.
- Existing installer packages and the source/context ZIP are distributed through the public `v14.1.5.21` GitHub Release, not normal Git history. See `docs/RELEASE_DOWNLOADS.md`. Installers use baseline `55f350a`, while the supplied source ZIP is `10196ec`; later source changes need a new build before distribution. Working credentials and real customer backups remain private.

## Source-of-truth documents

- Conversation decisions and cross-PC continuation context: `docs/CHAT_CONTEXT.md` (curated summary, not a verbatim chat export).

- Full chronological changes: `CHANGELOG.md`.
- Architecture and recovery context: `docs/ARCHITECTURE.md`, `docs/RECON.md`, `docs/FIDELITY_REPORT.md`.
- Build/dependencies: `docs/BUILD.md`, `docs/DEPENDENCIES.md`.
- Runtime configuration: `docs/CONFIGURATION.md`, `docs/settings.example.json`.
- Database migrations: `docs/DATABASE_UPGRADES.md`.
- Missing database/backup inspection and recovery boundaries: `docs/DATABASE_RECOVERY.md`.
- Defensive review: `docs/DEFENSIVE_CODE_AUDIT.md`.
- Final rounding: `docs/FINAL_BILL_ROUNDING.md`.
- Unpaid cancellation: `docs/UNPAID_BILL_CANCELLATION.md`.
- Back Office table deletion: `docs/TABLE_DELETION.md`.
- Billing-button GDI+ and font lifetime: `docs/BUTTON_PAINTING.md`.
- Installer upgrade/blocking process handling: `docs/INSTALLER_UPGRADES.md`.
- Operational validation: `docs/OPERATIONAL_VALIDATION.md`.

When this handoff and the implementation disagree, verify the current code and `CHANGELOG.md`, explain the discrepancy, and update this handoff as part of the next validated release.
