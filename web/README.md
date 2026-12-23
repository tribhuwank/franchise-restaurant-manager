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
| `apps/outlet` | `/outlet`, `/outlet/kitchen`, `/outlet/staff`, `/outlet/payroll`, `/outlet/accounts` | The outlet managers' own site: its own sign-in , menu and saved session, apart from head office. It shares the frame and styles below, not the content |
| `apps/hotel` | `/hotel-desk`, `/hotel-desk/front-desk`, `/hotel-desk/services`, `/hotel-desk/guest-register`, `/hotel-desk/rooms` | The hotel's own site: its own sign-in page and dashboard. It shares the saved session with the outlet site, so a manager moves between them. Customers book at `/hotel`, in the shop |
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

## Layout and styles

Every page is built for a phone first and shares one look:

- `packages/ui/src/design.css` holds the rules (sizes, cards, buttons, tabs, chips, tables, sheets). It loads last, after `globals.css` and `outlet.css`.
- `packages/ui/src/frame.tsx` is the frame: a bottom bar and page tabs on phones, a left sidebar from 961px. Head office (`shell.tsx`) and the outlet site (`outlet-layout.tsx`) each give it their own menu.
- Start a page with `PageHead` (`page-head.tsx`): title, one short line, an optional folded "How this works", and the page's buttons.
- One solid (`pri`) button per view. Tabs and date ranges are dark when chosen. Chips and filters are tinted when chosen.
- Touch targets are 44px and no text is under 12px. A table with four or more columns turns into cards on phones by itself; add `wide` to the table to keep it as a table.
- Use the CSS variables (`--red`, `--deep`, `--tint`, `--ink`), never colour codes: head office can change them on the Theme page.

The phone app follows the same rules in `mobile/src/components/screen.tsx` (`Screen`, `Sheet`, `Btn`, `Choice`, `Tabs`).
