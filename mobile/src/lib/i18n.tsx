import { createContext, useCallback, useContext, useEffect, useState, type ReactNode } from 'react';
import { Pressable, StyleSheet, Text, View } from 'react-native';
import { brandText, LANGS, translate, type Lang, type Vars } from '@/lib/strings';
import { store } from '@/lib/store';
import { useBrandName, useColors } from '@/lib/theme';

const KEY = 'franchise.lang';
const Ctx = createContext<{ lang: Lang; setLang: (l: Lang) => void }>({ lang: 'en', setLang: () => {} });

/** Holds the language chosen on this phone. It is kept on the phone, so each phone can use its own language. */
export function LangProvider({ children }: { children: ReactNode }) {
  const [lang, setState] = useState<Lang>('en');
  useEffect(() => {
    store.get<Lang>(KEY, '').then(l => { if (l && LANGS.some(x => x.code === l)) setState(l); });
  }, []);
  const setLang = useCallback((l: Lang) => { setState(l); store.set(KEY, l, ''); }, []);
  return <Ctx.Provider value={{ lang, setLang }}>{children}</Ctx.Provider>;
}

/** t('Sign in') gives the text in the chosen language, falling back to English. Fill gaps with t('Table {name}', { name }). */
export function useT() {
  const { lang, setLang } = useContext(Ctx);
  const name = useBrandName();
  const t = useCallback((key: string, vars?: Vars) => brandText(translate(lang, key, vars), name), [lang, name]);
  return { t, lang, setLang };
}

/** Dates in the chosen language (Gregorian calendar, Nepali or Hindi month and day names). */
export const dateLocale = (lang: string) => (lang === 'ne' ? 'ne-NP' : lang === 'hi' ? 'hi-IN' : 'en-IN');

/** EN · नेपाली · हिन्दी buttons. `light` is for the cream sign-in page, the default for the brown header. */
export function LangSwitch({ light }: { light?: boolean } = {}) {
  const c = useColors();
  const { lang, setLang } = useT();
  return (
    <View style={s.row} accessibilityRole="radiogroup" accessibilityLabel="Language / भाषा">
      {LANGS.map(l => {
        const on = l.code === lang;
        return (
          <Pressable key={l.code} onPress={() => setLang(l.code)} accessibilityRole="radio" accessibilityState={{ checked: on }}
            accessibilityLabel={l.english} style={[s.chip, light
              ? { backgroundColor: on ? c.red : c.tint }
              : { backgroundColor: on ? '#fff' : 'rgba(255,255,255,.18)' }]}>
            <Text style={{ color: light ? (on ? '#fff' : c.red) : (on ? c.red : '#fff'), fontWeight: '700', fontSize: 14 }}>{l.label}</Text>
          </Pressable>
        );
      })}
    </View>
  );
}

const s = StyleSheet.create({
  row: { flexDirection: 'row', gap: 6 },
  chip: { minHeight: 36, paddingHorizontal: 10, borderRadius: 99, justifyContent: 'center' },
});
