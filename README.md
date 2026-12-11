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
| Orders | `GET /api/outlets/{id}/orders?open=true`, `POST /api/outlets/{id}/orders`, `POST /api/outlets/{id}/orders/{orderId}/advance` |
| Inventory | `GET /api/outlets/{id}/stock`, `GET/POST /api/outlets/{id}/purchase-orders`, `POST /api/outlets/{id}/purchase-orders/{poId}/receive` |
| Staff | `GET/POST /api/outlets/{id}/staff`, `POST /api/outlets/{id}/staff/{staffId}/clock-in`, `.../clock-out` |
| Reports | `GET /api/reports/today` (each outlet's day uses its local time zone) |
| Live | SignalR hub at `/hubs/kitchen` (send the token as `access_token`). Call `JoinOutlet(id)` and listen for `orderChanged` |

OpenAPI is served at `/openapi/v1.json` in Development.

## Not built yet

- A first-run command to create the owner account in production, and password reset by email or SMS.
- Offline POS: queue orders on the device and sync when the connection returns.
- Receipt printing (Bluetooth thermal printers) and payment gateway hand-off (UPI, eSewa, Khalti, Fonepay).
- Tax invoices that meet India GST and Nepal IRD e-billing rules. The Nepal rules need confirming before launch.
- Sales history and trends beyond today, and staff scheduling.
