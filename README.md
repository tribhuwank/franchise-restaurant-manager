# Franchise restaurant manager

**Brand:** Nepali Grains. The logo is in `mobile/assets/images/` (icon, splash, sign-in logo) and `web/apps/shop/public/emblem.png`; the name printed on receipts and invoices is `Domain/Brand.cs`.

A restaurant management system for a franchise that starts in **Nepal and India** and can add more countries later. Staff use a mobile-first app. Head office uses a web dashboard. Both talk to one .NET API.

| Folder | What it is | Stack |
| --- | --- | --- |
| `backend/` | REST API and live kitchen updates | ASP.NET Core on .NET 10 (LTS), EF Core, PostgreSQL, SignalR |
| `mobile/` | Outlet app: POS, kitchen display, stock, staff | React Native with Expo (Expo Router), TypeScript |
| `customer-app/` | Customer app: order, pay, track, past orders. See [customer-app/README.md](customer-app/README.md) | React Native with Expo, TypeScript |
| `web/` | Separate web apps: seven head office areas (`apps/home`, `sell`, `menu`, `money`, `people`, `growth`, `admin`) and the customer website (`apps/shop`), sharing `packages/ui` (look, sign-in, navigation, API client). See [web/README.md](web/README.md) | Next.js, TypeScript |
| `billing/` | Tax invoices for Nepal as a program of its own, for a server in Nepal. This app and other software use it with a key. See [billing/README.md](billing/README.md) | ASP.NET Core, PostgreSQL, Docker Compose |
| `deploy/` | Running it on a server: Docker, HTTPS, nightly backups. **Start with [deploy/DEPLOY.md](deploy/DEPLOY.md)**; several restaurants on one server in [docs/RESTAURANTS.md](docs/RESTAURANTS.md); selling one outlet with only the parts it needs in [docs/PACKAGES.md](docs/PACKAGES.md); hotels with a restaurant in [docs/HOTEL.md](docs/HOTEL.md); the AI assistant in [docs/ASSISTANT.md](docs/ASSISTANT.md); security notes in [docs/SECURITY.md](docs/SECURITY.md) | Docker Compose, Caddy |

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
NEXT_PUBLIC_API_URL=http://localhost:5080 npm run dev        # every web app behind http://localhost:3000 (npm run dev -- sell: only the shop and Sell)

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
| Manager | Own outlet | Orders, kitchen, stock and reordering, staff, menu on/off, create sign-ins for the outlet and give each person a role |
| TableManager | Own outlet | Seat guests, send rounds to the kitchen, mark food served, bookings and waitlist. Takes no payments |
| Cashier | Own outlet | Take orders and payments, the cash drawer, table bills, hand deliveries to riders |
| Cook | Own outlet | Kitchen display, prep list, view stock, log waste, switch dishes off, food safety |
| Rider | Own outlet | Their own deliveries |
| FrontDesk | Own outlet, hotel only | Book, check in and out, the guest register and guest bills ([docs/HOTEL.md](docs/HOTEL.md)) |

The mobile app shows only the tabs a role can use. The head office web site only lets Owner and HeadOffice in. The outlet web site (`/outlet`) is one sign-in for everyone at an outlet: each role lands on its own dashboard and sees only its own pages (`web/packages/ui/src/outlet-pages.ts`), and the server refuses the rest. The hotel has a site and sign-in page of its own at `/hotel-desk`. Disabling an account stops its token working straight away. Sign-in allows 10 attempts a minute from one address.

In Development the API seeds demo accounts, all with the password `ChangeMe123!`: `owner`, `hq`, and for each outlet `<outlet>.manager`, `<outlet>.cashier`, `<outlet>.cook` (for example `thamel.cashier`, `connaughtplace.manager`). These are never created outside Development.

Outside Development, set `Jwt__Key` to a random secret of at least 32 characters. There's no sign-up page on purpose.

### First owner account

On a new server, create the owner once from the command line. The password is typed in (or read from `OWNER_PASSWORD`), never passed as an argument, so it stays out of shell history:

```bash
dotnet Franchise.Api.dll create-owner anita "Anita Shrestha"
```

It applies database migrations first, and refuses to run once any owner exists. The owner then adds head office users, who add outlet managers, who add cashiers and cooks.

### Passwords

- At least 8 characters, not a common password, and not containing the username.
- A new account, or a password set by someone else, must be changed at the next sign-in. Until then the API only allows the sign-in and password endpoints.
- **Change password:** `POST /api/auth/password`. Every other device signed in as that user is signed out.
- **Forgot password:** a manager (for cashiers and cooks) or head office (for anyone but the owner; the owner can reset head office too) creates a one-time 8-digit code with `POST /api/users/{id}/reset-code`, in the app's Staff tab or the web Users page, and reads it out. The user enters it under "Forgot password?" (`POST /api/auth/reset`). Codes last 30 minutes, work once, and stop after 5 wrong tries. Self-service reset by SMS or email can be added once an SMS or email provider is chosen.
- Updating to this version signs everyone out once.

## Offline POS

The POS saves every order on the phone first and sends it straight away. If there's no connection it keeps the order and sends it when the connection returns (it tries every 15 seconds, on reconnect, and when the app comes back to the front). Each order carries an id made on the phone, so an order sent twice is only saved once. An order taken offline keeps the time it was taken, up to 72 hours back. The menu and outlet list are kept on the phone so the POS opens offline. Offline, only cash and card can be taken, because wallets and UPI need the internet to confirm.

## Kitchen when the internet drops

The kitchen screen saves its tickets on the tablet and keeps showing them offline. Cooks' taps (Start, Ready, Served) are kept with the time they happened and sent when the connection is back (`POST /api/outlets/{id}/orders/kitchen-status`, forward only, safe to repeat).

Tills on the same Wi-Fi can still reach the kitchen: the kitchen tablet listens on port 8899 and tells the server its Wi-Fi address (`/api/outlets/{id}/kitchen-link`); tills remember that address and the outlet's kitchen key while online. When an order can't reach the server, the till hands the ticket straight to the tablet, signed with HMAC-SHA256 using that key. The tablet refuses unsigned tickets, tickets for another outlet and tickets over 12 hours old. When the till's order finally reaches the server, the kitchen swaps its local ticket for the real order and sends any taps made on it.

Needs the installed app build (react-native-tcp-socket, MIT), not Expo Go or a browser. Tills and the kitchen tablet must be on the outlet's Wi-Fi router (not mobile data), and the kitchen screen must stay open. A manager can change the key with `POST /api/outlets/{id}/kitchen-link/new-key`.

## Receipts

`GET /api/outlets/{id}/orders/{orderId}/receipt` returns the receipt, including a 42-column text version for 80 mm printers. India receipts add 5% GST under the subtotal. Nepal receipts show the 13% VAT inside the total. Head office sets each outlet's legal name, address, GSTIN or PAN and footer with `PUT /api/outlets/{id}/details`. The app prints through the phone's print service (AirPrint, or Android printing). Printing straight to a Bluetooth thermal printer needs a native printer library and an Expo development build, and isn't done yet.

## Bluetooth receipt printers

The app prints receipts, tax invoices and refund slips straight to a Bluetooth LE thermal printer using ESC/POS, on 58 mm or 80 mm paper, with a paper cut and an optional cash drawer kick for cash orders. Set it up from the printer line on the POS screen: find printers, pick yours, choose the paper width, run a test print, and turn on "print every order" if you want. With no printer set up, printing uses the phone's print service as before.

