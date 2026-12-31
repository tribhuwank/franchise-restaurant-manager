# Selling in Nepal: what the rules ask and what the app does

Read this before a restaurant in Nepal uses the app for tax bills. It is a working list from the Electronic Billing Procedure 2082 and public guidance, not legal advice. **Have a Nepali accountant confirm it.**

## Not allowed to claim yet

The app is **not on the Inland Revenue Department's (IRD) list of approved billing software**. Until it is, don't offer it as approved tax billing. A restaurant that the law makes use listed software has to keep using that software for its tax bills. The rest of the app (orders, kitchen, stock, staff, khata, reports) doesn't depend on this.

## The billing program on a server in Nepal

The rules want the billing software, and the bills, on a server in Nepal. So billing is also a program of its own, in [`billing/`](../billing/README.md): it makes, numbers and keeps the tax invoices, credit notes, tax books and purchase books, and sends bills to CBMS. Only that program has to be in Nepal. This app can run anywhere and asks it for bills.

- Set `NEPAL_BILLING_URL`, then each outlet's manager connects in **Tax books**, Billing server in Nepal. Invoices made before that stay here and in this app's books.
- When the billing server can't be reached, orders and payments go on. The cashier is told to make the tax invoice again when it answers. Credit notes that waited are made by themselves.
- Its own point-by-point list, and the papers for the application, are in [billing/docs/IRD.md](../billing/docs/IRD.md).
- It isn't on the IRD's list either, and only the IRD can say whether this app then needs a listing of its own.

The table below is about an outlet that **isn't** connected to it.

## Electronic billing, point by point

| The rule | In the app |
|---|---|
| Issued bills can't be edited or deleted, by users or in the database | Yes. The API has no way to, and the database itself refuses changes to issued invoices, their items and amounts, and credit notes |
| Cancelling leaves the bill and adds the reverse entry | Yes: a reason is required, the number is never used again, and it shows in the Cancelled book. If a credit note already took part of it back, only the rest is cancelled, and a new invoice for the sale is for the rest |
| Reprints say they are copies | Yes: "COPY OF ORIGINAL - n" |
| QR code with seller PAN, bill number, date, buyer PAN, total and VAT | Yes, on the phone app's and the outlet site's printouts |
| Who issued it, and when | Yes, with the Nepali date (miti) |
| Registers of sales, sales returns and cancellations, and an export | Yes: outlet site, **Tax books**, as CSV; "All bills, tax-office columns" has one row per bill |
| Registers of purchases and purchase returns | **No.** They are in the billing program |
| Send bills to the department (CBMS) | Built and **off by default**. Tested against a stand-in only: the department's real service has never been tried |
| Log of who did what | Yes: Admin, Audit log, including failed sign-ins |
| Backups to another device | Yes, if the off-server copy is set up (`deploy/DEPLOY.md`) |
| Server and hosting company in Nepal | **Your choice of server decides this.** A laptop or cloud server outside Nepal doesn't meet it |
| Security test report, and a listing with the IRD | **No.** Needs an outside tester and an application |

Who must connect to CBMS depends on yearly turnover. Different advisers quote different limits (Rs 5 crore for restaurants, Rs 20 crore in general), so ask the accountant for the current one.

### Before switching CBMS on

Two things in `Modules/Selling/Cbms.cs` are our reading of the department's guide. Check them with the department on its test account:

1. `total_sales` is sent including VAT.
2. A cancelled bill is sent as a sales return for the full amount, less any credit notes already sent for it, with the credit note number `<bill number>-R`.

### Nepali dates

`Domain/BikramSambat.cs` knows 1 Baisakh 2080 to the end of 2086 (13 April 2030). Two independent calendars agree on those years and disagree on 2087, so the app refuses to number tax invoices after that instead of guessing. Add later years from the official calendar.

## Other rules already followed

- Menu prices include 13% VAT and no service charge is added.
- Wallet money can only be spent at the restaurant: no cash out and no transfers. Confirm the licence position with Nepal Rastra Bank's rules or a lawyer before promoting it.
- Marketing texts go only to customers who agreed, and each has a stop link.
- Customers can ask what is kept about them, or to have it removed: Admin, **Your data**. Tax invoices keep the buyer's name because the law requires the record.

## Khata (credit)

Outlet site, **Khata**. A manager opens an account with a limit; the till refuses a bill that would go over it. Payments, refunds and write-offs are separate lines that can't be changed afterwards. In Accounts, khata is 1050 (customers owe) and write-offs are 6140 (bad debts). A sale on khata counts as a sale, with its VAT, on the day of the bill.

## The restaurant's own payment QR

Outlet site, **Bills & cash**, Settings: a manager adds a picture of the Fonepay, NepalPay, wallet or bank QR they already have. The cashier checks that the money arrived and types its transaction number. The app refuses a number already used at that outlet, but it **can't see the bank account**, so the check by eye matters. Khalti, eSewa and Fonepay merchant accounts still confirm by themselves.

## Hotels

The hotel module's rules, sources and gaps are in [HOTEL.md](HOTEL.md). In short: trips and treks need a licensed agency, online booking shows the seller and the terms first, room prices include 13% VAT, there is no service charge, the guest register keeps what the authorities ask for, foreign guests are entered in FNMIS by hand, and five-star hotels and luxury resorts aren't supported because their 2% luxury fee isn't calculated.

## Selling to customers online

The E-Commerce Act, the Privacy Act and what the customer website and app show are in [CUSTOMER-RULES.md](CUSTOMER-RULES.md).
