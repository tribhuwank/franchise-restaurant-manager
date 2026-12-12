import { useEffect, useState } from 'react';
import * as Location from 'expo-location';
import { api } from '@/lib/api';

/** How often the rider's phone reports where it is while they have deliveries. */
const EVERY_MS = 30_000;

export type Sharing = 'off' | 'on' | 'denied' | 'unavailable';

/**
 * While `active` (the rider has an order assigned or on the way), sends the phone's position to the server
 * so the customer and the manager can see it. Works while the app is open; it stops when the rider closes it.
 */
export function useShareLocation(outletId: number | undefined, active: boolean): Sharing {
  const [state, setState] = useState<Sharing>('off');
  useEffect(() => {
    if (!outletId || !active) return;
    let sub: Location.LocationSubscription | null = null;
    let stopped = false;
    (async () => {
      try {
        const perm = await Location.requestForegroundPermissionsAsync();
        if (stopped) return;
        if (perm.status !== 'granted') { setState('denied'); return; }
        sub = await Location.watchPositionAsync(
          { accuracy: Location.Accuracy.High, timeInterval: EVERY_MS, distanceInterval: 40 },
          p => { api.riderLocation(outletId, p.coords.latitude, p.coords.longitude, p.coords.accuracy).catch(() => {}); });
        if (stopped) sub.remove(); else setState('on');
      } catch { if (!stopped) setState('unavailable'); }
    })();
    return () => { stopped = true; sub?.remove(); setState('off'); };
  }, [outletId, active]);
  return active ? state : 'off';
}
