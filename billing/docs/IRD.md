# The billing rules, and how far this program is

Written from the Electronic Billing Procedure 2082 and public guidance, read in December 2026 partly through machine reading of the Nepali text. It is a working paper for the application, not legal advice. **Have a Nepali accountant or tax lawyer check it against the original, section by section.**

## Two separate permissions

1. **The software is listed.** The company that makes it applies to the IRD, with a security test report from an outside tester.
2. **The business gets permission to use it.** Each restaurant or shop applies to its own tax office.

Neither has been asked for yet. Don't tell a customer that the program is approved.

## Point by point

| The rule | In this program | State |
|---|---|---|
| The server is in Nepal, with a company registered in Nepal (s. 7) | The program is separate, so only it has to be there | **Depends on the server you rent** |
| Each customer's data is separate | One database for each company | Yes |
| Users, with different rights (s. 6.1) | Admin, accountant, cashier, and a look-only sign-in for a tax officer | Yes |
| Passwords are encrypted | Stored as hashes that can't be turned back. 10 wrong tries lock the account for 15 minutes | Yes |
| Several branches | Each has its own code and numbers | Yes |
| User manual in Nepali or English | The Help page, in English | Yes |
| Bill numbers run without gaps and start again each fiscal year (s. 6.2) | `KTM/2083-84/000001`. Two tills can't get the same number | Yes |
| The order slip's number on hotel and restaurant bills | "Order slip no." on the bill | Yes |
| Abbreviated bill only up to Rs 10,000 | From Rs 10,000 a full tax invoice with the buyer's details is required | Yes |
| QR with seller PAN, bill number, date, buyer PAN, total and VAT | On every bill | Yes |
| QR leads to the department's check page once connected to CBMS | Ready: set `CBMS_VERIFY_URL` | **Waits for the IRD to publish the address** |
| Reprints say "Copy of Original", with the count | Counted in the database, for every program that prints | Yes |
| Who issued it, and when | On the bill, with the Nepali date | Yes |
| Nothing is edited or deleted | See below | Yes |
| Cancelling leaves the bill and adds the reverse | A reason is required, and the number is never used again | Yes |
| Sales return | Credit notes, numbered separately for each branch | Yes |
| Sales, purchase, sales return and purchase return reports (s. 6.3) | Tax books, on screen and as Excel, CSV and XML. PDF through the browser's print window | Yes |
| The standard view of bills (Annex 5) | "All bills, tax department columns" | Built from public guides. **Check the column names against Annex 5** |
| A log of who did what, which can be searched and filtered | The Log page, by person, program, action and date, with Excel | Yes |
| Backup to another device | Nightly, locked, and every change within about 5 minutes | Yes, **when you give it a second disk** |
| Bills sent to CBMS in real time (s. 6.4) | Sent when made, and tried again until accepted | **Tested against a stand-in only** |
| Data handed over when a customer leaves | Settings, A copy of everything | Yes |
| Security test by an outside tester | | **Not done** |

## Not supported

- Sales without VAT, exports and any rate other than 13%. A business that has them can't use this program yet.
- Dates after 13 April 2030 (the end of 2086). Independent calendars disagree on the next year, so the program stops instead of guessing. Add the years from the official calendar.
- Two-step sign-in. The outside tester may ask for it.
- Bills and pages in Nepali.

## Two things to settle on the department's test account

1. `total_sales` is sent with VAT included.
2. A cancelled bill is sent as a return for the full amount, less any credit notes already sent, with the number `<bill number>-R`.

## The question that decides how much needs approval

Ask the IRD in writing:

> Our billing software runs on a server in Nepal and issues, numbers and stores every tax invoice. A separate restaurant app sends it the sales through an API and shows or prints the bill it returns. Does only the billing software need to be listed, or does the restaurant app need its own listing or security test?

The program was separated so that only this small part needs a server in Nepal and a security test. **That the IRD accepts the split is our expectation, not something it has confirmed.**

## For the application

### How it is built

```
Restaurant app, till or website          Server in Nepal
(hosted anywhere)                 ┌──────────────────────────────────┐
        │  HTTPS, with a key      │ Caddy ── billing program ── PostgreSQL
        └────────────────────────▶│              │            one database
Staff and tax officer, browser ──▶│              │            per company
                                  │              │                 │
                                  └──────────────┼─────────────────┼─┘
                                                 ▼                 ▼
                                           IRD's CBMS      second disk: locked
                                                           backups and change log
```

.NET 10, PostgreSQL 16, Caddy for HTTPS, all in Docker. Only ports 80 and 443 are open. The database can't be reached from outside.

### Why a bill can't be changed

- No page or request edits a bill. There are only: make, cancel with a reason, give money back, print again.
- The database refuses it too. Triggers stop changes and deletion of bills, their lines, credit notes, purchases and the log, whoever asks. On a bill only the cancellation can be added, and the printing count can only go up.
- Bills are numbered one at a time for each branch, inside the same save, so a failed save leaves no gap.
- Every change that is asked for goes in the log with the person or program, the time and the network address. Refused ones do too.

Someone with the server's own administrator password could still switch the triggers off. That is why few people should have it, and why the locked backups are kept on another device.

### Security

Session cookies the page's scripts can't read, 12 hours long; keys and sessions stored only as hashes; limits on sign-in tries; pages that load nothing from other sites; the CBMS password encrypted with `BILLING_SECRET_KEY`, which isn't in the database or the backups; known holes in the packages checked on every change.

### Papers to attach

| Paper | Where it comes from |
|---|---|
| Application forms (Annexes 1 and 2) | Company, signed |
| Company registration, PAN or VAT certificate, tax clearance | Company |
| Outside security test report | A tester the IRD accepts. Scope: this program and its server |
| Server location, and the hosting company's registration (Annex 3) | Letter from the hosting company |
| Agreement with the cloud provider (Annex 7) | Hosting company and your company |
| User manual | Print the Help page |
| Backup and recovery plan | "Backups" in the [README](../README.md) |
| Sample bills: tax invoice, abbreviated bill, credit note, a copy, a cancelled bill | Make them in a test company |
| How it is built, and how changes are prevented | This page |
