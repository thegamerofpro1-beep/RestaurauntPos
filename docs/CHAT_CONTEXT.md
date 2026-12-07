# Conversation context for continuing this project

Updated 7 December 2026. This is a curated summary of the user's requests, accepted corrections and delivery state. It is not a verbatim chat export, does not include internal reasoning/tool transcripts, and does not transfer the Codex chat itself. Read it together with `PROJECT_HANDOFF.md`, `CHANGELOG.md`, and the actual code before continuing on another PC.

## What the user is building

A Windows restaurant POS that upgrades old customer installations safely. There are two editions: Standard without online ordering and Online with the restaurant's own ordering website and table QR menu. Both editions can be installed on the same PC and select the same existing SQL restaurant database. Preserve the original restaurant's sales, stock, customer, order and accounting history.

Current file version: **14.1.5.21**. Assembly version remains **14.1.5.0** for vendor compatibility. Base SQL schema remains **6**, with a separate optional additive online-inbox table. Target: VB.NET / .NET Framework 4.8 / x86. SQL Server 2008 R2 compatibility remains required. See `BUILD.md` for toolchain and prerequisite details.

## Latest user updates included in the public push

On 7 December 2026 the user explicitly selected **public** GitHub publication and then asked to include their additional working-tree updates. These include the redesigned ordering website and new visual assets, dish images/modifiers/custom notes, waiter authentication/table features, e-receipts, hosting improvements and optional automatic KOT dispatch. The new `Hosting.AutoSendAndPrintKot` setting defaults to false. When enabled, `OnlineAutoDispatcher` writes validated incoming orders into native KOT/take-away records and attempts kitchen printing; the earlier manual-only receiving descriptions below describe the default/baseline workflow, not this new opt-in mode.

Ten website tests and an isolated Online Release/x86 build passed for the upload snapshot. Native automatic dispatch, real payment/printing hardware and a live ngrok tunnel were not exercised during this upload check. The file version remains 14.1.5.21, and the previously generated installer predates these latest source updates. Rebuild before distributing them. The repository is public at the user's explicit request; keep customer data, passwords, tokens and local runtime files out of Git.

## Requests and corrections that remain binding

- SST is a manually editable percentage beside Service Charge in Back Office settings and applies consistently across billing modes. Show numeric percentages and amounts on receipts.
- Receipt layout is **Subtotal first, SST below**. The later request to put SST above subtotal was explicitly undone. Service charge uses the same style. Align summary amounts with the item Amount column; keep text from overlapping.
- Receipt prices/totals use RM and two decimal places. Item quantities and the total quantity use whole numbers. Align the footer quantity with the item quantity column.
- The coloured secondary display shows RM, handles large totals without running offscreen, and has a setting to show/hide its SST amount column.
- Round only the final new/recalculated payable amount to the nearest RM0.10, with midpoint away from zero. RM1.67 displays RM1.70. Keep historical paid receipt totals on reprint; do not backfill old totals or round every line to ten sen.
- Use the receipt printer selected for the terminal. Do not silently redirect a configured receipt printer to PDF. Guard missing printers and cash drawer failures without losing saved bills or suppressing printing.
- The user reported GDI+ errors, crossed-out table buttons and menu resource leaks, including in an updated version. Fix resource ownership and oversized captions at their source; do not dispose shared system/vendor fonts. Retain full table identity outside shortened captions.
- Accept labelled/Unicode table names; do not insist that every displayed table label is an integer.
- Safe unpaid-bill cancellation was requested for ordinary users as well as admins, subject to the relevant existing workflow/permissions. Do not bypass paid-bill protections.
- Back Office table deletion must work for open and closed tables. It is a soft deletion: preserve historical records, references and remaining bills; never cascade-delete a customer's sales.
- Improve login and office-selection loading without moving expensive work back onto the UI thread.
- Old database upgrades must be idempotent and additive. New features must not break a database created with the first app version. Do not promise that synthetic tests guarantee every customer installation.

## Installer and customer recovery history

The user requested an installer under Program Files (x86) / Hitech Computers, automatic prerequisites, safe upgrade handling, and compatibility with their original SQL Server 2008 R2 installer on Windows 11. Existing SQL installations and records must be preserved. The SQL compatibility helper addresses the removed PowerShell dependency; it does not make SQL Server 2008 R2 officially supported on Windows 11.

Upgrade failures involved a previous uninstaller, a loaded barcode font, hidden running POS processes and database connection/file errors. Preserve the current in-place upgrade, font-retention and process-location checks. Do not stop unrelated processes, uninstall working SQL instances, or delete database files to get setup to proceed.

An earlier app-level Create/Blank DB replacement path was destructive. A customer selected its replacement prompt before a missing-database incident. Version 14.1.5.19 removed that path: refuse an existing/unavailable catalog and retain partial provisioning for review. Never reintroduce DROP/replace/automatic partial-database deletion.

