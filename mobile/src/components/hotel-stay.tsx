import { useCallback, useEffect, useState, type ReactNode } from 'react';
import { ActivityIndicator, StyleSheet, View, type TextInputProps } from 'react-native';
import { InvoiceSheet } from '@/components/invoice-sheet';
import { Btn, Choice, Sheet, Tabs } from '@/components/screen';
import { Text, TextInput } from '@/components/text';
import { api, money, type HotelBoard, type Khata, type Outlet, type Stay, type StayMoney, type Vacancy } from '@/lib/api';
import { addDays, countryName, findCountries, guests, MEALS } from '@/lib/hotel';
import { dateLocale, useT } from '@/lib/i18n';
import { printText } from '@/lib/print';
import { useSession } from '@/lib/session';
import { fonts, radius, useColors } from '@/lib/theme';

const err = (e: unknown) => (e instanceof Error ? e.message : String(e));
const cents = (n: number) => Math.round(n * 100) / 100;

export function Field({ label, ...props }: { label: string } & TextInputProps) {
  const c = useColors();
  return (
    <View style={{ gap: 4 }}>
      <Text style={{ color: c.ink, fontFamily: fonts.semi }}>{label}</Text>
      <TextInput style={[s.input, { color: c.ink, borderColor: c.line, backgroundColor: c.card }]} placeholderTextColor={c.mute} accessibilityLabel={label} autoCorrect={false} {...props} />
    </View>
  );
}
export function Card({ title, children }: { title?: string; children: ReactNode }) {
  const c = useColors();
  return <View style={[s.card, { backgroundColor: c.card, borderColor: c.line }]}>{title && <Text style={{ color: c.ink, fontFamily: fonts.bold, fontSize: 18 }}>{title}</Text>}{children}</View>;
}
/** One fewer, the value, one more. */
export function Stepper({ label, value, text, min, max, onChange }: { label: string; value: number; text?: string; min: number; max: number; onChange: (n: number) => void }) {
  const c = useColors();
  return (
    <View style={s.between}>
      <Text style={{ color: c.ink, flex: 1, fontFamily: fonts.semi }}>{label}</Text>
      <Btn small label="−" disabled={value <= min} onPress={() => onChange(value - 1)} />
      <Text style={{ color: c.ink, minWidth: 70, textAlign: 'center', fontFamily: fonts.bold }}>{text ?? value}</Text>
      <Btn small label="+" disabled={value >= max} onPress={() => onChange(value + 1)} />
    </View>
  );
}
const useDay = () => {
  const { lang } = useT();
  return (d: string) => new Date(`${d}T00:00:00Z`).toLocaleDateString(dateLocale(lang), { timeZone: 'UTC', weekday: 'short', day: 'numeric', month: 'short' });
};

