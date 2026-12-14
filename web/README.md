# Nepali Grains web apps

The web side is split into separate apps, one per area of the business, so each can change and ship without touching the others.

| App | Addresses | What |
|---|---|---|
| `apps/home` | `/`, `/insights`, `/franchise` | Dashboard: today's data, owner dashboard, franchise operations |
| `apps/sell` | `/sales`, `/orders`, `/tables`, `/delivery`, `/live`, `/areas`, `/table-qr`, `/catering-orders` | Selling: sales, orders, tables, delivery |
| `apps/menu` | `/menu`, `/ar-menu`, `/costing`, `/central-kitchen`, `/ready-to-cook`, `/suppliers`, `/waste` | Menu and supply |
| `apps/money` | `/accounts`, `/royalties`, `/wallets`, `/gift-cards` | Money |
| `apps/people` | `/payroll`, `/training`, `/operations`, `/equipment` | People and outlet operations |
| `apps/growth` | `/offers`, `/campaigns`, `/ratings`, `/complaints`, `/franchise-sales` | Growth |
| `apps/admin` | `/outlets`, `/users`, `/settings`, `/audit` | Admin |
| `apps/outlet` | `/outlet`, `/outlet/kitchen`, `/outlet/staff`, `/outlet/payroll`, `/outlet/accounts` | The outlet managers' own site: its own sign-in (managers only), brown outlet layout and saved session, apart from head office |
| `apps/shop` | everything else (`/order`, `/track`, `/book`, ...) | Customer website |
| `packages/ui` | | Shared: theme (`globals.css`), sign-in (`gate`), top pills and sidebar (`shell`), `areas.ts` (which page lives where), API client |

`packages/ui/src/areas.ts` is the single list of areas and pages. The navigation, the dev server, and the gateway's routing are all made from it, and a test checks that every app's pages match it.

## How it runs

- The head office apps are built into plain files (`next build` with static export into `apps/<area>/out`). Each app's files sit under `/_z/<area>/` so builds never clash.
- `web/Dockerfile` builds them and serves them with Caddy on port 3000 (the "gateway"). Anything that isn't a head office page goes to the shop.
- `web/Dockerfile.shop` builds the customer website, the only app with a Node server.
- Links between areas are normal page loads (`@ng/ui/link` decides); links inside an area are instant.

## Commands

```bash
npm install
NEXT_PUBLIC_API_URL=http://localhost:5080 npm run dev     # all apps behind http://localhost:3000
npm run dev -- sell menu                                   # only the shop, Sell and Menu
npm run build                                              # every app
npm run build -- sell                                      # one app
npm test && npm run lint
npm run caddyfile                                          # print the gateway config to gateway/Caddyfile
```

To add a page: create it in the right `apps/<area>/src/app/<page>/page.tsx` and add it to that area in `areas.ts`.
