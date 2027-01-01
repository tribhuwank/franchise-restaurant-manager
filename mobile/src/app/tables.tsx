import { useCallback, useEffect, useState, type ReactNode } from 'react';
import { Alert, Pressable, StyleSheet, View } from 'react-native';
import { Switch } from '@/components/switch';
import { Text, TextInput } from '@/components/text';
import { useFocusEffect, useLocalSearchParams, useRouter } from 'expo-router';
import { Btn, Choice, Screen, Sheet, Tabs } from '@/components/screen';
import { PaymentSheet } from '@/components/payment-sheet';
import { BookingsPanel } from '@/components/bookings-panel';
import { emptyOffer, OfferPanel, priceOffer, useDiscounts, type OfferState } from '@/components/offer-panel';
import { EXTRA_METHODS, extraFields, extraReady, noExtra, PayExtra, type Extra } from '@/components/pay-extra';
import { api, billPreview, IMMEDIATE, money, type Order, type Tab, type TableInfo } from '@/lib/api';
import { printReceipt } from '@/lib/print';
import { useT } from '@/lib/i18n';
import { useOutlet } from '@/lib/outlet';
import { useSession } from '@/lib/session';
import { fonts, radius, useColors } from '@/lib/theme';

const REFRESH_MS = 20_000;
const STATUS: Record<string, string> = { New: 'new', Preparing: 'preparing', Ready: 'ready', Served: 'served', Cancelled: 'cancelled', AwaitingPayment: 'waiting' };
const err = (e: unknown) => (e instanceof Error ? e.message : String(e));

