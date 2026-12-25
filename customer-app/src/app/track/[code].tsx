import { useCallback, useRef, useState } from 'react';
import { Alert, AppState, Linking, Platform, StyleSheet, View } from 'react-native';
import { router, useFocusEffect, useLocalSearchParams } from 'expo-router';
import { Image } from 'expo-image';
import { CookCartoon } from '@/components/cook-cartoon';
import { Icon } from '@/components/icon';
import { OrderMap, type Pin } from '@/components/map';
import { Text } from '@/components/text';
import { Btn, Card, Chips, Field, H2, Loading, Mute, Page, Problem, Retry, Row, Stars } from '@/components/ui';
import { seen } from '@/lib/alerts';
import { message, shop, type Track } from '@/lib/api';
import { rupees } from '@/lib/checkout';
import { dateLocale, useT } from '@/lib/i18n';
import { stageOf } from '@/lib/news';
import { openPayment, openSite } from '@/lib/open-site';
import { fonts, useColors } from '@/lib/theme';
import { callNumbers, refundPlace, refundWords } from '../../../../web/apps/shop/src/lib/refund';

const time = (at: string) => new Date(at).toLocaleTimeString([], { hour: 'numeric', minute: '2-digit' });

/** One order: where it is now, the rider on the map, the bill, and stars at the end. */
export default function TrackScreen() {
  const c = useColors();
  const { t: tr } = useT();
  const { code } = useLocalSearchParams<{ code: string }>();
  const [t, setT] = useState<Track | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [cancelling, setCancelling] = useState(false);
  const pending = useRef(false);

  const load = useCallback(async () => {
    try {
      // While a payment is open the server asks the provider too, in case they paid but didn't come back.
      const next = pending.current ? await shop<Track>(`/track/${code}/check`, {}) : await shop<Track>(`/track/${code}`);
      pending.current = next.payment?.status === 'Pending';
      setT(next); setError(null);
      await seen(next);
    } catch (e) { setError(message(e)); }
  }, [code]);
  useFocusEffect(useCallback(() => {
    load();
    const id = setInterval(() => { if (AppState.currentState === 'active') load(); }, 10_000);
    return () => clearInterval(id);
  }, [load]));

  if (!t) return <Page back title={tr('Your order')}>{error ? <Retry error={error} onRetry={load} /> : <Loading />}</Page>;

  const money = (n: number) => rupees(n, t.currency);
  const stage = stageOf(t);
  const waitingPay = t.status === 'AwaitingPayment';
  const going = !waitingPay && !['done', 'failed', 'cancelled'].includes(stage);
  const phone = callNumbers(t);
  const m = t.map;
  const pins: Pin[] = [];
  if (m && m.outletLat !== null && m.outletLng !== null) pins.push({ lat: m.outletLat, lng: m.outletLng, icon: '🍽️', label: t.outletName });
  if (m && m.dropLat !== null && m.dropLng !== null) pins.push({ lat: m.dropLat, lng: m.dropLng, icon: '🏠', label: tr('You') });
  if (m && m.riderLat !== null && m.riderLng !== null) pins.push({ lat: m.riderLat, lng: m.riderLng, icon: '🛵', label: tr('Your rider') });
  const head = stage === 'cancelled' ? tr('This order was cancelled') : stage === 'failed' ? tr("We couldn't deliver this order") : waitingPay ? tr('Waiting for your payment')
    : stage === 'done' ? (t.type === 'Delivery' ? tr('Delivered. Enjoy your meal!') : tr('Collected. Enjoy your meal!')) : tr(t.steps[t.step].label);

  async function cancel() {
    setCancelling(true);
    try { const next = await shop<Track>(`/track/${code}/cancel`, {}); setT(next); setError(null); await seen(next); } catch (e) { setError(message(e)); }
    setCancelling(false);
  }
  const askCancel = () => (Platform.OS === 'web' ? cancel() : Alert.alert(tr('Cancel this order?'), undefined, [{ text: tr('Keep it'), style: 'cancel' }, { text: tr('Cancel order'), style: 'destructive', onPress: cancel }]));

  return (
    <Page back title={tr('Order #{n}', { n: t.number })} sub={`${t.outletName}, ${t.outletCity}`} onRefresh={load}>
      <View style={{ gap: 4 }}>
        <Text style={{ color: c.ink, fontSize: 24, fontFamily: fonts.bold }} accessibilityLiveRegion="polite">{head}</Text>
        {going && t.etaAt && <Text style={{ color: c.deep, fontSize: 18, fontFamily: fonts.semi }}>{t.type === 'Delivery' ? tr('Arriving by {time}', { time: time(t.etaAt) }) : tr('Ready by {time}', { time: time(t.etaAt) })}</Text>}
        {going && t.late && <Mute>{tr('Running a little late. Sorry! You can call the restaurant below.')}</Mute>}
        {stage === 'failed' && <Mute>{tr(t.refunds ? 'The restaurant will call you.' : 'The restaurant will call you. If you paid online, the money will be returned.')}</Mute>}
      </View>
      <CookCartoon order={t} />
      {error && <Problem>{tr(error)}</Problem>}

      <Refunds t={t} />
      {(phone.restaurant || phone.rider) && (
        <Chips>
          {phone.rider && <Btn small primary icon="Phone" label={`${tr('Call rider')}${t.delivery?.riderName ? ` ${t.delivery.riderName}` : ''}`} onPress={() => Linking.openURL(`tel:${phone.rider}`)} />}
          {phone.restaurant && <Btn small icon="Phone" label={tr('Call restaurant')} onPress={() => Linking.openURL(`tel:${phone.restaurant}`)} />}
        </Chips>
      )}

      {waitingPay && t.payment && (
        <Card>
          {t.payment.status === 'Failed' ? <Problem>{t.payment.error ?? tr("The payment didn't go through.")} {tr('Nothing was charged. Please order again and choose another way to pay.')}</Problem> : <>
            <Text style={{ color: c.ink }}>{tr('Your order goes to the kitchen as soon as {method} confirms the payment of {amount}.', { method: t.payment.method, amount: money(t.total + t.tip) })}</Text>
            {t.payment.checkoutUrl && <Btn primary label={tr('Pay with {method}', { method: t.payment.method })} end={money(t.total + t.tip)} onPress={async () => { await openPayment(t.payment!.checkoutUrl!); load(); }} />}
            {t.payment.qrImageUrl && <>
              <Image source={{ uri: t.payment.qrImageUrl }} style={s.qr} contentFit="contain" accessibilityLabel={tr('{method} QR code', { method: t.payment.method })} />
              <Mute small>{tr('Scan with any UPI app, or save it and open it from your UPI app.')}</Mute>
            </>}
            <Mute small>{tr('After paying, close the payment page to come back here. This screen updates by itself.')}</Mute>
          </>}
        </Card>
      )}

      {stage === 'onway' && pins.length > 0 && <>
        <OrderMap pins={pins} />
        <Mute small>{m?.riderAt ? tr("Rider's position from {time}. Updates by itself.", { time: time(m.riderAt) }) : tr("Your rider's position will show once their phone shares it.")}</Mute>
      </>}
      {(going || stage === 'done') && (
        <Card>
          {t.steps.map((x, i) => {
            const done = i < t.step || stage === 'done', now = i === t.step && !done;
            return (
              <View key={x.label} style={s.step} accessible accessibilityLabel={`${tr(x.label)}${x.at ? `, ${time(x.at)}` : ''}`}>
                <View style={[s.dot, { borderColor: done || now ? c.red : c.line, backgroundColor: done ? c.red : c.card }]}>{done && <Icon name="Check" color={c.on} size={14} />}</View>
                <Text style={{ flex: 1, color: done || now ? c.ink : c.mute, fontFamily: now ? fonts.bold : fonts.regular }}>{tr(x.label)}</Text>
                {x.at && <Mute small>{time(x.at)}</Mute>}
              </View>
            );
          })}
        </Card>
      )}

      {t.canRate && <Rate t={t} onDone={setT} />}
      {t.rating && <Card><Text style={{ color: c.ink, fontFamily: fonts.semi }}>{tr('Thanks for rating this order')}</Text><Stars value={t.rating.food} label={tr('The food')} /></Card>}

      <H2>{tr('Your order')}</H2>
      <Card>
        {t.lines.map(l => <Row key={l.menuItemId} label={`${l.quantity} × ${l.name}`} value={money(l.unitPrice * l.quantity)} />)}
        {t.deliveryFee > 0 && <Row label={tr('Delivery charge')} value={money(t.deliveryFee)} />}
        {t.tip > 0 && <Row label={tr('Tip for the rider')} value={money(t.tip)} />}
        <Row strong label={t.paymentMethod === 'Cash' && going ? (t.type === 'Delivery' ? tr('Pay the rider') : tr('Pay at the counter')) : tr('Total')} value={money(t.total + t.tip)} />
        <Mute small>{tr(t.paymentMethod)}{t.payment?.status === 'Paid' && t.paymentMethod !== 'Cash' ? ` · ${tr('paid')}` : ''}</Mute>
        {t.delivery && <Mute small>{tr('Delivering to')} {t.delivery.address}</Mute>}
      </Card>
      {t.canCancel && <Btn label={tr('Cancel order')} busy={cancelling} onPress={askCancel} />}
      {!going && !waitingPay && <Btn label={tr('Order again')} onPress={() => router.push({ pathname: '/outlet/[id]', params: { id: String(t.outletId) } })} />}
      <Btn small icon="LifeBuoy" label={tr('Something not right?')} onPress={() => openSite(`/help?order=${t.code}`)} />
    </Page>
  );
}

