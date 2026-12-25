import { createContext, useCallback, useContext, useEffect, useState, type ReactNode } from 'react';
import { LANGS, translate, type Lang, type Vars } from './strings';
import { store } from './store';

const Ctx = createContext<{ lang: Lang; setLang: (l: Lang) => void }>({ lang: 'en', setLang: () => {} });

export function LangProvider({ children }: { children: ReactNode }) {
  const [lang, setState] = useState<Lang>('en');
  useEffect(() => { store.get<Lang>('lang').then(l => { if (l && LANGS.some(x => x.code === l)) setState(l); }); }, []);
  const setLang = useCallback((l: Lang) => { setState(l); store.set('lang', l); }, []);
  return <Ctx.Provider value={{ lang, setLang }}>{children}</Ctx.Provider>;
}

/** t('Sign in') gives the text in the chosen language, falling back to English. */
export function useT() {
  const { lang, setLang } = useContext(Ctx);
  const t = useCallback((key: string, vars?: Vars) => translate(lang, key, vars), [lang]);
  return { t, lang, setLang };
}

export const dateLocale = (lang: Lang) => (lang === 'ne' ? 'ne-NP' : lang === 'hi' ? 'hi-IN' : 'en-IN');
