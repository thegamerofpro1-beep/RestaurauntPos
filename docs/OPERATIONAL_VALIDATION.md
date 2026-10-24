# Operational validation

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
