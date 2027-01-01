# Testing the whole app, and what is ready for production

## What is checked on every change

GitHub runs all of this for every pull request and again on `main` (`.github/workflows/ci.yml`). Nothing is merged while one is red.

| Check | What it does | Run it yourself |
| --- | --- | --- |
| **api** | About 330 server tests: money, tax, stock, rights, one outlet never seeing another's data. Also sends nonsense to every address of the server as the owner, a manager and a stranger: it must refuse it and never crash. | `dotnet test backend/Franchise.slnx` |
| **money** | The VAT, bill and refund rules proved for every amount: [MONEY-CHECKS.md](MONEY-CHECKS.md) | `backend/proofs/check.sh` |
| **web**, **mobile**, **customer-app** | Types, code rules and unit tests; the apps build | `npm test` in each folder |
| **qa**, pages | A real browser opens **every page as every job that may see it**, on a phone and on a computer, and the customer website also in Nepali and Hindi. A page fails when it shows an error, a request fails, it is wider than the phone, or it breaks the accessibility rules (contrast, labels, names for screen readers). New pages are picked up by themselves. | `cd qa && npm test` |
| **qa**, stories | Eleven full stories with several people at once: delivery from order to cash, eSewa pickup, cancelling, a table, the counter and a refund, the table's QR code, a table booking, a complaint, a customer account, a hotel stay, signing in | the same |
| **qa**, modules | The same pages again as a client who bought only the outlet core, and the core with each part alone. A full day with only the core. The tax billing program: every page, a bill, a credit note, a cancelled bill, a purchase, the tax books, a tax officer who can only look, and an outlet connected to it. **A new part is tested by itself from the day it is added** to `part-pages.ts`; a new program sold by itself needs its stories in `qa/tests/modules.spec.mjs` before it is merged | the same |
| **qa**, speed | Adds a year of sales (100,000 orders), opens every address the apps read from (2 seconds at most), then lets 40 people order and cook at once (95 of 100 answers within a second) | `cd qa && npm run load`, with `npm run serve` running |
| **stack** | The real server in Docker: installs the version before, sells something, updates, checks nothing was lost, puts a backup back, stops a part to see that it is noticed, and installs a broken version to see that it is taken back | `qa/stack.sh` |
| **packages** | Known security holes in the packages the app uses | `npm audit`, `dotnet list package --vulnerable` |

The browser tests need PostgreSQL on this computer and a build first: `dotnet build backend/Franchise.slnx`, `dotnet build billing/NepalBilling.slnx`, `npm --prefix web ci && npm --prefix web run build`, `cd qa && npm ci && npx playwright install chromium`. They wipe and use a database called `franchise_qa` and refuse any other.

**Never point these tests at the live app.** They place orders and make up sales. For the live server use `deploy/scripts/check.sh`, which only looks.

## After every live update

`deploy/scripts/update.sh` runs `check.sh` by itself and puts the previous version back when something doesn't answer. The server then looks at itself every 10 minutes: app, both websites, age of the last backup, room on the disk. How to get a message on your phone: [DEPLOY.md, section 6](../deploy/DEPLOY.md).

## Ready for production?

**Ready, and checked by the tests above:** ordering, payments by cash and eSewa (test account), kitchen, tables, delivery, refunds, bookings, complaints, customer accounts, the hotel desk, stock, books and reports, updating, backup and restore.

**Not ready until somebody does this.** No test can do it:

| What | Why it matters |
| --- | --- |
| Move off the laptop, or keep it switched on, awake and online | When it sleeps, the website, the kitchen screens and the backups all stop |
| A copy of the backups somewhere else, locked with a passphrase (DEPLOY.md, section 5) | They are only on the same computer now: a broken disk or a theft loses everything |
| Encrypt the computer's disk | Customers' phone numbers and addresses are stored readable. Reports about Nepal's E-Commerce Directive say they must be protected |
| Merchant accounts for eSewa, Khalti, Fonepay and Razorpay | Only eSewa's test account has been tried. No real payment has gone through |
| IRD: the app is **not on the approved billing software list** ([NEPAL.md](NEPAL.md)) | Needed before an outlet that must use approved software bills with it |
| Company details, food licences and allergens in the app ([CUSTOMER-RULES.md](CUSTOMER-RULES.md)) | The law wants customers to see them. The app shows nothing until they are filled in |
| A lawyer for the terms, privacy page and refund rules; a native speaker for the Nepali and Hindi texts | Both are drafts |
| A security test by somebody outside | The checks here were written by the people who wrote the app |

**Tested less than the rest:**

- The two phone apps have unit tests, but nothing presses their buttons automatically. Before sharing a new file, go through a full order on a real phone.
- Real devices: receipt printers, temperature sensors, SMS phones, camera, push messages.
- Khalti, Fonepay and Razorpay are tested against stand-ins, not the real services.
- White text on the orange buttons has a contrast of 3 to 1. The accessibility guideline asks 4.5 for small text. The brand colour was chosen knowingly, and head office can pick a darker one on the Theme page.
- Two or more parts together, short of all of them, are not tried one by one.
- One server: if it fails, everything is down until a backup is put back on another one.
