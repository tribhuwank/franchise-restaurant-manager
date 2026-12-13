// Builds every web app: the shop (a server) and each head office area (plain files in apps/<area>/out).
import { spawnSync } from "node:child_process";
import { ZONES } from "./zones.mjs";

const only = process.argv.slice(2);
for (const key of ["shop", ...ZONES.map(z => z.key)]) {
  if (only.length && !only.includes(key)) continue;
  console.log(`\n=== ${key} ===`);
  const r = spawnSync("npm", ["run", "build", "-w", `@ng/${key}`], { stdio: "inherit" });
  if (r.status !== 0) process.exit(r.status ?? 1);
}
