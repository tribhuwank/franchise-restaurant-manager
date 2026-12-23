# How Nepali Grains is split

One idea runs through the whole system: the business has seven areas, and each area is kept apart in the web, the server and the database, so a change in one area can't quietly break another.

| Area | Web app (`web/apps`) | Server module (`backend/src/Franchise.Api/Modules`) | Database schema |
|---|---|---|---|
| Dashboard | `home` | `Reporting` (reads everything, owns no tables) | none |
| Sell | `sell` | `Selling`: orders, payments, refunds, invoices, tables, bookings, delivery, riders, customer website, catering | `selling` |
| Menu & supply | `menu` | `MenuSupply`: menu, AR menu, recipes and costs, stock, suppliers, waste, central kitchen, Ready to Cook | `menu` |
| Money | `money` | `Finance`: accounts and journals, royalties, wallets, gift cards | `finance` |
| People | `people` | `Workforce`: staff, rota, clock-in, payroll, training, operations checklists, equipment | `workforce` |
| Growth | `growth` | `Growth`: offers and loyalty, campaigns, complaints, franchise sales | `growth` |
| Admin | `admin` | `Platform`: sign-in, outlets, settings, audit log, alerts | `platform` |
| Customer website | `shop` | uses `Selling` and `MenuSupply` | |

## Web: separate apps

Each area is its own Next.js app, built into plain files and served by a small Caddy gateway (about 12 MB of memory for all seven). The customer website is the only web app with a Node server. Shared look, sign-in, navigation and the API client are in `web/packages/ui`. Details: [web/README.md](../web/README.md).

## Server: nine modules, one program or nine services

By default the API is one .NET program (one process, one database), which keeps it light enough for the laptop server. The same code can also run each module as its own service behind a gateway: see [HOSTING-MODULES.md](HOSTING-MODULES.md). Inside it:

- Each module has a folder and namespace (`Franchise.Api.Modules.Selling`, ...) and a `<Name>Module.cs` that adds its services, background jobs and endpoints.
- Each module's tables live in its own PostgreSQL schema (`selling."Orders"`, `menu."MenuItems"`, ...). `Modules/ModuleMap.cs` says who owns which table.
- `ModuleMap.Doors` lists the other modules' tables each module still reads or writes directly. `ModuleRulesTests` fails when code reaches into a table that isn't listed, and when a listed door is no longer used, so the list can only shrink. The next step for any door is to replace it with a call to the owning module.

One server can also run several separate restaurants, each with its own database: see [RESTAURANTS.md](RESTAURANTS.md).

Two modules have no area of their own. `Hotel` (schema `hotel`) runs rooms, bookings, the guest register and guest bills for outlets that switch it on; its pages are in the hotel site (`/hotel-desk`) and the phone app: see [HOTEL.md](HOTEL.md). `Assistant` answers questions from the reports, and can use a free AI model once one is set: see [ASSISTANT.md](ASSISTANT.md).

Separate services still share one database. Moving a module's schema to its own database means closing its doors first.
