import { createContext, useCallback, useContext, useEffect, useState, type ReactNode } from 'react';
import { ApiError, shop, token, type Account } from './api';
import { forgetAll } from './alerts';
import { NO_CONTACT, type Contact } from './checkout';
import { store } from './store';

export type SignIn = { countryCode: 'NP' | 'IN'; phone: string; password: string };
type Session = {
  /** undefined until the phone has been read; null when nobody is signed in. */
  account: Account | null | undefined;
  signIn: (f: SignIn) => Promise<void>;
  register: (f: SignIn & { name: string; code?: string }) => Promise<void>;
  signOut: () => Promise<void>;
  deleteAccount: (password: string) => Promise<void>;
  setAccount: (a: Account) => void;
};
const Ctx = createContext<Session | null>(null);
export const useSession = () => useContext(Ctx)!;

/** Orders placed on this phone without an account, newest first. */
export const guestOrders = {
  get: async () => (await store.get<string[]>('guestOrders')) ?? [],
  add: async (code: string) => store.set('guestOrders', [code, ...(await guestOrders.get()).filter(c => c !== code)].slice(0, 10)),
};

export function SessionProvider({ children }: { children: ReactNode }) {
  const [account, setState] = useState<Account | null | undefined>(undefined);
  const setAccount = useCallback((a: Account) => { setState(a); store.set('account', a); }, []);
  // Leaves nothing about the person on the phone.
  const clear = useCallback(async () => {
    await token.set(null);
    await Promise.all([store.set('account', null), store.set('contact', NO_CONTACT), store.set('guestOrders', []), forgetAll()]);
    setState(null);
  }, []);

  useEffect(() => {
    (async () => {
      if (!(await token.get())) { setState(null); return; }
      // Offline, the account this phone last saw is still theirs.
      const last = await store.get<Account>('account');
      if (last) setState(last);
      try { setAccount(await shop<Account>('/account')); } catch (e) {
        if (e instanceof ApiError && e.status === 401) await clear(); else if (!last) setState(null);
      }
    })();
  }, [clear, setAccount]);

  const start = useCallback(async (path: string, body: object) => {
    const r = await shop<{ token: string; account: Account }>(path, body);
    await token.set(r.token);
    const c = (await store.get<Contact>('contact')) ?? NO_CONTACT;
    await store.set('contact', { ...c, name: r.account.name, phone: r.account.phone });
    // Orders placed on this phone before signing in join the account, when they have its number.
    for (const code of (await guestOrders.get()).slice(0, 5)) await shop('/account/claim', { code }).catch(() => {});
    await store.set('guestOrders', []);
    setAccount(r.account);
  }, [setAccount]);

  const value: Session = {
    account, setAccount,
    signIn: f => start('/account/login', f),
    register: f => start('/account/register', f),
    signOut: async () => { await shop('/account/logout', {}).catch(() => {}); await clear(); },
    deleteAccount: async password => { await shop('/account/delete', { password }); await clear(); },
  };
  return <Ctx.Provider value={value}>{children}</Ctx.Provider>;
}
