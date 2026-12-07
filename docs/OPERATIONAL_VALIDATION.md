# Operational validation

## 7 December 2026 — local/ngrok hosting

Seven tests passed on the pinned Node 24 runtime, including local/public shared queue, forwarded management refusal, origin checks and Wi-Fi random-key fallback. Eighteen managed-host checks passed on generated SQL 2008 R2 databases: actual process startup, local checkout/inbox, no financial record on receipt, busy-port protection, owned stop/restart/identity preservation, protected key storage, rendered Advanced Settings, synthetic agent discovery, official ngrok download/publisher verification and actual offline generated-config validation. The existing 25 native order/cart tests passed after the shared synchronisation refactor. No real ngrok account session/public endpoint or destination customer data was used. See [hosting validation boundaries](LOCAL_NGROK_HOSTING.md).

## 20 November 2026 — editions and online ordering

Five service tests, 25 generated SQL Server 2008 R2 integration checks, 14 compiled-edition checks and 20 non-installing Inno policy checks passed for 14.1.5.20. SQL fixtures start with the original blank schema plus compatibility migrations. Real TA and QR KOT forms were populated; saved native headers/lines were simulated to check association/partial-save safeguards. Only generated fixture databases were changed. Local browser menu, synthetic checkout confirmation and phone-width menu/cart were reviewed. Full cashier payment/printing, destination customer database acceptance and public hosting/TLS were not exercised. See [edition validation details](EDITIONS_ONLINE_ORDERING.md). Earlier sections below describe historical validation.

Both full Release x86 installers compiled with the final shared directory-overlap policy. Their SHA-256 sidecars were verified. The deployment ZIP was extracted and started independently: menu/health/assets and private-data refusal passed, and all eleven approved files matched source hashes. No keys, order databases or test fixtures are included. Generated installers/ZIP remain local ignored output, not Git artifacts.

## 31 October 2026 - reviewed recovery activation (no app/installer change)

- The supplied customer recovery report confirms full restore and CHECKDB with zero allocation/consistency errors, core POS table presence and populated historical rows. It is evidence of recovery-copy creation, not yet of activation/application startup.
- `RecoveryActivationSmoke.cs` passed 22 checks on SQL Server 2008 R2 with generated `CodexRecoverySource_*`, `CodexRecoveryCopy_*` and `CodexActivation_*` fixtures. Wrong-machine/name/backup-date/count cases, offline state and existing target were refused; existing target marker rows remained unchanged. Planning performed no rename.
- An open connection blocked activation without being disconnected or rolled back. Changed recovered rows were refused. The successful rename preserved database identity, physical file metadata and marker contents, and the original source/backup remained unchanged. Repeat activation refused an existing target. Only generated fixtures were removed afterward.
- A caught validation issue was corrected before delivery: SQL Server updates create_date during rename. Creation time remains a pre-activation identity check and is excluded only from the post-rename equality comparison. No record/file preservation check was removed.
- Built targeted `output/database-check/RestaurantPOS_ActivateRecovery.exe` (23,552 bytes), SHA-256 `1BE56CEEBECEE68B3523BC53AEC46C218BA004DCD1921C7AC459DD46D066C774`; sidecar generated. Customer-specific target metadata is in an ignored generated source file, not Git. Log: `build/logs/reviewed-recovery-activation-smoke.log`.
- No customer activation, app connection change or production migration was executed from development. Product executable/installer remain 14.1.5.19.

## 31 October 2026 - separate recovery-copy utility (no app/installer change)

