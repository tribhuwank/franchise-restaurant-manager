import { useCallback, useEffect, useState } from 'react';
import { ActivityIndicator, Linking, Pressable, StyleSheet, View } from 'react-native';
import { Card, Field, Stepper } from '@/components/hotel-stay';
import { Btn, Choice, Sheet } from '@/components/screen';
import { Text } from '@/components/text';
import { api, money, type HotelDiary, type HotelService, type Outlet, type ServiceBooking, type StayRow } from '@/lib/api';
import { addDays, guests } from '@/lib/hotel';
import { dateLocale, useT } from '@/lib/i18n';
import { useSession } from '@/lib/session';
import { fonts, radius, useColors } from '@/lib/theme';

const err = (e: unknown) => (e instanceof Error ? e.message : String(e));
const STATUS: Record<ServiceBooking['status'], string> = { Requested: 'Waiting', Confirmed: 'Booked', Done: 'Done', Declined: 'Declined', Cancelled: 'Cancelled', NoShow: "Didn't come" };
const CLOCK = /^([01]\d|2[0-3]):[0-5]\d$/;

function useWhen() {
  const { t, lang } = useT();
  const day = (d: string) => new Date(`${d}T00:00:00Z`).toLocaleDateString(dateLocale(lang), { timeZone: 'UTC', weekday: 'short', day: 'numeric', month: 'short' });
  return { day, when: (r: ServiceBooking) => r.nights ? `${day(r.date)}, ${t('{n} nights', { n: r.nights })}` : `${day(r.date)}, ${r.time} – ${r.endDate === r.date ? '' : `${day(r.endDate)}, `}${r.endTime}` };
}

/** Trips, halls and services: what guests asked for on the website, and what is booked for the coming days. */
export function Services({ outlet, booking, onBooked, onBill }: { outlet: Outlet; booking: boolean; onBooked: () => void; onBill: (stay: number) => void }) {
  const c = useColors();
  const { t } = useT();
  const { when } = useWhen();
  const [d, setD] = useState<HotelDiary | null>(null);
  const [open, setOpen] = useState<ServiceBooking | null>(null);
  const [error, setError] = useState<string | null>(null);
  const load = useCallback(() => { api.hotelDiary(outlet.id).then(x => { setD(x); setError(null); }).catch(e => setError(err(e))); }, [outlet.id]);
  useEffect(() => {
    load();
    const timer = setInterval(load, 30_000);
    return () => clearInterval(timer);
  }, [load]);
  const row = (r: ServiceBooking) => (
    <Pressable key={r.id} onPress={() => setOpen(r)} accessibilityRole="button" style={({ pressed }) => [s.row, { backgroundColor: c.card, borderColor: r.status === 'Requested' ? c.red : c.line, opacity: pressed ? 0.7 : 1 }]}>
      <View style={{ flex: 1 }}>
        <Text style={{ color: c.ink, fontFamily: fonts.bold, fontSize: 17 }}>{r.what}</Text>
        <Text style={{ color: c.mute }}>{when(r)}</Text>
        <Text style={{ color: c.mute }}>{r.name} · {guests(t, r.people + r.children)}</Text>
      </View>
      <Text style={{ color: c.deep, fontFamily: fonts.semi }}>{t(STATUS[r.status])}</Text>
    </Pressable>);
  const title = (text: string) => <Text style={{ color: c.ink, fontFamily: fonts.bold, fontSize: 18, marginTop: 10, marginBottom: 8 }}>{text}</Text>;
  const live = d?.bookings.filter(r => r.status === 'Confirmed') ?? [];
  if (!d) return error ? <Text style={{ color: c.bad }}>{error}</Text> : <ActivityIndicator />;
  return (
    <>
      {error && <Text style={{ color: c.bad }}>{error}</Text>}
      {d.requests.length > 0 && <>{title(t('Asked for on the website'))}{d.requests.map(row)}</>}
      {title(t('Next 30 days'))}
      {live.length === 0 ? <Text style={{ color: c.mute }}>{d.services.length === 0 ? t('A manager adds trips, halls and services on the outlet website.') : t('Nothing booked yet.')}</Text> : live.map(row)}
      {booking && <BookService outlet={outlet} d={d} onClose={onBooked} onDone={r => { onBooked(); load(); setOpen(r); }} />}
      {open && <BookingSheet key={open.id} outlet={outlet} row={open} today={d.today} onClose={() => { setOpen(null); load(); }} onChange={setOpen} onBill={id => { setOpen(null); onBill(id); }} />}
    </>
  );
}

