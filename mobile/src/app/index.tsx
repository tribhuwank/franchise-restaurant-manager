import { useEffect, useMemo, useState } from 'react';
import { Alert, Pressable, StyleSheet, Text, View } from 'react-native';
import { Btn, Screen } from '@/components/screen';
import { api, billPreview, money, type MenuItem, type OrderType } from '@/lib/api';
import { Redirect } from 'expo-router';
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

  useEffect(() => {
    if (!outlet) return;
    setCart({}); setPay('Cash'); setNote(null);
    api.menu(outlet.id).then(m => { setMenu(m); setCat(m[0]?.category ?? null); }).catch(e => setNote(String(e.message ?? e)));
  }, [outlet]);

  const cats = useMemo(() => [...new Set(menu.map(m => m.category))], [menu]);
  const lines = Object.entries(cart).map(([id, qty]) => ({ item: menu.find(m => m.id === +id)!, qty })).filter(l => l.item);
  const sum = lines.reduce((a, l) => a + l.item.price * l.qty, 0);
  if (!outlet) return <Screen title="New order">{null}</Screen>;
  const bill = billPreview(outlet.countryCode, sum);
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
      const o = await api.placeOrder(outlet.id, type, pay, lines.map(l => ({ menuItemId: l.item.id, quantity: l.qty })));
      setCart({});
      setNote(`Order #${o.number} sent to the kitchen · ${money(o.total, o.currency)} by ${o.paymentMethod}`);
    } catch (e) {
      Alert.alert('Order not sent', e instanceof Error ? e.message : String(e));
    } finally { setBusy(false); }
  }

  return (
    <Screen title="New order">
      {note && <Text style={[s.note, { color: c.ok }]}>{note}</Text>}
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
        <View style={s.row}>{TYPES.map(([k, l]) => <Seg key={k} label={l} on={type === k} onPress={() => setType(k)} />)}</View>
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
        <Text style={{ color: c.ink, fontWeight: '600', marginBottom: 6 }}>Payment</Text>
        <View style={[s.row, { flexWrap: 'wrap' }]}>{outlet.paymentMethods.map(p => <Seg key={p} label={p} on={pay === p} onPress={() => setPay(p)} />)}</View>
        <View style={[s.row, { marginTop: 12 }]}>
          <Btn label="Clear" onPress={() => setCart({})} disabled={!lines.length || busy} />
          <View style={{ flex: 1 }}><Btn primary label={busy ? 'Sending…' : 'Send to kitchen'} onPress={send} disabled={!lines.length || busy} /></View>
        </View>
      </View>
    </Screen>
  );
}

function Seg({ label, on, onPress }: { label: string; on: boolean; onPress: () => void }) {
  const c = useColors();
  return (
    <Pressable onPress={onPress} accessibilityState={{ selected: on }}
      style={[s.seg, { backgroundColor: on ? c.ink : c.card }]}>
      <Text style={{ color: on ? c.bg : c.ink, fontWeight: '600', fontSize: 14 }}>{label}</Text>
    </Pressable>
  );
}

const s = StyleSheet.create({
  note: { fontWeight: '600', marginBottom: 12 },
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
