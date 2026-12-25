import { useCallback, useState, type ReactNode } from 'react';
import { Alert, Linking, Pressable, ScrollView, Share, StyleSheet, View } from 'react-native';
import { Switch } from '@/components/switch';
import { Text, TextInput } from '@/components/text';
import { useFocusEffect } from 'expo-router';
import { Btn, Choice, Screen, Sheet } from '@/components/screen';
import { api, money, type AlertLog, type Delivery, type DeliveryStatus, type PaySheet, type Rider, type SmsGateway, type Zone, trackingLink } from '@/lib/api';
import { RideSheet } from '@/components/ride-sheet';
import { useT } from '@/lib/i18n';
import { awayFrom, directionsUrl, type Away, type Point } from '@/lib/map';
import { useShareLocation, whereAmI } from '@/lib/share-location';
import { useOutlet } from '@/lib/outlet';
import { useSession } from '@/lib/session';
import { fonts, radius, useColors } from '@/lib/theme';

const REFRESH_MS = 15_000;
const err = (e: unknown) => (e instanceof Error ? e.message : String(e));
const SECTIONS: [DeliveryStatus[], string][] = [
  [['Waiting'], 'Waiting for a rider'], [['Assigned'], 'Getting ready to leave'], [['OnTheWay'], 'On the way'], [['Delivered', 'Failed'], 'Done today'],
];

/** Sent with Delivered: where the phone is, and the reason when it isn't at the address. */
type Proof = { latitude?: number; longitude?: number; reason?: string };
const at = (p: Point | null): Proof => (p ? { latitude: p.lat, longitude: p.lng } : {});