/** A new booking or walk-in. Only room types free for those nights can be picked. */
export function BookSheet({ outlet, board, start, onClose, onDone }: { outlet: Outlet; board: HotelBoard; start: { typeId?: number; roomId?: number }; onClose: () => void; onDone: (s: Stay) => void }) {
  const c = useColors();
  const { t } = useT();
  const day = useDay();
  const [inDays, setInDays] = useState(0);
  const [nights, setNights] = useState(1);
  const [adults, setAdults] = useState(1);
  const [children, setChildren] = useState(0);
  const [type, setType] = useState(start.typeId ?? 0);
  const [name, setName] = useState('');
  const [phone, setPhone] = useState('');
  const [meals, setMeals] = useState('None');
  const [note, setNote] = useState('');
  const [advance, setAdvance] = useState<StayMoney | null>(null);
  const [free, setFree] = useState<Vacancy[] | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const arrive = addDays(board.today, inDays), depart = addDays(arrive, nights);
  useEffect(() => {
    let live = true;
    api.hotelFree(outlet.id, arrive, depart).then(f => { if (live) setFree(f); }).catch(e => { if (live) setError(err(e)); });
    return () => { live = false; };
  }, [outlet.id, arrive, depart]);
  const chosen = free?.find(f => f.typeId === type);
  const save = () => {
    setBusy(true); setError(null);
    api.bookStay(outlet.id, { typeId: type, roomId: type === start.typeId ? start.roomId ?? null : null, arrive, depart, adults, children, guestName: name.trim(), phone: phone.trim() || null, meals, note: note.trim() || null,
      source: inDays === 0 ? 'Walk-in' : 'Phone', advance: advance && advance.amount > 0 ? advance : null }).then(onDone).catch(e => setError(err(e))).finally(() => setBusy(false));
  };
  return (
    <Sheet title={t('Book a room')} onClose={onClose}>
      <Card>
        <Stepper label={t('First night')} value={inDays} text={inDays === 0 ? t('Today') : day(arrive)} min={0} max={365} onChange={setInDays} />
        <Stepper label={t('Nights')} value={nights} min={1} max={180} onChange={setNights} />
        <Stepper label={t('Adults')} value={adults} min={0} max={20} onChange={setAdults} />
        <Stepper label={t('Under 18')} value={children} min={0} max={20} onChange={setChildren} />
        <Text style={{ color: c.mute }}>{t('Leaves on {day}', { day: day(depart) })}</Text>
      </Card>
      <View style={s.wrap}>{(free ?? []).map(f => <Choice key={f.typeId} on={type === f.typeId} disabled={f.free < 1} onPress={() => setType(f.typeId)} label={`${f.name}, ${money(f.rate, board.currency)}, ${f.free < 1 ? t('full') : t('{n} free', { n: f.free })}`} />)}</View>
      <Field label={t("Guest's name")} value={name} onChangeText={setName} maxLength={80} />
      <Field label={t('Phone')} value={phone} onChangeText={setPhone} keyboardType="phone-pad" maxLength={20} />
      <Text style={{ color: c.ink, fontFamily: fonts.semi }}>{t('Meals in the price')}</Text>
      <View style={s.wrap}>{Object.entries(MEALS).map(([m, label]) => <Choice key={m} on={meals === m} label={t(label)} onPress={() => setMeals(m)} />)}</View>
      <Field label={t('Note (optional)')} value={note} onChangeText={setNote} maxLength={300} />
      <Choice toggle on={!!advance} label={t('Paid something in advance')} onPress={() => setAdvance(advance ? null : { amount: 0, method: 'Cash' })} />
      {advance && <MoneyFields methods={board.paymentMethods} value={advance} onChange={setAdvance} />}
      {error && <Text style={{ color: c.bad }}>{error}</Text>}
      <Btn primary disabled={busy || !chosen || chosen.free < 1 || !name.trim() || adults + children < 1} onPress={save} label={chosen ? t('Book for {amount}', { amount: money(chosen.rate * nights, board.currency) }) : t('Pick a room type')} />
    </Sheet>
  );
}

const methodKey = (m: string) => (m === 'QR' ? 'Our QR' : m === 'Credit' ? 'Khata' : m);

function MoneyFields({ methods, value, onChange }: { methods: string[]; value: StayMoney; onChange: (m: StayMoney) => void }) {
  const { t } = useT();
  const [text, setText] = useState(value.amount ? String(value.amount) : '');
  return (
    <>
      <View style={s.wrap}>{methods.map(m => <Choice key={m} on={value.method === m} label={t(methodKey(m))} onPress={() => onChange({ ...value, method: m })} />)}</View>
      <Field label={t('Amount')} value={text} keyboardType="decimal-pad" onChangeText={x => { setText(x); onChange({ ...value, amount: Number(x) || 0 }); }} />
      {value.method !== 'Cash' && value.method !== 'Credit' && <Field label={t('Transaction number')} value={value.reference ?? ''} maxLength={40} autoCapitalize="characters" onChangeText={reference => onChange({ ...value, reference })} />}
    </>
  );
}
const paid = (m: StayMoney) => m.amount > 0 && (m.method !== 'QR' || (m.reference ?? '').trim().length >= 4);