/** Money coming back: how much, to where, how far it has got and since when. */
function Refunds({ t }: { t: Track }) {
  const c = useColors();
  const { t: tr, lang } = useT();
  if (!t.refunds?.length) return null;
  return (
    <Card>
      <Text style={{ color: c.ink, fontFamily: fonts.bold, fontSize: 17 }} accessibilityRole="header">{tr('Your refund')}</Text>
      {t.refunds.map((r, i) => (
        <View key={i} style={{ gap: 2 }}>
          <Row strong label={tr(refundWords(r.status).title)} value={rupees(r.amount, t.currency)} />
          <Mute small>{tr(refundPlace(r.method))} · {new Date(r.at).toLocaleString(dateLocale(lang), { day: 'numeric', month: 'short', hour: 'numeric', minute: '2-digit' })}</Mute>
          <Mute small>{tr(refundWords(r.status).body)}</Mute>
        </View>
      ))}
    </Card>
  );
}

/** Stars for the food and the rider, once. */
function Rate({ t, onDone }: { t: Track; onDone: (t: Track) => void }) {
  const c = useColors();
  const { t: tr } = useT();
  const [food, setFood] = useState(0);
  const [rider, setRider] = useState(0);
  const [comment, setComment] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const riderName = t.type === 'Delivery' ? t.delivery?.riderName : null;
  async function send() {
    setBusy(true); setError(null);
    try { onDone(await shop<Track>(`/track/${t.code}/rate`, { food, rider: riderName && rider ? rider : null, comment: comment.trim() || null })); } catch (e) { setError(message(e)); setBusy(false); }
  }
  return (
    <Card>
      <Text style={{ color: c.ink, fontFamily: fonts.bold, fontSize: 17 }}>{tr('How was your order?')}</Text>
      <Mute>{tr('The food')}</Mute>
      <Stars value={food} onChange={setFood} label={tr('The food')} />
      {!!riderName && <><Mute>{tr('Rider {name}', { name: riderName })}</Mute><Stars value={rider} onChange={setRider} label={tr('Rider {name}', { name: riderName })} /></>}
      <Field label={tr('Anything to tell the restaurant?')} optional value={comment} onChangeText={setComment} maxLength={500} multiline />
      {error && <Problem>{tr(error)}</Problem>}
      <Btn primary label={tr('Send rating')} disabled={food === 0} busy={busy} onPress={send} />
    </Card>
  );
}

const s = StyleSheet.create({
  step: { flexDirection: 'row', alignItems: 'center', gap: 12, minHeight: 34 },
  dot: { width: 24, height: 24, borderRadius: 12, borderWidth: 2, alignItems: 'center', justifyContent: 'center' },
  qr: { width: '100%', height: 260, borderRadius: 12, backgroundColor: '#fff' },
});
