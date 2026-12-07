# Hitech Restaurant POS

Windows restaurant point-of-sale application written in VB.NET for .NET Framework 4.8, SQL Server and SAP Crystal Reports.

The current source includes the SST and service-charge receipt work, legacy-database migrations, guarded receipt/cash-drawer printing, faster front/back-office loading, safe unpaid-bill cancellation, secondary customer-display options and final-bill rounding.

Version 14.1.5.22 provides **Standard** and **Online** editions installed side by side on an existing restaurant database. Online includes the upgraded GrabFood-style customer & waiter ordering website/QR menu (company logo, culinary artwork, dish photos, modifiers, custom notes, live table floor view, and printable E-Receipts), inbox, kitchen progress, and an opt-in immediate auto-send & KOT printing mode. **Advanced Setting → Online ordering** starts a local Wi-Fi address and an ngrok public address directly from the POS, using the restaurant PC. Ngrok requires your account token as well as the email field. See [local/ngrok setup](docs/LOCAL_NGROK_HOSTING.md), [edition setup](docs/EDITIONS_ONLINE_ORDERING.md) and [standalone website deployment](online-ordering/README.md).

## Open on another PC with Codex

1. Open this public repository on GitHub, or connect GitHub in Codex to continue from it.
2. Clone the repository in Codex or with `git clone <repository-url>`.
3. Open `src/RestaurantPOS14/RestaurantPOS14.sln`.
4. Read `AGENTS.md`, `docs/BUILD.md`, `docs/CONFIGURATION.md` and `docs/DATABASE_UPGRADES.md` before changing or running the application.

The durable project and conversation handoff is in [`docs/PROJECT_HANDOFF.md`](docs/PROJECT_HANDOFF.md). A new Codex task should read it before starting work.
The conversation decisions and latest continuation state are also summarised in [`docs/CHAT_CONTEXT.md`](docs/CHAT_CONTEXT.md); cloning the repository does not copy the live Codex chat.

The [v14.1.5.22 online ordering validation report](docs/ONLINE_ORDERING_VALIDATION_14.1.5.22.md) records passing website checks and three open issues affecting the desktop inbox, automatic KOT dispatch and menu updates.

The latest user-supplied source updates add the redesigned menu, dish images/modifiers, waiter features, e-receipts and optional automatic KOT dispatch. Ten website tests and an Online Release/x86 build passed before upload. The previously generated 14.1.5.21 installer predates these source updates; rebuild it before distributing the newer behaviour.

Machine-specific database credentials are not stored in Git. Configure them locally through the application or an ignored `appsettings.json`. Generated installers, runtime prerequisites, build output, logs and temporary receipt/PDF output are intentionally excluded.

The existing installers, standalone server ZIP, complete source/context ZIP and checksums are available as [GitHub Release downloads](docs/RELEASE_DOWNLOADS.md). These installer packages predate the newest source updates; the download guide identifies both snapshots.

## Build

Use Visual Studio 2022 Build Tools with the .NET desktop workload and target `Release|x86`:

```powershell
& 'C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\MSBuild.exe' `
  '.\src\RestaurantPOS14\RestaurantPOS14.vbproj' `
  /t:Rebuild /p:Configuration=Release /p:Platform=x86 /m
```

The required application reference assemblies are kept under `src/RestaurantPOS14/lib`. A working machine also needs SQL Server access, .NET Framework 4.8, the 32-bit Crystal Reports runtime and the x86 Visual C++ runtime. See `docs/BUILD.md` for the validated versions and installer workflow.