/** One stay: its guests, its bill, and checking in and out. */
export function StaySheet({ outlet, board, id, onClose }: { outlet: Outlet; board: HotelBoard; id: number; onClose: () => void }) {
  const c = useColors();
  const { t } = useT();
  const day = useDay();
  const [stay, setStay] = useState<Stay | null>(null);
  const [tab, setTab] = useState<'guests' | 'bill' | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const load = useCallback(() => api.stay(outlet.id, id).then(setStay).catch(e => setError(err(e))), [outlet.id, id]);
  useEffect(() => { load(); }, [load]);
  /** Runs one step, shows what the server says if it refuses, and says whether it worked. */
  const run = async (work: () => Promise<unknown>) => {
    setBusy(true); setError(null);
    try { await work(); await load(); return true; } catch (e) { setError(err(e)); return false; } finally { setBusy(false); }
  };
  const step = (name: string, body: object) => run(() => api.stayDo(outlet.id, id, name, body));
  if (!stay) return <Sheet title={t('Hotel')} onClose={onClose}>{error ? <Text style={{ color: c.bad }}>{error}</Text> : <ActivityIndicator />}</Sheet>;
  const r = stay.stay;
  const shown = tab ?? (r.status === 'Booked' ? 'guests' : 'bill');
  const part = { outlet, board, stay, busy, run, step };
  return (
    <Sheet title={r.roomName ? `${r.roomName} · ${r.guestName}` : r.guestName} onClose={onClose}>
      <Text style={{ color: c.mute }}>{r.visit ? t('Trips, events and services, without a room') : `${r.status === 'CheckedOut' ? `${t('Checked out')} · ` : ''}${r.typeName} · ${day(r.arrive)} – ${day(r.depart)} · ${guests(t, r.adults + r.children)} · ${t(MEALS[r.meals])}`}</Text>
      {r.note && <Text style={{ color: c.ink }}>{r.note}</Text>}
      {!r.visit && <Tabs value={shown} onChange={setTab} options={[['guests', t('Guests')], ['bill', t('Bill')]]} />}
      {error && <Text style={{ color: c.bad }} accessibilityLiveRegion="polite">{error}</Text>}
      {shown === 'guests' && !r.visit ? <Guests {...part} /> : <Bill {...part} />}
    </Sheet>
  );
}

type Part = { outlet: Outlet; board: HotelBoard; stay: Stay; busy: boolean; run: (work: () => Promise<unknown>) => Promise<boolean>; step: (name: string, body: object) => Promise<boolean> };