/** The outlet's own deliveries. Riders take and finish them; managers and cashiers hand them out and see the cash riders hold. */
export default function Deliveries() {
  const c = useColors();
  const { t } = useT();
  const { outlet } = useOutlet();
  const { user, can } = useSession();
  const rider = can('Rider');
  const desk = can('Manager', 'Cashier');
  const manager = can('Manager');
  const [list, setList] = useState<Delivery[]>([]);
  const [riders, setRiders] = useState<Rider[]>([]);
  const [zones, setZones] = useState<Zone[]>([]);
  const [error, setError] = useState<string | null>(null);
  const [finishing, setFinishing] = useState<{ job: Delivery; proof: Proof } | null>(null);
  /** Marking delivered away from the address: the rider says why first. */
  const [away, setAway] = useState<{ job: Delivery; here: Point | null; why: Away } | null>(null);
  const [checking, setChecking] = useState(false);
  const [failing, setFailing] = useState<Delivery | null>(null);
  /** The delivery whose map and details are open. */
  const [rideId, setRideId] = useState<number | null>(null);
  const [editing, setEditing] = useState<Partial<Zone> | null>(null);
  const [online, setOnline] = useState<boolean | null>(null);
  const [auto, setAuto] = useState<boolean | null>(null);
  const [onDuty, setOnDuty] = useState<boolean | null>(null);
  const [pay, setPay] = useState<PaySheet | null>(null);
  const [terms, setTerms] = useState<{ basePay: string; perKm: string } | null>(null);
  const [sms, setSms] = useState<SmsGateway | null>(null);
  const [smsForm, setSmsForm] = useState<{ enabled: boolean; url: string; user: string; password: string } | null>(null);
  const [testPhone, setTestPhone] = useState('');
  const [alerts, setAlerts] = useState<AlertLog[]>([]);
  const { sharing, here } = useShareLocation(outlet?.id, rider && list.some(d => d.riderId === user?.id && (d.status === 'Assigned' || d.status === 'OnTheWay')));

  const load = useCallback(() => {
    if (!outlet) return;
    api.deliveries(outlet.id).then(x => { setList(x); setError(null); }).catch(e => setError(err(e)));
    if (desk) api.riders(outlet.id).then(setRiders).catch(() => {});
    if (manager) api.zones(outlet.id).then(setZones).catch(() => {});
    if (desk) api.onlineOrdering(outlet.id).then(x => setOnline(x.open)).catch(() => {});
    api.dispatch(outlet.id).then(x => setAuto(x.autoAssign)).catch(() => {});
    if (rider) api.duty(outlet.id).then(x => setOnDuty(x.onDuty)).catch(() => {});
    if (rider || manager) api.riderPay(outlet.id).then(setPay).catch(() => {});
    if (manager) api.smsGateway(outlet.id).then(setSms).catch(() => {});
    if (manager) api.alertLog(outlet.id).then(setAlerts).catch(() => {});
  }, [outlet, desk, manager, rider]);
  useFocusEffect(useCallback(() => {
    load();
    const timer = setInterval(load, REFRESH_MS);
    return () => clearInterval(timer);
  }, [load]));

  if (!outlet) return <Screen title={t('Deliveries')}>{null}</Screen>;
  const act = (p: Promise<unknown>) => p.then(load).catch(e => { Alert.alert(t('Not done'), err(e)); load(); });
  const cashIn = (r: Rider) => Alert.alert(t('Cash from {name}', { name: r.name }), t('Did {name} hand you {amount}?', { name: r.name, amount: money(r.cashHeld, outlet.currency) }), [
    { text: t('Not yet'), style: 'cancel' },
    { text: t('Yes, received'), onPress: () => act(api.cashIn(outlet.id, r.userId)) },
  ]);
  const mine = (d: Delivery) => d.riderId === user?.id;
  const finish = (d: Delivery, proof: Proof) => {
    setAway(null);
    if (d.cashToCollect > 0) setFinishing({ job: d, proof }); else act(api.delivered(outlet.id, d.id, proof));
  };
  // At the customer's address a rider goes straight on; anywhere else they first say why.
  const deliver = async (d: Delivery) => {
    if (!rider || !d.deliverWithin) return finish(d, {});
    setChecking(true);
    const spot = d.latitude !== null ? await whereAmI() : null;
    setChecking(false);
    const why = awayFrom(d, spot);
    if (why) setAway({ job: d, here: spot, why }); else finish(d, at(spot));
  };
  // It closes by itself when the delivery is finished.
  const ride = list.find(d => d.id === rideId && d.status === 'OnTheWay');
  const owedTo = (id: number) => pay?.riders.find(r => r.riderId === id);
  const payOut = (r: Rider) => {
    const o = owedTo(r.userId);
    if (!o || o.total <= 0) return;
    Alert.alert(t('Pay {name}', { name: r.name }), t('{amount} for {n} deliveries, tips included. How did you pay?', { amount: money(o.total, outlet.currency), n: o.deliveries }), [
      ...(outlet.currency === 'NPR' ? ['Cash', 'eSewa', 'Bank'] : ['Cash', 'UPI', 'Bank']).map(m => ({ text: t(m), onPress: () => act(api.payRider(outlet.id, r.userId, m)) })),
      { text: t('Not yet'), style: 'cancel' as const },
    ]);
  };
  const me = rider && pay ? pay.riders[0] : undefined;

  return (
    <Screen title={t('Deliveries')}>
      {error && <Text style={{ color: c.bad, marginBottom: 8 }}>{error}</Text>}
      {rider && sharing !== 'off' && (
        <Text style={{ color: sharing === 'on' ? c.ok : c.bad, fontWeight: '600', marginBottom: 10 }}>
          {sharing === 'on' ? t('📍 Sharing your location with the customer while you deliver.')
            : sharing === 'denied' ? t('📍 Allow location for Nepali Grains in your phone settings so customers can see you coming.')
            : t("📍 This phone can't share its location.")}
        </Text>
      )}
      {me && (
        <View style={{ marginBottom: 14, padding: 16, borderRadius: radius.card, backgroundColor: c.card, borderWidth: 1, borderColor: c.line, gap: 2 }}>
          <Text style={{ color: c.ink, fontWeight: '700' }}>{t('My pay')}</Text>
          <Text style={{ color: c.ink, fontSize: 22, fontWeight: '800' }}>{money(me.total, outlet.currency)} <Text style={{ color: c.mute, fontSize: 14, fontWeight: '400' }}>{t('to be paid')}</Text></Text>
          <Text style={{ color: c.mute }}>{t('{n} deliveries · {km} km · tips {amount}', { n: me.deliveries, km: me.km.toFixed(1), amount: money(me.tips, outlet.currency) })}</Text>
          <Text style={{ color: c.mute }}>{t('Today: {n} delivered, {amount} earned', { n: me.todayDeliveries, amount: money(me.todayTotal, outlet.currency) })}</Text>
          <Text style={{ color: c.mute }}>{t('{base} a delivery + {perKm} a km', { base: money(pay!.terms.basePay, outlet.currency), perKm: money(pay!.terms.perKm, outlet.currency) })}</Text>
          {pay!.payouts[0] && <Text style={{ color: c.mute }}>{t('Last paid {amount} on {date}', { amount: money(pay!.payouts[0].total, outlet.currency), date: new Date(pay!.payouts[0].paidAt).toLocaleDateString() })}</Text>}
        </View>
      )}
      {desk && online !== null && (
        <View style={[s.between, { marginBottom: 14, padding: 16, borderRadius: radius.card, backgroundColor: c.card, borderWidth: 1, borderColor: c.line }]}>
          <Text style={{ color: online ? c.ok : c.bad, fontWeight: '700', flex: 1 }}>{online ? t('Website orders are open') : t('Website orders are paused')}</Text>
          {manager && <Btn small primary={!online} label={online ? t('Pause') : t('Open')}
            onPress={() => act(api.setOnlineOrdering(outlet.id, !online).then(x => setOnline(x.open)))} />}
        </View>
      )}
      {rider && onDuty !== null && (
        <View style={[s.between, { marginBottom: 14, padding: 16, borderRadius: radius.card, backgroundColor: c.card, borderWidth: 1, borderColor: c.line }]}>
          <View style={{ flex: 1 }}>
            <Text style={{ color: onDuty ? c.ok : c.ink, fontWeight: '700' }}>{onDuty ? t('On duty') : t('Off duty')}</Text>
            <Text style={{ color: c.mute }}>{onDuty ? (auto ? t('New deliveries come to you automatically.') : t('Take deliveries from the list below.')) : t('Go on duty when you start work.')}</Text>
          </View>
          <Switch value={onDuty} accessibilityLabel={t('On duty')}
            onValueChange={v => act(api.setDuty(outlet.id, v).then(x => setOnDuty(x.onDuty)))} />
        </View>
      )}
      {desk && auto !== null && (
        <View style={[s.between, { marginBottom: 14, padding: 16, borderRadius: radius.card, backgroundColor: c.card, borderWidth: 1, borderColor: c.line }]}>
          <View style={{ flex: 1 }}>
            <Text style={{ color: c.ink, fontWeight: '700' }}>{auto ? t('Riders are assigned automatically') : t('Riders are assigned by hand')}</Text>
            {auto && <Text style={{ color: c.mute }}>{t('Each waiting delivery goes to the free rider on duty with the least to carry.')}</Text>}
          </View>
          {manager ? <Switch value={auto} accessibilityLabel={t('Assign riders automatically')}
            onValueChange={v => act(api.setDispatch(outlet.id, v).then(x => setAuto(x.autoAssign)))} />
            : auto && <Btn small label={t('Assign now')} onPress={() => act(api.assignNow(outlet.id))} />}
        </View>
      )}
      {desk && riders.length === 0 && <Text style={{ color: c.mute, marginBottom: 12 }}>{t('No riders yet. A manager adds them on the Staff tab.')}</Text>}
      {desk && riders.length > 0 && (
        <ScrollView horizontal showsHorizontalScrollIndicator={false} contentContainerStyle={{ gap: 8, marginBottom: 14 }}>
          {riders.map(r => (
            <View key={r.userId} style={[s.rider, { backgroundColor: c.card, borderColor: c.line }]}>
              <Text style={{ color: c.ink, fontWeight: '700' }}>{r.name} <Text style={{ color: r.onDuty ? c.ok : c.mute, fontWeight: '600' }}>· {r.onDuty ? t('On duty') : t('Off duty')}</Text></Text>
              <Text style={{ color: c.mute }}>{r.active ? t('{n} out now', { n: r.active }) : t('Free')} · {t('{n} delivered today', { n: r.deliveredToday })}</Text>
              {r.stars !== null && <Text style={{ color: c.ink }}>★ {t('{n} from customers (30 days)', { n: r.stars.toFixed(1) })}</Text>}
              {r.cashHeld > 0 && <Text style={{ color: c.ink }}>{t('Holding {amount} cash', { amount: money(r.cashHeld, outlet.currency) })}</Text>}
              {r.seenAt && r.latitude !== null && r.longitude !== null && Date.now() - Date.parse(r.seenAt) < 10 * 60_000 && (
                <Text onPress={() => Linking.openURL(`https://www.google.com/maps/search/?api=1&query=${r.latitude},${r.longitude}`)} accessibilityRole="link"
                  style={{ color: c.red, fontWeight: '600' }}>📍 {t('Seen {n} min ago', { n: Math.max(0, Math.round((Date.now() - Date.parse(r.seenAt)) / 60_000)) })}</Text>
              )}
              {manager && r.cashHeld > 0 && <Btn small label={t('Cash received')} onPress={() => cashIn(r)} />}
              {manager && (owedTo(r.userId)?.total ?? 0) > 0 && <Btn small label={t('Pay {amount}', { amount: money(owedTo(r.userId)!.total, outlet.currency) })} onPress={() => payOut(r)} />}
            </View>
          ))}
        </ScrollView>
      )}
      {list.length === 0 && <Text style={{ color: c.mute }}>{rider ? t('Nothing to deliver right now.') : t('No deliveries today yet.')}</Text>}
      {SECTIONS.map(([statuses, title]) => {
        const here = list.filter(d => statuses.includes(d.status));
        if (!here.length) return null;
        return (
          <View key={title} style={{ marginBottom: 12 }}>
            <Text style={[s.h, { color: c.ink }]}>{t(title)} · {here.length}</Text>
            {here.map(d => {
              const mins = Math.floor(((d.finishedAt ? Date.parse(d.finishedAt) : Date.now()) - Date.parse(d.createdAt)) / 60000);
              const late = mins > d.promisedMinutes;
              const ready = d.orderStatus === 'Ready' || d.orderStatus === 'Served';
              const canDrive = mine(d) || desk;
              return (
                <View key={d.id} style={[s.card, { backgroundColor: c.card, borderColor: late && d.status !== 'Delivered' ? c.bad : c.line, borderWidth: late && d.status !== 'Delivered' ? 2 : 1 }]}>
                  <View style={s.between}>
                    <Text style={{ color: c.ink, fontWeight: '800', fontSize: 17 }}>#{d.orderNumber}{d.zone ? ` · ${d.zone}` : ''}</Text>
                    <Text style={{ color: late ? c.bad : c.mute }}>{t('{n} of {all} min', { n: mins, all: d.promisedMinutes })}</Text>
                  </View>
                  {d.customerName && <Text style={{ color: c.ink, fontWeight: '600' }}>{d.customerName}</Text>}
                  <Text style={{ color: c.ink }}>{d.address}</Text>
                  {d.note && <Text style={{ color: c.mute }}>{d.note}</Text>}
                  <View style={[s.between, { justifyContent: 'flex-start', gap: 16 }]}>
                    <Text onPress={() => Linking.openURL(`tel:${d.phone}`)} accessibilityRole="link" style={{ color: c.red, fontWeight: '600' }}>📞 {d.phone}</Text>
                    <Text onPress={() => Linking.openURL(directionsUrl(d, outlet.city))}
                      accessibilityRole="link" style={{ color: c.red, fontWeight: '600' }}>🗺 {t('Directions')}</Text>
                    {desk && d.trackingCode && d.status !== 'Delivered' && d.status !== 'Failed' && (
                      <Text onPress={() => Share.share({ message: t('Follow your Nepali Grains order: {link}', { link: trackingLink(d.trackingCode!) }) })}
                        accessibilityRole="link" style={{ color: c.red, fontWeight: '600' }}>🔗 {t('Send link')}</Text>
                    )}
                  </View>
                  <Text style={{ color: c.mute }}>{d.items}</Text>
                  <Text style={{ color: c.ink, fontWeight: '700' }}>
                    {d.cashToCollect > 0 ? t('Collect {amount} in cash', { amount: money(d.cashToCollect, d.currency) })
                      : t('{amount} paid by {method}', { amount: money(d.total, d.currency), method: t(d.paymentMethod) })}
                  </Text>
                  {d.riderName && <Text style={{ color: c.mute }}>{t('Rider')}: {d.riderName}</Text>}
                  {d.status === 'Delivered' && d.cashCollected !== null && <Text style={{ color: c.mute }}>
                    {t('Collected {amount}', { amount: money(d.cashCollected, d.currency) })}{d.cashHandedIn ? ` · ${t('handed in')}` : ''}</Text>}
                  {d.awayReason && <Text style={{ color: c.bad }}>{d.awayMeters != null ? t('Marked delivered {n} m from the address: {reason}', { n: d.awayMeters, reason: d.awayReason })
                    : t('Marked delivered without checking the place: {reason}', { reason: d.awayReason })}</Text>}
                  {d.status === 'Failed' && <Text style={{ color: c.bad }}>{t('Not delivered')}: {d.failReason}</Text>}
                  {d.tip > 0 && d.status !== 'Delivered' && d.status !== 'Failed' && <Text style={{ color: c.ok, fontWeight: '600' }}>{t('Tip {amount} for the rider', { amount: money(d.tip, d.currency) })}</Text>}
                  {(d.status === 'Delivered' || d.status === 'Failed') && (d.riderPay > 0 || d.tip > 0) && (mine(d) || manager) && <Text style={{ color: c.ok, fontWeight: '600' }}>
                    {t('Rider earns {amount}', { amount: money(d.riderPay, d.currency) })}{d.tip > 0 ? ` + ${t('tip {amount}', { amount: money(d.tip, d.currency) })}` : ''}{d.km !== null ? ` · ${d.km.toFixed(1)} km` : ''}</Text>}
                  {(d.status === 'Waiting' || d.status === 'Assigned') && !ready && <Text style={{ color: c.mute }}>{t('Kitchen: {status}', { status: t(d.orderStatus) })}</Text>}

                  <View style={[s.actions]}>
                    {d.status === 'Waiting' && rider && <Btn primary small label={t("I'll take it")} onPress={() => act(api.assign(outlet.id, d.id))} />}
                    {(d.status === 'Waiting' || d.status === 'Assigned') && desk && riders.filter(r => r.userId !== d.riderId).map(r => (
                      <Btn key={r.userId} small label={t('Give to {name}', { name: r.name })} onPress={() => act(api.assign(outlet.id, d.id, r.userId))} />
                    ))}
                    {d.status === 'Assigned' && canDrive && <Btn primary small label={ready ? t('Picked up') : t('Waiting for the kitchen')} disabled={!ready}
                      onPress={() => act(api.pickup(outlet.id, d.id).then(() => { if (mine(d)) setRideId(d.id); }))} />}
                    {d.status === 'OnTheWay' && mine(d) && <Btn primary small label={t('Map and details')} onPress={() => setRideId(d.id)} />}
                    {d.status === 'OnTheWay' && canDrive && <Btn primary={!mine(d)} small label={checking ? t('Checking…') : t('Delivered')} disabled={checking}
                      onPress={() => deliver(d)} />}
                    {(d.status === 'Assigned' || d.status === 'OnTheWay') && canDrive && <Btn small label={t("Couldn't deliver")} onPress={() => setFailing(d)} />}
                    {d.status === 'Assigned' && rider && mine(d) && <Btn small label={t("Can't take it")} onPress={() => act(api.decline(outlet.id, d.id))} />}
                  </View>
                </View>
              );
            })}
          </View>
        );
      })}

      {manager && (
        <View style={{ marginTop: 12 }}>
          <Text style={[s.h, { color: c.ink }]}>{t('Delivery areas')}</Text>
          {zones.map(z => (
            <Pressable key={z.id} onPress={() => setEditing(z)} accessibilityRole="button" style={[s.between, { paddingVertical: 10, borderBottomWidth: 1, borderColor: c.line, opacity: z.active ? 1 : 0.5 }]}>
              <Text style={{ color: c.ink, fontWeight: '600', flex: 1 }}>{z.name}</Text>
              <Text style={{ color: c.mute }}>{money(z.fee, outlet.currency)}{z.feePerKm ? ` + ${t('{amount}/km', { amount: money(z.feePerKm, outlet.currency) })}` : ''} · {t('min {amount}', { amount: money(z.minOrder, outlet.currency) })} · {t('{n} min', { n: z.minutes })}{z.shape ? ' · 🗺' : ''}</Text>
            </Pressable>
          ))}
          <View style={{ marginTop: 10 }}><Btn label={t('Add an area')} onPress={() => setEditing({ name: '', fee: 0, minOrder: 0, minutes: 45, active: true })} /></View>
        </View>
      )}
      {manager && pay && (
        <View style={{ marginTop: 16, gap: 8 }}>
          <Text style={[s.h, { color: c.ink }]}>{t('Rider pay')}</Text>
          <Text style={{ color: c.mute }}>{t('Riders earn a fixed amount for each delivery plus an amount per road km, and keep every tip. Failed deliveries earn the fixed amount if the rider had left.')}</Text>
          {pay.terms.default && <Text style={{ color: c.mute }}>{t('These are starting rates. Set your own.')}</Text>}
          {(['basePay', 'perKm'] as const).map(k => (
            <View key={k} style={s.between}>
              <Text style={{ color: c.ink, flex: 1 }}>{k === 'basePay' ? t('Per delivery ({currency})', { currency: outlet.currency }) : t('Per km ({currency})', { currency: outlet.currency })}</Text>
              <TextInput value={terms?.[k] ?? String(pay.terms[k])} keyboardType="decimal-pad" accessibilityLabel={k === 'basePay' ? t('Per delivery') : t('Per km')}
                onChangeText={v => setTerms({ basePay: terms?.basePay ?? String(pay.terms.basePay), perKm: terms?.perKm ?? String(pay.terms.perKm), [k]: v })}
                style={[s.input, { width: 120, color: c.ink, borderColor: c.line, backgroundColor: c.card }]} />
            </View>
          ))}
          {terms && <Btn primary label={t('Save rates')} onPress={() => act(api.savePayTerms(outlet.id, Number(terms.basePay), Number(terms.perKm)).then(() => setTerms(null)))} />}
          {pay.payouts.slice(0, 5).map(p => (
            <Text key={p.id} style={{ color: c.mute }}>{new Date(p.paidAt).toLocaleDateString()} · {p.riderName} · {money(p.total, p.currency)} · {t(p.method)}</Text>
          ))}
        </View>
      )}

      {manager && sms && (() => {
        const f = smsForm ?? { enabled: sms.enabled, url: sms.url ?? '', user: sms.user ?? '', password: '' };
        const edit = (k: keyof typeof f, v: string | boolean) => setSmsForm({ ...f, [k]: v });
        return (
          <View style={{ marginTop: 16, gap: 8 }}>
            <Text style={[s.h, { color: c.ink }]}>{t('Text messages to customers')}</Text>
            <Text style={{ color: c.mute }}>{t("Customers get a text when their order is confirmed, ready to collect, and on the way. Texts go out from an Android phone at the outlet running the free SMS Gateway for Android app, on that phone's SIM plan.")}</Text>
            {outlet.countryCode === 'IN' && <Text style={{ color: c.bad }}>{t("In India, texts from a business need a sender name registered with the phone companies (DLT). An ordinary SIM may be blocked. Leave this off until that's sorted out.")}</Text>}
            <View style={s.between}>
              <Text style={{ color: c.ink, flex: 1 }}>{t('Send texts')}</Text>
              <Switch value={f.enabled} onValueChange={v => edit('enabled', v)} accessibilityLabel={t('Send texts')} />
            </View>
            <TextInput value={f.url} onChangeText={v => edit('url', v)} placeholder="http://192.168.1.20:8080" placeholderTextColor={c.mute} autoCapitalize="none"
              accessibilityLabel={t('SMS phone address')} style={[s.input, { color: c.ink, borderColor: c.line, backgroundColor: c.card }]} />
            <TextInput value={f.user} onChangeText={v => edit('user', v)} placeholder={t('Username shown in the app')} placeholderTextColor={c.mute} autoCapitalize="none"
              accessibilityLabel={t('Username shown in the app')} style={[s.input, { color: c.ink, borderColor: c.line, backgroundColor: c.card }]} />
            <TextInput value={f.password} onChangeText={v => edit('password', v)} secureTextEntry autoCapitalize="none"
              placeholder={sms.hasPassword ? t('Password saved. Type to change it.') : t('Password shown in the app')} placeholderTextColor={c.mute}
              accessibilityLabel={t('Password shown in the app')} style={[s.input, { color: c.ink, borderColor: c.line, backgroundColor: c.card }]} />
            {smsForm && <Btn primary label={t('Save')} onPress={() => act(api.saveSmsGateway(outlet.id, f).then(x => { setSms(x); setSmsForm(null); }))} />}
            {sms.url && (
              <View style={s.between}>
                <TextInput value={testPhone} onChangeText={setTestPhone} keyboardType="phone-pad" placeholder={t('Your mobile number')} placeholderTextColor={c.mute}
                  accessibilityLabel={t('Your mobile number')} style={[s.input, { flex: 1, color: c.ink, borderColor: c.line, backgroundColor: c.card }]} />
                <Btn small label={t('Send a test')} disabled={testPhone.trim().length < 10}
                  onPress={() => api.testSms(outlet.id, testPhone).then(() => Alert.alert(t('Sent'), t('Check your phone for the test message.'))).catch(e => Alert.alert(t('Not sent'), err(e))).finally(load)} />
              </View>
            )}
            {alerts.length > 0 && <Text style={[s.h, { color: c.ink, marginTop: 8 }]}>{t('Latest alerts')}</Text>}
            {alerts.slice(0, 8).map((a, i) => (
              <Text key={i} style={{ color: a.sent ? c.mute : c.bad }}>
                {a.sent ? '✓' : '✗'} {new Date(a.at).toLocaleTimeString([], { hour: 'numeric', minute: '2-digit' })} · {a.channel === 'sms' ? t('Text') : a.channel === 'web' ? t('Browser') : t('Phone')} · {a.text}{a.error ? ` (${a.error})` : ''}
              </Text>
            ))}
          </View>
        );
      })()}

      {ride && !finishing && !failing && !away && <RideSheet job={ride} here={here} city={outlet.city} checking={checking} onClose={() => setRideId(null)}
        onDelivered={() => deliver(ride)} onFailed={() => setFailing(ride)} />}
      {finishing && <CashSheet job={finishing.job} onClose={() => setFinishing(null)}
        onSave={cash => { const { job, proof } = finishing; setFinishing(null); act(api.delivered(outlet.id, job.id, { ...proof, cashCollected: cash })); }} />}
      {away && <AwaySheet key={away.job.id} job={away.job} why={away.why} checking={checking} onClose={() => setAway(null)} onAgain={() => deliver(away.job)}
        onSave={reason => finish(away.job, { ...at(away.here), reason })} />}
      {failing && <ReasonSheet job={failing} onClose={() => setFailing(null)}
        onSave={reason => { const j = failing; setFailing(null); act(api.failed(outlet.id, j.id, reason)); }} />}
      {editing && <ZoneSheet zone={editing} currency={outlet.currency} onClose={() => setEditing(null)}
        onSave={z => api.saveZone(outlet.id, { sortOrder: 0, ...z } as Zone).then(() => { setEditing(null); load(); }).catch(e => Alert.alert(t('Not saved'), err(e)))} />}
    </Screen>
  );
}

