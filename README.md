# Franchise restaurant manager

A restaurant management system for a franchise that starts in **Nepal and India** and can add more countries later. Staff use a mobile-first app. Head office uses a web dashboard. Both talk to one .NET API.

| Folder | What it is | Stack |
| --- | --- | --- |
| `backend/` | REST API and live kitchen updates | ASP.NET Core on .NET 10 (LTS), EF Core, PostgreSQL, SignalR |
| `mobile/` | Outlet app: POS, kitchen display, stock, staff | React Native with Expo (Expo Router), TypeScript |
| `web/` | Head office: today's sales across outlets, central menu and prices | Next.js, TypeScript |

## Country rules built in

| | India | Nepal |
| --- | --- | --- |
| Currency | INR | NPR (pegged at 1.6 NPR = 1 INR; head office reports in INR) |
| Tax | 5% GST added to the bill | Menu prices include 13% VAT. No service charge (Supreme Court ruling, 2023) |
| Payments | Cash, UPI, Card | Cash, eSewa, Khalti, Fonepay, Card |

These rules live in `backend/src/Franchise.Api/Domain/Countries.cs`. Adding a country means adding an entry there.

## Run it locally

You need the .NET 10 SDK, Node 22 and Docker (or any PostgreSQL 16).

```bash
docker compose up -d                       # PostgreSQL on localhost:5432

cd backend/src/Franchise.Api
dotnet run --launch-profile http           # API on http://localhost:5080. Migrates and seeds 4 sample outlets in Development

cd web
NEXT_PUBLIC_API_URL=http://localhost:5080 npm run dev        # http://localhost:3000

cd mobile
EXPO_PUBLIC_API_URL=http://<your-computer-LAN-IP>:5080 npx expo start   # open in Expo Go, or press w for web
```

On a phone, `localhost` means the phone itself, so point `EXPO_PUBLIC_API_URL` at your computer's address on the same Wi-Fi. If you test the mobile app in a browser, also add that origin to `Cors:Origins` in `appsettings.Development.json`.

## Sign-in and roles

Everyone signs in with a username and password and gets a token that lasts 12 hours (one shift). What each role can do:

| Role | Sees | Can do |
| --- | --- | --- |
| Owner | Every outlet | Everything, including adding head office users |
| HeadOffice | Every outlet | Everything except managing the owner's account |
| Manager | Own outlet | Orders, kitchen, stock and reordering, staff, menu on/off, add cashiers and cooks |
| Cashier | Own outlet | Take orders, move tickets on the kitchen display |
| Cook | Own outlet | Kitchen display, view stock |

The mobile app shows only the tabs a role can use. The head office web site only lets Owner and HeadOffice in. Disabling an account stops its token working straight away. Sign-in allows 10 attempts a minute from one address.

In Development the API seeds demo accounts, all with the password `ChangeMe123!`: `owner`, `hq`, and for each outlet `<outlet>.manager`, `<outlet>.cashier`, `<outlet>.cook` (for example `thamel.cashier`, `connaughtplace.manager`). These are never created outside Development.

Outside Development, set `Jwt__Key` to a random secret of at least 32 characters, and create the first owner account directly in the database or with a one-off seed. There's no sign-up page on purpose.

## Offline POS

The POS saves every order on the phone first and sends it straight away. If there's no connection it keeps the order and sends it when the connection returns (it tries every 15 seconds, on reconnect, and when the app comes back to the front). Each order carries an id made on the phone, so an order sent twice is only saved once. An order taken offline keeps the time it was taken, up to 72 hours back. The menu and outlet list are kept on the phone so the POS opens offline. Offline, only cash and card can be taken, because wallets and UPI need the internet to confirm.

## Receipts

`GET /api/outlets/{id}/orders/{orderId}/receipt` returns the receipt, including a 42-column text version for 80 mm printers. India receipts add 5% GST under the subtotal. Nepal receipts show the 13% VAT inside the total. Head office sets each outlet's legal name, address, GSTIN or PAN and footer with `PUT /api/outlets/{id}/details`. The app prints through the phone's print service (AirPrint, or Android printing). Printing straight to a Bluetooth thermal printer needs a native printer library and an Expo development build, and isn't done yet.