function Guests({ outlet, board, stay, busy, run, step }: Part) {
  const c = useColors();
  const { t } = useT();
  const r = stay.stay, short = r.adults + r.children - stay.guests.length;
  const [adding, setAdding] = useState(false);
  const [visiting, setVisiting] = useState(false);
  const open = r.status === 'Booked' || r.status === 'InHouse';
  return (
    <>
      {stay.guests.map(g => (
        <Card key={g.id}>
          <Text style={{ color: c.ink, fontFamily: fonts.bold }}>{g.name}{g.minor ? ` · ${t('Under 18')}` : ''}</Text>
          <Text style={{ color: c.mute }}>{countryName(g.nationality)} · {t(g.idType)} {g.idNumber}{g.phone ? ` · ${g.phone}` : ''}</Text>
          {r.status === 'Booked' && <View style={s.wrap}><Btn small label={t('Remove')} disabled={busy} onPress={() => run(() => api.removeStayGuest(outlet.id, g.id))} /></View>}
          {r.status !== 'Booked' && g.nationality !== 'NP' && !g.erased && (g.fnmisAt ? <Text style={{ color: c.ok }}>{t('Entered in FNMIS')}</Text>
            : <View style={s.wrap}><Btn small label={t('Mark FNMIS done')} disabled={busy} onPress={() => run(() => api.guestInFnmis(outlet.id, g.id))} /></View>)}
        </Card>))}
      {open && (adding || (r.status === 'Booked' && short > 0)
        ? <GuestForm key={stay.guests.length} title={t('Guest {n}', { n: stay.guests.length + 1 })} first={stay.guests.length === 0 ? { name: r.guestName, phone: r.phone ?? '' } : undefined} busy={busy}
            onCancel={adding ? () => setAdding(false) : undefined} onSave={body => run(() => api.addStayGuest(outlet.id, r.id, body)).then(ok => { if (ok) setAdding(false); })} />
        : <Btn label={t('Add a guest')} onPress={() => setAdding(true)} />)}
      {r.status === 'Booked' && <CheckIn board={board} outlet={outlet} stay={stay} busy={busy} step={step} />}
      {r.status === 'InHouse' && <Card title={t('Visitors to the room')}>
        {stay.visitors.map(v => <View key={v.id} style={s.between}><Text style={{ color: c.ink, flex: 1 }}>{v.name} · {v.phone}</Text>
          {v.leftAt ? <Text style={{ color: c.mute }}>{t('Left')}</Text> : <Btn small label={t('Left now')} disabled={busy} onPress={() => run(() => api.visitorLeft(outlet.id, v.id))} />}</View>)}
        {visiting ? <VisitorForm busy={busy} onSave={body => run(() => api.addVisitor(outlet.id, r.id, body)).then(ok => { if (ok) setVisiting(false); })} /> : <Btn label={t('Somebody is visiting')} onPress={() => setVisiting(true)} />}
      </Card>}
    </>
  );
}

const DOCS = ['Citizenship', 'National ID', 'Passport', 'Driving licence', 'Voter ID', 'Aadhaar', 'Birth certificate', 'Other government ID'];

function GuestForm({ title, first, busy, onSave, onCancel }: { title: string; first?: { name: string; phone: string }; busy: boolean; onSave: (body: object) => void; onCancel?: () => void }) {
  const c = useColors();
  const { t } = useT();
  const [f, setF] = useState({ name: first?.name ?? '', nationality: 'NP', idType: 'Citizenship', idNumber: '', phone: first?.phone ?? '', address: '', minor: false, guardianName: '', guardianRelation: '', guardianPhone: '', guardianAgreed: false });
  const [find, setFind] = useState('');
  const [picking, setPicking] = useState(false);
  const set = (x: Partial<typeof f>) => setF(v => ({ ...v, ...x }));
  const text = (k: 'name' | 'idNumber' | 'phone' | 'address' | 'guardianName' | 'guardianRelation' | 'guardianPhone') => ({ value: f[k], onChangeText: (v: string) => set({ [k]: v }) });
  const passport = f.nationality !== 'NP' && f.nationality !== 'IN';
  const nation = (n: string) => { set({ nationality: n, idType: n === 'NP' ? 'Citizenship' : n === 'IN' ? 'Aadhaar' : 'Passport' }); setPicking(false); setFind(''); };
  return (
    <Card title={title}>
      <Field label={t('Name, as on the document')} maxLength={80} {...text('name')} />
      <View style={s.between}><Text style={{ color: c.ink, flex: 1 }}>{t('Nationality')}: {countryName(f.nationality)}</Text><Btn small label={t('Change')} onPress={() => setPicking(!picking)} /></View>
      {picking && <><Field label={t('Find a country')} value={find} onChangeText={setFind} /><View style={s.wrap}>{findCountries(find).map(([code, name]) => <Choice key={code} on={code === f.nationality} label={name} onPress={() => nation(code)} />)}</View></>}
      {!passport && <View style={s.wrap}>{DOCS.filter(d => f.nationality === 'NP' ? d !== 'Aadhaar' : d !== 'Citizenship').map(d => <Choice key={d} on={f.idType === d} label={t(d)} onPress={() => set({ idType: d })} />)}</View>}
      <Field label={t('{document} number', { document: t(f.idType) })} maxLength={40} autoCapitalize="characters" {...text('idNumber')} />
      <Field label={t('Phone')} keyboardType="phone-pad" maxLength={20} {...text('phone')} />
      <Field label={t('Permanent address')} maxLength={200} {...text('address')} />
      <Choice toggle on={f.minor} label={t('Under 18')} onPress={() => set({ minor: !f.minor })} />
      {f.minor && <>
        <Text style={{ color: c.mute }}>{t('A guest under 18 needs a parent or guardian on record. If no adult stays in the room, phone them first.')}</Text>
        <Field label={t('Parent or guardian')} maxLength={80} {...text('guardianName')} />
        <Field label={t('Relation')} maxLength={40} {...text('guardianRelation')} />
        <Field label={t('Their phone')} keyboardType="phone-pad" maxLength={20} {...text('guardianPhone')} />
        <Choice toggle on={f.guardianAgreed} label={t('They agreed by phone')} onPress={() => set({ guardianAgreed: !f.guardianAgreed })} />
      </>}
      <Btn primary label={t('Add to the register')} disabled={busy || !f.name.trim() || !f.idNumber.trim() || !f.address.trim() || (!f.minor && !f.phone.trim())}
        onPress={() => onSave(Object.fromEntries(Object.entries(f).map(([k, v]) => [k, typeof v === 'string' ? v.trim() || null : v])))} />
      {onCancel && <Btn label={t('Cancel')} onPress={onCancel} />}
    </Card>
  );
}