function CashSheet({ job, onClose, onSave }: { job: Delivery; onClose: () => void; onSave: (cash: number) => void }) {
  const c = useColors();
  const { t } = useT();
  const [cash, setCash] = useState(String(job.cashToCollect));
  const n = Number(cash.replace(',', '.'));
  return (
    <Sheet title={t('Delivered #{n}', { n: job.orderNumber })} onClose={onClose}>
      <Text style={{ color: c.ink }}>{t('How much cash did you collect? The bill is {amount}.', { amount: money(job.cashToCollect, job.currency) })}</Text>
      {job.tip > 0 && <Text style={{ color: c.mute }}>{t('That includes a tip of {amount} for you. Hand it all in; it comes back with your pay.', { amount: money(job.tip, job.currency) })}</Text>}
      <TextInput value={cash} onChangeText={setCash} keyboardType="decimal-pad" accessibilityLabel={t('Cash collected')}
        style={[s.input, { color: c.ink, borderColor: c.line, backgroundColor: c.card }]} />
      {n !== job.cashToCollect && cash.trim() !== '' && <Text style={{ color: c.bad }}>{t("That's not the bill amount. Your manager will see the difference.")}</Text>}
      <Btn primary label={t('Save')} disabled={cash.trim() === '' || !(n >= 0)} onPress={() => onSave(n)} />
    </Sheet>
  );
}

