import { useCallback, useEffect, useState } from 'react';
import { Alert, StyleSheet, View } from 'react-native';
import { Switch } from '@/components/switch';
import { Text, TextInput } from '@/components/text';
import { useFocusEffect } from 'expo-router';
import { Btn } from '@/components/screen';
import { api, type Booking, type BookingDay, type TableInfo, type WaitEntry } from '@/lib/api';
import { useT } from '@/lib/i18n';
import { useOutlet } from '@/lib/outlet';
import { fonts, radius, useColors } from '@/lib/theme';

const pad = (n: number) => String(n).padStart(2, '0');
const iso = (d: Date) => `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`;
const hhmm = (s: string) => { const d = new Date(s); return `${pad(d.getHours())}:${pad(d.getMinutes())}`; };
const err = (e: unknown) => (e instanceof Error ? e.message : String(e));

/** The day's bookings and the walk-in waitlist, inside the Tables tab. */
export function BookingsPanel({ tables, manager, onSeated }: { tables: TableInfo[]; manager: boolean; onSeated: () => void }) {
  const c = useColors();
  const { outlet } = useOutlet();
  const { t } = useT();
  const [date, setDate] = useState(() => new Date());
  const [day, setDay] = useState<BookingDay | null>(null);
  const [adding, setAdding] = useState<'booking' | 'wait' | null>(null);
  const [seatFor, setSeatFor] = useState<WaitEntry | null>(null);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(() => {
    if (!outlet) return;
    api.bookings(outlet.id, iso(date)).then(d => { setDay(d); setError(null); }).catch(e => setError(err(e)));
  }, [outlet, date]);
  useFocusEffect(useCallback(() => {
    load();
    const id = setInterval(load, 30_000);
    return () => clearInterval(id);
  }, [load]));

  if (!outlet) return null;
  const act = (p: Promise<unknown>) => p.then(() => { load(); onSeated(); }).catch(e => Alert.alert(t('Not saved'), err(e)));
  const shift = (n: number) => setDate(d => { const x = new Date(d); x.setDate(x.getDate() + n); return x; });
  const today = iso(date) === iso(new Date());
  const upcoming = day?.bookings.filter(b => b.status === 'Booked') ?? [];
  const covers = upcoming.reduce((a, b) => a + b.partySize, 0);
  const freeTables = tables.filter(x => x.active && !x.tab);
  const card = [s.card, { backgroundColor: c.card, borderColor: c.line }];

  return (
    <View style={{ gap: 10 }}>
      {error && <Text style={{ color: c.bad }}>{error}</Text>}
      {day && !day.settings.sms && <Text style={{ color: c.mute }}>{t('Texts to guests are off. A manager can set up the SMS phone on the Deliveries tab.')}</Text>}

      <Text style={[s.h, { color: c.ink }]}>{t('Waitlist')}</Text>
      {day?.waiting.length === 0 && <Text style={{ color: c.mute }}>{t('Nobody is waiting.')}</Text>}
      {day?.waiting.map(w => (
        <View key={w.id} style={card}>
          <View style={s.between}>
            <Text style={{ color: c.ink, fontWeight: '700', flex: 1 }}>{w.position}. {w.name} · {t('{n} guests', { n: w.partySize })}</Text>
            <Text style={{ color: w.status === 'Notified' ? c.ok : c.mute }}>
              {w.status === 'Notified' ? t('Told table is ready') : t('Waiting {n} min', { n: Math.max(0, Math.round((Date.now() - Date.parse(w.addedAt)) / 60000)) })}
            </Text>
          </View>
          <View style={[s.row, { flexWrap: 'wrap' }]}>
            <Btn small label={t('Table ready')} onPress={() => api.waitReady(outlet.id, w.id).then(r => { load(); if (!r.texted && w.phone) Alert.alert(t('Text not sent'), t('Call or wave them over.')); }).catch(e => Alert.alert(t('Not saved'), err(e)))} />
            <Btn small primary label={t('Seat')} onPress={() => setSeatFor(w)} />
            <Btn small label={t('Left')} onPress={() => act(api.waitLeft(outlet.id, w.id))} />
          </View>
          {seatFor?.id === w.id && (
            <View style={[s.row, { flexWrap: 'wrap' }]}>
              {freeTables.filter(x => x.seats >= w.partySize).concat(freeTables.filter(x => x.seats < w.partySize)).map(x => (
                <Btn key={x.id} small label={`${x.name} (${x.seats})`} onPress={() => { setSeatFor(null); act(api.seatWait(outlet.id, w.id, x.id)); }} />
              ))}
              {freeTables.length === 0 && <Text style={{ color: c.mute }}>{t('No free tables right now.')}</Text>}
            </View>
          )}
        </View>
      ))}
      {adding === 'wait' ? <NewWait onClose={() => setAdding(null)} onSaved={() => { setAdding(null); load(); }} />
        : <Btn label={t('Add to waitlist')} onPress={() => setAdding('wait')} />}

      <View style={[s.between, { marginTop: 12 }]}>
        <Btn small label="‹" onPress={() => shift(-1)} />
        <Text style={[s.h, { color: c.ink, marginTop: 0, flex: 1, textAlign: 'center' }]}>
          {t('Bookings')} · {today ? t('Today') : date.toLocaleDateString([], { weekday: 'short', day: 'numeric', month: 'short' })}
        </Text>
        <Btn small label="›" onPress={() => shift(1)} />
      </View>
      <Text style={{ color: c.mute }}>{t('{n} bookings, {g} guests to come.', { n: upcoming.length, g: covers })}</Text>
      {day?.bookings.map(b => <BookingRow key={b.id} b={b} onAct={act} />)}
      {adding === 'booking' ? <NewBooking date={date} onClose={() => setAdding(null)} onSaved={() => { setAdding(null); load(); }} />
        : <Btn label={t('New booking')} onPress={() => setAdding('booking')} />}

      {manager && day && <Settings initial={day.settings} onSaved={load} />}
    </View>
  );
}