function VisitorForm({ busy, onSave }: { busy: boolean; onSave: (body: object) => void }) {
  const { t } = useT();
  const [f, setF] = useState({ name: '', phone: '', idType: 'Citizenship', idNumber: '' });
  return (
    <>
      <Field label={t('Name')} value={f.name} maxLength={80} onChangeText={name => setF({ ...f, name })} />
      <Field label={t('Phone')} value={f.phone} keyboardType="phone-pad" maxLength={20} onChangeText={phone => setF({ ...f, phone })} />
      <View style={s.wrap}>{DOCS.map(d => <Choice key={d} on={f.idType === d} label={t(d)} onPress={() => setF({ ...f, idType: d })} />)}</View>
      <Field label={t('{document} number', { document: t(f.idType) })} value={f.idNumber} maxLength={40} onChangeText={idNumber => setF({ ...f, idNumber })} />
      <Btn primary label={t('Record the visitor')} disabled={busy || !f.name.trim() || !f.phone.trim() || !f.idNumber.trim()} onPress={() => onSave(f)} />
    </>
  );
}

function CheckIn({ outlet, board, stay, busy, step }: Omit<Part, 'run'>) {
  const c = useColors();
  const { t } = useT();
  const day = useDay();
  const r = stay.stay;
  const [free, setFree] = useState<Vacancy[] | null>(null);
  const [room, setRoom] = useState<number | null>(r.roomId);
  const [consent, setConsent] = useState(false);
  const [cancelling, setCancelling] = useState(false);
  const [reason, setReason] = useState('');
  useEffect(() => { api.hotelFree(outlet.id, r.arrive, r.depart, r.id).then(setFree).catch(() => {}); }, [outlet.id, r.arrive, r.depart, r.id]);
  const ids = new Set((free ?? []).filter(v => v.typeId === r.typeId).flatMap(v => v.roomIds));
  const rooms = board.rooms.filter(x => x.active && (ids.has(x.id) || x.id === r.roomId));
  const ready = stay.guests.length >= r.adults + r.children;
  const adults = Math.max(r.adults, stay.guests.filter(g => !g.minor).length);
  const sign = board.settings.consent && adults > 1;
  return (
    <Card title={t('Check in')}>
      {r.arrive > board.today ? <Text style={{ color: c.mute }}>{t('This booking starts on {day}.', { day: day(r.arrive) })}</Text> : <>
        <View style={s.wrap}>{rooms.map(x => <Choice key={x.id} on={room === x.id} disabled={x.state !== 'Clean' || !!x.stay} label={x.state === 'Dirty' ? `${x.name}, ${t('to clean')}` : x.name} onPress={() => setRoom(x.id)} />)}</View>
        {free && rooms.length === 0 && <Text style={{ color: c.bad }}>{t('No room of this type is free.')}</Text>}
        {!ready && <Text style={{ color: c.deep }}>{t('Add every guest with an identity document first.')}</Text>}
        {sign && <Choice toggle on={consent} label={t('Every adult signed the consent form')} onPress={() => setConsent(!consent)} />}
        <Btn primary label={t('Check in')} disabled={busy || !room || !ready || (sign && !consent)} onPress={() => step('check-in', { roomId: room, consent })} />
      </>}
      {cancelling ? r.paid > 0 ? <Text style={{ color: c.mute }}>{t('They paid in advance, so a manager cancels this on the outlet website.')}</Text> : <>
        <Field label={t('Why?')} value={reason} onChangeText={setReason} maxLength={200} />
        <Btn label={t('Cancel the booking')} disabled={busy || !reason.trim()} onPress={() => step('cancel', { reason: reason.trim() })} />
        <Btn label={t("They didn't come")} disabled={busy || !reason.trim()} onPress={() => step('cancel', { reason: reason.trim(), noShow: true })} />
      </> : <Btn label={t('Cancel the booking')} onPress={() => setCancelling(true)} />}
    </Card>
  );
}