/** Whose bill it goes on: a guest who is staying or coming, or a bill of its own. */
function PickBill({ outlet, value, onChange }: { outlet: Outlet; value: number | null; onChange: (id: number | null) => void }) {
  const c = useColors();
  const { t } = useT();
  const [stays, setStays] = useState<StayRow[]>([]);
  useEffect(() => { api.openBills(outlet.id).then(setStays).catch(() => {}); }, [outlet.id]);
  return (
    <>
      <Text style={{ color: c.ink, fontFamily: fonts.semi }}>{t('Put it on')}</Text>
      <View style={s.wrap}><Choice on={value === null} label={t('A bill of its own')} onPress={() => onChange(null)} />
        {stays.map(x => <Choice key={x.id} on={value === x.id} label={`${x.roomName ? `${x.roomName} · ` : ''}${x.guestName}`} onPress={() => onChange(x.id)} />)}</View>
    </>
  );
}

function BookService({ outlet, d, onClose, onDone }: { outlet: Outlet; d: HotelDiary; onClose: () => void; onDone: (r: ServiceBooking) => void }) {
  const c = useColors();
  const { t } = useT();
  const { day } = useWhen();
  const services = d.services.filter(x => x.active);
  const [service, setService] = useState<HotelService | null>(services.length === 1 ? services[0] : null);
  const [f, setF] = useState({ inDays: 0, time: services[0]?.times[0] ?? '10:00', people: 1, hours: 1, name: '', phone: '', note: '' });
  const [stay, setStay] = useState<number | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const set = (x: Partial<typeof f>) => setF(v => ({ ...v, ...x }));
  const total = service ? service.price * (service.per === 'Person' ? f.people : service.per === 'Hour' ? f.hours : 1) : 0;
  const save = (service: HotelService) => {
    setBusy(true); setError(null);
    api.bookService(outlet.id, { serviceId: service.id, date: addDays(d.today, f.inDays), time: f.time, people: f.people, hours: service.per === 'Hour' ? f.hours : null, name: f.name.trim(), phone: f.phone.trim() || null,
      note: f.note.trim() || null, stayId: service.partner ? null : stay }).then(onDone).catch(e => setError(err(e))).finally(() => setBusy(false));
  };
  return (
    <Sheet title={t('Book a service')} onClose={onClose}>
      {services.length === 0 && <Text style={{ color: c.mute }}>{t('A manager adds trips, halls and services on the outlet website.')}</Text>}
      <View style={s.wrap}>{services.map(x => <Choice key={x.id} on={service?.id === x.id} label={`${x.name}, ${x.price ? money(x.price, d.currency) : t('No charge')}`} onPress={() => { setService(x); set({ time: x.times[0] ?? f.time }); }} />)}</View>
      {service && <>
        <Card>
          <Stepper label={t('Day')} value={f.inDays} text={f.inDays === 0 ? t('Today') : day(addDays(d.today, f.inDays))} min={0} max={365} onChange={inDays => set({ inDays })} />
          <Stepper label={t('People')} value={f.people} min={1} max={service.capacity ?? 5000} onChange={people => set({ people })} />
          {service.per === 'Hour' && <Stepper label={t('Hours')} value={f.hours} min={1} max={72} onChange={hours => set({ hours })} />}
          {service.times.length > 0 && <View style={s.wrap}>{service.times.map(x => <Choice key={x} on={f.time === x} label={x} onPress={() => set({ time: x })} />)}</View>}
          <Field label={t('Starts at')} value={f.time} onChangeText={time => set({ time })} maxLength={5} placeholder="14:00" keyboardType="numbers-and-punctuation" />
        </Card>
        <Field label={t("Guest's name")} value={f.name} onChangeText={name => set({ name })} maxLength={80} />
        <Field label={t('Phone')} value={f.phone} onChangeText={phone => set({ phone })} keyboardType="phone-pad" maxLength={20} />
        {service.partner ? <Text style={{ color: c.deep }}>{t('{name} runs this and is paid by the guest.', { name: service.partner })}</Text> : <PickBill outlet={outlet} value={stay} onChange={setStay} />}
        <Field label={t('Note')} value={f.note} onChangeText={note => set({ note })} maxLength={300} />
        {error && <Text style={{ color: c.bad }} accessibilityLiveRegion="polite">{error}</Text>}
        <Btn primary label={total > 0 ? `${t('Book')}: ${money(total, d.currency)}` : t('Book')} disabled={busy || !f.name.trim() || !CLOCK.test(f.time)} onPress={() => save(service)} />
      </>}
    </Sheet>
  );
}