- Bluetooth needs the installed app, built with EAS (`eas build --profile development` for a test build on your phone, `preview` for an Android APK). Expo Go and the browser build have no Bluetooth and fall back to the phone's print service.
- Printers that only speak classic Bluetooth (no BLE) aren't supported yet; most dual-mode printers work.
- Code page 437 has no ₹ or Devanagari, so ₹ prints as "Rs" and other characters as "?".
- The byte encoding is tested with `npm test` in `mobile/`. Printing on real printers still needs a try on your hardware.

## Tax invoices

A cashier or manager issues a tax invoice for a paid order with `POST /api/outlets/{id}/orders/{orderId}/invoice`. The phone app has a **Tax invoice** button after each order.

- **Numbers** are per outlet and fiscal year, handed out one at a time with no gaps, and never reused, even after a cancel. India: `3/2627/000042` (at most 16 characters, as CGST Rule 46 requires; fiscal year April to March). Nepal: `1/2083-84/000042` (fiscal year from Shrawan 1).
- **India** (GST tax invoice): seller GSTIN, place of supply (the outlet's state), SAC 996331, taxable value, CGST 2.5% + SGST 2.5%, amount in words. A registered buyer must give a valid GSTIN, name and address. An unregistered buyer must give name, address and state for bills of ₹50,000 or more.
- **Nepal** (VAT): an abbreviated tax invoice for bills under NPR 10,000 with no buyer PAN. A full tax invoice, showing values before VAT and 13% VAT, when the buyer gives a PAN, asks for one, or the bill is NPR 10,000 or more (buyer PAN required).
- Seller details are copied onto the invoice when it is issued. Reprints (`.../invoice/print`) are marked "COPY OF ORIGINAL - n". A manager cancels with a reason (`.../invoice/cancel`); the order can then get a new invoice with the next number. `GET /api/outlets/{id}/invoices` lists every number for the accountant.
- Head office must set the outlet's GSTIN or PAN (and, in India, its state as `region`) with `PUT /api/outlets/{id}/details` first.
- Nepali dates (Bikram Sambat) and fiscal years come from `Domain/BikramSambat.cs`, which knows up to the end of 2086 (April 2030). Later dates are refused rather than numbered wrongly.
- Issued invoices, their items and credit notes are locked in the database itself, not only in the API.
- Nepal: the tax-office rules, what the app does about each, and what is still missing (it is **not on the IRD's approved list**) are in [docs/NEPAL.md](docs/NEPAL.md). An outlet can have its tax invoices made on a server in Nepal by the [billing program](billing/README.md).

## Khata, your own QR and tax books

- **Khata** (outlet site): regulars and offices who pay later, with a limit, statements, reminders and write-offs. Choose Khata at the till, on a table's bill or in the phone app.
- **Your payment QR** (Bills & cash, Settings): the QR you already have. The cashier types the transaction number; a number can't be used twice.
- **Tax books** (outlet site): sales, returns and cancellations by Nepali month, as CSV, and sending bills to Nepal's CBMS (off by default).
- **Your data** (Admin): the owner downloads everything as a ZIP; head office answers a customer who asks for their data or its removal.

Details: [docs/NEPAL.md](docs/NEPAL.md).

## Hotel rooms

For hotels in Nepal, with a restaurant or without one (**Hotel only** hides the restaurant pages). A manager switches it on for an outlet (outlet site, **Rooms & prices**). It adds room bookings, trips, event halls and other services, requests from the website, a room calendar, check-in with the guest register, housekeeping, food charged to a room, and one bill at check-out. Details and limits: [docs/HOTEL.md](docs/HOTEL.md).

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

## Sales history

`GET /api/reports/sales?from=2026-11-01&to=2026-11-30&outletId=&groupBy=Day|Week|Month` gives sales for up to 366 days: net sales per day, week (Monday start) or month, each outlet's totals against its daily target, the change on the same number of days before, payment mix, top 10 items, and orders by hour. Each outlet counts days on its own local calendar. Cancelled and unpaid orders are left out, refunds come off on the day they were made, and totals are in INR (NPR at 1.6). `GET /api/reports/sales.csv` gives one row per outlet per day for spreadsheets. Head office sees every outlet; a manager sees only their own.

The head office site has a **Sales** page with date presets, an outlet filter and charts. The phone app has a **Sales** tab for managers.

## Staff rota

Managers plan each week in the app's **Rota** tab (`/api/outlets/{id}/rota?week=2027-01-04`). Times are the outlet's local time, and an end before the start means the shift runs past midnight.

- Add, move or remove shifts, with an optional break and note. The API refuses double-booking someone and shifts over 14 hours.
- **Copy last week** makes drafts and skips any that would clash. **Publish** shows the week to cashiers and cooks, who see only published shifts and no pay.
- Warnings (they don't block saving): more than 8 hours in a day, more than 48 in a week (the usual limits before overtime in Nepal and India), or under 10 hours off between shifts.
- Labour cost for the week from hourly rates, and its share of last week's sales before tax.
- Planned against actual from clock-ins: on time, late (more than 10 minutes), not in yet, or no-show.

## Refunds and webhooks

A manager refunds all or part of a paid order from the **Orders** tab, with a reason (`POST /api/outlets/{id}/orders/{orderId}/refunds`). The API never lets refunds add up to more than was paid.

- **Khalti** and **UPI (Razorpay)** money goes back through the provider's refund API. Razorpay finishes refunds later and tells us with the `refund.processed` or `refund.failed` webhook.
- **Cash, card, eSewa and Fonepay** are handed back by staff (cash drawer, card terminal, or the wallet's merchant portal). eSewa's ePay v2 has no refund API. The app says what to do and records it.
- **What the customer sees:** the order's page (website and customer app) shows each refund's amount, method, date and status: not sent yet, being returned, returned, or didn't go through. The books count a refund when it is entered, but the customer only reads "Money returned" once the provider has sent it, or a manager has confirmed that they sent or handed over the money (`POST .../refunds/{refundId}/sent`). Refunds to a wallet, gift card or khata are returned at once. Cash that was never collected is never shown as a refund.
- **Refunds to send back:** paid orders that were cancelled or not delivered and not refunded in full, and refunds nobody has confirmed as sent, are listed on the outlet's **Bills & cash** page, in the staff app's **Orders**, and as a task on the outlet's Home (`GET /api/outlets/{id}/refunds-due`). Managers also get one push a day from 10 in the morning (`RefundReminderSweeper`, every `Refunds:RemindMinutes`, default 30, 0 turns it off). The limit is 7 days from the cancellation or failed delivery (`RefundReminders.Days`). News reports agree that Nepal's E-Commerce Directive 2082 sets it, but the official text hasn't been checked: have a lawyer confirm it. In India, where the rules only ask for a reasonable time, 7 days is our own choice. What is owed is everything the customer paid: tax, delivery charge and tip included. Nothing is refunded by itself.
- A full refund before the kitchen starts cancels the order and puts its ingredients back. Cancelling a paid order is now a full refund, so the money is on record.
- An order with a tax invoice gets a numbered **credit note** (`3/C2627/00001`) against that invoice, with the tax share. Today's sales in reports come down by the refunds made today.
- **Webhooks:** in the Razorpay dashboard, point a webhook at `{PublicBaseUrl}/webhooks/razorpay` for `qr_code.credited`, `refund.processed` and `refund.failed`, and set the same secret in `Payments:Razorpay:WebhookSecret`. The signature is checked, and a paid QR code is confirmed with Razorpay's API before the order goes to the kitchen.
- eSewa, Khalti and Fonepay don't call back reliably, so the server itself checks open wallet payments every `Payments:WatchSeconds` (15 by default; 0 turns it off). A paid order reaches the kitchen even if the cashier's phone closed the payment screen.

## Tests

```bash
cd backend && dotnet test     # unit tests for billing rules + API tests against a throwaway PostgreSQL database
```

What the law and Google Play ask of the customer website and app, and which personal data is removed when, is in [docs/CUSTOMER-RULES.md](docs/CUSTOMER-RULES.md).

How the money rules (VAT, bills, splits, refunds, khata) are proved and tested, and what that doesn't cover, is in [docs/MONEY-CHECKS.md](docs/MONEY-CHECKS.md).

How the whole app is tested, and what is still needed before production, is in [docs/QA.md](docs/QA.md).

The API tests use `FRANCHISE_TEST_DB`, which defaults to a local `franchise_test` database. They drop and recreate it.

## Tables and running bills

Cashiers and managers seat guests from the app's **Tables** tab. Every outlet starts with tables T1 to T8; managers add or rename them through the API.

- Tap a free table and enter the number of guests to open its tab. **Add a round** opens the POS for that table: the round goes straight to the kitchen (with the table on the ticket) and takes stock, but isn't paid yet. Rounds work offline like other orders.
- **Take the bill** bills everything left, or split it by lowering quantities: that bill takes those items and the rest stays on the table for the next bill. Each bill gets its own order number, receipt and tax invoice, and can be paid by any method, including a wallet QR.
- The table frees itself when everything is billed and paid. A wallet bill that's cancelled puts its items back on the table.
- Guests can move tables or change the guest count. Only a manager can cancel a round (its stock goes back) or close a table with items still unbilled.
- Sales count the bills, not the rounds, so nothing is counted twice.

## Offers and loyalty

Head office sets up offers on the web **Offers** page: a percent off (with an optional cap) or an amount off for one country, an optional minimum bill and dates, and whether only managers can give it (for example a staff meal).

- The till picks one offer per order or table bill. It comes off the menu prices before tax, so India's 5% GST and Nepal's 13% VAT are charged on the discounted amount. Receipts and tax invoices show the discount line.
- Loyalty members are known by mobile number in each country (Nepal 97/98, India 6 to 9, 10 digits). Enter the number with an order to credit it; a new number joins automatically.
- Members earn 1 point for every 100 rupees paid, once the bill is paid. They spend at least 100 points at a time, each worth 1 rupee off. Using points needs a connection; earning works offline.
- A cancelled unpaid bill gives back the points spent on it. A refund takes back the points it earned, in proportion.

## Royalties and fees

Each franchised outlet has terms: royalty and marketing fund as shares of net sales, a fixed monthly fee, and the tax head office charges on those (18% GST in India and 13% VAT in Nepal to start; confirm with your accountant). Head office sets them with `PUT /api/outlets/{id}/agreement`.

- On the web **Royalties** page, pick a finished month and work out statements. Net sales are sales before tax on the outlet's local calendar, less refunds before tax, so they match the sales report. Table rounds, cancelled and unpaid orders don't count.
- Drafts are worked out again each time. **Issue** fixes a statement and shows it to that outlet's manager (`GET /api/outlets/{id}/royalties`). **Mark paid** records the payment reference.
- Totals across countries are shown in INR at the fixed rate.

## Audit log

Every request that changes something (POST, PUT, PATCH or DELETE) by a signed-in user is written down after it finishes: who, their role, which outlet, what, when, from which IP, and whether it was done or refused. Key actions add a detail, such as an order's total and discount, or a refund's amount and reason. Request bodies are never stored, so passwords and reset codes stay out. The database refuses to change or delete entries.

Head office reads it on the web **Audit log** page (`GET /api/audit`, filter by outlet, action, dates or refused only). Managers read their own outlet's log at `GET /api/outlets/{id}/audit`.

## Delivery apps

Orders from Zomato and Swiggy (India) and Foodmandu and Pathao Food (Nepal) are keyed in on the POS: choose **Delivery**, the app, and the app's order number. They go straight to the kitchen as paid by the app, and the same app order number can't be entered twice.

- Commission is worked out on the order before tax at the app's rate. Rates start as guesses (25% in India, 20% in Nepal) and head office sets the real ones on the web **Delivery apps** page.
- In India, Zomato and Swiggy pay the 5% GST on food they deliver (GST section 9(5)) and issue the customer's invoice, so the app refuses a tax invoice for those orders and the payout report takes that GST out. Nepal orders keep their VAT with the outlet.
- The payout report (`GET /api/reports/delivery`) gives each outlet's expected payout per app, to check against the app's statement.
- No live link to the apps yet: Zomato and Swiggy only connect through approved partners such as UrbanPiper, which needs a partner account.

## Nepali and Hindi

The phone app can be used in English, Nepali or Hindi. The EN · नेपाली · हिन्दी buttons sit on the sign-in page and under each screen's title; the choice is kept on that phone.

- Translated: sign-in and passwords, tab names, the POS (including offers, loyalty and delivery apps), the kitchen display and tables with split bills.
- Still in English: the manager screens (orders, rota, sales, staff, printer), the payment QR, refund and tax invoice sheets, the HQ website, and anything the server sends (menu names, categories, error messages). Receipts stay in English because most receipt printers can't print Devanagari.
- The words live in `mobile/src/lib/strings.ts`, keyed by the English text. Show text with `const { t } = useT()` and `t('Table {name}', { name })`. `npm test` fails if a `t('...')` has no Nepali or Hindi, or if a translation drops a `{gap}`.
- The translations are a first draft. Have staff who speak each language read them before launch.

## Suppliers and waste

- **Suppliers** (HQ web, Suppliers page): each supplier serves one country, with a price per ingredient unit in that country's currency and how many days it takes to deliver. A supplier can't move country, because its prices are in that currency. The demo data has two suppliers per country with made-up prices.
- **Ordering:** on the phone's Stock tab, a manager's **Order to par** lists the suppliers that sell that ingredient, cheapest first, with the cost of the order, or the central kitchen. The purchase order keeps the supplier and the price at the time it was placed.
- **Waste:** cooks and managers tap **Thrown away** on an ingredient, enter how much, and pick a reason (past its date, spoiled, dropped, made too much, sent back, or other with a note). The amount comes off stock and is costed at the lowest active supplier price in that country. Entries with no supplier price are logged but not costed. A manager can take back a mistaken entry, which puts the stock back. Entries can't be edited or deleted, and the audit log records each one.
- **Stock counts:** when the shelf doesn't match the app, a manager presses **Count** (phone Stock tab, or Kitchen & stock on the outlet site), types what is there and picks a reason: regular count, first count, delivery not entered, stolen or missing, or other with a note. The old count, new count, reason, name and time are kept, and a mistyped count can be undone. The difference is reported as missing or found stock at the lowest supplier price: on the outlet's Kitchen & stock page, in Prime cost (as a cost of its own) and on the HQ Waste page. It never changes sales or the accounts, where the stock was already a cost when it was bought. First counts and unentered deliveries only add stock the app didn't know about, so they can't lower a count and are left out of the difference.
- **Report:** `GET /api/reports/waste` and the HQ web Waste page show cost by outlet (local currency and INR), by reason, and the 10 most wasted ingredients. Managers see their own outlet.

## Our own delivery (riders)

- **Areas:** each outlet has delivery areas with a charge, a smallest order and a promised time (managers edit them at the bottom of the phone's Deliveries tab). New outlets start with "Within 3 km" and "3 to 6 km"; the starting charges are placeholders.
- **Taking the order:** on the POS pick Delivery, then Our delivery. Enter the customer's mobile number (Find fills in their address from last time and their loyalty points), name, address, directions and area. The delivery charge is added to the bill and taxed like the food (5% GST added in India, 13% VAT included in Nepal), and shows as "Delivery charge" on receipts and tax invoices. The printed receipt carries the address for the rider.
- **Riders:** a new **Rider** role. Managers add riders (and cashiers and cooks) with "Add a sign-in" on the Staff tab; they pick their own password the first time. A rider's phone shows only Deliveries and Rota. Riders take a waiting delivery (or a manager or cashier gives it to them), tap **Picked up** once the kitchen has marked it ready (the order then counts as served), and **Delivered** or **Couldn't deliver** with a reason. Phone numbers open the dialler and addresses open Google Maps. After **Picked up** the phone opens a screen with a map, the customer, the dishes, the cash and directions.
- **At the address:** a rider marks an order delivered within 100 metres of the customer's place on the map (head office changes the distance under Settings; 0 switches it off). Further away, without a map pin, or when the phone gives no position, they must say why; the outlet's Deliveries page shows the reason to the manager. Managers and cashiers can finish a delivery from the outlet without the check. So that there is a pin to check, website delivery orders need a place on the map (Settings: "Customers must mark the map for delivery"); orders taken at the till or by phone don't.
- **Cash:** for cash orders the rider enters what they collected; any difference goes into the audit log. The rider list shows the cash each rider holds, and the manager taps **Cash received** when it is handed in.
- **Report:** `GET /api/reports/own-delivery` and the HQ web Delivery page show deliveries, failures, on-time share, average minutes, delivery charges and cash not yet handed in, per outlet.
- Not built: live rider location, customer tracking links, and taking delivery orders from a website. Wallet payments (eSewa, Khalti, Fonepay, UPI) for phone orders still need the customer to pay the QR before the food leaves.

## API overview

| Area | Endpoints |
| --- | --- |
| Sign-in | `POST /api/auth/login`, `GET /api/auth/me`, `POST /api/auth/password`, `POST /api/auth/reset` |
| Users | `GET /api/users`, `POST /api/users`, `PUT /api/users/{id}/active`, `PUT /api/users/{id}/password`, `POST /api/users/{id}/reset-code` |
| Outlets | `GET /api/outlets`, `GET /api/outlets/{id}` |
| Central menu (head office) | `GET /api/menu`, `POST /api/menu`, `PUT /api/menu/{id}` (name, category), `PUT /api/menu/{id}/active` (off the menu or back on), `PUT /api/menu/{id}/tags`, `PUT /api/menu/{id}/prices/{country}`. A new dish needs a price only for countries with an outlet |
| Outlet menu | `GET /api/outlets/{id}/menu`, `PUT /api/outlets/{id}/menu/{itemId}/availability` |
| Orders | `GET /api/outlets/{id}/orders?open=true`, `POST /api/outlets/{id}/orders`, `POST /api/outlets/{id}/orders/{orderId}/advance`, `.../cancel`, `.../receipt` |
| Refunds | `GET/POST /api/outlets/{id}/orders/{orderId}/refunds`. Razorpay webhook at `POST /webhooks/razorpay` |
| Tax invoices | `POST/GET /api/outlets/{id}/orders/{orderId}/invoice`, `.../invoice/print`, `.../invoice/cancel`, `GET /api/outlets/{id}/invoices` |
| Payments | `POST /api/outlets/{id}/orders/{orderId}/payment/check`, `.../payment/retry`, `.../payment/settle`. Customer pages under `/pay/...` |
| Tables | `GET/POST /api/outlets/{id}/tables`, `PUT .../tables/{tableId}`, `POST .../tables/{tableId}/tabs`, `GET/PUT .../tabs/{tabId}`, `POST .../tabs/{tabId}/bills`, `POST .../tabs/{tabId}/close`. Rounds are `POST .../orders` with `paymentMethod: "Tab"` and `tabId` |
| Offers and loyalty | `GET/POST /api/discounts`, `PUT /api/discounts/{id}`, `GET /api/customers` (head office). `GET /api/outlets/{id}/discounts`, `GET .../customers/lookup?phone=`, `GET .../customers/{customerId}/history`. Orders and table bills take `discountId`, `customerPhone`, `customerName`, `redeemPoints` |
| Royalties | `GET /api/agreements`, `PUT /api/outlets/{id}/agreement`, `POST /api/royalties/generate`, `GET /api/royalties?month=`, `POST /api/royalties/{id}/issue`, `.../paid`, `GET /api/outlets/{id}/royalties` (manager) |
| Delivery apps | `GET /api/outlets/{id}/channels`, `GET /api/channels`, `PUT /api/channels/{id}` (head office), `GET /api/reports/delivery?from=&to=&outletId=`. Orders take `channel` and `channelOrderId` with `paymentMethod` set to the app's code |
| Inventory | `GET /api/outlets/{id}/stock`, `POST /api/outlets/{id}/stock/{ingredientId}/count`, `GET /api/outlets/{id}/stock-counts`, `POST .../stock-counts/{countId}/undo`, `GET /api/reports/stock-counts`, `GET/POST /api/outlets/{id}/purchase-orders`, `POST /api/outlets/{id}/purchase-orders/{poId}/receive` |
| Rota | `GET /api/outlets/{id}/rota?week=`, `POST/PUT/DELETE .../rota/shifts`, `POST .../rota/copy`, `POST .../rota/publish` |
| Staff | `GET/POST /api/outlets/{id}/staff`, `POST /api/outlets/{id}/staff/{staffId}/clock-in`, `.../clock-out` |
| Reports | `GET /api/reports/today` (each outlet's day uses its local time zone), `GET /api/reports/sales`, `GET /api/reports/sales.csv` |
| Live | SignalR hub at `/hubs/kitchen` (send the token as `access_token`). Call `JoinOutlet(id)` and listen for `orderChanged` |

OpenAPI is served at `/openapi/v1.json` in Development.

## Not built yet

- Password reset by SMS or email (the outlet SMS gateway could carry codes later).
- Receiving delivery app orders automatically (needs a partner integration such as UrbanPiper), and TDS/TCS on app payouts.
- Recording failed sign-ins in the audit log, an audit screen in the phone app, and a retention period for old entries.
- Editing franchise terms on the web page (they are set through the API for now), and withholding tax on royalty payments.
- Splitting a table's bill equally by amount (bills split by items only), and a floor-plan editor in the app (tables are edited through the API).
- Classic-Bluetooth-only printers, Fonepay dynamic QR, and eSewa IPN (its format isn't published; the server checks eSewa itself).
- Nepal: IRD software approval and the purchase book (docs/NEPAL.md). India: e-invoicing (IRN).

## Online ordering (customer website)

Customers order at `/order` on the web app (no sign-in): pick an outlet, add items, choose delivery (area, address) or pickup, and pay
cash on delivery/at the counter, or online with eSewa, Khalti, Fonepay (Nepal) or UPI (India). Card isn't offered online.
Orders go to the till, the kitchen and the riders list like any other; online-paid orders wait for the payment first.
Each order gets a tracking link `/track/<code>`; payment providers send customers back there when `Shop:PublicUrl` is set.
A manager pauses website orders on the Deliveries tab. New outlets start paused (`Outlet.OnlineOrdering`).
Public endpoints are under `/api/shop`, rate-limited per address (`Shop:RequestsPerMinute`), and a phone number can have at most
3 unfinished website orders. Add the website's address to `Cors:Origins` in production.

### Tracking link

Website orders and own-delivery orders taken at the till get a tracking code; the link is `<Shop:PublicUrl>/track/<code>`
(phone app: set `EXPO_PUBLIC_SHOP_URL`, the Deliveries tab has "Send link"). The page shows each step with its time, an arrival
estimate (promised time, pushed later when the kitchen or rider runs behind), call buttons for the rider (their phone, set on the
Staff tab, shown only while they carry the order) and the restaurant (outlet phone, set on HQ web > Outlets), and lets the customer
cancel a website order while it is unpaid, or cash and not yet started by the kitchen.

### Live rider map

The rider app sends its position every ~30 s (expo-location, foreground only: the app must stay open) while the rider has an
order assigned or on the way. Customers see the rider, the outlet and their home on the tracking page while the order is on
the way; HQ web has a Live map (`/live`), and managers see "Seen n min ago" on each rider card. Positions older than 10 minutes
are hidden. Customers can share their location at checkout, which gives the rider turn-by-turn directions in Google Maps.
Set each outlet's position on HQ web > Outlets. Map tiles come from tile.openstreetmap.org (fine for light use; set
`NEXT_PUBLIC_MAP_TILES` to a tile provider's URL template for heavy traffic). Pings are not written to the audit log.

### Automatic rider assignment

Riders switch On duty / Off duty on the Deliveries tab (they can't go off duty holding deliveries). A manager turns on
"Assign riders automatically"; then each waiting delivery (paid, not cancelled) goes to the on-duty rider with the fewest in
hand, then the nearest to the outlet (fresh position), then the one idle longest. A rider carries at most 2 at once, picked up
together; a rider already on the road gets nothing new. Riders can hand an automatic one back ("Can't take it"); it isn't
offered to them again. The dispatcher runs on new orders, when riders come on duty or finish, and every
`Delivery:DispatchSeconds` (default 20). Arrival estimates use outlet-to-customer distance (×1.4 road factor, 20 km/h, +3 min)
when both positions are known.

### Customer accounts and ratings

- Customers sign up on the website (`/account`) with country, mobile number, name and a password. Sessions are separate from staff sign-in (`X-Customer-Token` header, 90 days, only a hash is stored), so a customer token can never reach staff endpoints.
- **Signing in** (`PhoneCheck.cs`): customers type their mobile number and a 6-digit code texted to it (10 minutes, 5 tries, one text a minute and five a day per number, 100 a day in all). New customers then give their name. There is no password. The code goes out from any outlet's SMS phone in Nepal, and codes are deleted within two days.
  - **The code fills itself in:** the text ends with a line the phone understands. The Android app uses Google's SMS Retriever, so it never asks to read texts; its hash is `Shop:AppSmsHash`, which changes if the app is signed with another key (Play App Signing does that). The website uses WebOTP in Chrome on Android, bound to the host of `Shop:PublicUrl`. Everywhere else, typing works.
  - **India:** no codes, because TRAI's rules want business texts sent from a registered header. Customers there use a password. `PhoneCheck.Allowed` lists the countries.
  - **When no text can be sent** (no SMS phone yet, the text failed, or the limits are used up) a password signs in or up instead. An account made that way is **unchecked**, and so are accounts from before codes: everything works except the wallet, until the number is confirmed on the account page. An account made with a code has no password, so its owner waits or orders as a guest.
  - Signing in with a code to a number that has an unchecked account asks for that account's password once, which keeps its addresses and orders. Someone who doesn't know it starts a new, clean account in its place. A checked account can't be replaced.
- Signed-in checkout fills in name and number, offers saved addresses (up to 10, labelled Home/Work/Other) and can save a new one.
- Past orders show only orders placed while signed in, or orders claimed with their tracking link when the order's phone matches the account. Loyalty points are not shown in the account.
- "Order again" refills the basket from a past order.
- After an order is delivered or collected, the tracking page asks for 1–5 stars for the food and, for deliveries, the rider, plus an optional comment. One rating per order.
- HQ and managers see averages per outlet and rider plus the latest comments on the HQ web **Ratings** page (`GET /api/reports/ratings`). The mobile Deliveries tab shows each rider's average over 30 days.

### Rider pay and tips

- Each outlet sets what a rider earns: a fixed amount per delivery plus an amount per road km (straight-line distance × 1.4, when the outlet and the customer both have a position). Starting rates are placeholders: Rs 50 + Rs 15/km in Nepal, ₹30 + ₹8/km in India. Managers change them on the phone (Deliveries tab, Rider pay).
- A failed delivery earns the fixed amount only if the rider had already left with it.
- Customers can tip on the website at checkout (Delivery only; choices Rs 20/50/100 or ₹10/20/50, capped at Rs 1,000 / ₹500, all placeholders). The tip is not on the bill or invoice and carries no tax, but it is paid with the order: payments and cash to collect are Total + Tip. A refund only reverses tax on the part up to the invoice total.
- Riders hand in all the cash they collect (tips included); the outlet pays riders their delivery pay and tips through a payout (`POST /api/outlets/{id}/riders/{userId}/payouts`), recorded with the method (Cash, Bank, eSewa, Khalti, UPI). Payouts are records only; no money is sent from the app.
- Riders see "My pay" on their Deliveries tab. HQ sees pay, tips, paid and owed per rider on the web Delivery page (`GET /api/reports/rider-pay`).

### Delivery areas on the map

- Head office draws each outlet's delivery areas on the HQ web **Delivery areas** page: click the map to add corners, and/or set a furthest road distance. Areas are checked in their order; the first that contains the customer's spot wins.
- An area's charge can add an amount per road km (straight-line × 1.4 from the outlet), rounded to whole rupees, when the customer's spot is known. Without a spot (for example orders taken at the till, including offline), the flat charge applies, the same as before.
- On the website checkout, customers tap the map or share their location; the quote picks their area and charge, or says the spot is outside every area. An order whose picked area doesn't contain the shared spot is refused.
- Managers can still add areas and change charges, per-km amounts and the distance limit on the phone; only head office draws shapes.
- Tiles come from OpenStreetMap by default; set `NEXT_PUBLIC_MAP_TILES` for a paid tile service at higher traffic.

### AR menu

- Head office turns a dish into an AR dish on the HQ web **AR menu** page: upload a 3D model (.glb, glTF 2.0, in metres, under 15 MB), add aroma and taste notes, heat (0–3) and portion, then "Save and show in AR".
- The server checks the file (glTF header, size, readable shapes) and reads the dish's size from it, warning when it looks like the wrong units. Files are stored under `Storage:LocalPath` (default `data/uploads` next to the API; use mounted cloud storage in production) and served publicly at `/api/shop/ar/{file}` with random names.
- On the ordering website, AR dishes get a "View in 3D" button. It opens Google's model-viewer (4.4.0): drag to turn the dish, and on AR-capable Android phones and iPhones tap "View on your table" to place it life-size through the camera (Scene Viewer / WebXR on Android, Quick Look on iPhone, converted from the .glb automatically). No app is needed.
- To make models, scan a plated dish with a phone 3D-scanning app (for example Polycam, or Apple's Object Capture on a Mac) and export .glb. There is no photo-to-3D conversion on our servers.

### Phone alerts

All alert channels are free and open source; nothing needs a paid account.

- **Staff and riders (phone push):** the phone app signs up for Expo push after sign-in and signs out of it on Sign out. Managers, cashiers and cooks get "New online order"; riders get "Delivery for you" when one is given to them and "Food is ready" when their delivery is packed. Tapping a push opens the right tab. Expo push is free; set `extra.eas.projectId` in `mobile/app.json` (or `EXPO_PUBLIC_EAS_PROJECT_ID`) from a free Expo account (`eas init`) and use a dev/preview build. Optional `Alerts:Expo:AccessToken` if push security is turned on in Expo.
- **Customers (browser alerts):** the tracking page has a "Tell me when it's on the way" button using standard Web Push (no Firebase account needed). Customers hear when the order is confirmed, ready to collect, on the way, delivered or couldn't be delivered. Make keys once with `dotnet run -- vapid-keys` and set `Alerts:WebPush:PublicKey`, `Alerts:WebPush:PrivateKey` and `Alerts:WebPush:Subject` (a `mailto:` or https address). Without keys the button stays hidden. iPhones need the site added to the Home Screen (iOS 16.4+).
- **Customers (website as an app):** the ordering website can be put on the home screen and then opens full screen from its own icon, on Android and iPhone, with no app store. Android gets an Install button; iPhones have no such button, so the page shows the steps. The offer is on the order page ("Not now" hides it for 30 days), on the tracking page (Android) and always on the account page. Name, colour and icon follow Admin > Theme. The app opens with any order still under way, and asks for menus, prices and open restaurants again each time the customer comes back to it. With no internet it shows its own offline page; menus, prices and orders are never kept (`web/apps/shop/public/sw.js`). On an iPhone the app keeps its own sign-in and basket, apart from Safari's.
- **Customers (text messages):** texts for confirmed, ready to collect and on the way, with the tracking link. They go out from an Android phone at the outlet running the open-source [SMS Gateway for Android](https://github.com/capcom6/android-sms-gateway) app (Apache-2.0), on that phone's SIM plan. Managers turn texts on and enter the app's address, user and password on the phone (Deliveries tab, Text messages to customers) and can send a test. The password is never shown back.
- Alerts go out after the order change is saved, from a background worker, and every attempt (sent or failed, with the error) is kept; managers see the latest on the phone (`GET /api/outlets/{id}/alerts`). Push tokens and browser subscriptions that stop working are removed.

## Payroll and clocking in

- **Clocking in on your own phone:** a manager links each staff record to the person's sign-in (Staff tab, People, Edit). The Rota tab then shows **Clock in / Clock out**. Clocking in needs the phone to be within 150 m of the outlet (plus up to 100 m for GPS accuracy) when the outlet is on the map; managers change the distance or turn the check off (0) under Payroll, Pay rules. The phone shares its location only at the tap. Clocking out works anywhere (riders may finish on the road); the spot is kept.
- **Fixing records:** Staff tab, People, Clocks lists a person's clock records for the month. Managers fix a missed clock-out, add a missed shift or delete a wrong record, always with a reason; each change is in the audit log. Months already made final can't be changed.
- **Monthly pay run:** Staff tab, Payroll works the month out from clock-ins. Hours over 8 a day, then regular hours over 48 in a Monday-to-Sunday week, are overtime. Hourly staff get hours × rate; salaried staff get their monthly salary, with overtime priced at salary ÷ 208 hours. Managers add a bonus (for example Dashain/Tihar/Diwali) and take off advances, then **Make final** once the month has ended (not while anyone has a clock-in without a clock-out), and mark each person paid (Cash, Bank, eSewa, Khalti, UPI, Cheque; a record only, no money is sent). Staff see their payslips on the Rota tab after the month is final. CSV per outlet and month: `GET /api/outlets/{id}/payroll/runs/{runId}/csv`; head office sees every outlet on the HQ web **Payroll** page (`GET /api/reports/payroll`).
- **Starting rules (placeholders, check with an accountant):** Nepal, Labour Act 2074: overtime at 1.5×, Social Security Fund 11% from staff and 20% from the employer on basic pay. India, labour codes (in force 21 Nov 2025): overtime at 2×, EPF 12% + 12% on basic pay up to ₹15,000, ESI 0.75% + 3.25% for people earning up to ₹21,000 a month. Managers can change hours, overtime rate and funds per outlet; each person can be taken out of the funds. Not built: income tax (TDS) withholding, leave and absence deductions for salaried staff, gratuity, and government filing.

## Recipe costing and automatic reordering

- **Recipe costs (HQ web):** each dish's food cost is its recipe priced at the cheapest active supplier in the country, compared with the menu price before tax (Nepal prices include 13% VAT, so they are divided by 1.13; India adds GST on top). Dishes over the target food cost (30% by default, adjustable on the page) are shown in red; a dish with an ingredient that no supplier prices shows no percentage until it does. Head office edits recipes there (outlet stock goes down by these amounts with every sale) and adds new ingredients, which every outlet then tracks from zero (`GET /api/costing?country=NP`, `PUT /api/menu/{id}/recipe`, `POST /api/ingredients`).
- **Reorder points:** each stock item has a par level (what an order tops up to) and a reorder point (40% of par unless a manager sets one: Stock tab, Levels).
- **Draft orders:** every 30 minutes (`Inventory:ReorderMinutes`, 0 turns it off) the server checks each outlet with automatic drafts on. Anything at or below its reorder point that isn't already ordered or drafted gets a draft order up to par from the cheapest supplier that sells it (the central kitchen when none does), and the outlet's managers get a phone alert. Managers see the drafts grouped by supplier on the Stock tab, change amounts, discard lines, **Approve**, then call the supplier or share the order text (WhatsApp, SMS and so on, through the phone's own share sheet). Nothing is ordered until approved, and approving only records the order; receiving it still adds the stock. Managers can also tap **Check now** or turn automatic drafts off.

## Ordering from the table (QR codes)

- Every table has its own QR code. Head office prints them from **Table QR** on the HQ website (`/table-qr`, three to an A4 page); codes are made with the MIT-licensed `qrcode` package, no paid service.
- A guest scans the code and gets `/t/<code>` on the customer website: the menu, **Send to kitchen** (each send is a round on the table's running bill, cooked like any other round), the table's rounds with their kitchen status, **Call staff**, **Ask for the bill**, and **Pay** with the country's wallets (eSewa, Khalti, Fonepay or UPI). Cash and card are still paid to staff.
- Orders only go through while staff have the table open on the till, so a photo of a code can't send food to an empty table. **New code** on the HQ page makes the old printed code stop working.
- Calls show as 🔔 on the phone's Tables tab with a **Seen** button, and push to the outlet's manager and cashier phones (one call a minute per table).
- Managers can switch table ordering off for their outlet on the Tables tab (`PUT /api/outlets/{id}/qr-ordering`). Guest API: `/api/shop/table/{code}` (GET, `/order`, `/pay`, `/check`, `/call`), rate limited like the rest of the shop.

## Bookings and waitlist

- Guests book on the website at `/book`: pick a restaurant, party size, day (up to 30 days ahead) and a half-hour time. Each booking holds the smallest free table that fits for 90 minutes, so a time shows as full once no table fits. One live booking per phone around the same time.
- Texts go through the outlet's own Android phone running SMS Gateway for Android (set up on the phone's Deliveries tab), so there's no SMS bill beyond the SIM plan: a confirmation with a link to see or cancel (`/booking/<code>`), and a reminder two hours before (`BookingSweeper`, every `Bookings:SweepMinutes`, default 5; `Bookings:ReminderHours`, default 2).
- Staff use **Tables → Bookings and waitlist** on the phone: the day's bookings (Seat opens the table's bill, No-show, Cancel), phone bookings, and the walk-in waitlist. Walk-ins get a text with their place in line (`/wait/<code>`), then **Table ready** texts them to come to the desk. The first wait quote is 15 minutes plus 10 for each party ahead (a starting guess).
- Managers set online bookings on or off, the first and last booking time (default 11:00-21:30) and the biggest online party (default 10).
- API: `/api/outlets/{id}/bookings`, `/waitlist`, `/booking-settings`; guests: `/api/shop/outlets/{id}/booking-slots`, `/api/shop/outlets/{id}/bookings`, `/api/shop/bookings/{code}`, `/api/shop/wait/{code}`.

## Owner dashboard and forecast

- **Owner dashboard** on the HQ website (`/insights`, also `GET /api/insights?days=28`): sales, orders and average ticket against the period before; outlets side by side with food rating, top dish and busiest hour; best sellers, slowest dishes (including ones nobody ordered) and dishes whose food cost is over 30% of the price before tax; a weekday-by-hour heatmap of orders; and what to prep tomorrow at each outlet.
- **Forecast:** the next seven days for each outlet, from the same weekday over the last eight weeks, recent weeks counted more, with the lowest and highest of those weeks as a range. Days before an outlet's first sale don't count, so new outlets show nothing until they have history. It's a simple, explainable method, not machine learning; it'll miss festivals and one-off events.
- Managers see their own outlet's forecast and prep list on the phone's Sales tab.

## Franchise operations

- **Daily checklists** (opening and closing) sit at the top of the phone's Rota tab. Anyone at the outlet ticks items Yes or No, adds a note when something's wrong, and takes a photo where the list asks for proof (fridge temperatures, the shop front). A list finishes only when every item is answered.
- **Audits** are head office's: start one from **Operations** on the HQ website for an outlet, fill it in on a tablet during the visit (with the camera), and it's scored. Each failed item becomes an action for the outlet: critical ones due the next day and needing a photo to close, others within a week.
- **New outlet onboarding**: head office starts the onboarding list for a new outlet; head office and the outlet manager tick steps off (licences, fit-out, staff, training, trial run, opening day).
- **Operations** on the HQ website shows every outlet today: checklists done or missing, last audit score, open and overdue actions, onboarding progress. Head office edits the lists there; the four starting lists are general guesses to change to your own standards and local rules (e.g. FSSAI in India, DFTQC in Nepal).
- Photos are saved under `Storage:LocalPath` with random names and served from `/api/ops/photos/{file}`.

## Accounts (own double-entry books)

Every outlet keeps its own book in its currency and head office keeps one in rupees (`/api/accounting`, HQ web **Accounts**, a summary on the manager's phone Sales tab).

- **Posted automatically, once each** (unique source key): sales (cash, card, wallet/UPI, delivery apps with commission), cancelled sales, refunds, received supplier orders, final payroll and each salary paid, royalty statements (a cost at the outlet, income at head office) and rider payouts. The sweeper runs every `Accounting:PostMinutes` (15); reports also post before they open.
- **Manual journals** for rent, bills, paying suppliers, card and wallet money landing in the bank, opening balances. They must balance and are never edited: reverse them instead.
- **Reports**: profit and loss (with food and labour share of sales), balance sheet, trial balance, any account's ledger (cash book is account 1000), VAT/GST by month, and a franchise-wide view in INR with royalties netted out. Financial years start 1 April (India) and on Shrawan 1 (Nepal, from `Invoicing.NepalFiscalYearStarts`).
- **Exports (extra)**: ERPNext Journal Entry CSV and Tally XML vouchers.
- Managers see only their outlet's book; head office sees all. Have an accountant check the chart of accounts and tax figures before filing.

## Gift cards and campaigns

- **Gift cards**: sold at the till (POS, "Sell a gift card") for 100 up to a cap per card (placeholders: NPR 25,000, INR 10,000), with an optional text of the code to the recipient through the outlet's SMS gateway and a printable slip. Spent as the "Gift card" payment method on a bill it fully covers, at any outlet in the same country (online only). Refunds go back on the card. A manager can cancel an unused card, giving the money back the way it was paid. Customers check the balance at `/gift/<code>`. `GiftCards:ExpiryMonths` sets an expiry (none by default). In the books, money for unspent cards sits in 2500 (a liability); spending a card is a sale paid from 2500, with tax charged then.
- **Buying online** (`/gifts` on the website): a customer picks the amount, says who it's for (optional name, mobile and message) and pays with eSewa, Khalti, Fonepay or UPI, or from their Nepali Grains wallet when signed in. Once the money is in, the card is issued and the code is texted to the buyer and recipient (through that outlet's SMS gateway) and shown on `/gifts/bought/<code>`. Behind the scenes the purchase rides on a hidden order (kind `GiftCardSale`) so the payment providers work unchanged; a global query filter keeps it out of the kitchen, sales, royalties and the books, where it's booked as money owed to the holder (2500).
- **Campaigns** (HQ web **Campaigns**): texts to loyalty members who said yes to offers at the till (`MarketingOptIn`, off by default), filtered by country, outlet, points and days away, with optional bonus points. Each member is texted from the gateway phone of the outlet they last ate at, a few per minute (`Campaigns:PerMinute`), and every text ends with a stop link (`/stop/<token>`). In India, bulk promotional SMS from an ordinary SIM may conflict with TRAI's DLT rules; check before large sends.

## Nepali Grains wallet

A closed-loop balance on a loyalty member's phone number. It can only be spent at Nepali Grains outlets in the same country: no cash-out and no sending to other people. Confirm the RBI (India) and NRB (Nepal) position on closed-system prepaid instruments with an accountant or lawyer before launch.

- **Top up at the till** (POS, find the member, "Wallet & top-up"): from 100 up to a cap per wallet (placeholders: NPR 25,000, INR 10,000), paid by any of the country's methods. Staff take the money first. The member gets a text when the outlet's SMS gateway is on.
- **Pay from it** on a bill it fully covers:
  - at the till: "Text code" sends a 6-digit code to the member's phone (10 minutes, 5 tries); the cashier types it in. Needs the outlet's SMS gateway.
  - at the table (QR page): the guest enters their number, gets the code and pays the whole bill.
  - online: signed in to their own account with the same number, once the number is checked (see Customer accounts).
  Wallets need the till to be online.
- **Refunds** on a wallet bill go back into the wallet. A manager can also refund any member's bill into their wallet instead of cash ("Put it in the member's wallet instead").
- **Cashback**: `Wallet:CashbackPercent` (0 by default, at most 20) pays a share of each wallet bill back in.
- **History**: the member sees their balance and history on the website account page; head office sees every wallet on HQ web **Wallets**.
- **Books**: top-ups credit 2510 "Wallet balances owed to members" (a liability); spending is a sale paid from 2510; cashback is a cost (6120). Each outlet's books show what was topped up or spent there, so a wallet topped up in one outlet and spent in another needs settling between them (as with gift cards).

## Central kitchen

A commissary per country that makes sauces, bases and doughs in batches and sends them to outlets.

- **Set up** on HQ web **Central kitchen**: add a kitchen (name, city, country, 2–4 letter batch prefix) and a recipe for each made item (what one batch yields, shelf life in days, ingredients per batch).
- **Raw ingredients** come in with "Goods in" (quantity and unit cost; costs are averaged).
- **Make a batch**: uses up the raw ingredients and gives the batch a code like `KTM-261213-01`, a use-by date and a cost per unit. Batches can be thrown away with a reason.
- **To send**: open outlet orders with no supplier (from automatic reordering or a manager) show up here; "Send all" fills them, oldest use-by first, from good batches and then raw stock. Deliveries can be cancelled until received; stock goes back.
- **Outlets** (phone, Stock tab) see what is on its way with batch codes and use-by dates and tap "Everything arrived" or enter what was short. A "Use soon" list shows kitchen items with two days or less left. When a kitchen exists in the country, a no-supplier order can only be received through the kitchen's delivery.
- **Cost to outlets** is the kitchen's cost plus `Kitchen:MarkupPercent` (0 by default).
- **Books**: goods in debit 5000 / credit 2000 in the HQ book; a received delivery is a purchase in the outlet's book owed to head office (5000 / 2400) and, in the HQ book, money owed by the outlet against 4520 "Central kitchen supplies to outlets".

## Franchise sales

HQ web **Franchise sales** tracks everyone who wants to open a Nepali Grains, from first enquiry to a running outlet.

- **Enquiries** come from the website form at `/franchise` (linked from the order page) or are added by head office (phone, walk-in, referral, event). Asking again with the same number adds to the open lead instead of making a new one.
- **Stages**: New enquiry → Contacted → Qualified → Applied → Approved → Agreement → Fit-out → Opened, or Lost (with a reason). Agreement needs the signing company and franchise fee; fit-out needs the signed date and the fee paid.
- **Follow-ups**: each lead has an owner, a next step and a date; overdue ones are counted and filterable. Notes and every change are kept in the lead's history.
- **Franchise fee**: recorded with a bank reference and date; head office's INR book gets Dr 1010 Bank, Cr 4510 fee income and Cr 2100 tax (13% VAT Nepal / 18% GST India, placeholders to confirm with an accountant).
- **Open the outlet** (at fit-out) creates the outlet with the lead's royalty, marketing and monthly fee terms (starting values 6% / 2% / NPR 15,000 or INR 10,000 are placeholders), 8 tables, delivery areas, the country's stock list at zero and the onboarding checklist. Website orders, bookings and automatic reordering start off. Then add the manager on **Users**.

## Staff training

Short courses staff take on their own phone (Rota tab): a few lessons, then a quiz.

- **Courses** are written on HQ web **Training**: title, who takes it (roles; none = everyone at an outlet), country, required or optional, pass mark, refresh period (a pass expires after that many months), lessons (text and an optional https video link) and multiple-choice questions.
- **Starting courses** (Welcome, Food safety basics every 12 months, Allergens every 24 months, Using the till) are examples to replace with your own standards and local food-safety rules.
- **Taking a course**: lessons one page at a time, then the quiz. A failed try shows which questions were wrong but not the right answers, so a retake still tests; a pass shows everything. Every try is kept.
- **Tracking**: managers see their team's status on the Rota tab; head office sees every outlet's score, expired passes and a person-by-course grid. Passes due again within 30 days show as "due again soon".

## Equipment maintenance

HQ web **Equipment** and the phone's Rota tab.

- **Equipment list** per outlet: kind, make, model, serial number, install date, warranty end, service interval, last service and the service contact. "Add a starter list" fills a new outlet with typical kitchen machines (service intervals are placeholders: use the makers' manuals).
- **Breakdowns**: any cashier, cook or manager taps "Report a problem" on the phone, picks the machine, says what is wrong and whether it is urgent. The machine shows as broken; the phone says if it is still in warranty and who to call.
- **Fixes and services**: the manager or head office marks a problem fixed, or logs a routine service, with what was done, who did it and the cost (paid cash, by bank, or not paid yet). Costs go to 6300 Repairs and maintenance in the outlet's books (credit cash 1000, bank 1010 or 2000 owed).
- **Head office** sees what is broken in every outlet and for how long, services due within 7 days, and this month's repair spend.

## Catering and bulk orders

- **Customers** ask on the website at `/catering` (linked from the order page): outlet, date and time, guests, delivery or collection, and portions of each dish at menu prices. Placeholders: 10 guests or more, at least 2 days ahead. They get a private quote link `/catering/<code>`.
- **The outlet or head office** (HQ web **Catering**, or a manager) prices it: dishes and portions, bulk discount (up to 50%) and delivery fee; tax is worked out as on any bill. Send the customer their link by SMS or WhatsApp; they tap "Accept this price". Changing the price after that asks them to accept again. Orders can also be taken by phone.
- **Deposit**: a 50% deposit (placeholder) confirms the order. Payments by cash, bank, card or the country's wallets are recorded by the manager or head office.
- **Kitchen**: confirmed events in the next 7 days show on the phone's Kitchen tab with the dishes and the total ingredients to prepare (from the recipes). The manager taps "Delivered".
- **Books**: payments go to 2600 "Catering deposits (less balances due)"; on delivery the order becomes food sales (4000) and output tax (2100), cleared against 2600. Catering is not on the till's sales report or tax invoices yet.

## Ready to Cook packaged products

- **Head office** (HQ web **Ready to Cook**) adds packaged products: name, net quantity, ingredients, allergens, veg or non-veg, storage, cooking steps, cook time, and a price per country (Nepal incl. VAT, India MRP). Each product gets a SKU (`RTC-001`) and an in-store EAN-13 barcode (prefix 200).
- **One product, three roles**: it is a menu item in the "Ready to Cook" category (sold at the till, on the website and by table QR in countries where it has a price), a stock item counted in packs, and a central-kitchen product. Set its kitchen recipe and shelf life on **Central kitchen**; batches get use-by dates; outlets order packs and receive kitchen deliveries; every sale takes packs off the outlet's stock.
- **Pack labels**: pick a batch and country and print a sheet of labels with net quantity, ingredients, allergens, storage, batch, packed-on and use-by dates, price/MRP, the India veg mark, barcode and a QR code to the cooking page `/rtc/<sku>`.
- **To confirm before selling**: FSSAI licence number (India) and DFTQC registration (Nepal) are blank lines on the label; the tax rate for packaged food (bills use the restaurant rules today); and a GS1 company prefix if the packs will be sold in other shops (prefix 200 barcodes only work in your own tills).

## Complaints desk

- **Where complaints come from**: the website (`/help`, linked from the order page and every tracking page), staff at the till or from a phone call (phone **Rota** tab, manager and cashiers), and automatically from any 1 or 2 star food or rider rating.
- **Target times** (placeholders, `Complaints:UrgentHours` / `Complaints:NormalHours`): 4 hours for food safety and hygiene, 24 hours for everything else. Late complaints go to the top in red.
- **Working on it**: replies to the customer are texted with a link to their private page `/help/<code>`, where they can write back. Staff notes stay internal. The manager or head office picks who is on it.
- **Putting it right**: the manager or head office writes what was done and picks a remedy: nothing, apology, replacement, refund (recorded here; the money goes back from the till's refund screen), wallet credit or a goodwill gift card. Managers can give up to NPR 2,000 / INR 1,000 (placeholders); head office can give any amount. Wallet credit and gift cards are booked as a cost to 6130 "Complaint goodwill", against what is owed to the customer (2510 / 2500).
- **Was the customer happy?** The customer answers on their page. "No" reopens the complaint with a new target time.
- **Head office** (HQ web **Complaints**): open and late complaints, share fixed on time, share of happy customers, goodwill given, a table per outlet and a count per category.

## Settings (replacing placeholders)

HQ web **Settings** lists every franchise-wide number the app started with a guess for: tips and the default rider rates, wallet and gift card limits, cashback, gift card expiry, complaint target times and the manager's goodwill limit, catering rules, terms for new franchisees, waiting-list guesses, the central kitchen markup, and the delivery apps' commission rates. It also holds head office's legal name, PAN/GSTIN and the packaged-food licence number that's printed on Ready to Cook labels. A value nobody has saved yet is marked as a placeholder. Saving confirms it, and the app uses it straight away. Each outlet's own details (tax number, delivery areas, agreement, rider pay, payroll terms) are listed with what's still missing. Values are stored in the `Settings` table and read through `Domain/Settings.cs`, which falls back to the old configuration keys, then to the starting defaults.
