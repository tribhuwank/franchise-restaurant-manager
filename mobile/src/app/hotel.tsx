import { useCallback, useState } from 'react';
import { ActivityIndicator, Alert, Pressable, StyleSheet, View } from 'react-native';
import { useFocusEffect } from 'expo-router';
import { Services } from '@/components/hotel-services';
import { BookSheet, StaySheet } from '@/components/hotel-stay';
import { Btn, Screen, Tabs } from '@/components/screen';
import { Text } from '@/components/text';
import { api, money, type HotelBoard, type HotelRoom, type StayRow } from '@/lib/api';
import { dateLocale, useT } from '@/lib/i18n';
import { useOutlet } from '@/lib/outlet';
import { fonts, radius, useColors } from '@/lib/theme';
import { guests } from '@/lib/hotel';

type View_ = 'today' | 'rooms' | 'coming' | 'services';

/** The front desk on a phone: who arrives and leaves today, the rooms, and the bookings to come. */
export default function Hotel() {
  const c = useColors();
  const { outlet } = useOutlet();
  const { t, lang } = useT();
  const [view, setView] = useState<View_>('today');
  const [board, setBoard] = useState<HotelBoard | null>(null);
  const [coming, setComing] = useState<StayRow[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [open, setOpen] = useState<number | null>(null);
  const [booking, setBooking] = useState<{ typeId?: number; roomId?: number } | null>(null);
  const [serving, setServing] = useState(false);
  const id = outlet?.id;
  const load = useCallback(() => {
    if (!id) return;
    const fail = (e: unknown) => setError(e instanceof Error ? e.message : String(e));
    api.hotel(id).then(b => { setBoard(b); setError(null); }).catch(fail);
    api.hotelBookings(id).then(setComing).catch(fail);
  }, [id]);
  useFocusEffect(useCallback(() => {
    load();
    const timer = setInterval(load, 30_000);
    return () => clearInterval(timer);
  }, [load]));

  const day = (d: string) => new Date(`${d}T00:00:00Z`).toLocaleDateString(dateLocale(lang), { timeZone: 'UTC', day: 'numeric', month: 'short' });
  const b = board;
  const card = [s.card, { backgroundColor: c.card, borderColor: c.line }];
  const row = (x: StayRow, action?: string) => (
    <Pressable key={x.id} onPress={() => setOpen(x.id)} accessibilityRole="button" style={({ pressed }) => [card, s.between, { opacity: pressed ? 0.7 : 1 }]}>
      <View style={{ flex: 1 }}>
        <Text style={{ color: c.ink, fontFamily: fonts.bold, fontSize: 17 }}>{x.roomName ? `${x.roomName} · ` : ''}{x.guestName}</Text>
        <Text style={{ color: c.mute }}>{x.typeName} · {day(x.arrive)} – {day(x.depart)} · {guests(t, x.adults + x.children)}</Text>
      </View>
      {action && <Text style={{ color: c.deep, fontFamily: fonts.semi }}>{action}</Text>}
    </Pressable>);
  const room = (r: HotelRoom) => {
    const off = r.state === 'OutOfOrder';
    return (
      <View key={r.id} style={[card, s.room, { backgroundColor: r.stay ? c.tint : c.card, borderColor: r.stay ? c.red : c.line, opacity: off ? 0.5 : 1 }]}>
        <Pressable disabled={off} onPress={() => (r.stay ? setOpen(r.stay.id) : setBooking({ typeId: r.typeId, roomId: r.id }))} accessibilityRole="button" accessibilityLabel={t('Room {name}', { name: r.name })} style={{ gap: 2, minHeight: 72 }}>
          <Text style={{ color: r.stay ? c.deep : c.ink, fontFamily: fonts.bold, fontSize: 20 }}>{r.name}</Text>
          <Text style={{ color: c.mute, fontSize: 14 }}>{r.typeName}</Text>
          <Text style={{ color: c.ink, fontSize: 14 }} numberOfLines={2}>{r.stay ? `${r.stay.guestName}, ${t('until {day}', { day: day(r.stay.depart) })}` : off ? t('Out of order') : r.nextArrive ? t('Kept for {day}', { day: day(r.nextArrive) }) : t('Free')}</Text>
        </Pressable>
        {r.state === 'Dirty' && <Btn small label={t('Mark clean')} onPress={() => api.roomClean(id!, r.id).then(load).catch(e => Alert.alert(t('Not saved'), e instanceof Error ? e.message : String(e)))} />}
      </View>);
  };
  const none = (text: string) => <Text style={{ color: c.mute, marginBottom: 8 }}>{text}</Text>;
  const later = (coming ?? []).filter(x => b && x.arrive > b.today);

  return (
    <Screen title={t('Hotel')} footer={b?.settings.on && view === 'services' ? <Btn primary label={t('Book a service')} onPress={() => setServing(true)} /> : b?.settings.on && b.rooms.length > 0 ? <Btn primary label={t('Book a room')} onPress={() => setBooking({})} /> : undefined}>
      {error && <Text style={{ color: c.bad, marginBottom: 8 }}>{error}</Text>}
      {!b ? !error && <ActivityIndicator /> : !b.settings.on ? none(t('A manager adds the rooms on the outlet website, under Rooms & prices.')) : <>
        <Tabs value={view} onChange={setView} options={[['today', t('Today')], ['rooms', t('Rooms')], ['coming', t('Coming')], ['services', t('Services')]]} />
        {view === 'services' && outlet && <Services outlet={outlet} booking={serving} onBooked={() => setServing(false)} onBill={setOpen} />}
        {view !== 'services' && b.rooms.length === 0 && none(t('A manager adds the rooms on the outlet website, under Rooms & prices.'))}
        {view === 'today' && <>
          {!!b.requests && <View style={{ marginBottom: 8 }}><Btn label={t('Requests from the website: {n}', { n: b.requests })} onPress={() => setView('services')} /></View>}
          <View style={[card, s.stats]}>
            {([[b.guests, t('staying')], [b.free, t('rooms free')], [b.toClean, t('to clean')], [b.fnmisWaiting, t('for FNMIS')]] as [number, string][]).map(([n, label]) => (
              <View key={label} style={{ flex: 1, alignItems: 'center' }}><Text style={{ color: c.ink, fontFamily: fonts.bold, fontSize: 22 }}>{n}</Text><Text style={{ color: c.mute, fontSize: 13, textAlign: 'center' }}>{label}</Text></View>))}
          </View>
          <Text style={[s.h, { color: c.ink }]}>{t('Arriving')}</Text>
          {b.arrivals.length === 0 ? none(t('Nobody else today.')) : b.arrivals.map(x => row(x, t('Check in')))}
          <Text style={[s.h, { color: c.ink }]}>{t('Leaving')}</Text>
          {b.leaving.length === 0 ? none(t('Nobody leaves today.')) : b.leaving.map(x => row(x, x.due > 0 ? money(x.due, b.currency) : t('Check out')))}
        </>}
        {view === 'rooms' && <View style={s.grid}>{b.rooms.filter(r => r.active).map(room)}</View>}
        {view === 'coming' && (later.length === 0 ? none(t('No bookings yet.')) : later.map(x => row(x)))}
      </>}
      {booking && b && outlet && <BookSheet outlet={outlet} board={b} start={booking} onClose={() => setBooking(null)} onDone={x => { setBooking(null); load(); if (x.stay.arrive <= b.today) setOpen(x.stay.id); }} />}
      {open !== null && b && outlet && <StaySheet key={open} outlet={outlet} board={b} id={open} onClose={() => { setOpen(null); load(); }} />}
    </Screen>
  );
}

const s = StyleSheet.create({
  card: { borderWidth: 1, borderRadius: radius.card, padding: 14, marginBottom: 8, gap: 8 },
  between: { flexDirection: 'row', alignItems: 'center', gap: 10 },
  stats: { flexDirection: 'row', paddingHorizontal: 6 },
  grid: { flexDirection: 'row', flexWrap: 'wrap', gap: 10 },
  room: { width: '47%', flexGrow: 1, marginBottom: 0 },
  h: { fontSize: 18, fontFamily: fonts.bold, marginTop: 10, marginBottom: 8 },
});
