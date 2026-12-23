# Hotels

For a hotel, lodge or guest house in Nepal, with a restaurant or without one. It is off until a manager switches it on for an outlet: sign in at `/hotel-desk`, then **Rooms & prices**.

## The hotel's own site

The hotel has its own address, `/hotel-desk`, with its own sign-in page, dashboard and menu, apart from the restaurant's outlet site at `/outlet`.

- **Today** is where everyone lands: website requests waiting for an answer, guests staying, arriving and leaving, money to collect, and the day's trips, events and services. A manager also sees how full the hotel has been and what it earned.
- The other pages are **Front desk** (rooms, calendar, bookings), **Trips, events & services**, **Guest register** and, for a manager, **Rooms & prices**.
- The front desk, the manager and cashiers can sign in. Cooks, riders and table managers can't.
- A manager or cashier moves between the two sites from the menu without signing in again.
- Guests book at `/hotel` on the customer website, not here.

## Who does what

| | Phone app | Hotel site |
|---|---|---|
| Front desk | Book rooms, trips, halls and services, answer website requests, register guests, check in and out, take payments, add extras, move rooms, mark rooms clean, see their own rota and clock in | the same (not the rota), and the guest register |
| Cashier | the same, plus the restaurant's till | the same as the front desk |
| Manager | the same | the same, plus room types and prices, the list of services, online booking, discounts, giving money back, cancelling a paid booking, refunds after check-out, full document numbers, the register download and the hotel report |

The front desk is a sign-in of its own. A manager adds it on the **Staff** page or in the phone app, or head office on **Users**. The server refuses it everything outside the hotel: orders, the till, the menu, stock, staff records, reports and the accounts. It can print the tax invoice of a guest's bill, not of a restaurant sale. Putting a bill on khata needs a manager or a cashier.

## A hotel without a restaurant

Switch on **Hotel only, no restaurant** under Rooms & prices. The hotel site then also lists bills and cash, khata, maintenance, staff and the books, and signing in at `/outlet` opens the hotel site. The phone app shows the same pages. Taking orders, tables, deliveries, the kitchen, the menu, stock, the daily routine, the assistant and customer pages are hidden.

- Finish open orders, tables and table bookings first; the app says so if any are left.
- Online orders, table QR orders and table bookings stop, because nobody would see them. Switching "Hotel only" off brings back the ones that were on.
- Nothing is deleted, and head office still sees everything. It hides pages; it is not a lock. What each person may do is decided by their role.

## From booking to bill

1. **Book** a room type for some nights. The app refuses more bookings than there are rooms. A payment in advance is recorded on the stay.
2. **Register** every guest with an identity document, then **check in** to a clean, empty room.
3. **Food**: at the till, on a table's bill or in the phone app, choose the hotel room as the way to pay. The order goes to the kitchen as usual and lands on the room's bill. Meals already in the room price are shown to the cashier, and are not priced or limited by the app.
4. **Check out**: the guest pays what is left and gets one bill, and one tax invoice, for the room, extras and food. Leaving early charges the nights slept, at least one.
5. The room becomes "to clean" until somebody marks it clean.

## Trips, events and other services

Outlet site: **Trips, events & services**. Phone app: Hotel, **Services**.

1. A manager adds what the hotel offers: a trip, a trek, a hall, an airport car, a massage or anything else. Each has a price (for a person, a booking or an hour, VAT included), a length, and if needed fixed start times, the most people at once, or "one booking at a time" for a hall.
2. The desk books it for a guest. The app refuses more people than there are places, and two events in one hall.
3. It goes on a bill: the guest's room, another open bill, or **a bill of its own** for somebody who isn't staying, such as a wedding party. A bill of its own takes advances, discounts, khata, a tax invoice and refunds like a room's bill, and holds no room.
4. Changing the time or the number of people changes the bill. Cancelling takes the line off. Once the service has begun, or money was paid on a bill without a room, only a manager can take it off. For a guest who didn't come, the price can stay on the bill.

A service run by a **partner agency** is only noted in the diary: the guest pays the agency, so it never goes on the hotel's bill or into its accounts. Food for an event is still a catering order or a restaurant bill.

## Booking on the website

Off until a manager switches it on (**Trips, events & services**, Website). Guests open `/hotel` on the customer website, see rooms with prices and whether one is free, and the services marked for the website, in English, Nepali or Hindi.

- What they send is a **request**. It holds nothing and charges nothing. The front desk confirms or declines it, and the app checks again that there is place.
- A confirmed room request becomes an ordinary room booking. A confirmed service goes on the bill the desk picks.
- The guest gets a private page with the answer. They can cancel there until the hotel has answered. A text goes out too if the outlet's SMS phone is set up.
- One phone number can have five requests waiting at one hotel.

## In the accounts

- Food on a room is an ordinary restaurant sale on the day it is served, owed by the hotel guest (ledger 1060). It shows as "Hotel rooms" in the day's payments, not as cash.
- Rooms, services and extras are 4200, and are booked when the bill is closed. It is not counted as a restaurant sale.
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
| A travel agency licence to sell tours, and a trekking agency licence to sell treks (Tourism Act 2035, sections 2 and 3; up to NPR 20,000 fine and closure under section 9). We found no exception for hotels | Yes: a trip or trek can't be saved without a licence number, the hotel's own or that of the partner agency that runs it. The app doesn't check that the number is real |
| Foreign trekkers go with a licensed guide, through a registered agency, with the permits for the area | The app reminds the desk and the guest. The agency arranges it |
| Online sellers show their name, address, contact, PAN, full price and cancellation terms (E-Commerce Act 2081) | Yes: online booking can't be switched on without them, and guests must accept the terms |
| Online sellers register on the Commerce Department's portal, and answer complaints in time | **By you.** The app shows the phone number for complaints |
| Approved billing software | **No**: see [NEPAL.md](NEPAL.md) |

To confirm with the accountant:

1. When VAT is due on money paid in advance. The app counts it at check-out.
2. A bill of NPR 10,000 or more for a guest without a PAN. The app issues a full tax invoice with their name and address.
3. How long the register has to be kept.
4. VAT on trips and cars. The app puts 13% VAT in every price; carrying passengers may be exempt.
5. Whether arranging a trip through a partner agency, for a commission, needs a licence of your own.

Sources for trips and online selling: [Tourism Act 2035](https://nitipartners.com/tourism-act-2035-1978/) ([FAO copy](https://faolex.fao.org/docs/pdf/nep100322.pdf)), [E-Commerce Act 2081](https://pioneerlaw.com/resource/e-commerce-act-2025/) (a law firm's summary), [trekking rules](https://ntb.gov.np/plan-your-trip/before-you-come/tims-card).

## Guests' details

Requests and service bookings keep a name, phone, email and note. They are part of what head office exports or clears when a customer asks (Admin, Your data).

Passport and citizenship numbers are sensitive. The desk sees only the last three characters. A manager can show a whole number or download the register, and both are written to the audit log. A manager can remove a guest's details after they leave, and only once a foreign guest is marked done in FNMIS. The app stores no pictures of documents.

## Not included

Connections to booking sites (type those bookings in and choose the source), paying online for a room or service, seasonal prices, India, and door locks.

## In the code

Module `Hotel` in `backend/src/Franchise.Api/Modules/Hotel`: `Rooms.cs`, `Stays.cs` (bookings and bills), `GuestRegister.cs`, `HotelServices.cs` (what is offered), `HotelBookings.cs` (services booked, and requests) and `HotelShop.cs` (the public website). A bill without a room is a `Stay` with `Visit` set. Tables are in the `hotel` schema.
