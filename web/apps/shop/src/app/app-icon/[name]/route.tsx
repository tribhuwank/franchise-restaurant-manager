import { readFile } from "node:fs/promises";
import { join } from "node:path";
import { ImageResponse } from "next/og";
import sharp from "sharp";
import { MAIN_NAME } from "@ng/ui/brand";
import { apiGet, siteTheme } from "@/lib/site-theme";

const SIZES: Record<string, { size: number; safe: boolean }> = {
  "180": { size: 180, safe: false }, "192": { size: 192, safe: false }, "512": { size: 512, safe: false },
  "maskable-192": { size: 192, safe: true }, "maskable-512": { size: 512, safe: true },
};
// An hour, so a new logo reaches phones the same day.
const CACHE = "public, max-age=3600";

/** The home screen icon: head office's logo, else the NG emblem for Nepali Grains, else the restaurant's first letter on its colour. */
export async function GET(req: Request, { params }: { params: Promise<{ name: string }> }) {
  const { name } = await params;
  if (!Object.hasOwn(SIZES, name)) return new Response("Not found", { status: 404 });
  const { size, safe } = SIZES[name];
  const host = req.headers.get("host");
  const t = await siteTheme(host);
  const box = { width: "100%", height: "100%", display: "flex", alignItems: "center", justifyContent: "center" } as const;
  // Android trims a "maskable" icon to a circle or another shape, so the mark stays well inside.
  const inner = Math.round(size * (safe ? 0.56 : 0.82));

  if (t.logoUrl?.startsWith("/")) {
    try {
      const logo = await apiGet(t.logoUrl, host);
      // Head office may upload PNG, JPG or WebP; ImageResponse draws a WebP as nothing at all, so everything becomes a PNG first.
      const src = `data:image/png;base64,${(await sharp(logo.body).resize(inner, inner, { fit: "inside" }).png().toBuffer()).toString("base64")}`;
      const res = new ImageResponse(
        // eslint-disable-next-line @next/next/no-img-element
        <div style={{ ...box, background: "#fff" }}><img src={src} alt="" width={inner} height={inner} style={{ objectFit: "contain" }} /></div>,
        { width: size, height: size });
      return png(await res.arrayBuffer());
    } catch (e) { console.error("The uploaded logo couldn't be made into an app icon", e); }
  }
  if (t.name === MAIN_NAME) return png(await readFile(join(process.cwd(), "public", "app", `${name}.png`)));
  const letter = [...t.name.trim()][0]?.toUpperCase() ?? "";
  const res = new ImageResponse(<div style={{ ...box, background: t.primary, color: "#fff", fontSize: Math.round(size * (safe ? 0.42 : 0.56)) }}>{letter}</div>, { width: size, height: size });
  return png(await res.arrayBuffer());
}

const png = (body: BodyInit) => new Response(body, { headers: { "content-type": "image/png", "cache-control": CACHE } });