/** Floor plan of the outlet's tables. Tap a free table to seat guests, or a busy one to add a round or take the bill. */
export default function Tables() {
  const c = useColors();
  const { outlet } = useOutlet();
  const params = useLocalSearchParams<{ open?: string }>();
  const router = useRouter();
  const [tables, setTables] = useState<TableInfo[]>([]);
  const [seating, setSeating] = useState<TableInfo | null>(null);
  const [tabId, setTabId] = useState<number | null>(null);
  const [error, setError] = useState<string | null>(null);
  const { t } = useT();
  const { user } = useSession();
  const manager = user?.role === 'Manager';
  const [qr, setQr] = useState<boolean | null>(null);
  const [view, setView] = useState<'floor' | 'bookings'>('floor');
  // Food the kitchen has finished for a table, for whoever carries it out.
  const [ready, setReady] = useState<Order[]>([]);

  const load = useCallback(() => {
    if (!outlet) return;
    api.tables(outlet.id).then(t => { setTables(t); setError(null); }).catch(e => setError(err(e)));
    api.openOrders(outlet.id).then(o => setReady(o.filter(x => x.kind === 'TabRound' && x.status === 'Ready'))).catch(() => {});
  }, [outlet]);
  useEffect(() => {
    if (outlet && manager) api.qrOrdering(outlet.id).then(x => setQr(x.qrOrdering)).catch(() => setQr(null));
  }, [outlet, manager]);
  const seen = (tableId: number) => { if (outlet) api.callDone(outlet.id, tableId).then(load).catch(e => setError(err(e))); };
  const served = (o: Order) => { if (outlet) api.advance(outlet.id, o.id, 'Ready').then(load).catch(e => setError(err(e))); };
  const switchQr = (on: boolean) => { if (outlet) api.setQrOrdering(outlet.id, on).then(() => setQr(on)).catch(e => setError(err(e))); };
  useFocusEffect(useCallback(() => {
    load();
    const t = setInterval(load, REFRESH_MS);
    return () => clearInterval(t);
  }, [load]));
  // Back from the POS after sending a round: show that table again.
  useEffect(() => {
    if (params.open) { setTabId(Number(params.open)); router.setParams({ open: undefined }); }
  }, [params.open, router]);
  useEffect(() => { setTabId(null); }, [outlet?.id]);

  if (!outlet) return <Screen title={t('Tables')}>{null}</Screen>;
  const areas = [...new Set(tables.filter(t => t.active).map(t => t.area ?? ''))];
  const busy = tables.filter(t => t.tab).length;
  const calls = tables.filter(x => x.tab && x.call);

  return (
    <Screen title={t('Tables')}>
      {error && <Text style={{ color: c.bad, marginBottom: 8 }}>{error}</Text>}
      <Tabs value={view} onChange={setView} options={[['floor', t('Floor')], ['bookings', t('Bookings and waitlist')]]} />
      {view === 'bookings' ? <BookingsPanel tables={tables} manager={manager} onSeated={load} /> : <>
      <Text style={{ color: c.mute, marginBottom: 12 }}>{t('{busy} of {all} tables have guests.', { busy, all: tables.filter(x => x.active).length })}</Text>
      {calls.map(x => (
        <View key={x.id} style={[s.call, { backgroundColor: c.card, borderColor: c.red }]} accessibilityLiveRegion="polite">
          <Text style={{ color: c.ink, fontWeight: '700', flex: 1 }}>
            🔔 {x.call === 'bill' ? t('{name} would like the bill.', { name: x.name }) : t('{name} is asking for staff.', { name: x.name })}
          </Text>
          <Btn label={t('Seen')} small onPress={() => seen(x.id)} />
        </View>
      ))}
      {ready.map(o => (
        <View key={o.id} style={[s.call, { backgroundColor: c.card, borderColor: c.ok }]} accessibilityLiveRegion="polite">
          <View style={{ flex: 1 }}>
            <Text style={{ color: c.ink, fontWeight: '700' }}>{t('Table {name}', { name: o.tableName ?? '' })} · {t('Ready to serve')}</Text>
            <Text style={{ color: c.mute }}>{o.lines.map(l => `${l.quantity}× ${l.name}`).join(', ')}</Text>
          </View>
          <Btn label={t('Served')} small onPress={() => served(o)} />
        </View>
      ))}
      {manager && qr !== null && (
        <View style={[s.between, { marginBottom: 12 }]}>
          <Text style={{ color: c.ink, flex: 1 }}>{t('Guests can order from the table QR code')}</Text>
          <Switch value={qr} onValueChange={switchQr} accessibilityLabel={t('Guests can order from the table QR code')} />
        </View>
      )}
      {areas.map(area => (
        <View key={area} style={{ marginBottom: 16 }}>
          {area !== '' && <Text style={[s.area, { color: c.ink }]}>{area}</Text>}
          <View style={s.grid}>
            {tables.filter(x => x.active && (x.area ?? '') === area).map(tb => {
              const mins = tb.tab ? Math.floor((Date.now() - Date.parse(tb.tab.openedAt)) / 60000) : 0;
              return (
                <Pressable key={tb.id} accessibilityRole="button"
                  accessibilityLabel={`${t('Table {name}', { name: tb.name })}, ${tb.tab ? t('{n} guests', { n: tb.tab.covers }) : t('free')}`}
                  onPress={() => (tb.tab ? setTabId(tb.tab.id) : setSeating(tb))}
                  style={({ pressed }) => [s.table, { backgroundColor: tb.tab ? c.red : c.card, borderColor: tb.tab ? c.red : c.line, opacity: pressed ? 0.8 : 1 }]}>
                  <Text style={{ color: tb.tab ? c.on : c.ink, fontSize: 20, fontWeight: '800' }}>{tb.name}{tb.tab && tb.call ? ' 🔔' : ''}</Text>
                  {tb.tab ? (
                    <>
                      <Text style={{ color: c.on }}>{t('{n} guests', { n: tb.tab.covers })} · {t('{n} min', { n: mins })}</Text>
                      <Text style={{ color: c.on, fontWeight: '700' }}>{money(tb.tab.total, outlet.currency)}{tb.tab.billing ? ` · ${t('billing')}` : ''}</Text>
                    </>
                  ) : <Text style={{ color: c.mute }}>{t('Free · {n} seats', { n: tb.seats })}</Text>}
                </Pressable>
              );
            })}
          </View>
        </View>
      ))}
      </>}
      {seating && <SeatSheet table={seating} onClose={() => setSeating(null)} onOpened={tab => { setSeating(null); load(); setTabId(tab.id); }} />}
      {tabId !== null && <TabSheet tabId={tabId} tables={tables} onClose={() => { setTabId(null); load(); }} />}
    </Screen>
  );
}

