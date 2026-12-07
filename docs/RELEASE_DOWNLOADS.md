# Downloadable project packages

The public [14.1.5.21 release](https://github.com/thegamerofpro1-beep/RestaurauntPos/releases/tag/v14.1.5.21) contains the existing packaged installers and a complete source archive. Large installers are release assets rather than files in normal Git history.

| Download | Contents |
|---|---|
| [Standard setup](https://github.com/thegamerofpro1-beep/RestaurauntPos/releases/download/v14.1.5.21/Hitech_RestaurantPOS14_Standard_Setup_14.1.5.21.exe) | Standard desktop installer with its bundled prerequisites |
| [Online setup](https://github.com/thegamerofpro1-beep/RestaurauntPos/releases/download/v14.1.5.21/Hitech_RestaurantPOS14_Online_Setup_14.1.5.21.exe) | Online desktop installer with local/ngrok hosting runtime and bundled prerequisites |
| [Ordering-server ZIP](https://github.com/thegamerofpro1-beep/RestaurauntPos/releases/download/v14.1.5.21/Hitech_OnlineOrdering_Server_14.1.5.21.zip) | Standalone website/server deployment package |
| [Complete source and context ZIP](https://github.com/thegamerofpro1-beep/RestaurauntPos/releases/download/v14.1.5.21/RestaurauntPos_Source_With_Context_10196ec.zip) | Source at commit `10196ec`, Markdown documentation, curated conversation-context handoff and tracked build references |
| [SHA-256 checksums](https://github.com/thegamerofpro1-beep/RestaurauntPos/releases/download/v14.1.5.21/SHA256SUMS.txt) | Checksums for the four downloads above; individual `.sha256` files are also attached |

## Source and installer versions differ

The installers and server ZIP were already built from the earlier managed-hosting baseline at commit `55f350a`. The source ZIP at `10196ec` and the `main` branch contain later user updates, including waiter/modifier/e-receipt features and optional automatic KOT dispatch. Those later source changes are **not** in these existing installers. Rebuild before distributing the newer behaviour; publication of these files is not a claim that they were rebuilt.

For the newest source, clone or pull `main`; the named ZIP remains a fixed snapshot. Read `PROJECT_HANDOFF.md` and `CHAT_CONTEXT.md` before continuing in Codex on another PC. Chat context is a curated Markdown summary, not the live chat or a verbatim transcript.

Customer database backups, working passwords, API/ngrok tokens, protected settings and private runtime data are excluded from the public release. Database creation and migration scripts are part of the source. Transfer real customer backups and credentials separately through private storage.