## Payments

| Method | Country | How the customer pays | How it's confirmed |
| --- | --- | --- | --- |
| Cash, Card | Both | At the counter. The card slip number is optional | Straight away |
| UPI | India | Scans a single-use Razorpay UPI QR code for the exact amount | Razorpay QR code status |
| eSewa | Nepal | Scans a QR code that opens eSewa checkout | Signed return and the eSewa status API |
| Khalti | Nepal | Scans a QR code that opens Khalti checkout | Khalti lookup API |
| Fonepay | Nepal | Scans a QR code that opens Fonepay web payment | Signed return from Fonepay |

Orders paid by wallet or UPI wait as `AwaitingPayment`. The kitchen doesn't see them and sales don't count them until the payment is confirmed. The POS checks every 3 seconds. If a payment fails, the cashier can show a new QR code, take cash or card instead (the API first checks the wallet payment didn't just go through), or cancel the order, which puts its ingredients back in stock.

Each provider stays off until its keys are set under `Payments` (environment variables such as `Payments__Khalti__SecretKey`):

- `Payments:PublicBaseUrl`: the API's public HTTPS address, used for the links customers open and for the providers' return links.
- `Payments:Esewa`: `ProductCode`, `SecretKey`, `FormUrl`, `StatusUrl`. Development uses eSewa's public test merchant (`EPAYTEST`).
- `Payments:Khalti`: `SecretKey` (from test-admin.khalti.com for sandbox), `BaseUrl`.
- `Payments:Fonepay`: `MerchantCode`, `SecretKey`, `RequestUrl`. This uses Fonepay's web payment. Fonepay's in-store dynamic QR needs Fonepay's merchant API documentation.
- `Payments:Razorpay`: `KeyId`, `KeySecret`. Razorpay has to enable UPI QR codes on the account.

None of these have been tried against the live providers yet. Test each one in its sandbox before going live.

## Tests

```bash
cd backend && dotnet test     # unit tests for billing rules + API tests against a throwaway PostgreSQL database
```

The API tests use `FRANCHISE_TEST_DB`, which defaults to a local `franchise_test` database. They drop and recreate it.

## API overview

| Area | Endpoints |
| --- | --- |
| Sign-in | `POST /api/auth/login`, `GET /api/auth/me` |
| Users | `GET /api/users`, `POST /api/users`, `PUT /api/users/{id}/active`, `PUT /api/users/{id}/password` |
| Outlets | `GET /api/outlets`, `GET /api/outlets/{id}` |
| Central menu (head office) | `GET /api/menu`, `POST /api/menu`, `PUT /api/menu/{id}/prices/{country}` |
| Outlet menu | `GET /api/outlets/{id}/menu`, `PUT /api/outlets/{id}/menu/{itemId}/availability` |
| Orders | `GET /api/outlets/{id}/orders?open=true`, `POST /api/outlets/{id}/orders`, `POST /api/outlets/{id}/orders/{orderId}/advance`, `.../cancel`, `.../receipt` |
| Payments | `POST /api/outlets/{id}/orders/{orderId}/payment/check`, `.../payment/retry`, `.../payment/settle`. Customer pages under `/pay/...` |
| Inventory | `GET /api/outlets/{id}/stock`, `GET/POST /api/outlets/{id}/purchase-orders`, `POST /api/outlets/{id}/purchase-orders/{poId}/receive` |
| Staff | `GET/POST /api/outlets/{id}/staff`, `POST /api/outlets/{id}/staff/{staffId}/clock-in`, `.../clock-out` |
| Reports | `GET /api/reports/today` (each outlet's day uses its local time zone) |
| Live | SignalR hub at `/hubs/kitchen` (send the token as `access_token`). Call `JoinOutlet(id)` and listen for `orderChanged` |

OpenAPI is served at `/openapi/v1.json` in Development.

## Not built yet

- A first-run command to create the owner account in production, and password reset by email or SMS.
- Direct Bluetooth thermal printing, Fonepay dynamic QR, and payment webhooks (the POS checks providers now).
- Refunds.
- Tax invoices that meet India GST and Nepal IRD e-billing rules. The Nepal rules need confirming before launch.
- Sales history and trends beyond today, and staff scheduling.