function Bill({ outlet, board, stay, busy, step }: Part) {
  const c = useColors();
  const { t } = useT();
  const r = stay.stay, cur = r.currency;
  const open = r.status === 'Booked' || r.status === 'InHouse';
  const [picked, setMode] = useState<'pay' | 'extra' | 'move' | 'out' | null>(null);
  const mode = open ? picked : null; // nothing more to do once they've left
  const [m, setM] = useState<StayMoney>({ amount: 0, method: 'Cash' });
  const [extra, setExtra] = useState({ name: '', price: '', quantity: 1 });
  const [invoice, setInvoice] = useState(false);
  const done = (ok: boolean) => { if (ok) setMode(null); };
  const ready = board.rooms.filter(x => x.active && x.state === 'Clean' && !x.stay && x.id !== r.roomId);
  if (invoice && stay.billOrderId) return <InvoiceSheet outletId={outlet.id} orderId={stay.billOrderId} orderNumber={stay.billNumber ?? 0} countryCode={outlet.countryCode} onClose={() => setInvoice(false)} />;
  return (
    <>
      <Card>
        {stay.lines.filter(l => !l.voided).map((l, i) => <View key={l.id ?? `n${i}`} style={s.between}><Text style={{ color: c.ink, flex: 1 }}>{l.quantity > 1 ? `${l.quantity} × ` : ''}{l.text}</Text><Text style={{ color: l.amount < 0 ? c.ok : c.ink }}>{l.amount < 0 ? '−' : ''}{money(Math.abs(l.amount), cur)}</Text></View>)}
        <View style={[s.between, { borderTopWidth: 1, borderColor: c.line, paddingTop: 8 }]}><Text style={{ color: c.ink, flex: 1, fontFamily: fonts.bold }}>{t('Total')}</Text><Text style={{ color: c.ink, fontFamily: fonts.bold }}>{money(r.total, cur)}</Text></View>
        <View style={s.between}><Text style={{ color: c.ink, flex: 1, fontFamily: fonts.bold }}>{r.due < 0 ? t('To give back') : t('Left to pay')}</Text><Text style={{ color: c.ink, fontFamily: fonts.bold }}>{money(Math.abs(r.due), cur)}</Text></View>
      </Card>
      {!mode && <>
        {(r.status === 'InHouse' || (r.visit && open)) && <Btn primary label={r.visit ? t('Settle the bill') : t('Check out')} onPress={() => setMode('out')} />}
        {open && <Btn label={t('Take a payment')} onPress={() => { setM({ amount: Math.max(0, r.due), method: 'Cash' }); setMode('pay'); }} />}
        {open && <Btn label={t('Add an extra')} onPress={() => setMode('extra')} />}
        {r.status === 'InHouse' && <Btn label={t('Move to another room')} onPress={() => setMode('move')} />}
        {(r.visit || r.status !== 'Booked') && <Btn label={t('Print the bill')} onPress={() => { printText(stay.text).catch(() => {}); }} />}
        {stay.billOrderId && stay.taxReady && <Btn label={t('Tax invoice')} onPress={() => setInvoice(true)} />}
      </>}
      {mode === 'pay' && <Card title={t('Take a payment')}><MoneyFields methods={board.paymentMethods} value={m} onChange={setM} /><Btn primary label={t('Save the payment')} disabled={busy || !paid(m)} onPress={() => step('payments', m).then(done)} /></Card>}
      {mode === 'extra' && <Card title={t('Add an extra')}>
        <Field label={t('What')} value={extra.name} maxLength={80} placeholder={t('Laundry, airport pickup, extra bed')} onChangeText={name => setExtra({ ...extra, name })} />
        <Field label={t('Price each, VAT included')} value={extra.price} keyboardType="decimal-pad" onChangeText={price => setExtra({ ...extra, price })} />
        <Stepper label={t('How many')} value={extra.quantity} min={1} max={100} onChange={quantity => setExtra({ ...extra, quantity })} />
        <Btn primary label={t('Add to the bill')} disabled={busy || !extra.name.trim() || !(Number(extra.price) > 0)}
          onPress={() => step('extras', { ...extra, price: Number(extra.price) }).then(ok => { done(ok); if (ok) setExtra({ name: '', price: '', quantity: 1 }); })} />
      </Card>}
      {mode === 'move' && <Card title={t('Move to another room')}>
        {ready.length === 0 ? <Text style={{ color: c.mute }}>{t('No other room is clean and empty.')}</Text> : <View style={s.wrap}>{ready.map(x => <Choice key={x.id} on={false} label={`${x.name}, ${x.typeName}`} disabled={busy} onPress={() => step('move', { roomId: x.id }).then(done)} />)}</View>}
      </Card>}
      {mode === 'out' && <CheckOut outlet={outlet} board={board} stay={stay} busy={busy} step={step} />}
      {mode && <Btn label={t('Back')} onPress={() => setMode(null)} />}
    </>
  );
}

