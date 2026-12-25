import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { router, useLocalSearchParams } from 'expo-router';
import * as Crypto from 'expo-crypto';
import * as Location from 'expo-location';
import { View } from 'react-native';
import { OrderMap, type Pin } from '@/components/map';
import { Text } from '@/components/text';
import { Btn, Card, Chips, Choice, Field, H2, Loading, Mute, Page, Problem, Qty, Radio, Retry, Row } from '@/components/ui';
import { follow } from '@/lib/alerts';
import { ApiError, message, shop, type Account, type OrderBody, type Outlet, type Quote, type Track, type Wallet } from '@/lib/api';
import { addToBasket, setBasket, useBasket } from '@/lib/basket';
import { attemptFor, methodLabel, missing, NO_CONTACT, rupees, type Attempt, type Contact } from '@/lib/checkout';
import { useT } from '@/lib/i18n';
import type { Point } from '@/lib/map';
import { openPayment, openSite } from '@/lib/open-site';
import { guestOrders, useSession } from '@/lib/session';
import { store } from '@/lib/store';
import { fonts, useColors } from '@/lib/theme';
import { useLoad } from '@/lib/use-load';

export default function CheckoutScreen() {
  const { t } = useT();
  const id = Number(useLocalSearchParams<{ id: string }>().id);
  const { account } = useSession();
  // What this phone remembers is read before the form opens, so nothing typed is overwritten.
  const get = useCallback(async () => {
    const [outlet, contact, zoneId] = await Promise.all([shop<Outlet>(`/outlets/${id}`), store.get<Contact>('contact'), store.get<number>(`zone.${id}`)]);
    return { outlet, contact: contact ?? NO_CONTACT, zoneId };
  }, [id]);
  const { data, error, load } = useLoad(get);
  if (!data || account === undefined) return <Page back title={t('Checkout')}>{error ? <Retry error={error} onRetry={load} /> : <Loading />}</Page>;
  // An account from the other country can't be used here, so its holder orders as a guest.
  const mine = account?.countryCode === data.outlet.countryCode ? account : null;
  return <Form key={mine?.id ?? 'guest'} outlet={data.outlet} saved={data.contact} savedZone={data.zoneId} account={mine} />;
}

