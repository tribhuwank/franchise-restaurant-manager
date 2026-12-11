import { useEffect, useMemo, useState } from 'react';
import { Alert, Pressable, StyleSheet, Text, TextInput, View } from 'react-native';
import { Btn, Screen } from '@/components/screen';
import { useNetworkState } from 'expo-network';
import { PaymentSheet } from '@/components/payment-sheet';
import { InvoiceSheet } from '@/components/invoice-sheet';
import { emptyOffer, OfferPanel, priceOffer, useDiscounts, type OfferState } from '@/components/offer-panel';
import { api, billPreview, IMMEDIATE, money, type Channel, type MenuItem, type Order, type OrderType } from '@/lib/api';
import { shortCode, useOutbox } from '@/lib/outbox';
import { store } from '@/lib/store';
import { printReceipt } from '@/lib/print';
import { Redirect, useFocusEffect, useLocalSearchParams, useRouter } from 'expo-router';
import { useCallback } from 'react';
import { loadPrinter, type PrinterSettings } from '@/lib/printer';
import { useOutlet } from '@/lib/outlet';
import { useSession } from '@/lib/session';
import { useColors } from '@/lib/theme';

const TYPES: [OrderType, string][] = [['DineIn', 'Dine in'], ['Takeaway', 'Takeaway'], ['Delivery', 'Delivery']];

export default function Pos() {
  const { can } = useSession();
  // Cooks open on the kitchen display; the POS tab is hidden for them.
  if (!can('Manager', 'Cashier')) return <Redirect href="/kitchen" />;
  return <PosScreen />;
}

