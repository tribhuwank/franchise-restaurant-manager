import { useCallback, useState } from 'react';
import { useFocusEffect } from 'expo-router';
import { message } from './api';

/** Loads something each time its screen comes into view, keeping the last answer while a new one is on its way. `get` must be stable. */
export function useLoad<T>(get: () => Promise<T>) {
  const [data, setData] = useState<T | null>(null);
  const [error, setError] = useState<string | null>(null);
  const load = useCallback(() => get().then(d => { setData(d); setError(null); }, e => setError(message(e))), [get]);
  useFocusEffect(useCallback(() => { load(); }, [load]));
  return { data, error, load, setData };
}
