# Selling one outlet with only the parts it needs

Every restaurant has the **outlet core**. The rest is seven parts that can be switched on or off for each restaurant. A part that is off is refused by the server and left out of the office, the outlet pages, the staff app and the customer website and app.

**Outlet core:** orders, tables, table QR codes, bookings, kitchen, menu, till, day close, refunds, bills and tax books, the customer list, khata, delivery-app orders typed in by hand, daily checklists, sales reports, staff list and sign-ins, notices, the assistant.

| Part | Name in the setting | What it adds |
|---|---|---|
| Stock and recipes | `Stock` | Stock counts, waste, recipe costs, profit for each dish, buying from suppliers |
| Online orders and delivery | `Online` | Orders from the website and the customer app, own riders, catering |
| Staff | `Staff` | Rota, clocking in, payroll, training, food safety, equipment |
| Accounts | `Accounts` | Expenses, journals, profit and loss, balance sheet |
| Regular customers | `Regulars` | Offers, points, wallet, gift cards, complaints, ratings, campaigns |
| Hotel | `Hotel` | Rooms, stays and the guest register ([HOTEL.md](HOTEL.md)) |
| Franchise | `Franchise` | Central kitchen, Ready to Cook, royalties, selling franchises |

## Switching

The value is `all` (the default), `none`, or names with commas between them and no spaces.

- **The first restaurant on a server** (or the only one): set `PARTS=Stock,Online` in `deploy/.env` and run `docker compose up -d`.
- **Another restaurant on the same server** ([RESTAURANTS.md](RESTAURANTS.md)): `docker compose exec api dotnet Franchise.Api.dll restaurant-parts momo-house Stock,Online`. It shows within 10 seconds. `restaurants` lists what each one has.

A name that is misspelled is an error. The server doesn't start with one in `PARTS`.

## Good to know

- **Nothing is deleted.** Switching a part back on shows its old records.
- **Stock and journals are still kept in the background** from sales, so a restaurant that buys Stock or Accounts later has them from its first day. Stock was never counted, though: count it on the day the part is switched on.
- **Before switching off Regulars**, settle the wallets and gift cards customers have already paid for. They can't be used while it is off. The link to stop messages keeps working.
- **Before switching off Online**, finish open deliveries.
- **The central kitchen needs Stock too.** It uses the ingredient list of Stock and recipes, so a restaurant with Franchise but not Stock doesn't see it.
- **Complaints without Regulars:** the website shows whom to call and write to instead of the form. Fill in those contacts under Settings, because the law asks for them.
- A restaurant without head office uses the same office pages, with one outlet.
- The switch is about what a customer bought. It isn't a licence check: someone who runs their own server can change it.
