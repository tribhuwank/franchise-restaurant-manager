import { useCallback, useEffect, useState, type ReactNode } from 'react';
import { Alert, Modal, Pressable, ScrollView, StyleSheet, Text, TextInput, View } from 'react-native';
import { Btn, Screen } from '@/components/screen';
import { KitchenDeliveriesPanel } from '@/components/kitchen-deliveries';
import { ReorderPanel } from '@/components/reorder-panel';
import { api, money, WASTE_REASONS, type PurchaseOrder, type Stock, type Supplier, type WasteList, type WasteReason } from '@/lib/api';
import { useT } from '@/lib/i18n';
import { useOutlet } from '@/lib/outlet';
import { useSession } from '@/lib/session';
import { useColors } from '@/lib/theme';

const err = (e: unknown) => (e instanceof Error ? e.message : String(e));
const qty = (n: number) => String(Math.round(n * 1000) / 1000);

/** Stock levels, ordering to par from the central kitchen or a supplier, and the waste log. */
export default function StockScreen() {
  const c = useColors();
  const { t } = useT();
  const { outlet } = useOutlet();
  const { can } = useSession();
  const manager = can('Manager');
  const [stock, setStock] = useState<Stock[]>([]);
  const [pos, setPos] = useState<PurchaseOrder[]>([]);
  const [suppliers, setSuppliers] = useState<Supplier[]>([]);
  const [waste, setWaste] = useState<WasteList | null>(null);
  const [wasting, setWasting] = useState<Stock | null>(null);
  const [ordering, setOrdering] = useState<Stock | null>(null);
  const [levels, setLevels] = useState<Stock | null>(null);
  const [changed, setChanged] = useState(0);
  const [hasKitchen, setHasKitchen] = useState(false);

  const load = useCallback(() => {
    if (!outlet) return;
    api.stock(outlet.id).then(setStock).catch(() => {});
    api.waste(outlet.id).then(setWaste).catch(() => {});
    if (manager) {
      api.purchaseOrders(outlet.id).then(setPos).catch(() => {});
      api.suppliers(outlet.id).then(setSuppliers).catch(() => {});
    }
  }, [outlet, manager]);
  useEffect(load, [load]);

  if (!outlet) return <Screen title={t('Stock')}>{null}</Screen>;
  const open = (id: number) => pos.find(p => p.ingredientId === id && p.status === 'Ordered');
  const low = stock.filter(x => x.low).length;
  const sellers = (id: number) => suppliers.filter(s => s.prices.some(p => p.ingredientId === id));
  const order = (x: Stock) => {
    if (sellers(x.ingredientId).length) { setOrdering(x); return; }
    api.reorder(outlet.id, x.ingredientId).then(load).catch(e => Alert.alert(t('Not ordered'), err(e)));
  };
  const undo = (id: number) => api.undoWaste(outlet.id, id).then(load).catch(e => Alert.alert(t('Not done'), err(e)));
  const shown = waste?.entries ?? [];

  return (
    <Screen title={t('Stock')}>
      <Text style={{ color: c.mute, marginBottom: 12 }}>
        {low ? t('{n} items are at or below their reorder point.', { n: low }) : t('Everything is above its reorder point.')} {t('Stock goes down as orders go through the POS.')}
      </Text>
      <Btn label={t('Refresh')} onPress={() => { load(); setChanged(x => x + 1); }} />
      <KitchenDeliveriesPanel outletId={outlet.id} changed={changed} onChange={load} onLoaded={d => setHasKitchen(d.hasKitchen)} />
      {manager && <ReorderPanel outletId={outlet.id} changed={changed} onChange={load} />}

      <View style={[s.box, { backgroundColor: c.soft }]}>
        <Text style={[s.h, { color: c.ink }]}>{t('Thrown away today')} · {money(waste?.cost ?? 0, outlet.currency)}</Text>
        {shown.length === 0 && <Text style={{ color: c.mute }}>{t('Nothing logged today.')}</Text>}
        {shown.map(w => (
          <View key={w.id} style={[s.top, { opacity: w.undone ? 0.45 : 1, paddingVertical: 4 }]}>
            <Text style={{ color: c.ink, flex: 1 }}>
              {qty(w.quantity)} {w.unit} {w.ingredient} · {t(w.reason)}{w.note ? ` · ${w.note}` : ''}{'\n'}
              <Text style={{ color: c.mute }}>{w.loggedBy}{w.undone ? ` · ${t('taken back')}` : ''}</Text>
            </Text>
            <Text style={{ color: c.ink }}>{w.cost === null ? '—' : money(w.cost, w.currency)}</Text>
            {manager && !w.undone && <Text onPress={() => undo(w.id)} accessibilityRole="button" style={{ color: c.red, fontWeight: '600' }}>{t('Undo')}</Text>}
          </View>
        ))}
        {(waste?.unpricedEntries ?? 0) > 0 && <Text style={{ color: c.mute, marginTop: 4 }}>{t('— no supplier price yet, so not in the total.')}</Text>}
      </View>

      {stock.map(x => {
        const ratio = x.parLevel > 0 ? Math.min(x.quantity / x.parLevel, 1.4) / 1.4 : 0;
        const po = open(x.ingredientId);
        return (
          <View key={x.ingredientId} style={[s.row, { borderColor: c.line }]}>
            <View style={s.top}>
              <Text style={{ color: c.ink, fontWeight: '600', flex: 1 }}>{x.name}</Text>
              <Text style={{ color: x.low ? c.bad : c.ink }}>{qty(x.quantity)} {x.unit}</Text>
            </View>
            <View style={[s.track, { backgroundColor: c.soft }]}>
              <View style={{ width: `${ratio * 100}%`, height: '100%', borderRadius: 6, backgroundColor: x.low ? c.red : c.ok }} />
              <View style={[s.par, { left: `${100 / 1.4}%`, backgroundColor: c.ink }]} />
            </View>
            <View style={[s.top, { flexWrap: 'wrap' }]}>
              {manager && (x.drafted > 0 && !po
                ? <Text style={{ color: c.mute, alignSelf: 'center' }}>{t('In a draft order')}</Text>
                : po && po.supplierId === null && hasKitchen
                ? <Text style={{ color: c.mute, alignSelf: 'center' }}>{t('On order from the central kitchen')}</Text>
                : po
                ? <Btn small label={t('Receive {n} {unit} from {from}', { n: qty(po.quantity), unit: x.unit, from: t(po.supplier) })}
                    onPress={() => api.receive(outlet.id, po.id).then(load).catch(e => Alert.alert(t('Not done'), err(e)))} />
                : <Btn small label={t('Order to par')} disabled={x.quantity >= x.parLevel} onPress={() => order(x)} />)}
              <Btn small label={t('Thrown away')} disabled={x.quantity <= 0} onPress={() => setWasting(x)} />
              {manager && <Btn small label={t('Levels')} onPress={() => setLevels(x)} />}
            </View>
          </View>
        );
      })}

      {wasting && <WasteSheet item={wasting} outletId={outlet.id} onClose={() => setWasting(null)} onSaved={() => { setWasting(null); load(); }} />}
      {levels && <LevelsSheet item={levels} outletId={outlet.id} onClose={() => setLevels(null)} onSaved={() => { setLevels(null); load(); }} />}
      {ordering && <OrderSheet item={ordering} outletId={outlet.id} suppliers={sellers(ordering.ingredientId)} currency={outlet.currency}
        onClose={() => setOrdering(null)} onSaved={() => { setOrdering(null); load(); }} />}
    </Screen>
  );
}

