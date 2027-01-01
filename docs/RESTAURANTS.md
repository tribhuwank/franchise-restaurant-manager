# Several restaurants on one server

One server can run the app for several separate restaurant businesses. Each gets its own web address, name, logo, staff, menu, customers and payment accounts. It's off by default: without the setting below there is one restaurant and nothing changes.

## How they're kept apart

| What | How |
|---|---|
| Data | Each restaurant has its own PostgreSQL database (`franchise_momo_house`). There's no shared table to filter, so a forgotten filter can't show one restaurant's orders to another. |
| Which restaurant | The web address of the request, or the restaurant code the phone app sends (`X-Restaurant`). An unknown address or code gets "not found", never the first restaurant's data. |
| Sign-in | A sign-in is stamped with its restaurant and refused at every other one, even for the same username. |
| Live kitchen | Kitchen screens join a channel named after their restaurant and outlet. |
| Background jobs | Reminders, reorders, campaigns and payment checks run once for each restaurant. A failure in one doesn't stop the rest. |
| Payments | Each has its own keys. A restaurant without keys can't take online payments; it never uses the first restaurant's account. |
| Files | Uploads are in a folder for each restaurant. |

The first business keeps the database it has (`franchise`) and has the code `main`. The list of restaurants is in that database, in `hosting."Restaurants"`.

## Turning it on

You need a server with a public address and ports 80 and 443 open ([DEPLOY.md](../deploy/DEPLOY.md)). A Tailscale Funnel address isn't enough for more than one restaurant, because it gives one name per computer.

1. In `deploy/.env`:

   ```
   RESTAURANTS_ENABLED=true
   COMPOSE_FILE=docker-compose.yml:docker-compose.restaurants.yml
   ```

   This needs Docker Compose 2.24.4 or newer (`docker compose version`). It also works together with `docker-compose.services.yml`: put the restaurants file last.
2. `docker compose up -d --build`

`SHOP_DOMAIN` stays the first restaurant's address. `API_DOMAIN` is used by every restaurant's phone app.

## Adding a restaurant

1. Point its web address at the server. It can be the restaurant's own domain or a free name, such as `momohouse.duckdns.org`.
2. Create it. You're asked for the owner's password:

   ```
   docker compose exec api dotnet Franchise.Api.dll create-restaurant momo-house \
     --name "Momo House" --site https://momohouse.duckdns.org --country NP \
     --outlet Patan --city Lalitpur --owner sita --owner-name "Sita Rai"
   ```

   Add `--parts Stock,Online` when they bought only some of the parts ([PACKAGES.md](PACKAGES.md)). Without it they get everything.

3. Open the address and sign in as the owner. The HTTPS certificate is made on the first visit, which takes a few seconds.
4. Set the colours and logo on the Theme page, add the menu, and turn on online ordering on the Outlets page when ready.

It starts with one outlet and an empty menu. More outlets are added as in the first business, through Franchise sales. If the command stops halfway, run it again: it carries on.

Staff install the same phone app. On the sign-in page they tap "Working at another restaurant?" and type the code (`momo-house`) once.

## Payment keys

Put them in `deploy/restaurants.env` (not committed to git), then run `docker compose up -d`. The names match the first restaurant's, with the code in them:

```
Restaurants__Payments__momo-house__Khalti__SecretKey=...
Restaurants__Payments__momo-house__Esewa__ProductCode=...
Restaurants__Payments__momo-house__Esewa__SecretKey=...
```

Razorpay sends payment news to a web address you give it. Use the restaurant's own: `https://<its address>/webhooks/razorpay`.

## Everyday commands

```
docker compose exec api dotnet Franchise.Api.dll restaurants
docker compose exec api dotnet Franchise.Api.dll pause-restaurant momo-house
docker compose exec api dotnet Franchise.Api.dll resume-restaurant momo-house
```

A paused restaurant's website, sign-in and background jobs stop. Its data stays.

## Backups

The nightly backup writes one file per restaurant (`franchise-2026-12-22.dump`, `franchise_momo_house-2026-12-22.dump`), and one for all uploads. `restore.sh` reads the restaurant from the file name and replaces only that one. The uploads file holds every restaurant's files, so leave it out when restoring one.

## Size

Each restaurant uses up to 10 database connections. PostgreSQL allows 100 by default, so raise `max_connections` before going past about 8 restaurants, or sooner if the modules run as [separate services](HOSTING-MODULES.md), since each service has its own connections.