function SeatSheet({ table, onClose, onOpened }: { table: TableInfo; onClose: () => void; onOpened: (t: Tab) => void }) {
  const c = useColors();
  const { outlet } = useOutlet();
  const [covers, setCovers] = useState(Math.min(2, table.seats));
  const { t } = useT();
  const [busy, setBusy] = useState(false);
  async function open() {
    if (!outlet) return;
    setBusy(true);
    try { onOpened(await api.openTab(outlet.id, table.id, covers)); }
    catch (e) { Alert.alert(t('Table not opened'), err(e)); }
    finally { setBusy(false); }
  }
  return (
    <Sheet title={t('Seat guests at {name}', { name: table.name })} onClose={onClose}>
      <Text style={{ color: c.ink, fontSize: 16 }}>{t('How many guests?')}</Text>
      <View style={[s.row, { alignItems: 'center' }]}>
        <Btn label="−" onPress={() => setCovers(n => Math.max(1, n - 1))} />
        <Text style={{ color: c.ink, fontSize: 28, fontWeight: '800', minWidth: 48, textAlign: 'center' }}>{covers}</Text>
        <Btn label="+" onPress={() => setCovers(n => Math.min(100, n + 1))} />
      </View>
      {covers > table.seats && <Text style={{ color: c.mute }}>{t('More than the {n} seats at this table.', { n: table.seats })}</Text>}
      <Btn primary label={busy ? t('Opening…') : t('Open table')} onPress={open} disabled={busy} />
    </Sheet>
  );
}