- `RecoveryCopySmoke.cs` passed 18 checks on the development SQL Server 2008 R2 instance. All mutation targets were generated `CodexRecoverySource_*` / `CodexRecoveryCopy_*` databases and a test-owned temporary backup directory.
- Planning did not create a catalog or files. Existing-file collisions preserved sentinel hashes, invalid target names/original-file mappings were rejected, and a repeated execution refused the existing recovery catalog. A replaced backup was rejected before creating its target.
- Actual RESTORE with parameterized MOVE destinations and full CHECKDB completed successfully. The restored marker matched the source; the original database identity/rows and backup hash were unchanged. No app migration, activation or connection setting was applied. Only generated fixtures were removed afterward.
- Built `output/database-check/RestaurantPOS_RecoveryCopy.exe` (29,696 bytes), SHA-256 `F899275643C8478862F5CF0C2B16ACD827E5C76B7BDE6569198E922CDB68774F`. Log: `build/logs/separate-recovery-copy-smoke.log`.
- The customer's backup and production files are on the customer PC and were not restored or modified here. This utility is a write-capable optional recovery step and must not be confused with the read-only checker. Product executable/installer remain 14.1.5.19.

## 31 October 2026 - database setup protection 14.1.5.19

- Release x86 rebuilt successfully. Schema remains version 6; no financial/report/hardware or installer upgrade policy change was made.
- `DatabaseProvisioningSafetySmoke.vb` passed 24 checks against uniquely generated `CodexDbGuard_*` catalogs. ONLINE and OFFLINE database identity, state, file locations and marker rows were preserved when creation was refused. The actual form's Blank DB method refused an existing catalog. An intentionally failing provisioning script retained its new partial database and marker. A genuinely new catalog completed the original BlankDBscript plus compatibility migrations and required-schema validation.
- Offscreen SQL settings reset preserved the saved SQL instance, defaulted to using the existing catalog, supported Windows authentication, retained SQL authentication and kept the password masked. Settings were injected in memory; no real connection configuration was saved. Cleanup dropped only the generated synthetic test catalogs.
- `DatabaseReadOnlyCheckSmoke.cs` passed 12 checks using the development SQL Server 2008 R2 instance, generated databases and COPY_ONLY backup files. It exercised two appended full sets, newest-set selection, apostrophes in the backup path, missing/mismatched backups, file-list reading, VERIFYONLY and online/offline metadata. Database marker/identity snapshots and backup SHA-256 values matched before/after inspection. Only the test-owned folder received a temporary service-access permission; customer files/permissions were untouched.
- Diagnostic self-test limits SQL to metadata SELECTs and the three metadata/verification-only RESTORE forms. The diagnostic contains no RESTORE DATABASE, replacement, create/drop/alter, attach, repair or migration operation. Backup readability verification does not replace a separately reviewed recovery and integrity check.
- Logs: `build/logs/database-safety-19-release.log`, `database-safety-19-smoke.log`, `database-read-only-check-smoke.log`, `database-safety-19-installer.log`.
- Combined installer compilation succeeded: 498,479,172 bytes, version 14.1.5.19, SHA-256 `D77DBDCA10C62291CA459FC187C99CCF15E2692B19BB29263A07E8CB5E7AE4A3`, matching the generated sidecar. The product setup was not installed over the customer deployment. The standalone diagnostic rebuilt and passed its query self-test; SHA-256 `0E6643068C951D5651F159BE2E7E50EFC6908628D06D7B39D196B41D9E892628`.

These tests did not connect to or restore the customer's affected production database. Their newest backup has not been inspected here. Existing missing files/sales are not recovered by this release, and no claim of successful customer recovery is made.

## 31 October 2026 - legacy font/uninstaller recovery 14.1.5.18

