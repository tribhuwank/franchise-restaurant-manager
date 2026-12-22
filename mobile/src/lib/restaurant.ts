import { useSyncExternalStore } from 'react';
import AsyncStorage from '@react-native-async-storage/async-storage';

/**
 * Which restaurant this phone works for, when one server runs several. The code (for example "momo-house") is typed once on the
 * sign-in page and sent with every request; empty means the business the app was built for. It only changes while signed out.
 */
const KEY = 'franchise.restaurant';
let code = '';
let ready = false;
const listeners = new Set<() => void>();
const changed = () => listeners.forEach(l => l());
const subscribe = (l: () => void) => { listeners.add(l); return () => { listeners.delete(l); }; };

AsyncStorage.getItem(KEY).then(v => { code = v ?? ''; }).catch(() => {}).finally(() => { ready = true; changed(); });

export const restaurantCode = () => code;
/** The code, or null until it has been read from the phone. */
export const useRestaurant = () => useSyncExternalStore(subscribe, () => (ready ? code : null), () => null);
export const cleanCode = (s: string) => s.trim().toLowerCase();

export async function setRestaurant(next: string) {
  code = cleanCode(next);
  await AsyncStorage.setItem(KEY, code).catch(() => {});
  changed();
}

export const restaurantHeader = (): Record<string, string> => (code ? { 'X-Restaurant': code } : {});
/** For addresses that can't carry a header: pictures and live connections. */
export const withRestaurant = (url: string) => (code ? `${url}${url.includes('?') ? '&' : '?'}restaurant=${encodeURIComponent(code)}` : url);