/** One table's running bill: its rounds, what's still to pay, and the bills taken so far. */
function TabSheet({ tabId, tables, onClose }: { tabId: number; tables: TableInfo[]; onClose: () => void }) {
  const c = useColors();
  const { outlet } = useOutlet();
  const { can, user } = useSession();
  const takesMoney = user?.role !== 'TableManager'; // the cashier bills the table
  const router = useRouter();
  const [tab, setTab] = useState<Tab | null>(null);
  const [busy, setBusy] = useState(false);
  const [billing, setBilling] = useState(false);
  const [moving, setMoving] = useState(false);
  const [paying, setPaying] = useState<Order | null>(null);
  const { t } = useT();
  const reload = useCallback(() => {
    if (outlet) api.tab(outlet.id, tabId).then(setTab).catch(e => Alert.alert(t('Table not loaded'), err(e)));
  }, [outlet, tabId]);
  useEffect(reload, [reload]);
  if (!outlet || !tab) return <Sheet title={t('Table')} onClose={onClose}><Text style={{ color: c.mute }}>{t('Loading…')}</Text></Sheet>;

  const open = tab.status === 'Open';
  const run = async (action: () => Promise<Tab>) => {
    setBusy(true);
    try { setTab(await action()); } catch (e) { Alert.alert(t('Not done'), err(e)); } finally { setBusy(false); }
  };
  const addRound = () => {
    onClose();
    router.navigate({ pathname: '/', params: { tab: String(tab.id), table: tab.tableName } });
  };
  const cancelRound = (o: Order) => Alert.alert(t('Cancel round #{n}?', { n: o.number }), t('Its items come off the bill and go back into stock.'), [
    { text: t('Keep'), style: 'cancel' },
    { text: t('Cancel round'), style: 'destructive', onPress: async () => {
      try { await api.cancel(outlet.id, o.id); reload(); } catch (e) { Alert.alert(t('Not cancelled'), err(e)); }
    } },
  ]);
  const close = () => {
    const force = tab.remaining.length > 0;
    Alert.alert(force ? t('Close without billing?') : t('Free this table?'),
      force ? t('Items not yet billed are written off. Use this only when guests left without paying.') : t('Nothing is left to pay on it.'), [
        { text: t('Keep open'), style: 'cancel' },
        { text: t('Close'), style: 'destructive', onPress: () => run(() => api.closeTab(outlet.id, tab.id, force)) },
      ]);
  };
  const live = tab.rounds.filter(r => r.status !== 'Cancelled');
  const free = tables.filter(x => x.active && !x.tab && x.id !== tab.tableId);

  return (
    <Sheet title={`${t('Table {name}', { name: tab.tableName })} · ${t('{n} guests', { n: tab.covers })}`} onClose={onClose}>
      {!open && <Text style={{ color: c.ok, fontWeight: '700' }}>{tab.status === 'Closed' ? t('Paid and closed.') : t('Closed without a bill.')}</Text>}
      {open && (
        <View style={[s.row, { flexWrap: 'wrap' }]}>
          <View style={{ flexGrow: 1 }}><Btn primary label={t('Add a round')} onPress={addRound} /></View>
          <Btn label={t('Move')} onPress={() => setMoving(m => !m)} />
        </View>
      )}
      {open && (
        <View style={[s.row, { alignItems: 'center' }]}>
          <Text style={{ color: c.ink, flex: 1 }}>{t('Guests')}</Text>
          <Btn small label="−" disabled={busy || tab.covers <= 1} onPress={() => run(() => api.updateTab(outlet.id, tab.id, { covers: tab.covers - 1 }))} />
          <Text style={{ color: c.ink, width: 32, textAlign: 'center', fontWeight: '700' }}>{tab.covers}</Text>
          <Btn small label="+" disabled={busy} onPress={() => run(() => api.updateTab(outlet.id, tab.id, { covers: tab.covers + 1 }))} />
        </View>
      )}
      {moving && open && (
        <View style={[s.row, { flexWrap: 'wrap' }]}>
          {free.length === 0 && <Text style={{ color: c.mute }}>{t('No free tables.')}</Text>}
          {free.map(x => <Btn key={x.id} small label={t('To {name}', { name: x.name })} onPress={() => { setMoving(false); run(() => api.updateTab(outlet.id, tab.id, { tableId: x.id })); }} />)}
        </View>
      )}

      <Text style={[s.h, { color: c.ink }]}>{t('Rounds')}</Text>
      {tab.rounds.length === 0 && <Text style={{ color: c.mute }}>{t('Nothing ordered yet.')}</Text>}
      {tab.rounds.map(r => (
        <View key={r.id} style={[s.card, { backgroundColor: c.card, borderColor: c.line, opacity: r.status === 'Cancelled' ? 0.5 : 1 }]}>
          <View style={s.between}>
            <Text style={{ color: c.ink, fontWeight: '700' }}>#{r.number} · {t(STATUS[r.status] ?? r.status)}</Text>
            {open && r.status === 'New' && can('Manager') && <Text onPress={() => cancelRound(r)} accessibilityRole="button" style={{ color: c.bad }}>{t('Cancel')}</Text>}
          </View>
          <Text style={{ color: c.ink }}>{r.lines.map(l => `${l.quantity}× ${l.name}`).join(', ')}</Text>
          {open && can('Manager') && r.status !== 'Cancelled' && <TakeOff round={r} tab={tab} busy={busy}
            onTake={(item, quantity, reason) => run(() => api.removeItem(outlet.id, r.id, item, quantity, reason))} />}
        </View>
      ))}

      {open && tab.remaining.length > 0 && (
        <>
          <View style={s.between}>
            <Text style={[s.h, { color: c.ink }]}>{t('To pay')}</Text>
            <Text style={[s.h, { color: c.ink }]}>{money(tab.remainingTotal, tab.currency)}</Text>
          </View>
          {tab.remaining.map(l => (
            <View key={`${l.menuItemId}-${l.unitPrice}`} style={s.between}>
              <Text style={{ color: c.ink }}>{l.quantity}× {l.name}</Text>
              <Text style={{ color: c.ink }}>{money(l.unitPrice * l.quantity, tab.currency)}</Text>
            </View>
          ))}
          {takesMoney ? <View style={{ marginTop: 12 }}><Btn primary label={t('Take the bill')} onPress={() => setBilling(true)} disabled={busy} /></View>
            : <Text style={{ color: c.mute, marginTop: 12 }}>{t('The cashier takes the payment.')}</Text>}
        </>
      )}

      {tab.bills.length > 0 && <Text style={[s.h, { color: c.ink }]}>{t('Bills')}</Text>}
      {tab.bills.map(b => (
        <View key={b.id} style={[s.card, { backgroundColor: c.card, borderColor: c.line, opacity: b.status === 'Cancelled' ? 0.5 : 1 }]}>
          <View style={s.between}>
            <Text style={{ color: c.ink, fontWeight: '700' }}>#{b.number} · {money(b.total, b.currency)} · {t(b.paymentMethod)}</Text>
            <Text style={{ color: b.status === 'Served' ? c.ok : c.mute }}>
              {b.status === 'Served' ? t('Paid') : b.status === 'AwaitingPayment' ? t('Waiting') : t('Cancelled')}
            </Text>
          </View>
          {takesMoney && b.status === 'Served' && <Text onPress={() => printReceipt(b.outletId, b.id).catch(e => Alert.alert(t('Not printed'), err(e)))}
            accessibilityRole="button" style={{ color: c.red, marginTop: 4, fontWeight: '600' }}>{t('Print receipt')}</Text>}
          {takesMoney && b.status === 'AwaitingPayment' && <Text onPress={() => setPaying(b)} accessibilityRole="button"
            style={{ color: c.red, marginTop: 4, fontWeight: '600' }}>{t('Show payment QR')}</Text>}
        </View>
      ))}

      {open && (live.length === 0 || can('Manager')) && !tab.bills.some(b => b.status === 'AwaitingPayment') && (
        <Text onPress={close} accessibilityRole="button" style={{ color: c.bad, marginTop: 16 }}>
          {live.length === 0 || tab.remaining.length === 0 ? t('Free this table') : t('Guests left without paying')}
        </Text>
      )}

      {billing && <BillSheet tab={tab} onClose={() => setBilling(false)} onBilled={(next, wallet) => {
        setBilling(false);
        setTab(next);
        if (wallet) setPaying(wallet);
      }} />}
      {paying && <PaymentSheet order={paying} methods={outlet.paymentMethods} onDone={() => { setPaying(null); reload(); }} />}
    </Sheet>
  );
}