- Rebuilt Release x86. Application behavior, vendor components and schema version 6 remain unchanged; only file-version metadata and setup/recovery code changed.
- The shared native Inno policy smoke passed 32 checks, covering quoted/unquoted paths, Program Files spaces, environment expansion, embedded .exe directory names, parameter preservation, rejection of C:\Program.exe/unrelated executables, relocated files, missing-uninstaller guards, and verified legacy font retention. A real harmless unins000.exe fixture launched successfully from an unquoted path with spaces and wrote its completion marker; no real uninstaller ran.
- Actual isolated native setup upgrades passed in three modes: same-folder in-place with a deliberately blocked old uninstaller; different-folder migration with its uninstaller removed; and different-folder migration with an old font file held open using read-only sharing that denies replacement/deletion. Old uninstallers were not invoked. New payloads installed, old user-data markers and recovery copies matched, and the held-open font hash was unchanged. Fixtures did not register fonts globally; their synthetic uninstall entries were removed after validation.
- Confirmed the bundled font's internal family name is IDAutomationHC39M through a private font collection, then disposed it. Setup reuses an existing family; fresh installs use autofonts with onlyifdoesntexist/uninsneveruninstall. No system font registration, font cache/service, SQL service or customer database was changed during these tests.
- The completed combined installer compiled successfully with no reported errors/warnings: 498,477,666 bytes, SHA-256 `64F7664C6683144F08309AA0AE0ECCFD387BF43369324E309F42C1F2FA3B827B`, matching its generated sidecar. It contains the 14.1.5.18 executable metadata and the preserved 14.1.5.16 application fixes. The product installer was not executed over the customer deployment.

The customer's exact old uninstall command/Windows launch error was not obtained. The supplied screenshot proves a launch failure, and the font screenshot identifies the locked asset. The fixes cover the reproduced parser failure and controlled locked-font/missing-uninstaller cases; the full product setup still requires running on the customer PC. Old font folders/registrations are intentionally retained rather than forcibly removed.

## 31 October 2026 - setup upgrade release 14.1.5.17

- Rebuilt Release x86; application business/UI code is unchanged from 14.1.5.16. No migration, SQL command or historical cleanup was added.
- The native Inno policy smoke passed 14 checks: current key/same directory, casing/trailing separators, normalized paths, missing InstallLocation fallback, and rejection of legacy/different/unknown products. InitializeSetup always aborts before installing anything.
- A harmless generated hidden RestaurantPOS14.exe fixture was detected by its actual PID through the same WMI routine used by setup. The check left it running; its own stop marker ended it. No customer POS process was closed by the test.
- An actual native Inno v1-to-v2 upgrade succeeded in a unique synthetic workspace installation despite a deliberately blocked old uninstaller. The shared policy selected in-place upgrade, the old uninstaller was not invoked, the payload became v2 and the user-data marker was unchanged. The new test uninstaller removed its synthetic HKCU uninstall entry afterward. No product/SQL installation was exercised.
- Source inspection confirms no old-uninstaller call remains in PrepareToInstall. The real migration calls occur at ssInstall after normal file-user handling. EXE/DLL and registered legacy resources are included; a remaining POS PID aborts before removal/replacement. Real legacy errors are retained and logged instead of bypassed. No forced process termination or forced reboot was added.
- The completed combined setup compiled successfully after the final quiet/no-restart flag handling change. Its 498,473,884-byte output matches its generated SHA-256 sidecar: `13A66A0E7BEE27F20D153C064B12D528AE3E2A44FA95D991C6F31BB94E6958A9`. The product installer was not run over a customer installation. No customer database was opened or changed for these setup tests; the existing 14.1.5.16 application/data checks remain applicable to the unchanged POS code.

## 31 October 2026 - billing-button GDI+ release 14.1.5.16