Recovery was handled separately from setup: read-only server/backup inspection, then an explicitly authorised restore into a unique separate recovery catalog/files, full CHECKDB without repair, and an optional guarded activation tool. A supplied report established a clean populated recovery copy. The customer later corrected their earlier answer about later sales to say there were none needing preservation. **Actual recovery activation and subsequent customer app launch remain unconfirmed.** Do not infer successful production activation from development fixture tests. Review `DATABASE_RECOVERY.md` before any recovery work; keep customer-specific paths, identifiers and target metadata local.

## Online editions and current hosting decision

The user chose:

1. Their own ordering website/QR menu connected to POS.
2. Internet ordering, not just restaurant Wi-Fi.
3. Standard and Online installed together on the same PC.
4. One shared existing restaurant SQL database.
5. Initially no domain or hosting provider.
6. Later, integrated ngrok public access and a local address, controlled from Advanced Settings.

Standard retains the original installation identity and `RestaurantPOS14` settings folder. Online uses a distinct installer identity, `RestaurantPOS14 Online` application directory and `RestaurantPOS14.Online` settings. Standard cannot enable online hosting through feature flags. Online can initially inherit the same Windows user's protected Standard database connection. Never create another blank restaurant database merely to enable Online.

Supported website scope is basic active dishes, pickup and signed table-QR dine-in, MYR, SST/service/parcel charges, final rounding, customer tracking and explicit kitchen progress. Payment remains in the restaurant's normal POS workflow. Online payment gateways, delivery dispatch, photo/modifier/pizza synchronisation and third-party ordering platforms were not implemented or validated.

Receiving an online order writes only the durable inbox. Staff review and load it into a native take-away cart or dine-in KOT, then use normal saving for bills, stock, ledger, payment and printing. Claim heartbeats, ownership checks and partial-save guards prevent duplicate carts. Payment alone does not mean food is fulfilled. Keep the immutable online quote and native record marker intact.

### Managed local/ngrok mode

Back Office → Advanced Setting → Online ordering provides account email, a masked protected ngrok authtoken, local port, local/public start, stop, login auto-start, addresses and separate QR/copy/open controls. Existing Settings save permission applies.

Email alone cannot authenticate ngrok. The user must sign in/create an account through the provider and enter its authtoken in the app. Do not ask for passwords/tokens in chat, invent an account/address, accept provider terms on the user's behalf, or claim a tunnel is live without verifying it.

Online setup includes the website and a pinned verified portable Node 24 runtime/licence. Ngrok downloads from its official HTTPS source and must pass Windows publisher verification. Local and public addresses serve one persistent website/queue. Management stays authenticated and loopback-only; SQL is never exposed. Tokens are DPAPI protected and absent from YAML, command lines and browser assets. The Windows firewall rule is limited to this runtime on Private networks. Other ngrok configurations/processes remain untouched.

Keep the PC awake and Online POS running; a tunnel is not independent hosting. Managed receiving continues in Back Office. The app owns helpers through a Windows process job, stops only its children, preserves website data across restart/upgrade, and refuses busy ports without terminating other programs. Free ngrok accounts may show a visitor notice and have usage limits. Local HTTP checkout includes a secure random-key fallback for browsers without `crypto.randomUUID` in an insecure context.

The separate Node/Docker/Caddy package remains an alternative deployment option. See `LOCAL_NGROK_HOSTING.md` and `../online-ordering/README.md` for concrete setup/storage instructions.

## Latest evidence and limits

- Both 14.1.5.21 Windows setup editions built; generated release SHA-256 sidecars were checked.
- Seven service/browser-key tests passed on the pinned Node 24 runtime.
- Nineteen managed-host checks passed against generated SQL 2008 R2 fixtures, including real portable startup, local checkout/inbox, restart persistence, busy-port and missing-helper guards, protected key storage, rendered settings, official ngrok signature verification and actual offline agent-config validation.
- The existing 25 website-to-native-cart/order tests and 14 compiled-edition checks passed.
- Public URL discovery/origin/QR checks used synthetic ngrok responses/hostnames locally. **A real public tunnel using the user's token and a second-network device has not been validated.**
- Test databases were generated fixtures. The current edition/hosting tests did not change customer production records. Full cashier payment/printing, physical hardware and destination database acceptance are not established by those tests.
- Generated installers, runtime prerequisites, databases, logs, workstation secrets and screenshots are separate local artifacts, not source-controlled project contents.

## Continuing on another PC

Clone/pull the GitHub repository, open `src/RestaurantPOS14/RestaurantPOS14.sln`, and read `AGENTS.md`, `README.md`, `PROJECT_HANDOFF.md`, this file, `CHANGELOG.md`, `BUILD.md` and the feature document relevant to the next request. Configure that PC's credentials locally. Build with Visual Studio MSBuild in Release/x86; edition/installer scripts are in `installer/`. Do not use a production SQL database for mutation tests.

The Git history and Markdown handoff preserve implementation decisions and the conversation's working context. The actual Codex chat, account connections, local credentials and currently running processes do not move automatically with a Git clone.
