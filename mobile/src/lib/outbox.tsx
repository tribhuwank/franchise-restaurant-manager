import { createContext, useCallback, useContext, useEffect, useRef, useState, type ReactNode } from 'react';
import { AppState } from 'react-native';
import * as Crypto from 'expo-crypto';
import * as Network from 'expo-network';
import { ApiError, api, type NewOrder, type Order } from './api';
import { store } from './store';

/**
 * Orders are saved on the phone first and sent from here. If the network is down they wait and are sent
 * when it comes back. Each order carries an id made on the phone, so sending it twice never makes two orders.
 * The outbox is kept on sign-out: those are real sales and must still reach the server.
 */
export type Pending = NewOrder & {
  outletId: number;
  /** For showing the ticket before the server gives it a number. */
  summary: { name: string; quantity: number }[];
  total: number;
  currency: string;
  state: 'waiting' | 'failed';
  error?: string;
};

const KEY = 'franchise.outbox';
const RETRY_MS = 15_000;

type Ctx = {
  pending: Pending[];
  online: boolean;
  /** Saves the order and tries to send it now. Resolves with the server's order if it went through. */
  submit: (outletId: number, o: Omit<NewOrder, 'clientOrderId' | 'placedAt'>, extra: Pick<Pending, 'summary' | 'total' | 'currency'>) => Promise<Order | null>;
  retryNow: () => void;
  discard: (clientOrderId: string) => void;
};
const OutboxContext = createContext<Ctx | null>(null);

export const shortCode = (clientOrderId: string) => clientOrderId.slice(0, 4).toUpperCase();

export function OutboxProvider({ children }: { children: ReactNode }) {
  const [pending, setPending] = useState<Pending[]>([]);
  const [online, setOnline] = useState(true);
  const ref = useRef<Pending[]>([]);
  const sending = useRef(false);

  const save = useCallback((next: Pending[]) => {
    ref.current = next;
    setPending(next);
    store.set(KEY, next);
  }, []);

  /** Sends waiting orders oldest first. Stops at the first network failure, since the rest would fail too. */
  const flush = useCallback(async (): Promise<Map<string, Order>> => {
    const done = new Map<string, Order>();
    if (sending.current) return done;
    sending.current = true;
    try {
      for (const p of ref.current.filter(x => x.state === 'waiting')) {
        try {
          const order = await api.placeOrder(p.outletId, {
            type: p.type, paymentMethod: p.paymentMethod, lines: p.lines, clientOrderId: p.clientOrderId, placedAt: p.placedAt, tabId: p.tabId,
            channel: p.channel, channelOrderId: p.channelOrderId,
            deliveryZoneId: p.deliveryZoneId, deliveryAddress: p.deliveryAddress, deliveryNote: p.deliveryNote,
            discountId: p.discountId, customerPhone: p.customerPhone, customerName: p.customerName, redeemPoints: p.redeemPoints,
          });
          done.set(p.clientOrderId, order);
          save(ref.current.filter(x => x.clientOrderId !== p.clientOrderId));
          setOnline(true);
        } catch (e) {
          if (e instanceof ApiError && e.status >= 400 && e.status < 500 && e.status !== 401 && e.status !== 408 && e.status !== 429) {
            // The server refused this order (for example an item switched off). Retrying won't help: a person must decide.
            save(ref.current.map(x => (x.clientOrderId === p.clientOrderId ? { ...x, state: 'failed', error: e.message } : x)));
            continue;
          }
          setOnline(!(e instanceof TypeError));
          break;
        }
      }
    } finally {
      sending.current = false;
    }
    return done;
  }, [save]);

  useEffect(() => {
    store.get<Pending[]>(KEY).then(saved => { if (saved?.length) { save(saved); flush(); } });
    const timer = setInterval(() => { if (ref.current.some(x => x.state === 'waiting')) flush(); }, RETRY_MS);
    const net = Network.addNetworkStateListener(s => { if (s.isConnected) flush(); });
    const app = AppState.addEventListener('change', s => { if (s === 'active') flush(); });
    return () => { clearInterval(timer); net.remove(); app.remove(); };
  }, [flush, save]);

  const submit: Ctx['submit'] = useCallback(async (outletId, o, extra) => {
    const p: Pending = { ...o, ...extra, outletId, clientOrderId: Crypto.randomUUID(), placedAt: new Date().toISOString(), state: 'waiting' };
    save([...ref.current, p]);
    const sent = await flush();
    return sent.get(p.clientOrderId) ?? null;
  }, [flush, save]);

  const retryNow = useCallback(() => {
    save(ref.current.map(x => ({ ...x, state: 'waiting' as const, error: undefined })));
    flush();
  }, [flush, save]);

  const discard = useCallback((id: string) => save(ref.current.filter(x => x.clientOrderId !== id)), [save]);

  return <OutboxContext.Provider value={{ pending, online, submit, retryNow, discard }}>{children}</OutboxContext.Provider>;
}

export function useOutbox() {
  const ctx = useContext(OutboxContext);
  if (!ctx) throw new Error('useOutbox must be used inside OutboxProvider');
  return ctx;
}
