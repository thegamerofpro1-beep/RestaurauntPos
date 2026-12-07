# Hitech Restaurant POS — online ordering server

Release 14.1.5.21 supplies a mobile menu, checkout, tracking and authenticated POS connection. **Online POS can now host it directly**: Back Office → Advanced Setting → Online ordering supports local Wi-Fi and ngrok public addresses, with a bundled portable runtime. Managed hosting instructions are in `docs/LOCAL_NGROK_HOSTING.md` in source and `LOCAL_NGROK_HOSTING.md` in the deployment ZIP. An ngrok account token is required for public access; email alone is insufficient. The standalone server instructions below remain available if you prefer separate hosting.

## Included scope

Pickup and table QR dine-in; active basic dishes; MYR prices, SST, service/parcel charges and final rounding to RM0.10; durable orders and kitchen progress; QR copy/printing in the Online POS. Payment is handled at the restaurant through normal POS billing. Online card payments, delivery dispatch, modifiers/pizza customisation, photos and third-party ordering platforms are not included. One restaurant per server deployment. A shared table QR identifies a table, not a customer's physical presence or identity: staff must review incoming orders.

## Local check

Use Node.js 24 LTS. No npm packages or build step are required. Run `node server.mjs` and open `http://127.0.0.1:8080`. The page remains unconfigured until the Online POS publishes its menu. For same-PC testing only, use that address in Online POS and copy `data/pos-connection.key` privately and directly into its connection-key field. HTTP is accepted by the POS only for loopback tests. Never put this key in browser code, chat or shared screenshots.

## Internet deployment

Use a Linux server with Docker Engine/Compose, a domain pointing at it, and incoming ports 80/443 available. Install server software from its official distribution. Upload this package to a private deployment folder.

1. Copy `.env.example` to `.env`. Set `ORDERING_DOMAIN` to the hostname only, for example `orders.yourrestaurant.com`, without `https://` or a slash.
2. Run `docker compose config`, then `docker compose up -d --build`. Caddy obtains HTTPS certificates for the configured hostname.
3. Visit `https://YOUR_HOSTNAME`. A menu-unavailable notice is expected before POS connection. Use `docker compose ps` and `docker compose logs --tail=50` to investigate startup failures.
4. Read the generated private key on the server with `docker compose exec ordering cat /app/data/pos-connection.key`. Copy it directly into the Online POS; keep this command's output out of shared logs.
5. In **Online POS → Front Office → Online orders → Website connection / QR**, enter the HTTPS address/key, enable **Receive online orders**, then choose **Test, save and publish menu**. Website setup requires Admin or Super Admin.
6. Use **View / print QR codes** for the general pickup link and individual table codes. Test a pickup and a QR table order before distributing codes.

Only Caddy exposes public ports. The ordering container is internal. Never expose restaurant SQL Server, SQLite data, the POS key or Docker API. Use `TRUST_PROXY=1` only behind the supplied private proxy; do not publicly map backend port 8080.

## Daily use

Keep Online POS Front Office open, logged in and connected. It publishes changed menus and checks orders about every 15 seconds. After 90 seconds without a POS check-in, customers can browse but cannot submit new orders. A recent in-flight order may remain pending until reconnection.

Select an order in **Online orders**, then **Load / resume in POS**. Finish other open carts first. Use normal **Send Order** or **Save & Print** on the loaded cart. Receiving alone does not create a sale, deduct stock, take payment or print. A matching saved POS record marks the website order accepted. Native billing retains responsibility for financial operations.

QR dine-in becomes a KOT for the exact active table; bill/settle it later in Dine In Billing. Pickup becomes a take-away cart. Save online orders as received; the guard refuses changed dishes, quantities, rates or payable totals. If menu prices/availability changed, contact the customer and reject/reorder.

Use **Preparing**, **Ready** and **Completed** for kitchen progress. Payment alone does not mean food is completed. New unopened orders can be rejected with a reason. Native voiding of an unfinished bound order is reflected as cancelled online; payment/refund arrangements remain the restaurant's responsibility.

**Return loaded cart** returns an unsaved order to the inbox. After a terminal closes unexpectedly, wait over two minutes after it stops before resuming elsewhere. A saved or partly saved native header blocks creating a duplicate cart: review that record instead. Never delete records or clear a queue to bypass this protection.

## Backups and updates

The persistent `order-data` volume contains SQLite orders/journals, restaurant identity and `pos-connection.key`. Retain it across updates. Do not run `docker compose down -v`. Deleting/changing this volume loses queued orders and changes restaurant identity. Rotating the key invalidates table QR codes and requires updating the POS key.

For a consistent backup, stop ordering briefly, copy the complete data directory to a new private destination, then restart:

```sh
docker compose stop ordering
docker compose cp ordering:/app/data ./private-ordering-backup
docker compose start ordering
```

Choose a fresh backup destination each time and protect it: it contains customer contact details and the connection key. Back up SQL sales separately using normal POS procedures. Website backups are not substitutes for SQL backups. For updates retain `.env` and all data/HTTPS volumes, replace package source files, then run `docker compose up -d --build`. Neither this service nor Windows setup restores, replaces or deletes the customer's SQL database.

## Validation limits

Local service and desktop integration checks used generated SQL Server 2008 R2 databases, including original-schema upgrades, duplicate delivery, QR transfer, partial-save protection and rounding. Public DNS/TLS hosting, real customer records, printers, cash drawer and payment hardware were not exercised. Perform a small approved destination test before opening public ordering.