function WasteSheet({ item, outletId, onClose, onSaved }: { item: Stock; outletId: number; onClose: () => void; onSaved: () => void }) {
  const c = useColors();
  const { t } = useT();
  const [amount, setAmount] = useState('');
  const [reason, setReason] = useState<WasteReason | null>(null);
  const [note, setNote] = useState('');
  const [busy, setBusy] = useState(false);
  const n = Number(amount.replace(',', '.'));
  const ok = n > 0 && n <= item.quantity && reason !== null && (reason !== 'Other' || note.trim() !== '');

  async function save() {
    if (!reason) return;
    setBusy(true);
    try { await api.logWaste(outletId, { ingredientId: item.ingredientId, quantity: n, reason, note: note.trim() || undefined }); onSaved(); }
    catch (e) { Alert.alert(t('Not saved'), err(e)); }
    finally { setBusy(false); }
  }

  return (
    <Sheet title={t('Thrown away: {name}', { name: item.name })} onClose={onClose}>
      <Text style={{ color: c.mute }}>{t('{n} {unit} in stock. It comes off stock and counts as waste.', { n: qty(item.quantity), unit: item.unit })}</Text>
      <View style={[s.top, { alignItems: 'center' }]}>
        <TextInput value={amount} onChangeText={setAmount} keyboardType="decimal-pad" placeholder="0" placeholderTextColor={c.mute}
          accessibilityLabel={t('How much')} style={[s.input, { color: c.ink, borderColor: c.line, backgroundColor: c.card }]} />
        <Text style={{ color: c.ink, fontSize: 16 }}>{item.unit}</Text>
      </View>
      {n > item.quantity && <Text style={{ color: c.bad }}>{t('More than is in stock.')}</Text>}
      <Text style={{ color: c.ink, fontWeight: '600' }}>{t('Why?')}</Text>
      <View style={[s.top, { flexWrap: 'wrap' }]}>
        {WASTE_REASONS.map(r => (
          <Pressable key={r} onPress={() => setReason(r)} accessibilityRole="radio" accessibilityState={{ checked: reason === r }}
            style={[s.chip, { backgroundColor: reason === r ? c.red : c.soft }]}>
            <Text style={{ color: reason === r ? c.bg : c.ink, fontWeight: '600' }}>{t(r)}</Text>
          </Pressable>
        ))}
      </View>
      <TextInput value={note} onChangeText={setNote} maxLength={200} placeholder={reason === 'Other' ? t('What happened?') : t('Note (optional)')}
        placeholderTextColor={c.mute} accessibilityLabel={t('Note')} style={[s.input, { color: c.ink, borderColor: c.line, backgroundColor: c.card }]} />
      <Btn primary label={busy ? t('Saving…') : t('Log waste')} disabled={!ok || busy} onPress={save} />
    </Sheet>
  );
}

