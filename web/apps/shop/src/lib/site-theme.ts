import http from "node:http";
import https from "node:https";
import { API_URL, MANY_RESTAURANTS } from "@ng/ui/api";
import { DEFAULT_THEME, isHex, MAIN_NAME, type BrandTheme } from "@ng/ui/brand";

// The website's own server asks the API which restaurant this is, for the parts a phone reads without running the page:
// the app's name, colours and icon. API_INTERNAL_URL is the API's address inside Docker; without it the public one is used.
const BASE = process.env.API_INTERNAL_URL || API_URL;
const KEEP_MS = 60_000, WAIT_MS = 2_000, MOST = 200;
const kept = new Map<string, { at: number; theme: BrandTheme }>();

/** A GET that keeps the visitor's own web address, which is how a server with several restaurants tells them apart (fetch can't set Host). */
export function apiGet(path: string, host: string | null): Promise<{ type: string; body: Buffer }> {
  return new Promise((resolve, reject) => {
    if (!BASE) { reject(new Error("API_INTERNAL_URL isn't set")); return; }
    const url = new URL(path, BASE);
    const req = (url.protocol === "https:" ? https : http).get(url, { headers: MANY_RESTAURANTS && host ? { host } : {}, timeout: WAIT_MS }, res => {
      const parts: Buffer[] = [];
      res.on("data", (d: Buffer) => parts.push(d));
      res.on("error", reject);
      res.on("end", () => res.statusCode === 200 ? resolve({ type: res.headers["content-type"] ?? "", body: Buffer.concat(parts) }) : reject(new Error(`${path}: ${res.statusCode}`)));
    });
    req.on("timeout", () => req.destroy(new Error(`${path}: no answer`)));
    req.on("error", reject);
  });
}

/** The restaurant's name, colours and logo. With one restaurant the shipped theme stands in when the API is away; with several there's no safe guess, so it throws. */
export async function siteTheme(host: string | null): Promise<BrandTheme & { name: string }> {
  const key = MANY_RESTAURANTS ? host ?? "" : "";
  const had = kept.get(key);
  if (had && Date.now() - had.at < KEEP_MS) return { ...had.theme, name: had.theme.name || MAIN_NAME };
  try {
    const t = JSON.parse((await apiGet("/api/theme", host)).body.toString("utf8")) as BrandTheme;
    if (!isHex(t.primary) || !isHex(t.accent)) throw new Error("/api/theme: bad colours");
    if (kept.size >= MOST) kept.clear();
    kept.set(key, { at: Date.now(), theme: t });
    return { ...t, name: t.name || MAIN_NAME };
  } catch (e) {
    if (had) return { ...had.theme, name: had.theme.name || MAIN_NAME };
    if (MANY_RESTAURANTS) throw e;
    return { ...DEFAULT_THEME, name: MAIN_NAME };
  }
}
