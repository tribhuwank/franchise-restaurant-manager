// The Nepali Grains colour theme. Head office sets it on Admin > Theme; the server keeps it (GET /api/theme) and every
// web app paints itself from it through CSS variables. Only a few colours are chosen by people: the rest are worked out
// here, so buttons, pills, charts and tints always match the main colour.

export type ThemeMode = "system" | "light" | "dark";
export type BrandTheme = { primary: string; accent: string; mode: ThemeMode; logoUrl: string | null; version: string; name?: string };

/** The business the apps were made for. Its name is in the texts; brandText puts another restaurant's name in its place. */
export const MAIN_NAME = "Nepali Grains";
const MAIN_NAMES = [MAIN_NAME, "नेपाली ग्रेन्स"];

/** A text with the restaurant's own name in it. */
export function brandText(text: string, name: string): string {
  return name === MAIN_NAME ? text : MAIN_NAMES.reduce((s, n) => s.split(n).join(name), text);
}

/** The mark shown until head office uploads a logo: the NG emblem for Nepali Grains, the first letter for anyone else. */
export function emblem(t: Pick<BrandTheme, "name" | "primary"> | null): string {
  if (!t?.name || t.name === MAIN_NAME) return "/emblem.png";
  const letter = [...t.name.trim()][0]?.toUpperCase().replace(/[<>&"']/g, "") ?? "";
  return `data:image/svg+xml,${encodeURIComponent(`<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 64 64"><rect width="64" height="64" rx="16" fill="${t.primary}"/><text x="32" y="44" font-family="sans-serif" font-size="34" font-weight="700" fill="#fff" text-anchor="middle">${letter}</text></svg>`)}`;
}

export const DEFAULT_THEME: BrandTheme = { primary: "#f2621c", accent: "#22a05e", mode: "system", logoUrl: null, version: "default" };

/** Ready-made choices. The first is the brand as it shipped: the orange of the NG monogram with the green of its grains. */
export const PRESETS: { name: string; primary: string; accent: string }[] = [
  { name: "Nepali Grains orange", primary: "#f2621c", accent: "#22a05e" },
  { name: "Grain green", primary: "#1f8a4c", accent: "#f2621c" },
  { name: "Himalayan saffron", primary: "#d9480f", accent: "#2b7a78" },
  { name: "Clay brown", primary: "#8a3d14", accent: "#c9a227" },
  { name: "Chilli red", primary: "#c62828", accent: "#2e7d32" },
  { name: "Mountain blue", primary: "#1d5fa8", accent: "#f2621c" },
];

const HEX = /^#[0-9a-f]{6}$/i;
export const isHex = (s: string) => HEX.test(s);

type RGB = [number, number, number];
const toRgb = (hex: string): RGB => [1, 3, 5].map(i => parseInt(hex.slice(i, i + 2), 16)) as RGB;
const toHex = (c: RGB) => "#" + c.map(v => Math.round(Math.max(0, Math.min(255, v))).toString(16).padStart(2, "0")).join("");

/** Mixes a colour toward another one: amount 0 keeps a, 1 gives b. */
export function mix(a: string, b: string, amount: number): string {
  const x = toRgb(a), y = toRgb(b);
  return toHex([0, 1, 2].map(i => x[i] + (y[i] - x[i]) * amount) as RGB);
}

/** Relative luminance, as WCAG 2.x defines it. */
export function luminance(hex: string): number {
  const [r, g, b] = toRgb(hex).map(v => { const s = v / 255; return s <= 0.03928 ? s / 12.92 : ((s + 0.055) / 1.055) ** 2.4; });
  return 0.2126 * r + 0.7152 * g + 0.0722 * b;
}

/** WCAG contrast ratio between two colours, 1 to 21. */
export function contrast(a: string, b: string): number {
  const [hi, lo] = [luminance(a), luminance(b)].sort((p, q) => q - p);
  return (hi + 0.05) / (lo + 0.05);
}

/** AA needs 4.5 for normal text and 3 for large or bold text and for controls. */
export const grade = (ratio: number) => ratio >= 7 ? "AAA" : ratio >= 4.5 ? "AA" : ratio >= 3 ? "AA large" : "Fails";

const LIGHT_BG = "#ffffff", DARK_BG = "#1c1917";

/** Lightens a colour (in steps of 5%) until it reads on the dark background, for dark mode. */
function forDark(hex: string): string {
  let c = hex;
  for (let i = 1; i <= 12 && contrast(c, DARK_BG) < 4.5; i++) c = mix(hex, "#ffffff", i * 0.05);
  return c;
}

/** Darkens a colour until it reads as text on white (or another light background), for links and pill text. */
function forLight(hex: string, on = LIGHT_BG): string {
  let c = hex;
  for (let i = 1; i <= 12 && contrast(c, on) < 4.5; i++) c = mix(hex, "#000000", i * 0.05);
  return c;
}

/** Contrast checks shown on the Theme page. Buttons carry white text on the main colour. */
export function checks(t: Pick<BrandTheme, "primary" | "accent">) {
  const deep = forLight(mix(t.primary, "#000000", 0.2), mix(t.primary, "#ffffff", 0.9));
  return [
    { what: "White text on buttons", ratio: contrast("#ffffff", t.primary), need: 3 },
    { what: "Main colour on white (icons, outlines)", ratio: contrast(t.primary, LIGHT_BG), need: 3 },
    { what: "Dark text on tinted pills", ratio: contrast(deep, mix(t.primary, "#ffffff", 0.9)), need: 4.5 },
    { what: "Second colour on white", ratio: contrast(t.accent, LIGHT_BG), need: 3 },
  ];
}

/** Every CSS variable the theme sets. The names are the ones globals.css has always used. */
export function cssVars(t: Pick<BrandTheme, "primary" | "accent" | "mode">): Record<string, string> {
  const p = t.primary, a = t.accent;
  const deep = forLight(mix(p, "#000000", 0.2), mix(p, "#ffffff", 0.9)), darkP = forDark(p), darkA = forDark(a);
  const ld = (light: string, dark: string) => `light-dark(${light}, ${dark})`;
  return {
    "color-scheme": t.mode === "system" ? "light dark" : t.mode,
    "--red": ld(p, darkP),
    "--deep": ld(deep, mix(darkP, "#ffffff", 0.35)),
    "--teal": ld(forLight(a), darkA),
    "--brand-accent": ld(a, darkA),
    "--tint": ld(mix(p, "#ffffff", 0.9), mix(p, DARK_BG, 0.78)),
    "--grad": `linear-gradient(135deg, ${mix(p, "#ffffff", 0.28)} 0%, ${p} 100%)`,
    "--t-orange": ld(mix(p, "#ffffff", 0.25), mix(p, "#000000", 0.2)),
    "--p-orange": ld(mix(p, "#ffffff", 0.92), mix(p, DARK_BG, 0.8)),
    "--t-mint": ld(mix(a, "#ffffff", 0.5), mix(a, DARK_BG, 0.5)),
    "--p-mint": ld(mix(a, "#ffffff", 0.9), mix(a, DARK_BG, 0.8)),
    "--brand-glow": `color-mix(in srgb, ${p} 28%, transparent)`,
  };
}

const CACHE = "ng.theme";

/** Puts a theme on the page and remembers it, so the next visit paints in the right colours straight away. */
export function applyTheme(t: BrandTheme, root: HTMLElement = document.documentElement) {
  const vars = { ...cssVars(t), "--brand-logo": t.logoUrl ? `url("${encodeURI(t.logoUrl)}")` : `url("${emblem(t)}")` };
  for (const [k, v] of Object.entries(vars)) root.style.setProperty(k, v);
  root.dataset.brand = t.version;
  const meta = document.querySelector('meta[name="theme-color"]');
  if (meta) meta.setAttribute("content", t.primary);
  try { localStorage.setItem(CACHE, JSON.stringify({ ...t, vars })); } catch { /* private mode */ }
  window.dispatchEvent(new CustomEvent("ng-theme", { detail: t }));
}

export function cachedTheme(): BrandTheme | null {
  try {
    const t = JSON.parse(localStorage.getItem(CACHE) ?? "null");
    return t && isHex(t.primary) && isHex(t.accent) ? t : null;
  } catch { return null; }
}

/** Runs in <head> before the page paints: puts the remembered theme on the page so there's no flash of the old colours.
 *  Kept tiny and free of imports, so it's sent as a plain inline script. */
export const BOOT_SCRIPT = `try{var t=JSON.parse(localStorage.getItem("${CACHE}")||"null");if(t&&t.vars){var r=document.documentElement;for(var k in t.vars)r.style.setProperty(k,t.vars[k]);}}catch(e){}`;

/** Fetches the live theme from the server and applies it. Falls back to what's cached, then to the default. */
export async function loadTheme(apiUrl: string): Promise<BrandTheme> {
  try {
    const res = await fetch(apiUrl + "/api/theme", { cache: "no-store" });
    if (res.ok) {
      const t = (await res.json()) as BrandTheme;
      if (isHex(t.primary) && isHex(t.accent)) {
        if (t.logoUrl && t.logoUrl.startsWith("/")) t.logoUrl = apiUrl + t.logoUrl;
        applyTheme(t);
        return t;
      }
    }
  } catch { /* offline: keep what we have */ }
  const t = cachedTheme() ?? DEFAULT_THEME;
  applyTheme(t);
  return t;
}
