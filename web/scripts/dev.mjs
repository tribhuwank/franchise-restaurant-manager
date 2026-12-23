// Runs every web app in development behind one address (http://localhost:3000), routed like the real gateway.
// npm run dev            all apps
// npm run dev -- sell    only the shop and the Sell area (other areas show "not running")
import { spawn } from "node:child_process";
import http from "node:http";
import net from "node:net";
import { MOVED, SHOP, ZONES, zoneFor } from "./zones.mjs";

const only = process.argv.slice(2);
const apps = [SHOP, ...ZONES.filter(z => !only.length || only.includes(z.key))];
const kids = apps.map(a => spawn("npm", ["run", "dev", "-w", `@ng/${a.key}`], { stdio: ["ignore", "inherit", "inherit"] }));
const stop = () => { for (const k of kids) k.kill(); process.exit(0); };
process.on("SIGINT", stop); process.on("SIGTERM", stop);

const portFor = path => (zoneFor(path) ?? SHOP).port;
const server = http.createServer((req, res) => {
  const [path, query] = (req.url ?? "/").split("?");
  if (MOVED[path]) { res.writeHead(308, { location: MOVED[path] + (query ? `?${query}` : "") }); res.end(); return; }
  const port = portFor(req.url ?? "/");
  const up = http.request({ host: "127.0.0.1", port, path: req.url, method: req.method, headers: req.headers }, r => { res.writeHead(r.statusCode ?? 502, r.headers); r.pipe(res); });
  up.on("error", () => { res.writeHead(502, { "content-type": "text/plain" }); res.end(`That app isn't running (port ${port}). Start it with npm run dev.`); });
  req.pipe(up);
});
// Hot reload uses websockets: pass them through to the same app.
server.on("upgrade", (req, socket, head) => {
  const up = net.connect(portFor(req.url ?? "/"), "127.0.0.1", () => {
    up.write(`${req.method} ${req.url} HTTP/1.1\r\n` + Object.entries(req.headers).map(([k, v]) => `${k}: ${v}`).join("\r\n") + "\r\n\r\n");
    up.write(head); socket.pipe(up); up.pipe(socket);
  });
  up.on("error", () => socket.destroy()); socket.on("error", () => up.destroy());
});
server.listen(3000, () => console.log(`\nNepali Grains web on http://localhost:3000 (${apps.map(a => a.key).join(", ")})\n`));
