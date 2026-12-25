import { useEffect, useState } from 'react';
import * as Location from 'expo-location';
import { api } from '@/lib/api';
import type { Point } from '@/lib/map';

/** How often the rider's phone reports where it is while they have deliveries. */
const EVERY_MS = 30_000;

export type Sharing = 'off' | 'on' | 'denied' | 'unavailable';

/** Where the phone is right now, or null when location is off, refused or takes over ten seconds. */
export async function whereAmI(): Promise<Point | null> {
  try {
    const perm = await Location.requestForegroundPermissionsAsync();
    if (perm.status !== 'granted') return null;
    const p = await Promise.race([
      Location.getCurrentPositionAsync({ accuracy: Location.Accuracy.High }),
      new Promise<null>(done => setTimeout(() => done(null), 10_000)),
    ]);
    return p && { lat: p.coords.latitude, lng: p.coords.longitude };
  } catch { return null; }
}

/**
 * While `active` (the rider has an order assigned or on the way), sends the phone's position to the server
 * so the customer and the manager can see it. Works while the app is open; it stops when the rider closes it.
 */
export function useShareLocation(outletId: number | undefined, active: boolean): { sharing: Sharing; here: Point | null } {
  const [state, setState] = useState<Sharing>('off');
  // The rider's own latest position, for the map on their delivery screen.
  const [here, setHere] = useState<Point | null>(null);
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
          p => { setHere({ lat: p.coords.latitude, lng: p.coords.longitude }); api.riderLocation(outletId, p.coords.latitude, p.coords.longitude, p.coords.accuracy).catch(() => {}); });
        if (stopped) sub.remove(); else setState('on');
      } catch { if (!stopped) setState('unavailable'); }
    })();
    return () => { stopped = true; sub?.remove(); setState('off'); setHere(null); };
  }, [outletId, active]);
  return { sharing: active ? state : 'off', here: active ? here : null };
}
