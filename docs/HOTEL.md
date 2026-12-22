# Hotels

For a hotel, lodge or guest house in Nepal, with a restaurant or without one. It is off until a manager switches it on for an outlet: outlet site, **Rooms & prices**.

## Who does what

| | Phone app | Outlet site |
|---|---|---|
| Front desk | Book, register guests, check in and out, take payments, add extras, move rooms, mark rooms clean, see their own rota and clock in | the same (not the rota), and the guest register |
| Cashier | the same, plus the restaurant's till | no sign-in |
| Manager | the same | the same, plus room types and prices, discounts, giving money back, cancelling a paid booking, refunds after check-out, full document numbers, the register download and the hotel report |

The front desk is a sign-in of its own. A manager adds it on the **Staff** page or in the phone app, or head office on **Users**. The server refuses it everything outside the hotel: orders, the till, the menu, stock, staff records, reports and the accounts. It can print the tax invoice of a guest's bill, not of a restaurant sale. Putting a bill on khata needs a manager or a cashier.

## A hotel without a restaurant

Switch on **Hotel only, no restaurant** under Rooms & prices. The outlet site and the phone app then show the hotel pages, bills and cash, khata, maintenance, staff and the books. Taking orders, tables, deliveries, the kitchen, the menu, stock, the daily routine, the assistant and customer pages are hidden.

- Finish open orders, tables and table bookings first; the app says so if any are left.
- Online orders, table QR orders and table bookings stop, because nobody would see them. Switch them on again yourself if the restaurant opens.
- Nothing is deleted, and head office still sees everything. It hides pages; it is not a lock. What each person may do is decided by their role.

## From booking to bill

1. **Book** a room type for some nights. The app refuses more bookings than there are rooms. A payment in advance is recorded on the stay.
2. **Register** every guest with an identity document, then **check in** to a clean, empty room.
3. **Food**: at the till, on a table's bill or in the phone app, choose the hotel room as the way to pay. The order goes to the kitchen as usual and lands on the room's bill. Meals already in the room price are shown to the cashier, and are not priced or limited by the app.
4. **Check out**: the guest pays what is left and gets one bill, and one tax invoice, for the room, extras and food. Leaving early charges the nights slept, at least one.
5. The room becomes "to clean" until somebody marks it clean.

## In the accounts

- Food on a room is an ordinary restaurant sale on the day it is served, owed by the hotel guest (ledger 1060). It shows as "Hotel rooms" in the day's payments, not as cash.
- Room income is 4200, and is booked at check-out. It is not counted as a restaurant sale.
- Lines on a stay can't be edited or deleted, in the app or in the database. A mistake is undone with a second line.

## What the rules ask

Collected in December 2026 from published guides and news, not legal advice. **Have a Nepali accountant and a lawyer confirm it.**

| The rule | In the app |
|---|---|
| 13% VAT on rooms | Yes, inside the room price, like menu prices |
| No service charge | None is added |
| 2% luxury fee on five-star hotels and luxury resorts (older sources also say four-star) | **Not calculated, so the app isn't for them yet** |
| A record of each guest: identity document, contact, permanent and temporary address, times in and out | Yes, required before check-in |
| A guardian for guests under 18, and a phone call when no adult stays with them | Yes: the app asks for it. If the guardian can't be reached, tell the police |
| Visitors to a room: identity and times | Yes |
| Consent form for adults sharing a room (notice of 26 Mangsir 2083) | Yes, on by default. The notice is disputed, so a manager can switch it off on the advice of the local authority or a lawyer |
| Foreign guests entered in FNMIS, the Department of Immigration's system | **By hand.** We found no public connection to it. The app lists who is waiting and keeps the mark when it is done. Sources differ on when each kind of hotel must start (January or March 2026) |
| Approved billing software | **No**: see [NEPAL.md](NEPAL.md) |

To confirm with the accountant:

1. When VAT is due on money paid in advance. The app counts it at check-out.
2. A bill of NPR 10,000 or more for a guest without a PAN. The app issues a full tax invoice with their name and address.
3. How long the register has to be kept.

## Guests' details

Passport and citizenship numbers are sensitive. The desk sees only the last three characters. A manager can show a whole number or download the register, and both are written to the audit log. A manager can remove a guest's details after they leave, and only once a foreign guest is marked done in FNMIS. The app stores no pictures of documents.

## Not included

Connections to booking sites (type those bookings in and choose the source), rooms on the public website, seasonal prices, India, and door locks.

## In the code

Module `Hotel` in `backend/src/Franchise.Api/Modules/Hotel`: `Rooms.cs`, `Stays.cs` (bookings and bills) and `GuestRegister.cs`. Tables are in the `hotel` schema.