function PosScreen() {
  const c = useColors();
  const { outlet } = useOutlet();
  const [menu, setMenu] = useState<MenuItem[]>([]);
  const [cat, setCat] = useState<string | null>(null);
  const [cart, setCart] = useState<Record<number, number>>({});
  const [type, setType] = useState<OrderType>('DineIn');
  const [pay, setPay] = useState('Cash');
  const [busy, setBusy] = useState(false);
  const [note, setNote] = useState<string | null>(null);
  const outbox = useOutbox();
  const discounts = useDiscounts(outlet?.id);
  const [offer, setOffer] = useState<OfferState>(emptyOffer);
  // Delivery app orders: the app has been paid, so there's no payment to take here.
  const [channels, setChannels] = useState<Channel[]>([]);
  const [channel, setChannel] = useState<string | null>(null);
  const [channelOrderId, setChannelOrderId] = useState('');
  const [last, setLast] = useState<{ outletId: number; id: number; number: number } | null>(null);
  const [paying, setPaying] = useState<Order | null>(null);
  const [invoicing, setInvoicing] = useState(false);
  const router = useRouter();
  // Opened from the Tables tab: this order is a round for that table, paid later on its bill.
  const params = useLocalSearchParams<{ tab?: string; table?: string }>();
  const tabId = params.tab ? Number(params.tab) : undefined;
  const leaveTable = () => router.setParams({ tab: undefined, table: undefined });
  const [printer, setPrinter] = useState<PrinterSettings | null>(null);
  useFocusEffect(useCallback(() => { loadPrinter().then(setPrinter); }, []));
  // Prints the receipt for a paid order when the printer is set to print every order. Cash orders can open the drawer.
  const autoPrint = (o: { outletId: number; id: number; paymentMethod: string }) => {
    if (printer?.autoPrint) printReceipt(o.outletId, o.id, { openDrawer: o.paymentMethod === 'Cash' })
      .catch(e => Alert.alert('Receipt not printed', e instanceof Error ? e.message : String(e)));
  };
  // Wallets and UPI need the internet to confirm the payment, so only cash and card are offered offline.
  const net = useNetworkState();
  const offline = net.isConnected === false || !outbox.online;
  useEffect(() => { if (offline && !IMMEDIATE.includes(pay)) setPay('Cash'); }, [offline, pay]);

  useEffect(() => {
    if (!outlet) return;
    setCart({}); setPay('Cash'); setNote(null); setOffer(emptyOffer);
    // Show the saved menu at once, then refresh it from the server when it can be reached.
    const key = `franchise.menu.${outlet.id}`;
    const use = (m: MenuItem[]) => { setMenu(m); setCat(c => (c && m.some(x => x.category === c) ? c : m[0]?.category ?? null)); };
    store.get<MenuItem[]>(key).then(m => { if (m) use(m); });
    setChannel(null); setChannelOrderId('');
    const ck = `franchise.channels.${outlet.id}`;
    store.get<Channel[]>(ck).then(x => { if (x) setChannels(x); });
    api.channels(outlet.id).then(x => { setChannels(x); store.set(ck, x); }).catch(() => {});
    api.menu(outlet.id).then(m => { use(m); store.set(key, m); }).catch(() => {});
  }, [outlet]);

  const cats = useMemo(() => [...new Set(menu.map(m => m.category))], [menu]);
  const lines = Object.entries(cart).map(([id, qty]) => ({ item: menu.find(m => m.id === +id)!, qty })).filter(l => l.item);
  const sum = lines.reduce((a, l) => a + l.item.price * l.qty, 0);
  if (!outlet) return <Screen title="New order">{null}</Screen>;
  // Table rounds carry no offers: those go on the table's bill.
  const fromApp = !tabId && type === 'Delivery' && channel ? channels.find(x => x.code === channel) ?? null : null;
  const priced = priceOffer(tabId || fromApp ? emptyOffer : offer, discounts, sum);
  const bill = billPreview(outlet.countryCode, sum - priced.discount);
  const add = (id: number, d: number) => setCart(cur => {
    const n = (cur[id] ?? 0) + d;
    const next = { ...cur };
    if (n > 0) next[id] = n; else delete next[id];
    return next;
  });

  async function send() {
    if (!outlet) return;
    setBusy(true);
    try {
      const o = await outbox.submit(outlet.id,
        fromApp
          ? { type: 'Delivery', paymentMethod: fromApp.code, channel: fromApp.code, channelOrderId: channelOrderId.trim(), lines: lines.map(l => ({ menuItemId: l.item.id, quantity: l.qty })) }
          : { type: tabId ? 'DineIn' : type, paymentMethod: tabId ? 'Tab' : pay, tabId, lines: lines.map(l => ({ menuItemId: l.item.id, quantity: l.qty })), ...priced.fields },
        { summary: lines.map(l => ({ name: l.item.name, quantity: l.qty })), total: bill.total, currency: outlet.currency });
      setCart({});
      setOffer(emptyOffer);
      setChannelOrderId('');
      if (tabId) {
        const table = params.table;
        leaveTable();
        setLast(null);
        setNote(o ? `Round for table ${table} sent to the kitchen.` : `Round for table ${table} saved on this phone. It goes to the kitchen when the connection is back.`);
        router.navigate({ pathname: '/tables', params: { open: String(tabId) } });
        return;
      }
      if (o?.status === 'AwaitingPayment') { setPaying(o); setNote(null); setLast(null); return; }
      setLast(o ? { outletId: o.outletId, id: o.id, number: o.number } : null);
      if (o) autoPrint(o);
      setNote(o
        ? `Order #${o.number} sent to the kitchen · ${money(o.total, o.currency)} by ${o.paymentMethod}${o.pointsEarned ? ` · ${o.pointsEarned} points earned` : ''}`
        : 'Saved on this phone. It goes to the kitchen as soon as the connection is back.');
    } catch (e) {
      Alert.alert('Order not saved', e instanceof Error ? e.message : String(e));
    } finally { setBusy(false); }
  }

  return (
    <Screen title={tabId ? `Table ${params.table}` : 'New order'}>
      {tabId && (
        <View style={[s.outbox, { borderColor: c.ink, backgroundColor: c.soft }]}>
          <Text style={{ color: c.ink, fontWeight: '700' }}>Adding a round to table {params.table}. It goes to the kitchen now and is paid on the table's bill.</Text>
          <Text onPress={leaveTable} accessibilityRole="link" style={{ color: c.red, marginTop: 6, fontWeight: '600' }}>Back to a counter order</Text>
        </View>
      )}
      {note && <Text style={[s.note, { color: c.ok }]}>{note}</Text>}
      {last && (
        <View style={{ marginBottom: 12, gap: 8 }}>
          <Btn label={`Print receipt for #${last.number}`} onPress={() =>
            printReceipt(last.outletId, last.id).catch(e => Alert.alert('Not printed', e instanceof Error ? e.message : String(e)))} />
          <Btn label={`Tax invoice for #${last.number}`} onPress={() => setInvoicing(true)} />
        </View>
      )}
      {last && invoicing && <InvoiceSheet outletId={last.outletId} orderId={last.id} orderNumber={last.number}
        countryCode={outlet.countryCode} onClose={() => setInvoicing(false)} />}
      <Text onPress={() => router.push('/printer')} accessibilityRole="link" style={{ color: c.mute, marginBottom: 8 }}>
        🖨 {printer ? `${printer.name}${printer.autoPrint ? ' · prints every order' : ''}` : 'No receipt printer · set one up'}
      </Text>
      <OutboxPanel outletId={outlet.id} />
      <View style={s.row}>
        {cats.map(k => (
          <Pressable key={k} onPress={() => setCat(k)} style={[s.pill, { backgroundColor: k === cat ? c.ink : c.soft }]}>
            <Text style={{ color: k === cat ? c.bg : c.ink, fontWeight: '600' }}>{k}</Text>
          </Pressable>
        ))}
      </View>
      <View style={s.grid}>
        {menu.filter(m => m.category === cat).map(m => (
          <Pressable key={m.id} disabled={!m.available} onPress={() => add(m.id, 1)}
            style={({ pressed }) => [s.item, { backgroundColor: c.soft, opacity: !m.available ? 0.4 : pressed ? 0.75 : 1 }]}>
            <Text style={{ color: c.ink, fontSize: 16, fontWeight: '600' }}>{m.name}</Text>
            <Text style={{ color: c.mute }}>{m.available ? money(m.price, m.currency) : 'Not sold here'}</Text>
            {cart[m.id] ? <Text style={[s.badge, { backgroundColor: c.red }]}>{cart[m.id]}</Text> : null}
          </Pressable>
        ))}
      </View>

      <View style={[s.cart, { backgroundColor: c.soft }]}>
        <Text style={[s.h, { color: c.ink }]}>Current order</Text>
        {!tabId && <View style={s.row}>{TYPES.map(([k, l]) => <Seg key={k} label={l} on={type === k} onPress={() => setType(k)} />)}</View>}
        {!tabId && type === 'Delivery' && channels.length > 0 && (
          <View style={{ marginBottom: 8 }}>
            <View style={[s.row, { flexWrap: 'wrap' }]}>
              <Seg label="Our delivery" on={!channel} onPress={() => setChannel(null)} />
              {channels.map(x => <Seg key={x.code} label={x.name} on={channel === x.code} onPress={() => setChannel(x.code)} />)}
            </View>
            {fromApp && <TextInput value={channelOrderId} onChangeText={setChannelOrderId} placeholder={`${fromApp.name} order number`}
              placeholderTextColor={c.mute} accessibilityLabel="Delivery app order number" autoCapitalize="characters"
              style={{ minHeight: 44, borderWidth: 1, borderColor: c.line, borderRadius: 10, paddingHorizontal: 12, fontSize: 16, color: c.ink, backgroundColor: c.card }} />}
          </View>
        )}
        {lines.length === 0 && <Text style={{ color: c.mute, paddingVertical: 12 }}>Tap items to add them.</Text>}
        {lines.map(l => (
          <View key={l.item.id} style={s.line}>
            <Text style={{ color: c.ink, flex: 1 }}>{l.item.name}</Text>
            <Btn small label="−" onPress={() => add(l.item.id, -1)} />
            <Text style={{ color: c.ink, width: 28, textAlign: 'center' }}>{l.qty}</Text>
            <Btn small label="+" onPress={() => add(l.item.id, 1)} />
            <Text style={{ color: c.ink, width: 80, textAlign: 'right' }}>{money(l.item.price * l.qty, outlet.currency)}</Text>
          </View>
        ))}
        <View style={s.total}>
          <Text style={[s.h, { color: c.ink }]}>Total</Text>
          <Text style={[s.h, { color: c.ink }]}>{money(bill.total, outlet.currency)}</Text>
        </View>
        <Text style={{ color: c.mute, marginBottom: 12 }}>{bill.taxNote}</Text>
        {fromApp && <Text style={{ color: c.mute, marginBottom: 8 }}>Paid through {fromApp.name}.{fromApp.collectsTax ? ` ${fromApp.name} pays the GST on this order.` : ''}</Text>}
        {!tabId && !fromApp && <>
          <OfferPanel outlet={outlet} discounts={discounts} menuSum={sum} offer={offer} onChange={setOffer} offline={offline} />
          <Text style={{ color: c.ink, fontWeight: '600', marginBottom: 6 }}>Payment</Text>
          <View style={[s.row, { flexWrap: 'wrap' }]}>
            {outlet.paymentMethods.map(p => <Seg key={p} label={p} on={pay === p} disabled={offline && !IMMEDIATE.includes(p)} onPress={() => setPay(p)} />)}
          </View>
          {offline && <Text style={{ color: c.mute, marginBottom: 8 }}>Offline: cash and card only.</Text>}
        </>}
        <View style={[s.row, { marginTop: 12 }]}>
          <Btn label="Clear" onPress={() => setCart({})} disabled={!lines.length || busy} />
          <View style={{ flex: 1 }}><Btn primary label={busy ? 'Sending…' : tabId ? 'Send round to kitchen' : fromApp ? `Send ${fromApp.name} order to kitchen` : IMMEDIATE.includes(pay) ? 'Send to kitchen' : `Take payment by ${pay}`} onPress={send}
            disabled={!lines.length || busy || (fromApp ? !channelOrderId.trim() : !tabId && offline && !IMMEDIATE.includes(pay))} /></View>
        </View>
      </View>
      {paying && <PaymentSheet order={paying} methods={outlet.paymentMethods} onDone={o => {
        setPaying(null);
        if (o.status === 'Cancelled') { setNote(`Order #${o.number} cancelled.`); return; }
        setLast({ outletId: o.outletId, id: o.id, number: o.number });
        autoPrint(o);
        setNote(`Order #${o.number} paid by ${o.paymentMethod} and sent to the kitchen · ${money(o.total, o.currency)}`);
      }} />}
    </Screen>
  );
}

