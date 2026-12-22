# Hosting each module as its own service

The server has seven modules: `Platform`, `Selling`, `MenuSupply`, `Finance`, `Workforce`, `Growth` and `Reporting`. There are two ways to run them, from the same code and the same Docker image.

| | One program (default) | Separate services |
|---|---|---|
| Start with | `docker compose up -d --build` | `docker compose -f docker-compose.yml -f docker-compose.services.yml up -d --build` |
| API memory after light use (measured 2026-12-22) | about 250 MB | about 1.2 GB (seven services and a gateway) |
| Typical menu request on one machine | about 4 ms | about 8 ms |
| If one area crashes | the whole API restarts | only that area answers "not available right now" |
| Scale or host one area on its own | no | yes |

Stay on one program for a small server or the laptop. Switch when one area needs its own machine. Switching either way changes no data, and the web and phone apps keep the same address.

## How it works

Settings (environment variables) decide what a running copy does:

| Setting | Meaning |
|---|---|
| `Modules__Host` | Which modules run here: one name, several separated by commas, empty for all seven, or `none` for a gateway that only passes requests on |
| `Modules__Remotes__<Name>` | Where to find a module that doesn't run here, e.g. `Modules__Remotes__Selling=http://selling:8080` |
| `Database__MigrateAndSeedOnStartup` | `true` on `Platform` only. Start it first: it applies database changes for everyone |

- Every endpoint is marked with its module, so a service that receives a request for another module passes it to the right address, live kitchen connections included (`Modules/ModuleHosting.cs`). There is no separate list of routes to maintain.
- The service that runs a module checks sign-in, rate limits and the audit log. All services need the same `Jwt__Key`.
- Background jobs (payments, dispatch, bookings, reordering, accounting, campaigns) run only with their module, so nothing runs twice. **Run one copy of each module**: two copies of `Selling` would run its jobs twice and split the live kitchen connections.
- A change on the Settings or Theme page reaches the other services within 10 seconds.
- `GET /health` lists the modules that copy runs.

## On cloud servers

Any host that runs Docker containers works. For each module, start the `backend` image with the settings above plus the ones under `api` in `deploy/docker-compose.yml`, and point every service at the same PostgreSQL.

- Only the gateway should be reachable from the internet. Keep the module services on a private network: they trust the customer address the gateway sends them, which the sign-in and ordering limits depend on.
- Each service opens up to 100 database connections unless `Maximum Pool Size` is in its connection string. The compose file uses 10 each, which fits PostgreSQL's usual limit of 100.
- `Platform` (logo), `MenuSupply` (AR models) and `Workforce` (checklist photos) keep files in `/data/uploads`. Give each a disk that survives restarts, and include it in backups. In the compose file they share one.

## What still ties the modules together

They run apart, but they share **one database**, and a module still contains the others' code. If the database is down, everything is down. `ModuleMap.Doors` lists every table a module reads or writes in another module's schema:

| Module | Other modules' tables it uses |
|---|---|
| Workforce | 3 |
| Platform | 4 |
| MenuSupply | 6 |
| Selling | 9 |
| Growth | 11 |
| Finance | 21 |
| Reporting | reads everything, by design |

Selling is also joined to Finance and Growth inside a single save: a bill can spend a gift card, a wallet balance and loyalty points at once, and either all of it happens or none. Giving those modules separate databases would need a design for undoing half-finished bills. Do that only if one database becomes the bottleneck. Workforce is the easiest to give its own database first.

## Next stages

1. **Modules as services**: this document.
2. **Other restaurants (SaaS)**: proposed as one database per restaurant, chosen by web address, with the same program serving all of them. That keeps one restaurant's data out of another's by construction, and lets each be backed up, moved or deleted alone. The alternative, a restaurant column on every table, risks a leak from any query that forgets it. What it touches: the database connection per request, the restaurant in the sign-in token, background jobs looping over restaurants, the settings cache, live kitchen groups, upload folders, payment webhooks, and the brand name that is fixed in `Domain/Brand.cs`. Until then, a second restaurant can already have its own complete copy of the compose stack.
3. **AI as a service**: proposed as an eighth module, `Assistant`, that other modules call and that can be hosted on its own machine. It would take over the guest helper's optional Ollama call (`Selling/Crm.cs`) and stay on free, open models. Local models need far more memory than the rest of the app, so this is the module most likely to need its own server.