function BookingSheet({ outlet, row: r, today, onClose, onChange, onBill }: { outlet: Outlet; row: ServiceBooking; today: string; onClose: () => void; onChange: (r: ServiceBooking) => void; onBill: (stay: number) => void }) {
  const c = useColors();
  const { t } = useT();
  const { when } = useWhen();
  const { can } = useSession();
  const [stay, setStay] = useState<number | null>(null);
  const [ending, setEnding] = useState<'decline' | 'cancel' | 'noShow' | null>(null);
  const [reason, setReason] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const step = (name: string, body: object) => {
    setBusy(true); setError(null);
    api.serviceDo(outlet.id, r.id, name, body).then(x => { setEnding(null); onChange(x); }).catch(e => setError(err(e))).finally(() => setBusy(false));
  };
  const room = r.serviceId === null, begun = r.date <= today, manager = can('Manager');
  const cancel = (keepCharge: boolean) => step(ending === 'decline' ? 'decline' : 'cancel', { reason: reason.trim(), noShow: ending === 'noShow', keepCharge });
  return (
    <Sheet title={r.what} onClose={onClose}>
      <Card>
        <Text style={{ color: c.deep, fontFamily: fonts.semi }}>{t(STATUS[r.status])}</Text>
        <Text style={{ color: c.ink, fontFamily: fonts.bold }}>{when(r)}</Text>
        <Text style={{ color: c.ink }}>{r.name} · {guests(t, r.people + r.children)}</Text>
        <Text style={{ color: c.ink }}>{r.amount ? money(r.amount, r.currency) : t('No charge')}{r.due ? ` · ${r.due > 0 ? t('Left to pay') : t('To give back')} ${money(Math.abs(r.due), r.currency)}` : ''}</Text>
        {r.partner && <Text style={{ color: c.mute }}>{t('{name} runs this and is paid by the guest.', { name: r.partner })}</Text>}
        {r.note && <Text style={{ color: c.ink }}>{r.note}</Text>}
        {r.reason && <Text style={{ color: c.mute }}>{r.reason}</Text>}
        {r.phone && <View style={s.wrap}><Btn small label={r.phone} onPress={() => Linking.openURL(`tel:${r.phone}`).catch(() => {})} /></View>}
      </Card>
      {error && <Text style={{ color: c.bad }} accessibilityLiveRegion="polite">{error}</Text>}
      {r.status === 'Requested' && !ending && <>
        {!room && !r.partner && r.amount > 0 && <PickBill outlet={outlet} value={stay} onChange={setStay} />}
        <Btn primary label={t('Confirm')} disabled={busy} onPress={() => step('confirm', { stayId: stay })} />
        <Btn label={t('Decline')} onPress={() => setEnding('decline')} />
      </>}
      {r.status !== 'Requested' && r.stayId !== null && !ending && <Btn primary={r.status === 'Confirmed'} label={room ? t('Open the booking') : t('Open the bill')} onPress={() => onBill(r.stayId!)} />}
      {r.status === 'Confirmed' && !room && !ending && <>
        {begun && <Btn label={t('Done')} disabled={busy} onPress={() => step('done', {})} />}
        {begun && <Btn label={t("They didn't come")} onPress={() => setEnding('noShow')} />}
        <Btn label={t('Cancel the booking')} onPress={() => setEnding('cancel')} />
      </>}
      {ending && <Card>
        <Field label={t('Why? The guest sees this.')} value={reason} onChangeText={setReason} maxLength={200} />
        {ending === 'decline' ? <Btn primary label={t('Decline')} disabled={busy || !reason.trim()} onPress={() => cancel(false)} /> : <>
          {(!begun || manager || r.stayId === null) && <Btn primary label={r.stayId === null ? t('Save') : t('Save and take it off the bill')} disabled={busy || !reason.trim()} onPress={() => cancel(false)} />}
          {r.stayId !== null && <Btn label={t('Save and leave it on the bill')} disabled={busy || !reason.trim()} onPress={() => cancel(true)} />}
        </>}
        <Btn label={t('Back')} onPress={() => setEnding(null)} />
      </Card>}
    </Sheet>
  );
}

const s = StyleSheet.create({
  row: { flexDirection: 'row', alignItems: 'center', gap: 10, borderWidth: 1, borderRadius: radius.card, padding: 14, marginBottom: 8 },
  wrap: { flexDirection: 'row', flexWrap: 'wrap', gap: 8 },
});
