// Which web app serves which address. Read by the dev server, the build and the gateway config.
import { AREAS } from "../packages/ui/src/areas.ts";

export const SHOP = { key: "shop", port: 3100 };
/** The outlet managers' site: its own app at /outlet, with its own sign-in and layout, apart from the head office areas. */
export const OUTLET = { key: "outlet", label: "Outlet", port: 3108, paths: ["/outlet"] };
export const ZONES = [...AREAS.map((a, i) => ({ key: a.key, label: a.label, port: 3101 + i, paths: a.pages.map(p => p.href) })), OUTLET];

/** The zone for a request path, or null for the customer website. */
export function zoneFor(path) {
  const m = path.match(/^\/_z\/([a-z]+)(\/|$)/);
  if (m) return ZONES.find(z => z.key === m[1]) ?? null;
  const clean = path.split(/[?#]/)[0].replace(/\.(html|txt)$/, "");
  let best = null, len = 0;
  for (const z of ZONES) for (const p of z.paths) {
    const hit = p === "/" ? clean === "/" || clean === "/index" || clean.startsWith("/__next.") : clean === p || clean.startsWith(p + "/");
    if (hit && p.length > len) { best = z; len = p.length; }
  }
  return best;
}