/** Orders still on this phone: waiting for a connection, or refused by the server and needing a decision. */
function OutboxPanel({ outletId }: { outletId: number }) {
  const c = useColors();
  const { pending, online, retryNow, discard } = useOutbox();
  const mine = pending.filter(p => p.outletId === outletId);
  if (!mine.length) return null;
  const waiting = mine.filter(p => p.state === 'waiting').length;
  return (
    <View style={[s.outbox, { borderColor: c.red, backgroundColor: c.soft }]}>
      <Text style={{ color: c.ink, fontWeight: '700', marginBottom: 6 }}>
        {waiting ? `${waiting} ${waiting === 1 ? 'order' : 'orders'} waiting to send${online ? '' : ' · offline'}` : 'Orders that need attention'}
      </Text>
      {mine.map(p => (
        <View key={p.clientOrderId} style={s.line}>
          <Text style={{ color: p.state === 'failed' ? c.bad : c.ink, flex: 1 }}>
            {shortCode(p.clientOrderId)} · {p.summary.map(x => `${x.quantity}× ${x.name}`).join(', ')} · {money(p.total, p.currency)}
            {p.error ? `\n${p.error}` : ''}
          </Text>
          {p.state === 'failed' && <Btn small label="Discard" onPress={() => discard(p.clientOrderId)} />}
        </View>
      ))}
      <View style={{ marginTop: 8 }}><Btn small label="Send now" onPress={retryNow} /></View>
    </View>
  );
}

