import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { Alert, StyleSheet, View } from 'react-native';
import { Text } from '@/components/text';
import { HubConnectionBuilder, LogLevel } from '@microsoft/signalr';
import { Btn, Screen } from '@/components/screen';
import { CateringCard } from '@/components/catering-card';
import { API_URL, ApiError, api, getToken, type KitchenLinkInfo, type Order, type OrderStatus } from '@/lib/api';
import { useT } from '@/lib/i18n';
import { listen, localLinkAvailable, wifiAddress } from '@/lib/kitchen-net';
import { addAction, cards, keepTickets, nextStep, PORT, readTicket, undoAction, type Card, type KitchenAction, type LocalTicket } from '@/lib/kitchen-tickets';
import { has } from '@/lib/nav';
import { useOutlet } from '@/lib/outlet';
import { withRestaurant } from '@/lib/restaurant';
import { store } from '@/lib/store';
import { fonts, radius, useColors } from '@/lib/theme';

const COLS: [OrderStatus, string, string][] = [['New', 'New', 'Start'], ['Preparing', 'Preparing', 'Ready'], ['Ready', 'Ready to serve', 'Served']];
const LATE_MIN = 15;
const RETRY_MS = 15_000;
const TYPE_LABEL: Record<string, string> = { DineIn: 'Dine in', Takeaway: 'Takeaway', Delivery: 'Delivery' };
// Column titles and buttons above go through t() when shown; strings.ts lists them so the translation check finds them.

/**
 * The kitchen screen keeps working when the internet drops: it shows the tickets it last had, cooks' taps are kept on the
 * tablet and sent later (with the times they happened), and tills on the same Wi-Fi can hand it new orders directly.
 */