function BookingRow({ b, onAct }: { b: Booking; onAct: (p: Promise<unknown>) => void }) {
  const c = useColors();
  const { outlet } = useOutlet();
  const { t } = useT();
  if (!outlet) return null;
  const done = b.status !== 'Booked';
  const label: Record<Booking['status'], string> = { Booked: '', Seated: t('Seated'), Cancelled: t('Cancelled'), NoShow: t('No-show') };
  return (
    <View style={[s.card, { backgroundColor: c.card, borderColor: c.line, opacity: done ? 0.6 : 1 }]}>
      <View style={s.between}>
        <Text style={{ color: c.ink, fontWeight: '800', fontSize: 17 }}>{hhmm(b.at)}</Text>
        <Text style={{ color: c.ink, fontWeight: '700', flex: 1 }}>{b.name} · {t('{n} guests', { n: b.partySize })}</Text>
        <Text style={{ color: c.mute }}>{b.table ?? ''}{done ? ` · ${label[b.status]}` : ''}</Text>
      </View>
      <Text style={{ color: c.mute }}>
        {b.phone}{b.source === 'web' ? ` · ${t('booked online')}` : ''}{b.reminded ? ` · ${t('reminded')}` : ''}{b.note ? ` · ${b.note}` : ''}
      </Text>
      {!done && (
        <View style={s.row}>
          <Btn small primary label={t('Seat')} onPress={() => onAct(api.seatBooking(outlet.id, b.id))} />
          <Btn small label={t('No-show')} onPress={() => onAct(api.noShow(outlet.id, b.id))} />
          <Btn small label={t('Cancel')} onPress={() => Alert.alert(t('Cancel booking?'), `${b.name}, ${hhmm(b.at)}`, [
            { text: t('Keep') }, { text: t('Cancel booking'), style: 'destructive', onPress: () => onAct(api.cancelBooking(outlet.id, b.id)) }])} />
        </View>
      )}
    </View>
  );
}

function NewBooking({ date, onClose, onSaved }: { date: Date; onClose: () => void; onSaved: () => void }) {
  const c = useColors();
  const { outlet } = useOutlet();
  const { t } = useT();
  const [name, setName] = useState('');
  const [phone, setPhone] = useState('');
  const [size, setSize] = useState('2');
  const [time, setTime] = useState('19:00');
  const [note, setNote] = useState('');
  const input = [s.input, { borderColor: c.line, color: c.ink, backgroundColor: c.card }];
  const save = () => {
    const m = /^(\d{1,2}):(\d{2})$/.exec(time.trim());
    if (!outlet || !m) { Alert.alert(t('Not saved'), t('Write the time like 19:30.')); return; }
    const at = new Date(date.getFullYear(), date.getMonth(), date.getDate(), +m[1], +m[2]);
    api.addBooking(outlet.id, { name: name.trim(), phone, partySize: Number(size) || 0, at: at.toISOString(), note: note.trim() || null })
      .then(onSaved).catch(e => Alert.alert(t('Not saved'), err(e)));
  };
  return (
    <View style={[s.card, { backgroundColor: c.card, borderColor: c.line }]}>
      <TextInput style={input} value={name} onChangeText={setName} placeholder={t('Name')} placeholderTextColor={c.mute} accessibilityLabel={t('Name')} />
      <TextInput style={input} value={phone} onChangeText={setPhone} keyboardType="phone-pad" placeholder={t('Mobile number')} placeholderTextColor={c.mute} accessibilityLabel={t('Mobile number')} />
      <View style={s.row}>
        <TextInput style={[input, { flex: 1, minWidth: 0 }]} value={size} onChangeText={setSize} keyboardType="number-pad" accessibilityLabel={t('Guests')} placeholder={t('Guests')} placeholderTextColor={c.mute} />
        <TextInput style={[input, { flex: 1, minWidth: 0 }]} value={time} onChangeText={setTime} accessibilityLabel={t('Time')} placeholder="19:30" placeholderTextColor={c.mute} />
      </View>
      <TextInput style={input} value={note} onChangeText={setNote} placeholder={t('Note (optional)')} placeholderTextColor={c.mute} accessibilityLabel={t('Note (optional)')} />
      <View style={s.row}>
        <Btn label={t('Cancel')} onPress={onClose} />
        <View style={{ flex: 1 }}><Btn primary label={t('Book')} onPress={save} disabled={!name.trim() || !phone.trim()} /></View>
      </View>
    </View>
  );
}

