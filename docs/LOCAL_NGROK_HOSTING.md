# Local and ngrok ordering — 14.1.5.21

The Online edition can run the ordering website on the restaurant PC. Local/Wi-Fi and public/ngrok addresses serve the same menu and durable order queue, connected to the same existing restaurant SQL database. A separate paid web server/domain is not required for this mode. Standard has no hosting controls or hosting startup.

## Setup on the restaurant PC

1. Install the new **Online** setup. It includes the website and a verified portable Node 24 runtime; no separate Node installation or Docker is needed on the POS. The installer adds a Windows Firewall rule for this runtime on **Private** networks only. It does not open SQL Server or router ports.
2. Log in to Online POS and open **Back Office → Advanced Setting → Online ordering**. The existing Settings save permission controls start/stop/configuration actions.
3. For Wi-Fi only, choose **Start local only**. No email, ngrok account or internet connection is required. The screen lists loopback and detected private IPv4 addresses; customers use the Wi-Fi address, not 127.0.0.1. Open/copy it or print **Local QR codes**. Guest Wi-Fi client isolation or a Public Windows network profile can prevent local access; use the public address if necessary.
4. For internet ordering, enter your **ngrok account email**. Use the sign-in/account link to sign in or create your own account, and paste its **authtoken** into the masked field. Email is a local account label, not an authentication credential; ngrok requires its token. The application does not create accounts or accept ngrok terms on your behalf. Do not send the token through chat.
5. Choose **Start public + local**. The app downloads ngrok from its official HTTPS source if needed, verifies its Windows signature/publisher, starts an isolated agent, discovers its HTTPS address and shows it in the Public address field. It leaves other ngrok processes and their configuration alone. Copy/open the address or print **Public QR codes** for customers on any network.
6. Optionally select **Start automatically after I log in to Online POS**, then start the desired mode to save that choice. Hosting restarts in the background after a later login. The app continues receiving orders in Back Office as well as Front Office; staff still load and save orders using the existing Online orders inbox.

Keep the PC awake, Online POS running, and internet connected for public access. Ngrok is a tunnel to this PC, not an independent always-on server. Free plans have provider usage limits and may show visitors an ngrok notice. The account's assigned address is selected by ngrok. Existing table QR links identify a table, not a customer's physical presence: review orders before saving.

**Start local only** also stops this app's public tunnel if running. **Stop website** stops only this app's children and disables hosting restart until started again; saved orders remain. Closing or crashing Online POS closes its Windows process job and stops its website/agent. Restart preserves restaurant identity, orders and table-signing key. If the local port is busy, select another port; the app never terminates the other program. Reprint local QR codes after changing network address/port. After changing ngrok account/address, reprint public codes.

## Storage and protection

- Website data: `%LocalAppData%\RestaurantPOS14.Online\OrderingSite\data`; SQLite orders/journals and restaurant identity persist across setup upgrades/uninstall. Back up this folder consistently while the site is stopped.
- Website API key and ngrok token: existing DPAPI secret store under the same Windows user's `RestaurantPOS14.Online` settings directory. No token is placed in terminal JSON, command-line arguments, YAML, browser assets or application logs. The agent receives its token through its own process environment. DPAPI backups alone cannot be decrypted by another Windows user/profile.
- Account email, port and auto-start preferences: Online terminal settings only; no new restaurant settings columns or historical-record backfill.
- Ngrok agent/configuration: this user's `OrderingSite\tools` and `ngrok-agent.yml`. The config contains no token. Agent inspection is disabled and the local agent API binds only to a random loopback port. Download failure or Windows publisher-verification failure does not bypass Windows protection.
- Website management endpoints are authenticated and loopback-only in this mode. Public/LAN requests cannot publish menus, read queued customer details or change hosting settings, even when forwarded through ngrok. Ordinary menu/checkout/tracking endpoints remain public. Unknown origins/hostnames are refused.
- All POS traffic uses the loopback connection/key; customer Wi-Fi HTTP pages never receive it. Checkout uses secure random request keys even on HTTP pages that lack `crypto.randomUUID`. Public ngrok customers use HTTPS.
- Node runtime is pinned to 24.23.0 with an official SHA-256 archive check, a Windows signature check and its bundled licence. HTTPS ordering/download clients explicitly use TLS 1.2 while retaining certificate verification, for compatibility with the recovered app's legacy CLR settings.

The standalone Docker/HTTPS deployment from [the server README](../online-ordering/README.md) remains available. Stop managed hosting before changing the Front Office connection to an external server. Local/public modes use one server identity; inbox delivery metadata follows an address/port change without rewriting native sales.

## Validation and remaining deployment check

Seven Node 24 service/browser-key tests passed. Eighteen managed-host checks used generated SQL 2008 R2 fixtures: actual portable Node startup, local checkout → durable inbox without a financial record, stop/restart preservation, busy-port refusal without affecting the other listener, protected key storage, Advanced Settings rendering, synthetic agent URL validation, official ngrok download/publisher verification and actual offline ngrok configuration validation. A fake ngrok hostname was used only for local origin/QR tests; no public session was created. A valid user account token and a second-network device are still needed to verify the real public tunnel on the destination PC. Destination Wi-Fi/firewall/hardware acceptance is not inferred from local tests.

Provider references: [agent authtokens](https://ngrok.com/docs/gateway/agent/authtokens), [agent local API](https://ngrok.com/docs/gateway/agent/api), [free-plan limits](https://ngrok.com/docs/pricing-limits/free-plan-limits), [official Windows download](https://ngrok.com/download/windows).

The final managed-host run also checked a blocked/missing helper startup, retaining the original Windows error while releasing its process job: 19 checks passed. The existing 25 native order/cart checks and 14 compiled-edition checks also passed. These additions do not replace the destination live-tunnel check above.