- Reproduced the exact vendor DrawString `ExternalException: A generic error occurred in GDI+` with a 32,810-character button caption. The old billing query concatenated the table's lifetime order-number history. A separate equal-font replacement probe reproduced invalid live-font painting through the same CButton DrawString method.
- Release x86 rebuilt successfully. The vendor DLL, original database scripts, schema version 6 and historical records were not changed by the fixes.
- `ButtonFontLifetimeSmoke` passed 2,014 assertions and 6,004 direct button paints, including 2,000 equal/different-font theme/mouse-press cycles. GDI counts stayed 3 -> 3. Rejected equal replacements were released, retained live fonts stayed usable, inherited parent fonts were preserved and closing controls released owned fonts.
- `BillingTableButtonsSmoke` passed 24 checks using original table definitions in a disposable `CodexBillingButtons_*` SQL database. A 58,814-character historical list was reduced to a maximum eight-ticket preview and 256-character caption; all 202 current orders remained represented in the query counts. Waiter filtering, deleted-table billing, XML decoding, full quoted/Unicode/newline identity and oversized-input painting passed. Complete source-row snapshots were identical before/after loading and painting, and the synthetic fixture was removed.
- All 238 forms passed three construction/drawing/disposal rounds. The all-screen harness passed 731 checks / 5,330 paints / 121 refreshes; its separate pizza process passed 448 checks / 352 paints / 224 refreshes. Kitchen paging retained all 9,099 matching tickets with at most 24 live cards and GDI counts of 55 -> 55. Both rounds of 71 report templates loaded/disposed successfully. Theme checks now include a non-empty CButton. No print job or settlement was performed.
- The all-screen before/after full-row SHA-256 signatures matched across 108 tables / 1,802,515 rows in the isolated restored customer fixture. The source resource-ownership audit scanned 613 application files, 78 report scopes and 82 owned font sites with zero flagged issues.
- The final actual-table regression passed 6,591 checks, 450 refreshes and 5,940 direct/bitmap paints after equal-valued font changes, covering table/floor/layout/editor/available/waiter/billing lists. GDI counts stayed 54 -> 54 and USER counts 183 -> 183. Selection worked, and its separate full before/after row signatures also matched across the same 108 tables / 1,802,515 rows. These checks did not save, settle or cancel an order.
- Inno Setup built the final combined installer successfully: 498,468,299 bytes, SHA-256 `444997A108D4D8378659938D631DD4BF663883504785B8E060D6F8BB0EC34F52`, matching its generated checksum sidecar. Existing SQL/data preservation and the documented clean-PC SQL installation limits from 14.1.5.14 remain applicable. This installer was not run over the customer's live deployment.

The customer's current live PC/database was not accessed for this investigation. See `BUTTON_PAINTING.md` for the matching failure mechanism, the scope of the fix and deployment checks.

## 24 October 2026 - Back Office table deletion 14.1.5.15

- Release x86 rebuilt successfully. No schema upgrade or database cleanup was added; schema version remains 6.
- The 32-bit `TableDeletionSmoke` harness passed 40 checks in an automatically named disposable `CodexTableDeletion_*` database. It used original table definitions and all six original inbound R_Table foreign keys, including cascade-delete rules.
- Open, closed/disabled and empty table deletion passed, with quoted/Unicode labels and a leading-space label with legacy trailing padding. All seven linked order/billing/reservation/layout/mapping snapshots were identical before/after, and the retained R_Table keys, labels, geometry and colors were unchanged. Only the explicitly selected table status and its audit record changed.
- Deleted tables were excluded from normal table/management queries, retained open orders remained billable, duplicate/missing deletion was harmless, and stale activation excluded deleted rows. A simulated audit-write failure rolled the status change back. Two simultaneous deletion requests produced exactly one successful change/audit entry.
- Mutations were confined to the synthetic fixture, which was removed after testing. No deletion was performed on the live customer database or the restored customer backup. Application-level delete permission and confirmation remain in place.
- The final combined installer compiled successfully after the label-padding regression fix. Its 498,471,152-byte output matches the generated SHA-256 sidecar: `03D06FE33E690DB5D82B79292F8DAD6385FE0E1E60F4EE72DFA4A5B51E0C841B`. It retains the SQL/prerequisite package from 14.1.5.14 and its documented fresh-PC validation limits. No installation was run over the active customer deployment.

## 24 October 2026 - combined new-PC setup 14.1.5.14