function Form({ outlet, saved, savedZone, account }: { outlet: Outlet; saved: Contact; savedZone: number | null; account: Account | null }) {
  const c = useColors();
  const { t } = useT();
  const { setAccount } = useSession();
  const basket = useBasket(outlet.id);
  const [type, setType] = useState<'Delivery' | 'Pickup'>(outlet.zones.length ? 'Delivery' : 'Pickup');
  const [zoneId, setZoneId] = useState(outlet.zones.some(z => z.id === savedZone) ? savedZone : null);
  const [spot, setSpot] = useState<Point | null>(null);
  const [finding, setFinding] = useState(false);
  const [placeNote, setPlaceNote] = useState<string | null>(null);
  const [contact, setContact] = useState<Contact>(account ? { ...saved, name: account.name, phone: account.phone } : saved);
  const [keep, setKeep] = useState<string | null>(null);
  const [tip, setTip] = useState(0);
  const [pay, setPay] = useState('Cash');
  const [wallet, setWallet] = useState<Wallet | null>(null);
  const [quote, setQuote] = useState<Quote | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const attempt = useRef<Attempt | null>(null);
  const money = (n: number) => rupees(n, outlet.currency);
  const delivery = type === 'Delivery';
  const needsPin = outlet.needsPin ?? false;
  const noPlace = needsPin ? "Location wasn't shared. Tap the map instead." : "Location wasn't shared. The address is enough.";
  const signedIn = account !== null;
  useEffect(() => { if (signedIn) shop<Wallet>('/account/wallet').then(setWallet, () => {}); }, [signedIn]);

  const lines = useMemo(() => outlet.menu.filter(m => basket[m.id]).map(m => ({ menuItemId: m.id, quantity: basket[m.id] })), [basket, outlet]);
  const count = lines.reduce((n, l) => n + l.quantity, 0);

  // The server works out the exact bill whenever the basket or the place changes.
  useEffect(() => {
    if (lines.length === 0) return;
    let old = false;
    const wait = setTimeout(() => {
      shop<Quote>(`/outlets/${outlet.id}/quote`, { lines, zoneId: delivery ? zoneId : null, latitude: delivery ? spot?.lat : null, longitude: delivery ? spot?.lng : null }).then(q => {
        if (old) return;
        setQuote(q); setError(null);
        // With a spot on the map, the area is the one it is in.
        if (delivery && spot && q.zoneId !== null) setZoneId(q.zoneId);
      }, e => { if (!old) { setQuote(null); setError(message(e)); } });
    }, 250);
    return () => { old = true; clearTimeout(wait); };
  }, [outlet.id, lines, delivery, zoneId, spot]);

  async function locate() {
    setFinding(true); setPlaceNote(null);
    try {
      if ((await Location.requestForegroundPermissionsAsync()).status !== 'granted') { setPlaceNote(noPlace); return; }
      const p = await Location.getCurrentPositionAsync({ accuracy: Location.Accuracy.High });
      setSpot({ lat: p.coords.latitude, lng: p.coords.longitude });
    } catch { setPlaceNote(noPlace); } finally { setFinding(false); }
  }

  const home = outlet.latitude !== null && outlet.longitude !== null ? { lat: outlet.latitude, lng: outlet.longitude } : null;
  const mapped = home !== null && outlet.zones.some(z => z.shape || z.maxKm);
  const pins: Pin[] = [...(home ? [{ ...home, icon: '🍽️', label: outlet.name }] : []), ...(spot ? [{ ...spot, icon: '📍', label: t('You') }] : [])];
  const total = quote ? quote.total + (delivery ? tip : 0) : 0;
  const walletShort = wallet !== null && quote !== null && wallet.balance < total;
  const otherNumber = pay === 'Wallet' && account !== null && contact.phone.replace(/\D/g, '').slice(-10) !== account.phone;
  const stop = missing({ open: outlet.open, count, delivery, zoneId, needsPin, pinned: spot !== null, contact, quote })
    ?? (otherNumber ? "Use your account's number to pay from your wallet." : pay === 'Wallet' && walletShort ? 'Your wallet needs more money for this order.' : null);
  const set = (k: keyof Contact) => (v: string) => setContact(x => ({ ...x, [k]: v }));
  const newAddress = account !== null && contact.address.trim().length >= 5 && !account.addresses.some(a => a.address === contact.address.trim());

  async function place() {
    setBusy(true); setError(null);
    const body: OrderBody = {
      type, lines, name: contact.name.trim(), phone: contact.phone.trim(), paymentMethod: pay, tip: delivery ? tip : 0,
      zoneId: delivery ? zoneId : null, address: delivery ? contact.address.trim() : null, note: delivery ? contact.note.trim() || null : null,
      latitude: delivery ? spot?.lat ?? null : null, longitude: delivery ? spot?.lng ?? null : null,
    };
    attempt.current = attemptFor(attempt.current, body, () => Crypto.randomUUID());
    let order: Track;
    try { order = await shop<Track>(`/outlets/${outlet.id}/orders`, { ...body, clientOrderId: attempt.current.id }); } catch (e) {
      setError(e instanceof ApiError && e.status === 0 ? "We couldn't hear back from the restaurant. Press the button again: it won't be ordered twice." : message(e));
      setBusy(false);
      return;
    }
    // It is placed from here on: nothing below may make it look as if it wasn't.
    await Promise.all([store.set('contact', contact), store.set(`zone.${outlet.id}`, zoneId), account ? null : guestOrders.add(order.code)]);
    if (newAddress && delivery && keep) await shop<Account>('/account/addresses', { label: keep, address: body.address, note: body.note, latitude: body.latitude, longitude: body.longitude }).then(setAccount, () => {});
    router.dismissAll();
    router.push({ pathname: '/track/[code]', params: { code: order.code } });
    setBasket(outlet.id, {});
    if (order.payment?.status === 'Pending' && order.payment.checkoutUrl) await openPayment(order.payment.checkoutUrl);
    await follow(order).catch(() => {});
  }

  return (
    <Page back title={t('Checkout')} sub={outlet.name} footer={<>
      {error ? <Problem>{t(error)}</Problem> : stop && <Mute small>{t(stop)}</Mute>}
      <Btn primary busy={busy} disabled={!!stop || !quote} onPress={place} end={quote && count ? money(total) : undefined}
        label={busy ? t('Placing your order…') : pay === 'Cash' ? t('Place order') : t('Pay with {method}', { method: t(methodLabel(pay, delivery)) })} />
    </>}>
      <Card>
        {count === 0 && <Mute>{t('Your basket is empty.')}</Mute>}
        {outlet.menu.filter(m => basket[m.id]).map(m => (
          <View key={m.id} style={{ flexDirection: 'row', alignItems: 'center', gap: 12 }}>
            <View style={{ flex: 1 }}>
              <Text style={{ color: c.ink, fontFamily: fonts.semi }}>{m.name}</Text>
              <Mute small>{t('{amount} each', { amount: money(m.price) })}</Mute>
            </View>
            <Qty name={m.name} count={basket[m.id]} onChange={by => addToBasket(outlet.id, m.id, by)} />
          </View>
        ))}
      </Card>

      <H2>{t('Delivery or pickup')}</H2>
      <Chips>
        <Choice label={t('Deliver to me')} on={delivery} onPress={() => setType('Delivery')} />
        <Choice label={t("I'll pick it up")} on={!delivery} onPress={() => setType('Pickup')} />
      </Chips>
      {delivery && outlet.zones.length === 0 && <Problem>{t("This restaurant isn't delivering right now. Choose pickup.")}</Problem>}
      {delivery && outlet.zones.length > 0 && <>
        {account !== null && account.addresses.length > 0 && <>
          <Mute>{t('Your saved addresses')}</Mute>
          <Chips>{account.addresses.map(a => (
            <Choice key={a.id} label={a.label} on={contact.address === a.address} onPress={() => {
              setContact(x => ({ ...x, address: a.address, note: a.note ?? '' }));
              setSpot(a.latitude !== null && a.longitude !== null ? { lat: a.latitude, lng: a.longitude } : null);
            }} />
          ))}</Chips>
        </>}
        {home && (mapped || needsPin) && <>
          <Mute>{t(mapped ? "Tap the map where we should deliver, or share your location. We'll pick your area and charge." : 'Mark where we should deliver on the map, or share your location.')}</Mute>
          <OrderMap pins={pins} outlet={outlet} onPick={p => { setSpot(p); setPlaceNote(null); }} />
        </>}
        <Btn small icon="LocateFixed" busy={finding} label={finding ? t('Finding you…') : spot ? t('Location shared with the rider') : t('Share my location with the rider')} onPress={locate} />
        {!spot && <Mute small>{t('We send this spot to the restaurant and rider so they can find you.')}</Mute>}
        {placeNote && <Mute small>{t(placeNote)}</Mute>}
        <Mute>{mapped ? t('Or pick your area:') : t('How far are you from {name}?', { name: outlet.name })}</Mute>
        {outlet.zones.map(z => (
          <Radio key={z.id} on={zoneId === z.id} onPress={() => { setZoneId(z.id); if (mapped) setSpot(null); }} label={z.name}
            sub={`${t('About {n} min', { n: z.minutes })} · ${t('minimum {amount}', { amount: money(z.minOrder) })}`}
            end={z.fee > 0 || z.feePerKm > 0 ? `${money(z.fee)}${z.feePerKm > 0 ? ` + ${money(z.feePerKm)}/km` : ''}` : t('Free')} />
        ))}
        <Field label={t('Delivery address')} value={contact.address} onChangeText={set('address')} maxLength={200} multiline autoComplete="street-address" placeholder={t('House, street, area')} />
        <Field label={t('Directions for the rider')} optional value={contact.note} onChangeText={set('note')} maxLength={200} placeholder={t('Landmark, gate colour, floor')} />
        {newAddress && <>
          <Mute>{t('Save this address as')}</Mute>
          <Chips>{['Home', 'Work', 'Other'].map(l => <Choice key={l} label={t(l)} on={keep === l} onPress={() => setKeep(keep === l ? null : l)} />)}</Chips>
        </>}
      </>}

      <H2>{t('Your details')}</H2>
      {!account && <Mute>{t('No account needed. Sign in on the Account tab to keep your addresses and see all your orders.')}</Mute>}
      <Field label={t('Name')} value={contact.name} onChangeText={set('name')} maxLength={80} autoComplete="name" />
      <Field label={t('Mobile number')} value={contact.phone} onChangeText={set('phone')} maxLength={16} keyboardType="phone-pad" autoComplete="tel"
        placeholder={outlet.countryCode === 'NP' ? '98XXXXXXXX' : t('10-digit mobile')} />

      {delivery && !!outlet.tipChoices?.length && <>
        <H2>{t('Tip your rider')}</H2>
        <Mute>{t('Your rider gets all of it.')}</Mute>
        <Chips>{[0, ...outlet.tipChoices].map(n => <Choice key={n} label={n === 0 ? t('No tip') : money(n)} on={tip === n} onPress={() => setTip(n)} />)}</Chips>
      </>}

      <H2>{t('Payment')}</H2>
      {outlet.paymentMethods.map(m => <Radio key={m} label={t(methodLabel(m, delivery))} on={pay === m} onPress={() => setPay(m)} />)}
      {wallet !== null && wallet.balance > 0 && <Radio label={t('Nepali Grains wallet')} on={pay === 'Wallet'} disabled={walletShort} onPress={() => setPay('Wallet')}
        sub={`${t('{amount} left', { amount: rupees(wallet.balance, wallet.currency) })}${walletShort ? ` (${t('not enough for this order')})` : ''}`} />}

      {count > 0 && <>
        <H2>{t('Bill')}</H2>
        <Card>
          {quote ? <>
            <Row label={t('Items')} value={money(quote.items)} />
            {delivery && <Row label={t('Delivery charge')} value={money(quote.deliveryFee)} />}
            {outlet.taxMode === 'Exclusive' && <Row label={`${outlet.taxName} ${Math.round(outlet.taxRate * 1000) / 10}%`} value={money(quote.tax)} />}
            {delivery && tip > 0 && <Row label={t('Tip for the rider')} value={money(tip)} />}
            <Row strong label={t('To pay')} value={money(total)} />
            {outlet.taxMode === 'Inclusive' && <Mute small>{t('Includes {tax} of {amount}.', { tax: outlet.taxName, amount: money(quote.tax) })}</Mute>}
          </> : <Mute>{t('Working out your bill…')}</Mute>}
        </Card>
      </>}

      {!!outlet.seller && <Mute small>{t('Sold by {name}.', { name: [outlet.seller.name, outlet.seller.address].filter(Boolean).join(', ') })}</Mute>}
      <Mute small>{pay === 'Cash' ? t('You can cancel free on your order page until cooking starts.') : t('You can cancel free until you pay. After that, call the restaurant.')}</Mute>
      <Chips>
        <Btn small label={t('Terms')} onPress={() => openSite('/terms')} />
        <Btn small label={t('How we use your details')} onPress={() => openSite('/privacy')} />
      </Chips>
    </Page>
  );
}