function OrderSheet({ item, outletId, suppliers, currency, onClose, onSaved }: {
  item: Stock; outletId: number; suppliers: Supplier[]; currency: string; onClose: () => void; onSaved: () => void;
}) {
  const c = useColors();
  const { t } = useT();
  const [busy, setBusy] = useState(false);
  const need = Math.ceil(item.parLevel - item.quantity);
  const price = (sup: Supplier) => sup.prices.find(p => p.ingredientId === item.ingredientId)!.unitPrice;
  const byPrice = [...suppliers].sort((a, b) => price(a) - price(b));

  async function order(supplierId?: number) {
    setBusy(true);
    try { await api.reorder(outletId, item.ingredientId, supplierId); onSaved(); }
    catch (e) { Alert.alert(t('Not ordered'), err(e)); }
    finally { setBusy(false); }
  }

  return (
    <Sheet title={t('Order {n} {unit} of {name}', { n: need, unit: item.unit, name: item.name })} onClose={onClose}>
      <Text style={{ color: c.mute }}>{t('Brings it up to par. Pick who supplies it.')}</Text>
      {byPrice.map((sup, i) => (
        <Pressable key={sup.id} disabled={busy} onPress={() => order(sup.id)} accessibilityRole="button"
          style={({ pressed }) => [s.option, { backgroundColor: c.soft, opacity: pressed ? 0.8 : 1 }]}>
          <View style={s.top}>
            <Text style={{ color: c.ink, fontWeight: '700', flex: 1 }}>{sup.name}{i === 0 && byPrice.length > 1 ? ` · ${t('cheapest')}` : ''}</Text>
            <Text style={{ color: c.ink, fontWeight: '700' }}>{money(price(sup) * need, currency)}</Text>
          </View>
          <Text style={{ color: c.mute }}>
            {money(price(sup), currency)}/{item.unit} · {sup.leadDays === 1 ? t('next day') : t('{n} days', { n: sup.leadDays })}{sup.phone ? ` · ${sup.phone}` : ''}
          </Text>
        </Pressable>
      ))}
      <Btn label={t('From the central kitchen')} disabled={busy} onPress={() => order()} />
    </Sheet>
  );
}