export default function Kitchen() {
  const c = useColors();
  const { outlet } = useOutlet();
  const { t } = useT();
  const [orders, setOrders] = useState<Order[]>([]);
  const [tickets, setTickets] = useState<LocalTicket[]>([]);
  const [actions, setActions] = useState<KitchenAction[]>([]);
  const [live, setLive] = useState(false);
  const [reachable, setReachable] = useState(true);
  const [wifi, setWifi] = useState<string | null>(null);
  const [linkError, setLinkError] = useState<string | null>(null);
  const [, tick] = useState(0);
  const [served, setServed] = useState<Card | null>(null);
  const refs = useRef({ orders: [] as Order[], tickets: [] as LocalTicket[], actions: [] as KitchenAction[], key: null as string | null, sending: false });

  const id = outlet?.id;
  const keys = useMemo(() => id ? { orders: `franchise.kitchen.orders.${id}`, tickets: `franchise.kitchen.tickets.${id}`, actions: `franchise.kitchen.actions.${id}`, link: `franchise.kitchenLink.${id}` } : null, [id]);

  const putOrders = useCallback((next: Order[]) => {
    refs.current.orders = next; setOrders(next);
    if (keys) store.set(keys.orders, next);
    const kept = keepTickets(refs.current.tickets, next);
    if (kept.length !== refs.current.tickets.length) { refs.current.tickets = kept; setTickets(kept); if (keys) store.set(keys.tickets, kept); }
  }, [keys]);
  const putTickets = useCallback((next: LocalTicket[]) => { refs.current.tickets = next; setTickets(next); if (keys) store.set(keys.tickets, next); }, [keys]);
  const putActions = useCallback((next: KitchenAction[]) => { refs.current.actions = next; setActions(next); if (keys) store.set(keys.actions, next); }, [keys]);

  const load = useCallback(async () => {
    if (!id) return;
    try { putOrders(await api.openOrders(id)); setReachable(true); } catch (e) { if (e instanceof TypeError) setReachable(false); }
  }, [id, putOrders]);

  /** Sends cooks' taps the server hasn't got yet, oldest first. */
  const flush = useCallback(async () => {
    if (!id || refs.current.sending || !refs.current.actions.length) return;
    refs.current.sending = true;
    try {
      for (const a of [...refs.current.actions].sort((x, y) => x.at.localeCompare(y.at))) {
        try {
          const o = await api.kitchenStatus(id, a);
          refs.current.orders = refs.current.orders.map(x => (x.id === o.id ? o : x));
          putActions(refs.current.actions.filter(x => x !== a));
          setReachable(true);
        } catch (e) {
          if (e instanceof TypeError) { setReachable(false); break; }
          // 404: the till hasn't sent that order yet. Keep the tap for a day, then let it go.
          const keep = e instanceof ApiError && e.status === 404 && Date.now() - Date.parse(a.at) < 86_400_000;
          if (!keep) putActions(refs.current.actions.filter(x => x !== a));
        }
      }
    } finally { refs.current.sending = false; }
    putOrders(refs.current.orders);
  }, [id, putActions, putOrders]);

  // Saved state first, so a tablet that restarts offline still shows its tickets.
  useEffect(() => {
    if (!keys) return;
    Promise.all([store.get<Order[]>(keys.orders), store.get<LocalTicket[]>(keys.tickets), store.get<KitchenAction[]>(keys.actions), store.get<KitchenLinkInfo>(keys.link)])
      .then(([o, tk, a, link]) => {
        refs.current.tickets = tk ?? []; setTickets(tk ?? []);
        refs.current.actions = a ?? []; setActions(a ?? []);
        if (o) { refs.current.orders = o; setOrders(o); }
        if (link?.key) refs.current.key = link.key;
      });
  }, [keys]);

  // Live updates from the server, and a steady retry while anything is waiting.
  useEffect(() => {
    if (!id) return;
    load().then(flush);
    const hub = new HubConnectionBuilder().withUrl(withRestaurant(`${API_URL}/hubs/kitchen`), { accessTokenFactory: () => getToken() ?? '' }).withAutomaticReconnect().configureLogging(LogLevel.Warning).build();
    hub.on('orderChanged', (o: Order) => putOrders([o, ...refs.current.orders.filter(x => x.id !== o.id)]));
    hub.onreconnected(() => { setLive(true); hub.invoke('JoinOutlet', id); flush().then(load); });
    hub.onreconnecting(() => setLive(false));
    hub.onclose(() => setLive(false));
    hub.start().then(() => hub.invoke('JoinOutlet', id)).then(() => setLive(true)).catch(() => setLive(false));
    const timer = setInterval(() => { tick(n => n + 1); if (refs.current.actions.length) flush(); else if (hub.state !== 'Connected') load(); }, RETRY_MS);
    return () => { clearInterval(timer); hub.stop(); };
  }, [id, load, flush, putOrders]);

  // The Wi-Fi link: listen for tills, and tell the server where this tablet is so tills can find it.
  useEffect(() => {
    if (!id || !keys || !localLinkAvailable()) return;
    let stop = () => {};
    let cancelled = false;
    (async () => {
      let link: KitchenLinkInfo | null = null;
      try { link = await api.kitchenLink(id); await store.set(keys.link, link); } catch { link = await store.get<KitchenLinkInfo>(keys.link); }
      if (cancelled || !link?.key) { setLinkError(t('Connect to the internet once to set up the Wi-Fi link.')); return; }
      refs.current.key = link.key;
      const ip = await wifiAddress();
      if (cancelled) return;
      if (!ip) { setLinkError(t('Join the outlet Wi-Fi so tills can reach this tablet.')); return; }
      const address = `${ip}:${PORT}`;
      stop = listen(PORT, line => {
        const key = refs.current.key;
        if (!key) return JSON.stringify({ ok: false, error: 'not ready' });
        const r = readTicket(line, key, id);
        if ('error' in r) return JSON.stringify({ ok: false, error: r.error });
        if (!refs.current.tickets.some(x => x.clientOrderId === r.ticket.clientOrderId))
          putTickets([...refs.current.tickets, { ...r.ticket, receivedAt: new Date().toISOString() }]);
        return JSON.stringify({ ok: true });
      }, () => setLinkError(t('Could not open the Wi-Fi link on this tablet.')));
      setWifi(address); setLinkError(null);
      if (link.address !== address) api.setKitchenLink(id, address).then(l => store.set(keys.link, l)).catch(() => {});
    })();
    return () => { cancelled = true; stop(); };
  }, [id, keys, putTickets, t]);

  const tap = (card: Card) => {
    const step = nextStep(card.status);
    if (!step) return;
    putActions(addAction(refs.current.actions, card.orderId != null ? { orderId: card.orderId, status: step, at: new Date().toISOString() }
      : { clientOrderId: card.clientOrderId, status: step, at: new Date().toISOString() }));
    setServed(step === 'Served' ? { ...card, status: step } : null);
    flush();
  };
  // A tap still waiting to be sent is simply taken back; otherwise the server moves the order one step back.
  const back = async (card: Card) => {
    setServed(null);
    const waiting = refs.current.actions.some(a => (card.orderId != null && a.orderId === card.orderId) || (!!card.clientOrderId && a.clientOrderId === card.clientOrderId));
    if (waiting && !refs.current.sending) { putActions(undoAction(refs.current.actions, card, new Date().toISOString())); return; }
    if (!id || card.orderId == null) return;
    try { await api.stepBack(id, card.orderId, card.status); } catch (e) { Alert.alert(t('Not done'), e instanceof Error ? e.message : String(e)); }
    load();
  };
  useEffect(() => { if (!served) return; const x = setTimeout(() => setServed(null), 20_000); return () => clearTimeout(x); }, [served]);

  const shown = cards(orders, tickets, actions);
  const offline = !live && !reachable;
  const where = (card: Card) => {
    const o = card.order;
    if (o) return `${o.online ? `${t('Website')} · ` : ''}${o.tableName ? t('Table {name}', { name: o.tableName }) : o.channel ? `${o.channel} ${o.channelOrderId}` : t(TYPE_LABEL[o.type] ?? o.type)}`;
    const tk = card.ticket!;
    return tk.type === 'DineIn' && tk.label ? t('Table {name}', { name: tk.label }) : tk.label ?? t(TYPE_LABEL[tk.type] ?? tk.type);
  };

  return (
    <Screen title={t('Kitchen')}>
      <Text style={{ color: live ? c.ok : offline ? c.bad : c.mute, marginBottom: 6 }}>
        {live ? t('Live: new orders appear automatically') : offline ? t('Offline. Showing saved tickets; your taps are kept and sent when the internet is back.') : t('Not live. Pull the latest with Refresh.')}
      </Text>
      {actions.length > 0 && <Text style={{ color: c.mute, marginBottom: 6 }}>{actions.length === 1 ? t('1 tap waiting to send') : t('{n} taps waiting to send', { n: actions.length })}</Text>}
      <Text style={{ color: c.mute, marginBottom: 12 }}>
        {wifi ? t('Tills on this Wi-Fi can send orders here when the internet is down ({address}). Keep this screen open.', { address: wifi })
          : linkError ?? (localLinkAvailable() ? '' : t('The Wi-Fi link to tills works in the installed app, not in a browser.'))}
      </Text>
      {!live && <View style={{ marginBottom: 12 }}><Btn label={t('Refresh')} onPress={() => { flush().then(load); }} /></View>}
      {served && (
        <View style={[s.undo, { backgroundColor: c.card, borderColor: c.ok }]} accessibilityLiveRegion="polite">
          <Text style={{ color: c.ink, flex: 1, fontWeight: '700' }}>{served.order ? `#${served.order.number}` : served.ticket!.code} · {t('served')}</Text>
          <Btn small label={t('Undo')} onPress={() => back(served)} />
        </View>
      )}
      {has(outlet, 'Online') && <CateringCard />}
      {COLS.map(([status, label, action]) => {
        const list = shown.filter(x => x.status === status);
        return (
          <View key={status} style={[s.col, { backgroundColor: c.soft }]}>
            <Text style={[s.h, { color: c.ink }]}>{t(label)} · {list.length}</Text>
            {list.length === 0 && <Text style={{ color: c.mute }}>{t('No tickets.')}</Text>}
            {list.map(card => {
              const mins = Math.max(0, Math.floor((Date.now() - Date.parse(card.createdAt)) / 60000));
              const lines = card.order ? card.order.lines.map(l => ({ name: l.name, quantity: l.quantity })) : card.ticket!.lines;
              return (
                <View key={card.key} style={[s.ticket, { backgroundColor: c.card, borderColor: mins >= LATE_MIN ? c.bad : c.line, borderWidth: mins >= LATE_MIN ? 2 : 1 }]}>
                  <View style={s.meta}>
                    <Text style={{ color: c.ink, fontWeight: '800', fontSize: 18 }}>
                      {card.order ? `#${card.order.number}` : card.ticket!.code}{card.local ? ` · ${t('via Wi-Fi')}` : ''}
                    </Text>
                    <Text style={{ color: mins >= LATE_MIN ? c.bad : c.mute }}>{where(card)} · {t('{n} min', { n: mins })}</Text>
                  </View>
                  {lines.map((l, i) => <Text key={i} style={{ color: c.ink, fontSize: 16 }}>{l.quantity} × {l.name}</Text>)}
                  {card.pending && !card.local && <Text style={{ color: c.mute, marginTop: 4 }}>{t('Not sent yet')}</Text>}
                  <View style={{ marginTop: 10, flexDirection: 'row', gap: 8 }}>
                    {status !== 'New' && <Btn small label={t('Back')} onPress={() => back(card)} />}
                    <View style={{ flex: 1 }}><Btn primary small label={t(action)} onPress={() => tap(card)} /></View>
                  </View>
                </View>
              );
            })}
          </View>
        );
      })}
    </Screen>
  );
}

const s = StyleSheet.create({
  col: { borderRadius: radius.card, padding: 14, marginBottom: 14 },
  h: { fontSize: 18, fontFamily: fonts.bold, marginBottom: 10 },
  ticket: { borderRadius: radius.card, padding: 12, marginBottom: 10 },
  undo: { flexDirection: 'row', alignItems: 'center', gap: 8, padding: 10, borderRadius: radius.card, borderWidth: 2, marginBottom: 12 },
  meta: { flexDirection: 'row', justifyContent: 'space-between', alignItems: 'center', marginBottom: 6, flexWrap: 'wrap', gap: 4 },
});