- Release x86 rebuilt with zero reported errors/warnings. The application changes in this release are version metadata only; the resource fixes and schema version 6 from 14.1.5.13 remain in place.
- The combined installer includes the exact original Microsoft-signed SQL Server 2008 R2 Express 10.50.1600.1 installer (259,545,952 bytes, SHA-256 `C2210394515A96DBA37B88EA3B1E87659AA5984026AB97D0EAA63E7AE42F6F1B`), the compatibility helper and all previously bundled workstation prerequisites. The original SQL file was not altered.
- The quiet compatibility repair passed on Windows 11 Pro build 26200. Real x64 and x86 CLR 2 runspaces both reported PowerShell 2.0 / CLR 2.0.50727.9188. Execution policies were unchanged, and the existing SQL service remained running.
- The bootstrap passed all 32 combinations of its preservation decision inputs. On this actual workstation, `--ensure` with deliberately nonexistent SQL/repair payload paths returned `PRESERVE_EXISTING` and exit 0 before invoking either executable or opening a connection. Existing engine/services and POS settings were detected. The new-install command uses Windows authentication, with no embedded SQL password or upgrade/repair/uninstall/restore action.
- Source inspection confirms prerequisite preparation, restart boundaries and SQL preparation precede legacy POS removal. A required restart or prerequisite failure stops setup while preserving the old application. Restart requires rerunning this same setup; no automatic resume is claimed.
- The completed Release application passed the read-only customer-fixture snapshot verification: all SHA-256 row signatures matched across 108 tables / 1,802,515 rows. No customer record, database script or migration changed in this release. The installed live application and customer database were not upgraded by the test.
- Inno Setup compiled the final combined installer successfully: 498,475,894 bytes, SHA-256 `025C71F2D35BF0F9C6FDA6769FE396CFF0319252F465F3BF583945265E6BF9E4`. The generated checksum sidecar matches.

The fresh SQL installation branch has not been executed on a clean Windows 11 PC; this workstation already contains a customer SQL instance and correctly takes the preservation branch. SQL Server 2008 R2 remains unsupported on Windows 11 despite the PowerShell prerequisite mitigation. Enabling .NET 3.5 may require Windows Update or matching installation media. Backup restoration is deliberately manual: choose the customer's latest backup and retain external image folders. Physical receipt-printer/cash-drawer checks remain necessary on the target PC.

## 24 October 2026 - full resource audit release 14.1.5.13

- `Audit-ResourceOwnership.ps1` scanned 611 application VB files: 78 scoped report allocations and 83 explicitly owned/scoped runtime font sites, with zero flagged ownership patterns. Designer-generated shared resources and normal framework-owned control components are distinguished from repeated runtime allocations.
- All 238 application forms passed three construction/button-or-image-drawing/disposal rounds (714 form lifecycles), including the two forms needing constructor arguments. No form types were skipped. Native GDI counts at pass boundaries were 52, 55 and 58; the test bounds cache growth rather than claiming every framework cache has zero allocations.
- Targeted non-empty handlers passed 345 refreshes and 5,582 drawing checks in total: 121 customer/printer/kitchen refreshes and 5,230 paints in the parent harness; 224 synthetic pizza/topping/modifier refreshes and 352 paints in a separate process. The customer lookup tables were not seeded or edited; synthetic pizza rows live only in a separate `CodexResourceLists_*` database.
- The 9,099-ticket customer Kitchen Display result set remained accessible through first/middle/latest pages, with at most 24 live cards. Native GDI handles remained 55 -> 55 through the paging/disposal test. No BUMP action, order save or status update was invoked.
- Theme fonts passed 100 replacement/paint rounds; QR refresh/close released owned bitmaps. Owner-drawn tabs passed 320 draws across all orientations while preserving the caller's graphics transform. Eight checklist pages were rendered to an in-memory surface without Windows print jobs.
- All 71 embedded Crystal report template types loaded/disposed twice. The available customer DIB/TA/EB receipts exported successfully to PDF using current embedded wrappers. This backup has no home-delivery invoice lines, so HD was covered by template loading and existing receipt compatibility checks rather than a customer HD export.
- Full SHA-256 before/after row signatures matched across all 108 tables / 1,802,515 rows in the isolated upgraded customer fixture. The active installed 14.1.5.7 application and `RPOS_DB` were not modified. No SQL migration or historical cleanup was added in this release.
- Release x86 rebuilt successfully with zero reported build errors/warnings. Inno Setup compiled the final 14.1.5.13 package successfully; bundled prerequisite hashes and the generated installer SHA-256 sidecar matched. The final installer is 233,886,555 bytes with SHA-256 `C7F7EE27252D52DA08FF9DBC604F581AB2CFE46F1E90127103E334F2D8406BA9`.

