import AsyncStorage from '@react-native-async-storage/async-storage';
import { restaurantCode } from './restaurant';

const named = (key: string, code: string) => (code ? `${code}:${key}` : key);

/**
 * Small JSON cache on the device, kept apart for each restaurant so one's menu or waiting orders never show up in another's.
 * Failures are ignored: the app still works, it just remembers less.
 */
export const store = {
  async get<T>(key: string, code = restaurantCode()): Promise<T | null> {
    try { const raw = await AsyncStorage.getItem(named(key, code)); return raw ? (JSON.parse(raw) as T) : null; } catch { return null; }
  },
  async set(key: string, value: unknown, code = restaurantCode()) {
    try { await AsyncStorage.setItem(named(key, code), JSON.stringify(value)); } catch { /* storage full or unavailable */ }
  },
};
