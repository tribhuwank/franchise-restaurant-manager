import AsyncStorage from '@react-native-async-storage/async-storage';

/** Small JSON notes kept on the phone. Failures are ignored: the app still works, it just remembers less. */
export const store = {
  async get<T>(key: string): Promise<T | null> {
    try { const raw = await AsyncStorage.getItem(`ng.${key}`); return raw ? (JSON.parse(raw) as T) : null; } catch { return null; }
  },
  async set(key: string, value: unknown) {
    try { await AsyncStorage.setItem(`ng.${key}`, JSON.stringify(value)); } catch { /* storage full */ }
  },
};