const NO_PIN_REASONS = ['Handed over at the address', 'Customer met me somewhere else'];
const AWAY_REASONS = ['Customer met me somewhere else', 'Map place is wrong', "Phone location isn't working"];

function AwaySheet({ job, why, checking, onClose, onAgain, onSave }: {
  job: Delivery; why: Away; checking: boolean; onClose: () => void; onAgain: () => void; onSave: (reason: string) => void;
}) {
  const c = useColors();
  const { t } = useT();
  const [reason, setReason] = useState('');
  return (
    <Sheet title={why.why === 'pin' ? t('Delivered #{n}', { n: job.orderNumber }) : t('Not at the address for #{n}?', { n: job.orderNumber })} onClose={onClose}>
      <Text style={{ color: c.ink, fontWeight: '700' }}>{why.why === 'pin' ? t('This order has no place on the map.')
        : why.why === 'position' ? t("Your phone didn't give its position. Turn on location and check again.")
        : why.meters < 1000 ? t('You are {n} m from the customer.', { n: why.meters }) : t('You are {n} km from the customer.', { n: (why.meters / 1000).toFixed(1) })}</Text>
      <Text style={{ color: c.mute }}>{why.why === 'pin' ? t('Say how you handed it over. Your manager sees it.')
        : t("Mark it delivered at the customer's address, or say why you can't. Your manager sees the reason.")}</Text>
      <View style={[s.actions]}>
        {(why.why === 'pin' ? NO_PIN_REASONS : AWAY_REASONS).map(r => <Choice key={r} on={reason === t(r)} label={t(r)} onPress={() => setReason(t(r))} />)}
      </View>
      <TextInput value={reason} onChangeText={setReason} maxLength={200} placeholder={t('What happened?')} placeholderTextColor={c.mute}
        accessibilityLabel={t('What happened?')} style={[s.input, { color: c.ink, borderColor: c.line, backgroundColor: c.card }]} />
      <Btn primary label={t('Continue')} disabled={!reason.trim()} onPress={() => onSave(reason.trim())} />
      {why.why !== 'pin' && <Btn label={checking ? t('Checking…') : t('Check my position again')} disabled={checking} onPress={onAgain} />}
    </Sheet>
  );
}

