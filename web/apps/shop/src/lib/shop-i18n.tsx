"use client";
import { createContext, useCallback, useContext, useEffect, useState, type ReactNode } from "react";
import { brandText, MAIN_NAME } from "@ng/ui/brand";
import { useBrandName } from "@ng/ui/brand-boot";
import { SHOP_STRINGS } from "./shop-strings";

/**
 * The customer website in English, Nepali or Hindi. Words are keyed by the English text (see shop-strings.ts),
 * so t("Book a table") gives the chosen language and falls back to English. The choice is kept in this browser.
 */
export type ShopLang = "en" | "ne" | "hi";
export type Vars = Record<string, string | number>;
export const SHOP_LANGS: { code: ShopLang; label: string }[] = [
  { code: "en", label: "EN" },
  { code: "ne", label: "नेपाली" },
  { code: "hi", label: "हिन्दी" },
];
const KEY = "ng.lang";

export function translate(lang: ShopLang, key: string, vars?: Vars): string {
  const row = SHOP_STRINGS[key];
  let text = lang === "ne" && row ? row[0] : lang === "hi" && row ? row[1] : key;
  if (vars) for (const [k, v] of Object.entries(vars)) text = text.split(`{${k}}`).join(String(v));
  return text;
}

/** Locale for dates in the chosen language. */
export const dateLocale = (lang: ShopLang) => (lang === "ne" ? "ne-NP" : lang === "hi" ? "hi-IN" : "en-IN");

const Ctx = createContext<{ lang: ShopLang; setLang: (l: ShopLang) => void }>({ lang: "en", setLang: () => {} });

export function ShopLangProvider({ children }: { children: ReactNode }) {
  const [lang, setState] = useState<ShopLang>("en");
  useEffect(() => {
    let saved: string | null = null;
    try { saved = localStorage.getItem(KEY); } catch { /* private mode */ }
    // eslint-disable-next-line react-hooks/set-state-in-effect -- the saved choice only exists in the browser
    if (saved === "ne" || saved === "hi") setState(saved);
  }, []);
  useEffect(() => { document.documentElement.lang = lang === "en" ? "en" : lang; }, [lang]);
  const setLang = useCallback((l: ShopLang) => {
    setState(l);
    try { localStorage.setItem(KEY, l); } catch { /* private mode */ }
  }, []);
  return <Ctx.Provider value={{ lang, setLang }}>{children}</Ctx.Provider>;
}

export function useShopT() {
  const { lang, setLang } = useContext(Ctx);
  const name = useBrandName();
  const t = useCallback((key: string, vars?: Vars) => brandText(translate(lang, key, vars), name), [lang, name]);
  return { t, lang, setLang };
}

/** Text in a server-rendered spot: <Tr>Account</Tr>. */
export function Tr({ children, vars }: { children: string; vars?: Vars }) {
  const { t } = useShopT();
  return <>{t(children, vars)}</>;
}

/** The line under the name. It describes Nepali Grains' food, so other restaurants don't get it. */
export function Tagline() {
  return useBrandName() === MAIN_NAME ? <small><Tr>Himalayan grain kitchen</Tr></small> : null;
}

export function ShopLangPicker() {
  const { lang, setLang } = useShopT();
  return (
    <span className="shop-langs" role="radiogroup" aria-label="Language / भाषा">
      {SHOP_LANGS.map(l => (
        <button key={l.code} type="button" role="radio" aria-checked={lang === l.code} className={lang === l.code ? "on" : ""} onClick={() => setLang(l.code)}>
          {l.label}
        </button>
      ))}
    </span>
  );
}