/** Managers take a dish that was sent back or ordered by mistake off the bill, with a reason. Dishes already billed stay. */
function TakeOff({ round, tab, busy, onTake }: { round: Order; tab: Tab; busy: boolean; onTake: (item: number, quantity: number, reason: string) => Promise<void> }) {
  const c = useColors();
  const { t } = useT();
  const [open, setOpen] = useState(false);
  const [item, setItem] = useState<number | null>(null);
  const [count, setCount] = useState(1);
  const [reason, setReason] = useState('');
  const left = (id: number) => tab.remaining.filter(x => x.menuItemId === id).reduce((a, x) => a + x.quantity, 0);
  const lines = round.lines.map(l => ({ ...l, max: Math.min(l.quantity, left(l.menuItemId)) })).filter(l => l.max > 0);
  const line = lines.find(l => l.menuItemId === item);
  const reset = () => { setOpen(false); setItem(null); setCount(1); setReason(''); };
  if (lines.length === 0) return null;
  if (!open) return <Text onPress={() => setOpen(true)} accessibilityRole="button" style={{ color: c.red, marginTop: 4, paddingVertical: 8, fontWeight: '600' }}>{t('Take a dish off')}</Text>;
  return (
    <View style={{ gap: 8, marginTop: 8 }}>
      <View style={[s.row, { flexWrap: 'wrap' }]}>
        {lines.map(l => <Choice key={l.menuItemId} on={item === l.menuItemId} label={l.name} onPress={() => { setItem(l.menuItemId); setCount(1); }} />)}
      </View>
      {line && line.max > 1 && (
        <View style={[s.row, { alignItems: 'center' }]}>
          <Btn small label="−" disabled={count <= 1} onPress={() => setCount(n => n - 1)} />
          <Text style={{ color: c.ink, minWidth: 64, textAlign: 'center' }}>{t('{n} of {all}', { n: count, all: line.max })}</Text>
          <Btn small label="+" disabled={count >= line.max} onPress={() => setCount(n => n + 1)} />
        </View>
      )}
      {line && <TextInput value={reason} onChangeText={setReason} maxLength={200} placeholder={t('Why? For example: sent back, cold')} placeholderTextColor={c.mute} accessibilityLabel={t('Reason')}
        style={[s.input, { borderColor: c.line, color: c.ink, backgroundColor: c.card }]} />}
      <View style={s.row}>
        <Btn small label={t('Keep')} onPress={reset} />
        {line && <View style={{ flex: 1 }}><Btn small primary label={t('Take {n} × {dish} off', { n: count, dish: line.name })} disabled={busy || reason.trim().length < 3}
          onPress={() => onTake(line.menuItemId, count, reason.trim()).then(reset)} /></View>}
      </View>
    </View>
  );
}