function Seg({ label, on, onPress, disabled }: { label: string; on: boolean; onPress: () => void; disabled?: boolean }) {
  const c = useColors();
  return (
    <Pressable onPress={onPress} disabled={disabled} accessibilityState={{ selected: on, disabled }}
      style={[s.seg, { backgroundColor: on ? c.ink : c.card, opacity: disabled ? 0.4 : 1 }]}>
      <Text style={{ color: on ? c.bg : c.ink, fontWeight: '600', fontSize: 14 }}>{label}</Text>
    </Pressable>
  );
}

const s = StyleSheet.create({
  note: { fontWeight: '600', marginBottom: 12 },
  outbox: { borderWidth: 1, borderRadius: 12, padding: 12, marginBottom: 14 },
  row: { flexDirection: 'row', gap: 8, marginBottom: 12 },
  pill: { paddingHorizontal: 16, minHeight: 40, justifyContent: 'center', borderRadius: 10 },
  grid: { flexDirection: 'row', flexWrap: 'wrap', gap: 10 },
  item: { width: '48%', minHeight: 92, padding: 14, borderRadius: 14, justifyContent: 'space-between' },
  badge: { position: 'absolute', top: 8, right: 8, color: '#fff', fontWeight: '800', minWidth: 24, textAlign: 'center', borderRadius: 12, overflow: 'hidden', paddingHorizontal: 6 },
  cart: { marginTop: 20, padding: 16, borderRadius: 16 },
  h: { fontSize: 20, fontWeight: '800', marginBottom: 10 },
  line: { flexDirection: 'row', alignItems: 'center', gap: 6, paddingVertical: 4 },
  total: { flexDirection: 'row', justifyContent: 'space-between', marginTop: 12 },
  seg: { minHeight: 40, paddingHorizontal: 12, borderRadius: 10, justifyContent: 'center' },
});
