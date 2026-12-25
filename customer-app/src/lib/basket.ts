import { useEffect, useSyncExternalStore } from 'react';
import { store } from './store';

export type Basket = Record<number, number>;
const EMPTY: Basket = {};
const baskets = new Map<number, Basket>();
const listeners = new Set<() => void>();
const subscribe = (l: () => void) => { listeners.add(l); return () => { listeners.delete(l); }; };

export function setBasket(outletId: number, b: Basket) {
  const kept = Object.fromEntries(Object.entries(b).filter(([, q]) => q > 0));
  baskets.set(outletId, kept);
  store.set(`basket.${outletId}`, kept);
  listeners.forEach(l => l());
}
export const addToBasket = (outletId: number, dish: number, by: number) => {
  const b = baskets.get(outletId) ?? EMPTY;
  setBasket(outletId, { ...b, [dish]: Math.max(0, Math.min(50, (b[dish] ?? 0) + by)) });
};

/** The basket for one restaurant. It is kept on the phone until the order is placed. */
export function useBasket(outletId: number): Basket {
  useEffect(() => {
    if (baskets.has(outletId)) return;
    store.get<Basket>(`basket.${outletId}`).then(b => { if (!baskets.has(outletId)) { baskets.set(outletId, b ?? EMPTY); listeners.forEach(l => l()); } });
  }, [outletId]);
  return useSyncExternalStore(subscribe, () => baskets.get(outletId) ?? EMPTY, () => EMPTY);
}