/**
 * Takes one bill at a time. Leave every item ticked to bill the whole table; untick some to split:
 * this bill takes the ticked items, and the rest stay on the table for the next bill.
 */
function BillSheet({ tab, onClose, onBilled }: { tab: Tab; onClose: () => void; onBilled: (t: Tab, wallet: Order | null) => void }) {
  const c = useColors();
  const { outlet } = useOutlet();
  const key = (l: { menuItemId: number; unitPrice: number }) => `${l.menuItemId}-${l.unitPrice}`;
  const [take, setTake] = useState<Record<string, number>>(() => Object.fromEntries(tab.remaining.map(l => [key(l), l.quantity])));
  const [pay, setPay] = useState('Cash');
  const [more, setMore] = useState<Extra>(noExtra);
  const [busy, setBusy] = useState(false);
  const discounts = useDiscounts(outlet);
  const [offer, setOffer] = useState<OfferState>(emptyOffer);
  const { t } = useT();
  if (!outlet) return null;

  const chosen = tab.remaining.map(l => ({ ...l, quantity: take[key(l)] ?? 0 })).filter(l => l.quantity > 0);
  const everything = chosen.length === tab.remaining.length && chosen.every(l => l.quantity === tab.remaining.find(r => key(r) === key(l))!.quantity);
  const sum = chosen.reduce((a, l) => a + l.unitPrice * l.quantity, 0);
  const priced = priceOffer(offer, discounts, sum);
  const preview = billPreview(outlet.countryCode, sum - priced.discount);
  const set = (k: string, n: number, max: number) => setTake(t => ({ ...t, [k]: Math.max(0, Math.min(max, n)) }));

  async function bill() {
    if (!outlet) return;
    setBusy(true);
    try {
      // An item can be listed twice if its price changed during the meal; the server takes quantities per item.
      const byItem = new Map<number, number>();
      for (const l of chosen) byItem.set(l.menuItemId, (byItem.get(l.menuItemId) ?? 0) + l.quantity);
      const next = await api.billTab(outlet.id, tab.id, [{
        paymentMethod: pay,
        ...extraFields(pay, more),
        lines: everything ? undefined : [...byItem].map(([menuItemId, quantity]) => ({ menuItemId, quantity })),
        ...priced.fields,
      }]);
      const known = new Set(tab.bills.map(b => b.id));
      const made = next.bills.find(b => !known.has(b.id)) ?? null;
      onBilled(next, made && made.status === 'AwaitingPayment' ? made : null);
    } catch (e) { Alert.alert(t('Bill not made'), err(e)); } finally { setBusy(false); }
  }

  return (
    <Sheet title={everything ? t('Bill for {name}', { name: tab.tableName }) : t('Split bill for {name}', { name: tab.tableName })} onClose={onClose}>
      <Text style={{ color: c.mute }}>{t('To split, lower the quantities to what this guest pays for. The rest stays on the table.')}</Text>
      {tab.remaining.map(l => {
        const k = key(l);
        const n = take[k] ?? 0;
        return (
          <View key={k} style={[s.between, { paddingVertical: 4 }]}>
            <Text style={{ color: c.ink, flex: 1 }}>{l.name}</Text>
            <Btn small label="−" onPress={() => set(k, n - 1, l.quantity)} />
            <Text style={{ color: c.ink, minWidth: 64, textAlign: 'center' }} pointerEvents="none">{t('{n} of {all}', { n, all: l.quantity })}</Text>
            <Btn small label="+" onPress={() => set(k, n + 1, l.quantity)} />
          </View>
        );
      })}
      <OfferPanel outlet={outlet} discounts={discounts} menuSum={sum} offer={offer} onChange={setOffer} offline={false} />
      <View style={s.between}>
        <Text style={[s.h, { color: c.ink }]}>{t('This bill')}</Text>
        <Text style={[s.h, { color: c.ink }]}>{money(preview.total, outlet.currency)}</Text>
      </View>
      <Text style={{ color: c.mute }}>{t(preview.taxNote, { amount: money(preview.tax, outlet.currency) })}</Text>
      <View style={[s.row, { flexWrap: 'wrap', marginTop: 8 }]}>
        {outlet.paymentMethods.map(p => (
          <Choice key={p} on={pay === p} label={t(p)} onPress={() => setPay(p)} />
        ))}
        <Choice on={pay === 'QR'} label={t('Our QR')} onPress={() => setPay('QR')} />
        <Choice on={pay === 'Credit'} label={t('Khata')} onPress={() => setPay('Credit')} />
        {outlet.hotel && <Choice on={pay === 'Room'} label={t('Hotel room')} onPress={() => setPay('Room')} />}
      </View>
      <PayExtra outletId={outlet.id} pay={pay} total={preview.total} currency={outlet.currency} value={more} onChange={setMore} />
      <Btn primary disabled={busy || chosen.length === 0 || !extraReady(pay, more, preview.total)} onPress={bill}
        label={busy ? t('Billing…') : pay === 'Credit' ? t('Put it on the khata') : pay === 'Room' ? t('Put it on the room') : pay === 'QR' ? t('Paid by {method}', { method: t('Our QR') }) : IMMEDIATE.includes(pay) ? t('Paid by {method}', { method: t(pay) }) : t('Take payment by {method}', { method: t(pay) })} />
    </Sheet>
  );
}

const s = StyleSheet.create({
  area: { fontSize: 16, fontWeight: '700', marginBottom: 8 },
  call: { flexDirection: 'row', alignItems: 'center', gap: 8, padding: 10, borderRadius: radius.card, borderWidth: 2, marginBottom: 8 },
  grid: { flexDirection: 'row', flexWrap: 'wrap', gap: 10 },
  table: { width: '31%', minWidth: 100, minHeight: 96, padding: 12, borderRadius: radius.card, borderWidth: 1, justifyContent: 'space-between' },
  row: { flexDirection: 'row', gap: 8 },
  input: { minHeight: 48, borderWidth: 1, borderRadius: radius.control, paddingHorizontal: 12, fontSize: 16 },
  between: { flexDirection: 'row', justifyContent: 'space-between', alignItems: 'center', gap: 8 },
  h: { fontSize: 18, fontFamily: fonts.bold, marginTop: 12 },
  card: { padding: 16, borderRadius: radius.card, borderWidth: 1 },
});