These are graphics/resource and read-only regression checks, not live financial actions. They do not validate every business workflow or replace an attended customer-PC receipt/printer/drawer check. Use the customer's freshest live database or fresh backup, never the older test backup over newer sales.

## 24 October 2026 - table-button release 14.1.5.12

- Extended cleanup to standard/available/waiter-assigned tables, floor-layout tables and the layout editor, including owned fonts and the Front Office's retained table dialogs.
- The actual customer table screens passed 30 cycles: 450 refreshes and 5,940 direct/bitmap paint checks, with 6,589 assertions. Removed buttons were disposed, all active tables rendered per floor and selecting a table still updated the ordering screen. No order or layout was saved.
- After warm-up, native GDI handles remained 54 -> 54; USER handles were 183 -> 185 across the repeated test.
- The restored customer database contains 21 active tables without a saved layout. Rendering now uses in-memory defaults for these, without adding layout rows or changing table names.
- The tests found an additional real failure: a legacy table label with a suffix such as `16ERROR` failed the old integer sorting expression. Mixed text, no-digit labels, oversized numbers and fixed-width padded names now sort safely on the customer's SQL Server 2008 R2. `TABLE 2` remains before `TABLE 10`.
- Release x86 rebuilt successfully. The rendering/resource tests used the completed table lifetime changes; the subsequent sorting-only padding correction was independently checked against fixed-width test labels and every actual customer table name.
- Full before/after SHA-256 row signatures matched across all 108 tables / 1,802,515 rows in the already-upgraded isolated fixture after table refreshes and selection. The active installed 14.1.5.7 application/database were untouched. No tables, orders, layouts or historical invoices were rewritten by these tests.
- The final 14.1.5.12 installer compiled successfully after the sorting correction, with bundled prerequisite checks and its generated SHA-256 sidecar verified. Physical customer hardware and an attended customer-PC installation remain deployment checks.

## 24 October 2026 - image/resource release 14.1.5.11

- Rebuilt Release x86 successfully, with zero build errors/warnings in the validation output.
- Restored the supplied customer backup into a separate `CodexCustomerUpgrade_*` SQL database. The active `RPOS_DB` and its running installation were not upgraded or used for mutation tests.
- Seeded a synthetic newer invoice, an additional table and an unknown column only in the restored fixture. SHA-256 signatures of every row value in every pre-existing column matched across migration and after menu browsing: 106 baseline tables and 1,802,515 rows, including the synthetic fixtures. Migration-history metadata was excluded from the preservation contract. Newly added feature/schema fields were allowed; existing business values were not rewritten.
- A second schema migration preserved the complete upgraded snapshot, confirming idempotence.
- The 32-bit `ImageResourceUpgradeSmoke.vb` harness passed 558 assertions covering same-file image saves, external-lock failure preserving the original bytes, invalid/missing/null images, explicit JPEG encoding, detached blob images, resource replacement/disposal and actual category/search handlers.
- Actual customer menu handlers passed 96 reloads and 12 searches across all four modes and all three layouts, including the customer's 259-item category and 618 missing external photo files. Old control trees were disposed before replacement.
- The defensive-guard harness passed. All four current receipt wrapper types passed the stale Service Charge/SST formula repair regression test.
- Inno Setup compiled the 14.1.5.11 installer successfully; bundled prerequisite hashes and the generated installer SHA-256 sidecar were verified.

This is validation of the supplied backup and the tested upgrade paths, not a guarantee for arbitrary future data, absent printer drivers or every customer hardware configuration. Deployment must use the customer's latest live database/fresh backup and preserve the external image directories. Do not overwrite later sales with the older development test backup.

