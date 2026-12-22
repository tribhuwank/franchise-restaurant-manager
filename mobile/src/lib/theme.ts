import { useEffect, useSyncExternalStore } from 'react';
import { useColorScheme } from 'react-native';
import { API_URL, setSite } from './api';
import { restaurantCode, restaurantHeader, useRestaurant, withRestaurant } from './restaurant';
import { store } from './store';

// Warm orange on light grey with white cards, matching the owner's reference designs (2026-12-13).
// Head office can change the brand colours, light/dark and the logo on Admin > Theme (GET /api/theme); the app follows.
const palette = {
  light: { bg: '#ffffff', page: '#f4f4f2', ink: '#1c1917', mute: '#78716c', soft: '#f5f4f1', line: '#ebe9e4', red: '#f2621c', teal: '#15803d', tint: '#fff1e8',
    ok: '#15803d', bad: '#dc2626', card: '#ffffff', on: '#ffffff', deep: '#b3440f' },
  dark: { bg: '#1c1917', page: '#0f0d0c', ink: '#f5f5f4', mute: '#a8a29e', soft: '#292524', line: '#3a3532', red: '#ff8a4c', teal: '#4ade80', tint: '#3a2214',
    ok: '#4ade80', bad: '#f87171', card: '#1c1917', on: '#1c1917', deep: '#ff9d68' },
};
export type Palette = typeof palette.light;

export type BrandTheme = { primary: string; accent: string; mode: 'system' | 'light' | 'dark'; logoUrl: string | null; version: string; name?: string; siteUrl?: string | null };

export const MAIN_NAME = 'Nepali Grains';

const HEX = /^#[0-9a-f]{6}$/i;
const rgb = (h: string) => [1, 3, 5].map(i => parseInt(h.slice(i, i + 2), 16));
const hex = (c: number[]) => '#' + c.map(v => Math.round(Math.max(0, Math.min(255, v))).toString(16).padStart(2, '0')).join('');
export const mix = (a: string, b: string, t: number) => { const x = rgb(a), y = rgb(b); return hex(x.map((v, i) => v + (y[i] - v) * t)); };
const lum = (h: string) => { const [r, g, b] = rgb(h).map(v => { const s = v / 255; return s <= 0.03928 ? s / 12.92 : ((s + 0.055) / 1.055) ** 2.4; }); return 0.2126 * r + 0.7152 * g + 0.0722 * b; };
export const contrast = (a: string, b: string) => { const [hi, lo] = [lum(a), lum(b)].sort((p, q) => q - p); return (hi + 0.05) / (lo + 0.05); };
/** Moves a colour toward white (or black) in 5% steps until it reads at 4.5:1 on the given background. */
const readable = (c: string, on: string, toward: string) => { let out = c; for (let i = 1; i <= 12 && contrast(out, on) < 4.5; i++) out = mix(c, toward, i * 0.05); return out; };

/** The palette with head office's brand colours worked in (same rules as the web apps' brand.ts). */
export function branded(t: BrandTheme | null, dark: boolean): Palette {
  const base = palette[dark ? 'dark' : 'light'];
  if (!t || !HEX.test(t.primary) || !HEX.test(t.accent)) return base;
  if (dark) return { ...base, red: readable(t.primary, base.bg, '#ffffff'), teal: readable(t.accent, base.bg, '#ffffff'), tint: mix(t.primary, base.bg, 0.78), deep: readable(t.primary, mix(t.primary, base.bg, 0.78), '#ffffff') };
  return { ...base, red: t.primary, teal: readable(t.accent, base.bg, '#000000'), tint: mix(t.primary, '#ffffff', 0.9), deep: readable(t.primary, mix(t.primary, '#ffffff', 0.9), '#000000') };
}

let current: BrandTheme | null = null;
const listeners = new Set<() => void>();
const set = (t: BrandTheme | null) => { current = t; setSite(t?.siteUrl ?? null); listeners.forEach(l => l()); };
const subscribe = (l: () => void) => { listeners.add(l); return () => { listeners.delete(l); }; };
export const useBrand = () => useSyncExternalStore(subscribe, () => current);
/** The restaurant's name; its code until the server has given the name. */
export const useBrandName = () => useBrand()?.name ?? (restaurantCode() || MAIN_NAME);

/** Loads the remembered theme straight away, then the live one from the server. Call once in the root layout. */
export function useBrandLoader() {
  const code = useRestaurant();
  useEffect(() => {
    if (code === null) return;
    let live = false, gone = false;
    set(null);
    store.get<BrandTheme>('brand.theme').then(t => { if (t && !live && !gone) set(t); });
    fetch(`${API_URL}/api/theme`, { headers: restaurantHeader() }).then(r => (r.ok ? r.json() : null)).then((t: BrandTheme | null) => {
      if (gone || !t || !HEX.test(t.primary)) return;
      live = true;
      const full = { ...t, logoUrl: t.logoUrl?.startsWith('/') ? withRestaurant(API_URL + t.logoUrl) : t.logoUrl };
      set(full);
      store.set('brand.theme', full);
    }).catch(() => { /* offline: keep the remembered theme */ });
    return () => { gone = true; };
  }, [code]);
}

export const useColors = (): Palette => {
  const t = useBrand();
  const system = useColorScheme();
  const dark = t?.mode === 'dark' || (t?.mode !== 'light' && system === 'dark');
  return branded(t, dark);
};

/** Josefin Sans, loaded in the root layout. Falls back to the system font until it's ready. */
export const fonts = { regular: 'JosefinSans_400Regular', medium: 'JosefinSans_500Medium', semi: 'JosefinSans_600SemiBold', bold: 'JosefinSans_700Bold' };
/** The two corner sizes: cards, and everything you press or type in. */
export const radius = { card: 16, control: 12 };
export const shadow = { shadowColor: '#000', shadowOpacity: 0.06, shadowRadius: 24, shadowOffset: { width: 0, height: 4 }, elevation: 2 };