const REASONS = ['Nobody answered', 'Wrong address', 'Customer refused it', 'Customer cancelled'];

function ReasonSheet({ job, onClose, onSave }: { job: Delivery; onClose: () => void; onSave: (reason: string) => void }) {
  const c = useColors();
  const { t } = useT();
  const [reason, setReason] = useState('');
  return (
    <Sheet title={t("Couldn't deliver #{n}", { n: job.orderNumber })} onClose={onClose}>
      <Text style={{ color: c.mute }}>{t('Bring the food back. A manager decides whether to cancel the order.')}</Text>
      <View style={[s.actions]}>
        {REASONS.map(r => <Choice key={r} on={reason === t(r)} label={t(r)} onPress={() => setReason(t(r))} />)}
      </View>
      <TextInput value={reason} onChangeText={setReason} maxLength={200} placeholder={t('What happened?')} placeholderTextColor={c.mute}
        accessibilityLabel={t('What happened?')} style={[s.input, { color: c.ink, borderColor: c.line, backgroundColor: c.card }]} />
      <Btn primary label={t('Save')} disabled={!reason.trim()} onPress={() => onSave(reason.trim())} />
    </Sheet>
  );
}

function ZoneSheet({ zone, currency, onClose, onSave }: { zone: Partial<Zone>; currency: string; onClose: () => void; onSave: (z: Partial<Zone>) => void }) {
  const c = useColors();
  const { t } = useT();
  const [z, setZ] = useState({ ...zone, fee: String(zone.fee ?? 0), minOrder: String(zone.minOrder ?? 0), minutes: String(zone.minutes ?? 45),
    feePerKm: String(zone.feePerKm ?? 0), maxKm: zone.maxKm == null ? '' : String(zone.maxKm) });
  const field = (label: string, key: 'fee' | 'minOrder' | 'minutes' | 'feePerKm' | 'maxKm') => (
    <View style={s.between}>
      <Text style={{ color: c.ink, flex: 1 }}>{label}</Text>
      <TextInput value={z[key]} onChangeText={v => setZ({ ...z, [key]: v })} keyboardType="decimal-pad" accessibilityLabel={label}
        style={[s.input, { width: 120, color: c.ink, borderColor: c.line, backgroundColor: c.card }]} />
    </View>
  );
  return (
    <Sheet title={zone.id ? t('Edit {name}', { name: zone.name ?? '' }) : t('Add an area')} onClose={onClose}>
      <TextInput value={z.name ?? ''} onChangeText={name => setZ({ ...z, name })} placeholder={t('Area name, for example Within 3 km')} placeholderTextColor={c.mute}
        maxLength={40} accessibilityLabel={t('Area name')} style={[s.input, { color: c.ink, borderColor: c.line, backgroundColor: c.card }]} />
      {field(t('Delivery charge ({currency})', { currency }), 'fee')}
      {field(t('Smallest order ({currency})', { currency }), 'minOrder')}
      {field(t('Promised minutes'), 'minutes')}
      {field(t('Extra per road km ({currency})', { currency }), 'feePerKm')}
      {field(t('Furthest road km (empty for no limit)'), 'maxKm')}
      <Text style={{ color: c.mute }}>{zone.shape ? t('This area is drawn on the map. Head office changes the shape on the website.') : t('Head office can draw this area on the map on the website.')}</Text>
      <View style={s.between}>
        <Text style={{ color: c.ink, flex: 1 }}>{t('In use')}</Text>
        <Switch value={z.active ?? true} onValueChange={active => setZ({ ...z, active })} accessibilityLabel={t('In use')} />
      </View>
      <Btn primary label={t('Save')} disabled={!z.name?.trim()}
        onPress={() => onSave({ ...z, fee: Number(z.fee), minOrder: Number(z.minOrder), minutes: Number(z.minutes), feePerKm: Number(z.feePerKm || 0), maxKm: z.maxKm.trim() ? Number(z.maxKm) : null })} />
    </Sheet>
  );
}

const s = StyleSheet.create({
  h: { fontSize: 18, fontFamily: fonts.bold, marginBottom: 8 },
  card: { borderRadius: radius.card, borderWidth: 1, padding: 16, marginBottom: 10, gap: 4 },
  between: { flexDirection: 'row', justifyContent: 'space-between', alignItems: 'center', gap: 8 },
  actions: { flexDirection: 'row', flexWrap: 'wrap', gap: 8, marginTop: 8 },
  rider: { borderRadius: radius.card, borderWidth: 1, padding: 16, gap: 4, minWidth: 170 },
  input: { minHeight: 48, borderWidth: 1, borderRadius: radius.control, paddingHorizontal: 12, fontSize: 16 },
});
