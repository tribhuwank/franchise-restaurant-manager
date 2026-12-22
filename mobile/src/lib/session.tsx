import { createContext, useCallback, useContext, useEffect, useState, type ReactNode } from 'react';
import { Platform } from 'react-native';
import * as SecureStore from 'expo-secure-store';
import { api, setAuth, type LoginResponse, type Role, type User } from './api';
import { registerPush, unregisterPush } from './push';

const KEY = 'franchise.session';
type Saved = { token: string; expiresAt: string; user: User };

// The token lives in the device keychain. SecureStore has no web version, so the browser build keeps it for the tab only.
const store = {
  get: async () => (Platform.OS === 'web' ? globalThis.sessionStorage?.getItem(KEY) ?? null : SecureStore.getItemAsync(KEY)),
  set: async (v: string) => (Platform.OS === 'web' ? globalThis.sessionStorage?.setItem(KEY, v) : SecureStore.setItemAsync(KEY, v)),
  clear: async () => (Platform.OS === 'web' ? globalThis.sessionStorage?.removeItem(KEY) : SecureStore.deleteItemAsync(KEY)),
};

type Ctx = {
  user: User | null; ready: boolean;
  /** `code` is the second step, for people who switched it on. */
  signIn: (username: string, password: string, code?: string) => Promise<void>;
  /** Takes over a fresh session, for example after a password change or a reset with a code. */
  adopt: (res: LoginResponse) => Promise<void>;
  signOut: () => void;
  can: (...roles: Role[]) => boolean;
};
const SessionContext = createContext<Ctx | null>(null);

export function SessionProvider({ children }: { children: ReactNode }) {
  const [user, setUser] = useState<User | null>(null);
  const [ready, setReady] = useState(false);

  const signOut = useCallback(() => {
    unregisterPush();
    setAuth(null, null);
    setUser(null);
    store.clear().catch(() => {});
  }, []);

  useEffect(() => {
    store.get().then(raw => {
      const saved: Saved | null = raw ? JSON.parse(raw) : null;
      if (saved && Date.parse(saved.expiresAt) > Date.now()) {
        setAuth(saved.token, signOut);
        setUser(saved.user);
        registerPush();
      }
    }).catch(() => {}).finally(() => setReady(true));
  }, [signOut]);

  const adopt = useCallback(async (res: LoginResponse) => {
    setAuth(res.token, signOut);
    setUser(res.user);
    await store.set(JSON.stringify(res)).catch(() => {});
    if (!res.user.mustChangePassword) registerPush();
  }, [signOut]);

  const signIn = useCallback(async (username: string, password: string, code?: string) => adopt(await api.login(username, password, code)), [adopt]);

  // Head office can do everything an outlet role can.
  const can = useCallback((...roles: Role[]) => !!user && (user.role === 'Owner' || user.role === 'HeadOffice' || roles.includes(user.role)), [user]);

  return <SessionContext.Provider value={{ user, ready, signIn, adopt, signOut, can }}>{children}</SessionContext.Provider>;
}

export function useSession() {
  const ctx = useContext(SessionContext);
  if (!ctx) throw new Error('useSession must be used inside SessionProvider');
  return ctx;
}
