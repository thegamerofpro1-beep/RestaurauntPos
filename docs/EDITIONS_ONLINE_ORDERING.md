# Standard and Online editions — 14.1.5.20

**14.1.5.21 update:** Online now includes managed local Wi-Fi and ngrok public hosting in Advanced Settings, with the portable runtime in setup. Separate domain/hosting is needed only for the standalone deployment option. See [local/ngrok instructions](LOCAL_NGROK_HOSTING.md). Edition identities/paths and base schema 6 below are retained.

The user selected an owned internet ordering website with table QR ordering. Both editions install on the same PC and share the existing restaurant SQL database. No domain/hosting is available yet: the website is a deployment package, not a live public service.

| Item | Standard | Online |
|---|---|---|
| Product name | Restaurant POS Standard | Restaurant POS Online |
| Folder under Program Files (x86)/Hitech Computers | RestaurantPOS14 | RestaurantPOS14 Online |
| Inno product GUID | CF8D9C8A-8B39-4F0E-9F0D-9E0D1A23C2B4 | 2D3B9454-85F0-4DCA-8F19-8473F05E4CBA |
| LocalAppData / ProgramData settings folder | RestaurantPOS14 | RestaurantPOS14.Online |
| Online inbox/worker | Absent | Available, connection opt-in |

Both retain executable/assembly name RestaurantPOS14 and assembly version 14.1.5.0 for Crystal/licensing compatibility. File version is 14.1.5.20. Build with `PosEdition=Standard` or `PosEdition=Online`. Standard's online feature getter always returns false, regardless of JSON/runtime flags. Its host attachment is a no-op and online schema creation is refused.

Install Standard first when upgrading an existing POS. It retains the old product identity, folder/configuration and font/uninstaller safeguards. Online has separate shortcuts, identity, folder, logs and secrets, and never runs Standard's uninstaller. Setup rejects another edition's registered/default directory, including overlapping parent/child directories. Shared runtimes and the existing SQL bootstrap are retained; a working SQL engine is not uninstalled and setup never restores a database.

First Online launch copies the same Windows user's saved Standard SQL connection into its own protected store if no Online connection exists. Standard settings are read only. Otherwise select the same existing catalog in SQL Server Setting. DPAPI secrets do not transfer between Windows accounts. Online can initially use Standard's installed menu images; customise paths if that installation moves. Other terminal preferences are not cloned. Both read common restaurant/terminal data from SQL; verify selected printers/hardware before use. Simultaneous shared hardware still needs an operational check.

## Data boundary

Base schema remains 6. Online lazily adds only `dbo.HitechOnlineOrders`, under a transaction/schema application lock. Standard ignores this optional table. It stores immutable incoming payloads, cart claim/heartbeat, native references and a durable status outbox. No historical backfill, native sale import, record deletion, restore or database replacement occurs in the worker.

Orders move New → Loading → Bound when a matching native header and all quoted quantities/totals exist. Active claims cannot be stolen while heartbeats are current; partial native headers prevent duplicate load/release. A `[WEB:guid]` native note preserves identity. Native ownership and cart fields are checked before saves. Fulfilment progresses explicitly rather than being inferred from payment. Unfinished native voids produce outbound cancellation.

Pickup transfers to a Take Away cart; QR dine-in transfers to a new KOT for the exact active table label. Staff use normal cashier saving for native bills, stock, ledger, payment and printing. If legacy saving fails after partial writes, review the retained record instead of re-submitting it. The integration does not make that existing workflow transactional.

## Website/server

See [deployment/use instructions](../online-ordering/README.md). Node 24 LTS, built-in SQLite, no external npm dependencies. Docker Compose supplies private backend + public Caddy HTTPS. POS makes outbound HTTPS requests; restaurant SQL is never exposed. Persistent server data is separate from SQL sales.

Prices and taxes are calculated using integer cents/basis points; tax rounding matches Decimal ToEven and final payable rounds to RM0.10 AwayFromZero. Native online takeaway totals preserve quoted cents. The POS revalidates the current menu before accepting. Idempotent checkout retries work after menu changes/disconnection. Tracking tokens omit customer contact details. Signed table links, constant-time key checks, bounded bodies, allowlisted assets, origin checks, strict content policy and request limits protect the interface. Signed QR codes alone do not authenticate physical customers.

Scope: active basic dishes, pickup/table dine-in, MYR, SST/service/parcel charges, pay at restaurant, tracking and QR print/copy. No online payment gateway, delivery dispatch, photo/modifier sync or third-party ordering integration.

## Validation

- `node --test online-ordering/test/service.test.mjs`: five service tests covering money, authentication, private tracking, signed QR, stale menu/origin refusal, restart/retry, offline blocking, cancellation and invalid input.
- `build/phase3/OnlineOrderingSmoke.vb`: 25 SQL Server 2008 R2 checks using generated `CodexOnlineOrders_<guid>` fixtures, original BlankDBscript + schema 6 and loopback service. Tests inbox dedup/no financial writes on receipt, real TA/QR KOT cart transfer, claims, return/resume, partial-save refusal, association, progress, cancellation and cent rounding. Only generated fixtures are created/dropped. Saved native headers/lines are simulated; full payment/printing is not certified.
- `build/phase3/EditionIsolationSmoke.cs`: 8 Standard + 6 Online compiled-identity/feature/host/storage checks; no profile/database writes.
- `build/phase3/EditionInstallerSmoke.iss`: 10 checks per edition against shared product upgrade/overlap policy. Exits before installation, registry or uninstall actions.
- Local browser menu, checkout confirmation and phone-width menu/cart reviewed in a separate synthetic preview service.

Both full setups compile independently; they are not installed over a live POS for testing. Destination database acceptance/hardware and public DNS/TLS hosting remain deployment checks. Do not claim guaranteed error-free installation from synthetic tests.