function CheckOut({ outlet, board, stay, busy, step }: Omit<Part, 'run'>) {
  const c = useColors();
  const { t } = useT();
  const { can } = useSession();
  const cur = stay.stay.currency, due = cents(stay.totalToday - stay.stay.paid);
  const [pays, setPays] = useState<StayMoney[]>([{ amount: Math.max(0, due), method: 'Cash' }]);
  const [back, setBack] = useState('Cash');
  const [khatas, setKhatas] = useState<Khata[]>([]);
  const [khata, setKhata] = useState<number | null>(null);
  // Nobody without a room is on the guest register, so a big bill has no address for its tax invoice yet.
  const big = !!stay.stay.visit && stay.taxReady && stay.totalToday >= 10_000;
  const [company, setCompany] = useState(big);
  const [buyer, setBuyer] = useState({ buyerName: big ? stay.stay.guestName : '', buyerAddress: '', buyerTaxId: '' });
  const credit = pays.some(p => p.method === 'Credit');
  useEffect(() => { if (credit) api.khata(outlet.id).then(b => setKhatas(b.accounts.filter(a => a.active))).catch(() => {}); }, [credit, outlet.id]);
  const left = cents(due - pays.reduce((a, p) => a + p.amount, 0));
  return (
    <Card title={`${stay.stay.visit ? t('Settle the bill') : t('Check out')}: ${money(stay.totalToday, cur)}`}>
      {stay.nightsToday < stay.stay.nights && <Text style={{ color: c.deep }}>{t('They leave early. Nights to pay: {n}', { n: stay.nightsToday })}</Text>}
      {due > 0 && pays.map((p, i) => <MoneyFields key={i} methods={can('Manager', 'Cashier') ? [...board.paymentMethods, 'Credit'] : board.paymentMethods} value={p} onChange={v => setPays(pays.map((x, j) => (j === i ? v : x)))} />)}
      {credit && <View style={s.wrap}>{khatas.map(k => <Choice key={k.id} on={khata === k.id} label={k.name} onPress={() => setKhata(k.id)} />)}</View>}
      {due > 0 && left > 0 && <><Text style={{ color: c.mute }}>{t('{amount} more to pay.', { amount: money(left, cur) })}</Text><Btn small label={t('Pay the rest another way')} onPress={() => setPays([...pays, { amount: left, method: 'Card' }])} /></>}
      {due < 0 && <><Text style={{ color: c.ink }}>{t('Give back {amount} by', { amount: money(-due, cur) })}</Text><View style={s.wrap}>{board.paymentMethods.map(x => <Choice key={x} on={back === x} label={t(methodKey(x))} onPress={() => setBack(x)} />)}</View></>}
      {big && <Text style={{ color: c.deep }}>{t('A tax invoice of NPR 10,000 or more needs a name and an address.')}</Text>}
      <Choice toggle on={company} label={big ? t('Name and address on the tax invoice') : t('Tax invoice for a company')} onPress={() => setCompany(!company)} />
      {company && <>
        <Field label={big ? t('Name') : t('Company name')} value={buyer.buyerName} maxLength={120} onChangeText={buyerName => setBuyer({ ...buyer, buyerName })} />
        <Field label={t('Address')} value={buyer.buyerAddress} maxLength={200} onChangeText={buyerAddress => setBuyer({ ...buyer, buyerAddress })} />
        <Field label="PAN" value={buyer.buyerTaxId} maxLength={15} keyboardType="number-pad" onChangeText={buyerTaxId => setBuyer({ ...buyer, buyerTaxId })} />
      </>}
      <Btn primary label={stay.stay.visit ? due > 0 ? t('Take {amount} and close the bill', { amount: money(due, cur) }) : t('Close the bill') : due > 0 ? t('Take {amount} and check out', { amount: money(due, cur) }) : t('Check out')} disabled={busy || (due > 0 && (left !== 0 || !pays.every(paid))) || (credit && !khata)}
        onPress={() => step('check-out', { expectedTotal: stay.totalToday, payments: due > 0 ? pays : [], creditAccountId: credit ? khata : null, giveBackMethod: due < 0 ? back : null,
          ...(company ? { buyerName: buyer.buyerName.trim() || null, buyerAddress: buyer.buyerAddress.trim() || null, buyerTaxId: buyer.buyerTaxId.trim() || null, fullInvoice: true } : {}) })} />
    </Card>
  );
}

const s = StyleSheet.create({
  card: { borderWidth: 1, borderRadius: radius.card, padding: 14, gap: 10 },
  between: { flexDirection: 'row', alignItems: 'center', gap: 10 },
  wrap: { flexDirection: 'row', flexWrap: 'wrap', gap: 8 },
  input: { minHeight: 48, borderWidth: 1, borderRadius: radius.control, paddingHorizontal: 12, fontSize: 16 },
});