The installer was built and inspected; it was not installed over the active customer's restored database on the development PC. An attended customer-PC receipt/device check remains necessary after upgrade.

Validation was performed against the recovered `RestaurantPOS14` source and the locally configured workstation. Operational checks avoid financial side effects; the additive schema-version upgrade was explicitly applied to the configured database as part of the requested compatibility work.

## Verified

- The solution rebuilds for both `Debug|x86` and `Release|x86` with Visual Studio 2022 MSBuild and the .NET Framework 4.8 targeting pack.
- The configured SQL connection opens successfully against `RPOS_DB` on SQL Server 10.50.4000.
- A read-only schema probe found 104 user tables and confirmed the required `Hotel`, `OtherSetting`, `PosPrinterSetting`, `RestaurantPOS_BillingInfoKOT`, and `RestaurantPOS_OrderedProductKOT` tables.
- The payment-provider dry run completes without contacting a payment terminal.
- The print-service dry run completes without creating a Windows print job.
- The integration-event dry run completes without publishing to an external endpoint.
- Crystal Reports can load `RestaurantPOS14.rptCreditCustomerBalance.rpt`: one table, zero parameters, and five sections were discovered, and a Crystal viewer control created its window handle.
- The invoice print smoke test rendered the exact reported `DIB-0008` dataset through `rptRestaurantPOSFinalBillKOTInvoice`, exported a non-empty PDF through the Microsoft Print to PDF route, and rejected a missing printer with a clear result without creating a Windows print job.
- The freshly rebuilt Debug application remained running throughout a bounded eight-second startup observation and was then stopped by the test harness.
- Visual Studio loads the solution and opens recovered VB source files.
- The untouched original `DBscript.sql` and `BlankDBscript.sql` schemas each created 104-table disposable databases and upgraded successfully to schema version 4.
- Both original-schema upgrade cases produced all 6 Advanced Setting columns, 3 printer compatibility columns, 21 invoice MyInvois columns, and the complete 11-column e-invoice queue.
- A second migration run preserved the upgraded legacy row counts, proving idempotency. Both uniquely named disposable databases were removed after verification.
- The configured `RPOS_DB` was upgraded and independently passed the complete current-schema check; repeated current-schema checks left the four migration-history rows unchanged.

The repeatable diagnostic source is `build\phase3\OperationalSmoke.vb`. Its configuration file now targets the same Crystal `13.0.3500.0` assembly version as the application and installed SP24 x86 runtime.

## Designer limitation

The Windows Forms designer was retried with `frmLogin.vb`. Visual Studio entered the `[Design]` view but refused to render the form, reporting one design-time parsing error at recovered line 1420 (`MyBase.SuspendLayout()` within `InitializeComponent`). This is a limitation of the one-file decompiler output, not a compiler error. No line-ending normalization, designer rewrite, or save was accepted during the check.

The application source remains buildable, but designer round-tripping is not claimed. Restoring designer compatibility would require a separate, behavior-sensitive normalization pass over recovered `InitializeComponent` methods and should not be mixed into the fidelity-preserving delivery.

## Environment readiness

- Windows printers detected: AnyDesk Printer, Brother DCP-T420W, Microsoft Print to PDF, OneNote, and PDF-XChange Lite.
- No COM ports were detected, so caller ID, weighing scale, customer display, cash drawer, and payment-terminal serial communication could not be exercised.
- The installed x86 Crystal runtime is SP24 `13.0.24.2970` and exposes assemblies versioned `13.0.3500.0`, matching the application's compile-time assemblies.

## Deliberately not executed

- No order, bill, settlement, tax, work-period, stock, or customer records were inserted, updated, or deleted.
- No real payment authorization, MyInvois submission, online-order publication, email, or Excel automation was attempted.
- No physical printer, cash-drawer, display, scale, caller-ID, or payment-terminal command was sent.

Those flows require representative test hardware, test credentials/endpoints, and an isolated database before they can be validated safely.
