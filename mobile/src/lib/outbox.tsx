import { createContext, useCallback, useContext, useEffect, useRef, useState, type ReactNode } from 'react';
import { AppState } from 'react-native';
import * as Crypto from 'expo-crypto';
import * as Network from 'expo-network';
import { ApiError, api, type KitchenLinkInfo, type NewOrder, type Order } from './api';
import { sendLine } from './kitchen-net';
import { PORT, signTicket } from './kitchen-tickets';
import { restaurantCode } from './restaurant';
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
  /** Shown on the kitchen ticket, like the table's name. */
  label?: string | null;
  /** Handed to the kitchen tablet over the outlet's Wi-Fi while the internet was down. */
  kitchen?: 'sent' | 'refused';
};

const KEY = 'franchise.outbox';
const linkKey = (outletId: number) => `franchise.kitchenLink.${outletId}`;
/** Paid at the till (or on a table's bill, or by a delivery app), so the kitchen can start without the server. */
const kitchenCanStart = (p: Pending) => !!p.channel || ['Cash', 'Card', 'Tab'].includes(p.paymentMethod);

/** Remembers where this outlet's kitchen tablet is, while online, for when the internet drops. */
export async function refreshKitchenLink(outletId: number) {
  try { await store.set(linkKey(outletId), await api.kitchenLink(outletId)); } catch { /* offline or not allowed: keep what we had */ }
}
const RETRY_MS = 15_000;

type Ctx = {
  pending: Pending[];
  online: boolean;
  /** Saves the order and tries to send it now. Resolves with the server's order if it went through, null if it waits for a connection. Throws if the server refuses it. */
  submit: (outletId: number, o: Omit<NewOrder, 'clientOrderId' | 'placedAt'>, extra: Pick<Pending, 'summary' | 'total' | 'currency' | 'label'>) => Promise<Order | null>;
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
  // The restaurant these orders belong to. The layout starts a new outbox when the phone changes restaurant.
  const [home] = useState(restaurantCode);

  const save = useCallback((next: Pending[]) => {
    ref.current = next;
    setPending(next);
    store.set(KEY, next, home);
  }, [home]);

  /** While the internet is down: hands waiting orders to the kitchen tablet on the Wi-Fi, if this outlet has one. */
  const toKitchen = useCallback(async () => {
    for (const p of ref.current.filter(x => x.state === 'waiting' && !x.kitchen && kitchenCanStart(x))) {
      const link = await store.get<KitchenLinkInfo>(linkKey(p.outletId), home);
      if (!link?.address) continue;
      const line = signTicket({ clientOrderId: p.clientOrderId, outletId: p.outletId, code: shortCode(p.clientOrderId), type: p.type,
        label: p.label ?? (p.channel ? `${p.channel} ${p.channelOrderId ?? ''}`.trim() : null), lines: p.summary, placedAt: p.placedAt }, link.key);
      try {
        const reply = JSON.parse(await sendLine(link.address.includes(':') ? link.address : `${link.address}:${PORT}`, line)) as { ok?: boolean };
        const mark = reply.ok ? 'sent' as const : 'refused' as const;
        save(ref.current.map(x => (x.clientOrderId === p.clientOrderId ? { ...x, kitchen: mark } : x)));
      } catch {
        break; // Tablet off or not on this Wi-Fi: try again on the next round.
      }
    }
  }, [save, home]);

  /** Sends waiting orders oldest first. Stops at the first network failure, since the rest would fail too. */
  const flush = useCallback(async (): Promise<Map<string, Order>> => {
    const done = new Map<string, Order>();
    if (sending.current || restaurantCode() !== home) return done;
    sending.current = true;
    try {
      for (const p of ref.current.filter(x => x.state === 'waiting')) {
        // Never send one restaurant's orders to another.
        if (restaurantCode() !== home) break;
        try {
          // Everything but this phone's own notes goes to the server, so a new kind of payment can't be dropped on the way.
          const { outletId, summary: _summary, total: _total, currency: _currency, state: _state, error: _error, label: _label, kitchen: _kitchen, ...body } = p;
          const order = await api.placeOrder(outletId, body);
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
          if (e instanceof TypeError) await toKitchen();
          break;
        }
      }
    } finally {
      sending.current = false;
    }
    return done;
  }, [save, toKitchen, home]);

  useEffect(() => {
    store.get<Pending[]>(KEY, home).then(saved => { if (saved?.length) { save(saved); flush(); } });
    const timer = setInterval(() => { if (ref.current.some(x => x.state === 'waiting')) flush(); }, RETRY_MS);
    const net = Network.addNetworkStateListener(s => { if (s.isConnected) flush(); });
    const app = AppState.addEventListener('change', s => { if (s === 'active') flush(); });
    return () => { clearInterval(timer); net.remove(); app.remove(); };
  }, [flush, save, home]);

  const submit: Ctx['submit'] = useCallback(async (outletId, o, extra) => {
    const p: Pending = { ...o, ...extra, outletId, clientOrderId: Crypto.randomUUID(), placedAt: new Date().toISOString(), state: 'waiting' };
    save([...ref.current, p]);
    const sent = await flush();
    // Refused while the cashier is still at the order: say why and let them fix it, instead of parking it as a problem for later.
    const refused = ref.current.find(x => x.clientOrderId === p.clientOrderId && x.state === 'failed');
    if (refused) {
      save(ref.current.filter(x => x !== refused));
      throw new Error(refused.error);
    }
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