/** Par level (what an order tops up to) and reorder point (when the app drafts an order). */
function LevelsSheet({ item, outletId, onClose, onSaved }: { item: Stock; outletId: number; onClose: () => void; onSaved: () => void }) {
  const c = useColors();
  const { t } = useT();
  const [par, setPar] = useState(qty(item.parLevel));
  const [at, setAt] = useState(qty(item.reorderAt));
  const p = Number(par.replace(',', '.')), a = Number(at.replace(',', '.'));
  async function save() {
    try { await api.setStockLevels(outletId, item.ingredientId, p, at.trim() ? a : null); onSaved(); }
    catch (e) { Alert.alert(t('Not saved'), err(e)); }
  }
  const field = (label: string, v: string, set: (x: string) => void) => (
    <View style={[s.top, { alignItems: 'center' }]}>
      <Text style={{ color: c.ink, flex: 1 }}>{label}</Text>
      <TextInput value={v} onChangeText={set} keyboardType="decimal-pad" accessibilityLabel={label}
        style={[s.input, { flex: 0, width: 110, color: c.ink, borderColor: c.line, backgroundColor: c.card }]} />
      <Text style={{ color: c.ink }}>{item.unit}</Text>
    </View>
  );
  return (
    <Sheet title={item.name} onClose={onClose}>
      {field(t('Par level (order up to)'), par, setPar)}
      {field(t('Reorder point'), at, setAt)}
      <Text style={{ color: c.mute }}>{t('When stock falls to the reorder point, the app drafts an order up to par. Leave it empty for 40% of par.')}</Text>
      <Btn primary label={t('Save')} disabled={!(p >= 0) || (at.trim() !== '' && !(a >= 0 && (a < p || p === 0)))} onPress={save} />
    </Sheet>
  );
}

function Sheet({ title, onClose, children }: { title: string; onClose: () => void; children: ReactNode }) {
  const c = useColors();
  const { t } = useT();
  return (
    <Modal animationType="slide" presentationStyle="pageSheet" onRequestClose={onClose}>
      <ScrollView style={{ backgroundColor: c.bg }} contentContainerStyle={{ padding: 20, gap: 12, paddingBottom: 60 }} keyboardShouldPersistTaps="handled">
        <View style={s.top}>
          <Text style={{ color: c.ink, fontSize: 22, fontWeight: '800', flex: 1 }}>{title}</Text>
          <Text onPress={onClose} accessibilityRole="button" style={{ color: c.red, fontSize: 16, fontWeight: '600' }}>{t('Close')}</Text>
        </View>
        {children}
      </ScrollView>
    </Modal>
  );
}

const s = StyleSheet.create({
  row: { paddingVertical: 12, borderBottomWidth: 1, gap: 8 },
  top: { flexDirection: 'row', gap: 8 },
  track: { height: 18, borderRadius: 6, position: 'relative' },
  par: { position: 'absolute', top: -3, bottom: -3, width: 2 },
  box: { borderRadius: 14, padding: 14, marginVertical: 14, gap: 2 },
  h: { fontSize: 17, fontWeight: '800', marginBottom: 6 },
  chip: { minHeight: 40, paddingHorizontal: 12, borderRadius: 10, justifyContent: 'center' },
  input: { flex: 1, minHeight: 48, borderWidth: 1, borderRadius: 10, paddingHorizontal: 12, fontSize: 16 },
  option: { padding: 14, borderRadius: 12, gap: 4 },
});