function NewWait({ onClose, onSaved }: { onClose: () => void; onSaved: () => void }) {
  const c = useColors();
  const { outlet } = useOutlet();
  const { t } = useT();
  const [name, setName] = useState('');
  const [phone, setPhone] = useState('');
  const [size, setSize] = useState('2');
  const input = [s.input, { borderColor: c.line, color: c.ink, backgroundColor: c.card }];
  const save = () => {
    if (!outlet) return;
    api.addWait(outlet.id, { name: name.trim(), phone: phone.trim() || null, partySize: Number(size) || 0 }).then(onSaved).catch(e => Alert.alert(t('Not saved'), err(e)));
  };
  return (
    <View style={[s.card, { backgroundColor: c.card, borderColor: c.line }]}>
      <TextInput style={input} value={name} onChangeText={setName} placeholder={t('Name')} placeholderTextColor={c.mute} accessibilityLabel={t('Name')} />
      <View style={s.row}>
        <TextInput style={[input, { flex: 2, minWidth: 0 }]} value={phone} onChangeText={setPhone} keyboardType="phone-pad" placeholder={t('Mobile (for a text)')} placeholderTextColor={c.mute} accessibilityLabel={t('Mobile (for a text)')} />
        <TextInput style={[input, { flex: 1, minWidth: 0 }]} value={size} onChangeText={setSize} keyboardType="number-pad" accessibilityLabel={t('Guests')} />
      </View>
      <View style={s.row}>
        <Btn label={t('Cancel')} onPress={onClose} />
        <View style={{ flex: 1 }}><Btn primary label={t('Add to waitlist')} onPress={save} disabled={!name.trim()} /></View>
      </View>
    </View>
  );
}

/** Manager only: online bookings on or off, the hours they can start, and the biggest party. */
function Settings({ initial, onSaved }: { initial: BookingDay['settings']; onSaved: () => void }) {
  const c = useColors();
  const { t } = useT();
  const { outlet } = useOutlet();
  const [on, setOn] = useState(initial.bookings);
  const [hours, setHours] = useState(initial.hours);
  const [max, setMax] = useState(String(initial.maxParty));
  useEffect(() => { setOn(initial.bookings); setHours(initial.hours); setMax(String(initial.maxParty)); }, [initial]);
  const input = [s.input, { borderColor: c.line, color: c.ink, backgroundColor: c.card, flex: 1, minWidth: 0 }];
  const save = (bookings = on) => outlet && api.setBookingSettings(outlet.id, { bookings, hours: hours.trim() || null, maxParty: Number(max) || null })
    .then(onSaved).catch(e => Alert.alert(t('Not saved'), err(e)));
  return (
    <View style={[s.card, { backgroundColor: c.card, borderColor: c.line, marginTop: 12 }]}>
      <View style={s.between}>
        <Text style={{ color: c.ink, flex: 1, fontWeight: '700' }}>{t('Guests can book on the website')}</Text>
        <Switch value={on} onValueChange={v => { setOn(v); save(v); }} accessibilityLabel={t('Guests can book on the website')} />
      </View>
      <Text style={{ color: c.mute }}>{t('Booking times (first and last) and the biggest party online')}</Text>
      <View style={s.row}>
        <TextInput style={input} value={hours} onChangeText={setHours} placeholder="11:00-21:30" placeholderTextColor={c.mute} accessibilityLabel={t('Booking hours')} />
        <TextInput style={input} value={max} onChangeText={setMax} keyboardType="number-pad" accessibilityLabel={t('Biggest party')} />
        <Btn small label={t('Save')} onPress={() => save()} />
      </View>
    </View>
  );
}

const s = StyleSheet.create({
  h: { fontSize: 18, fontFamily: fonts.bold, marginTop: 4 },
  card: { padding: 16, borderRadius: radius.card, borderWidth: 1, gap: 8 },
  row: { flexDirection: 'row', gap: 8, alignItems: 'center' },
  between: { flexDirection: 'row', justifyContent: 'space-between', alignItems: 'center', gap: 8 },
  input: { borderWidth: 1, borderRadius: radius.control, paddingHorizontal: 12, minHeight: 48, fontSize: 16 },
});
