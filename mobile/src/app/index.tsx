import { useCallback, useEffect, useMemo, useRef, useState, type ComponentRef } from 'react';
import { Alert, Image, Pressable, ScrollView, StyleSheet, useWindowDimensions, View } from 'react-native';
import { Text, TextInput } from '@/components/text';
import { Icon } from '@/components/icon';
import { Btn, Choice, Screen } from '@/components/screen';
import { useNetworkState } from 'expo-network';
import { PaymentSheet } from '@/components/payment-sheet';
import { InvoiceSheet } from '@/components/invoice-sheet';
import { GiftCardSheet } from '@/components/gift-card-sheet';
import { WalletSheet } from '@/components/wallet-sheet';
import { EXTRA_METHODS, extraFields, extraReady, noExtra, PayExtra, type Extra } from '@/components/pay-extra';
import { emptyOffer, OfferPanel, priceOffer, useDiscounts, type OfferState } from '@/components/offer-panel';
import { api, API_URL, billPreview, IMMEDIATE, money, type Channel, type MenuItem, type Order, type OrderType, type Zone } from '@/lib/api';
import { refreshKitchenLink, shortCode, useOutbox } from '@/lib/outbox';
import { store } from '@/lib/store';
import { printReceipt } from '@/lib/print';
import { Redirect, useFocusEffect, useLocalSearchParams, useRouter } from 'expo-router';
import { loadPrinter, type PrinterSettings } from '@/lib/printer';
import { useT } from '@/lib/i18n';
import { has, barFor, screenAt } from '@/lib/nav';
import { useOutlet } from '@/lib/outlet';
import { withRestaurant } from '@/lib/restaurant';
import { useSession } from '@/lib/session';
import { fonts, radius, useColors } from '@/lib/theme';

const TYPES: [OrderType, string][] = [['DineIn', 'Dine in'], ['Takeaway', 'Takeaway'], ['Delivery', 'Delivery']];

export default function Pos() {
  const { user } = useSession();
  const { outlet } = useOutlet();
  const { t } = useT();
  // Cooks open on the kitchen display, riders on their deliveries and the front desk on the hotel; the POS tab is hidden for them.
  // Which one it is depends on the outlet too, so wait until that is known.
  const first = barFor(user?.role, outlet)[0];
  // A table manager takes orders here too, but only as a round for a table.
  const { tab } = useLocalSearchParams<{ tab?: string }>();
  if (first === 'index' || (user?.role === 'TableManager' && tab)) return <PosScreen />;
  if (!outlet) return <Screen title={t(screenAt(first, outlet).title)}>{null}</Screen>;
  return <Redirect href={`/${first}` as never} />;
}

function PosScreen() {
  const c = useColors();
  const { outlet } = useOutlet();
  const roundsOnly = useSession().user?.role === 'TableManager';
  // On a phone the order sits below the menu, so a bar with "View order" shows until it's on screen.
  const scroller = useRef<ComponentRef<typeof ScrollView>>(null);
  const [cartTop, setCartTop] = useState({ wrap: 0, cart: 0 });
  const [seenTo, setSeenTo] = useState(0);
  const [menu, setMenu] = useState<MenuItem[]>([]);
  const [cat, setCat] = useState<string | null>(null);
  const [search, setSearch] = useState('');
  // Tablets and the web till: menu on the left, the order on the right, like a counter screen.
  const wide = useWindowDimensions().width >= 900;
  const [cart, setCart] = useState<Record<number, number>>({});
  const [type, setType] = useState<OrderType>('DineIn');
  const [pay, setPay] = useState('Cash');
  const [giftCode, setGiftCode] = useState('');
  const [more, setMore] = useState<Extra>(noExtra);
  const [giftInfo, setGiftInfo] = useState<string | null>(null);
  const [selling, setSelling] = useState(false);
  // The member's Nepali Grains wallet: its balance, and the code texted to them to pay from it.
  const [walletBalance, setWalletBalance] = useState<number | null>(null);
  const [walletCode, setWalletCode] = useState('');
  const [walletInfo, setWalletInfo] = useState<string | null>(null);
  const [walletOpen, setWalletOpen] = useState(false);
  const [busy, setBusy] = useState(false);
  const [note, setNote] = useState<string | null>(null);
  const outbox = useOutbox();
  const { t } = useT();
  // Without our own riders, a delivery is an order from a delivery app.
  const regulars = has(outlet, 'Regulars'), riders = has(outlet, 'Online');
  const discounts = useDiscounts(outlet);
  const [offer, setOffer] = useState<OfferState>(emptyOffer);
  // Delivery app orders: the app has been paid, so there's no payment to take here.
  const [channels, setChannels] = useState<Channel[]>([]);
  const [channel, setChannel] = useState<string | null>(null);
  const [channelOrderId, setChannelOrderId] = useState('');
  // Our own delivery: the area sets the charge; the rider needs the address and the customer's phone.
  const [zones, setZones] = useState<Zone[]>([]);
  const [zoneId, setZoneId] = useState<number | null>(null);
  const [address, setAddress] = useState('');
  const [directions, setDirections] = useState('');
  const [finding, setFinding] = useState(false);
  const [last, setLast] = useState<{ outletId: number; id: number; number: number } | null>(null);
  const [paying, setPaying] = useState<Order | null>(null);
  const [invoicing, setInvoicing] = useState(false);
  const router = useRouter();
  // Opened from the Tables tab: this order is a round for that table, paid later on its bill.
  const params = useLocalSearchParams<{ tab?: string; table?: string }>();
  const tabId = params.tab ? Number(params.tab) : undefined;
  const leaveTable = () => router.setParams({ tab: undefined, table: undefined });
  const [printer, setPrinter] = useState<PrinterSettings | null>(null);
  useFocusEffect(useCallback(() => { loadPrinter().then(setPrinter); }, []));
  // Prints the receipt for a paid order when the printer is set to print every order. Cash orders can open the drawer.
  const autoPrint = (o: { outletId: number; id: number; paymentMethod: string }) => {
    if (printer?.autoPrint) printReceipt(o.outletId, o.id, { openDrawer: o.paymentMethod === 'Cash' })
      .catch(e => Alert.alert(t('Receipt not printed'), e instanceof Error ? e.message : String(e)));
  };
  // Wallets and UPI need the internet to confirm the payment, so only cash and card are offered offline.
  const net = useNetworkState();
  const offline = net.isConnected === false || !outbox.online;
  useEffect(() => { if (offline && !IMMEDIATE.includes(pay)) setPay('Cash'); }, [offline, pay]);
  const gift = pay === 'GiftCard';
  const wallet = pay === 'Wallet';
  const extra = EXTRA_METHODS.includes(pay);
  // A delivery can't go on a room.
  useEffect(() => { if (type === 'Delivery' && pay === 'Room') setPay('Cash'); }, [type, pay]);
  const memberId = offer.member?.id;
  useEffect(() => {
    setWalletBalance(null); setWalletCode(''); setWalletInfo(null);
    if (!outlet || !regulars || !memberId || offline) return;
    api.wallet(outlet.id, memberId).then(w => setWalletBalance(w.balance)).catch(() => {});
  }, [outlet, regulars, memberId, offline]);
  useEffect(() => { if (wallet && (!memberId || offline)) setPay('Cash'); }, [wallet, memberId, offline]);

  // Remember where the kitchen tablet is, so orders can still reach it over the Wi-Fi if the internet drops.
  useEffect(() => { if (outlet && !offline) refreshKitchenLink(outlet.id); }, [outlet, offline]);

  useEffect(() => {
    if (!outlet) return;
    setCart({}); setPay('Cash'); setNote(null); setOffer(emptyOffer);
    // Show the saved menu at once, then refresh it from the server when it can be reached.
    const key = `franchise.menu.${outlet.id}`;
    const use = (m: MenuItem[]) => { setMenu(m); setCat(c => (c && m.some(x => x.category === c) ? c : m[0]?.category ?? null)); };
    store.get<MenuItem[]>(key).then(m => { if (m) use(m); });
    setChannel(null); setChannelOrderId('');
    const ck = `franchise.channels.${outlet.id}`;
    store.get<Channel[]>(ck).then(x => { if (x) setChannels(x); });
    api.channels(outlet.id).then(x => { setChannels(x); store.set(ck, x); }).catch(() => {});
    setZoneId(null); setAddress(''); setDirections('');
    const zk = `franchise.zones.${outlet.id}`;
    store.get<Zone[]>(zk).then(x => { if (x) setZones(x); });
    if (has(outlet, 'Online')) api.zones(outlet.id).then(x => { setZones(x); store.set(zk, x); }).catch(() => {});
    api.menu(outlet.id).then(m => { use(m); store.set(key, m); }).catch(() => {});
  }, [outlet]);

  const cats = useMemo(() => [...new Set(menu.map(m => m.category))], [menu]);
  const lines = Object.entries(cart).map(([id, qty]) => ({ item: menu.find(m => m.id === +id)!, qty })).filter(l => l.item);
  const sum = lines.reduce((a, l) => a + l.item.price * l.qty, 0);
  // Same scroll props as below: the browser build only picks them up when the list first appears.
  if (!outlet) return <Screen title={t('New order')} scrollRef={scroller} onScrollTo={setSeenTo}>{null}</Screen>;
  // Table rounds carry no offers: those go on the table's bill.
  const fromApp = !tabId && type === 'Delivery' && channel ? channels.find(x => x.code === channel) ?? null : null;
  const own = !tabId && type === 'Delivery' && !fromApp;
  const zone = own ? zones.find(z => z.id === zoneId && z.active) ?? null : null;
  const priced = priceOffer(tabId || fromApp ? emptyOffer : offer, discounts, sum);
  const fee = zone?.fee ?? 0;
  const bill = billPreview(outlet.countryCode, sum - priced.discount + fee);
  const belowMin = zone !== null && sum - priced.discount < zone.minOrder;
  const deliveryReady = !own || (zone !== null && !belowMin && address.trim().length >= 5 && offer.phone.trim().length >= 10);
  // The customer's phone: a loyalty member's points, and the address they used last time.
  async function findCustomer() {
    if (!outlet) return;
    setFinding(true);
    const phone = offer.phone.trim();
    const [member, last] = await Promise.all([api.member(outlet.id, phone).catch(() => null), api.lastAddress(outlet.id, phone).catch(() => null)]);
    setOffer(o => ({ ...o, member, usePoints: false, name: o.name || member?.name || last?.customerName || '' }));
    if (last) {
      if (!address.trim()) setAddress(last.address);
      if (!directions.trim() && last.note) setDirections(last.note);
      if (last.zoneId && zones.some(z => z.id === last.zoneId && z.active)) setZoneId(last.zoneId);
    }
    setFinding(false);
  }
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
      const o = await outbox.submit(outlet.id,
        fromApp
          ? { type: 'Delivery', paymentMethod: fromApp.code, channel: fromApp.code, channelOrderId: channelOrderId.trim(), lines: lines.map(l => ({ menuItemId: l.item.id, quantity: l.qty })) }
          : { type: tabId ? 'DineIn' : type, paymentMethod: tabId ? 'Tab' : pay, tabId, lines: lines.map(l => ({ menuItemId: l.item.id, quantity: l.qty })), ...priced.fields,
              ...(gift ? { giftCardCode: giftCode.trim() } : {}),
              ...(tabId ? {} : extraFields(pay, more)),
              ...(wallet ? { walletCode: walletCode.trim() } : {}),
              ...(own && zone ? { deliveryZoneId: zone.id, deliveryAddress: address.trim(), deliveryNote: directions.trim() || undefined } : {}) },
        { summary: lines.map(l => ({ name: l.item.name, quantity: l.qty })), total: bill.total, currency: outlet.currency,
          label: tabId ? params.table ?? null : null });
      setCart({});
      setOffer(emptyOffer);
      if (extra) { setMore(noExtra); setPay('Cash'); }
      if (gift) { setGiftCode(''); setGiftInfo(null); setPay('Cash'); }
      if (wallet) { setWalletCode(''); setWalletInfo(null); setPay('Cash'); }
      setChannelOrderId('');
      if (own) { setAddress(''); setDirections(''); setZoneId(null); }
      if (tabId) {
        const table = params.table;
        leaveTable();
        setLast(null);
        setNote(o ? t('Round for table {name} sent to the kitchen.', { name: table ?? '' }) : t('Round for table {name} saved on this phone. It goes to the kitchen when the connection is back.', { name: table ?? '' }));
        router.navigate({ pathname: '/tables', params: { open: String(tabId) } });
        return;
      }
      if (o?.status === 'AwaitingPayment') { setPaying(o); setNote(null); setLast(null); return; }
      setLast(o ? { outletId: o.outletId, id: o.id, number: o.number } : null);
      if (o) autoPrint(o);
      setNote(o
        ? t('Order #{n} sent to the kitchen · {amount} by {method}', { n: o.number, amount: money(o.total, o.currency), method: t(o.paymentMethod) })
          + (o.pointsEarned ? ` · ${t('{n} points earned', { n: o.pointsEarned })}` : '')
        : t('Saved on this phone. It goes to the kitchen as soon as the connection is back.'));
    } catch (e) {
      Alert.alert(t('Order not saved'), e instanceof Error ? e.message : String(e));
    } finally { setBusy(false); }
  }

  const count = lines.reduce((a, l) => a + l.qty, 0);
  const cartInView = seenTo > cartTop.wrap + cartTop.cart + 120;
  return (
    <Screen title={tabId ? t('Table {name}', { name: params.table ?? '' }) : t('New order')} scrollRef={scroller} onScrollTo={setSeenTo}
      footer={!wide && count > 0 && !cartInView ? (
        <Btn primary label={`${t('View order')} · ${count === 1 ? t('1 item') : t('{n} items', { n: count })}`}
          onPress={() => scroller.current?.scrollTo({ y: cartTop.wrap + cartTop.cart, animated: true })} />
      ) : null}>
      {tabId && (
        <View style={[s.outbox, { borderColor: c.ink, backgroundColor: c.card }]}>
          <Text style={{ color: c.ink, fontWeight: '700' }}>{t("Adding a round to table {name}. It goes to the kitchen now and is paid on the table's bill.", { name: params.table ?? '' })}</Text>
          <Text onPress={roundsOnly ? () => router.navigate('/tables') : leaveTable} accessibilityRole="link" style={{ color: c.red, marginTop: 6, fontWeight: '600' }}>{roundsOnly ? t('Back to the tables') : t('Back to a counter order')}</Text>
        </View>
      )}
      {note && <Text style={[s.note, { color: c.ok }]}>{note}</Text>}
      {last && (
        <View style={{ marginBottom: 12, gap: 8 }}>
          <Btn label={t('Print receipt for #{n}', { n: last.number })} onPress={() =>
            printReceipt(last.outletId, last.id).catch(e => Alert.alert(t('Not printed'), e instanceof Error ? e.message : String(e)))} />
          <Btn label={t('Tax invoice for #{n}', { n: last.number })} onPress={() => setInvoicing(true)} />
        </View>
      )}
      {last && invoicing && <InvoiceSheet outletId={last.outletId} orderId={last.id} orderNumber={last.number}
        countryCode={outlet.countryCode} onClose={() => setInvoicing(false)} />}
      {!roundsOnly && <Text onPress={() => router.push('/printer')} accessibilityRole="link" style={{ color: c.mute, marginBottom: 8 }}>
        {printer ? `${printer.name}${printer.autoPrint ? ` · ${t('prints every order')}` : ''}` : t('No receipt printer · set one up')}
      </Text>}
      <OutboxPanel outletId={outlet.id} />
      <View style={wide ? s.split : undefined} onLayout={e => { const wrap = e.nativeEvent.layout.y; setCartTop(p => ({ ...p, wrap })); }}>
      <View style={wide ? { flex: 1.5 } : undefined}>
      <View style={[s.search, { backgroundColor: c.card, borderColor: c.line }]}>
        <Icon name="Search" color={c.mute} size={18} />
        <TextInput value={search} onChangeText={setSearch} placeholder={t('Search the menu')} placeholderTextColor={c.mute}
          accessibilityLabel={t('Search the menu')} style={{ flex: 1, minHeight: 44, fontSize: 16, color: c.ink, fontFamily: fonts.regular }} />
      </View>
      <ScrollView horizontal showsHorizontalScrollIndicator={false} contentContainerStyle={s.pills}>
        {cats.map(k => {
          const on = k === cat && !search.trim();
          return (
            <Pressable key={k} onPress={() => { setCat(k); setSearch(''); }} accessibilityRole="button" accessibilityState={{ selected: on }}
              style={[s.pill, { backgroundColor: on ? c.ink : c.card, borderColor: on ? c.ink : c.line }]}>
              <Text style={{ color: on ? c.bg : c.ink, fontFamily: fonts.semi }}>{k}</Text>
              <Text style={[s.pillCount, { color: on ? c.bg : c.mute }]}>{menu.filter(m => m.category === k).length}</Text>
            </Pressable>
          );
        })}
      </ScrollView>
      <View style={s.grid}>
        {menu.filter(m => search.trim() ? m.name.toLowerCase().includes(search.trim().toLowerCase()) : m.category === cat).map(m => (
          <Pressable key={m.id} disabled={!m.available} onPress={() => add(m.id, 1)} accessibilityRole="button"
            accessibilityLabel={`${m.name}, ${money(m.price, m.currency)}`}
            style={({ pressed }) => [s.item, wide && s.itemWide, { backgroundColor: c.card, borderColor: cart[m.id] ? c.red : c.line,
              opacity: !m.available ? 0.4 : 1, transform: [{ scale: pressed ? 0.97 : 1 }] }]}>
            <View style={[s.plate, { backgroundColor: c.tint }]}>
              <Text style={{ color: c.red, fontSize: 20, fontFamily: fonts.bold }}>{m.name.slice(0, 1)}</Text>
              {m.photoUrl ? <Image source={{ uri: withRestaurant(API_URL + m.photoUrl) }} style={StyleSheet.absoluteFill} resizeMode="cover" accessible={false} /> : null}
            </View>
            <Text style={{ color: c.ink, fontSize: 16, fontFamily: fonts.semi }} numberOfLines={2}>{m.name}</Text>
            <View style={s.itemFoot}>
              <Text style={{ color: m.available ? c.red : c.mute, fontFamily: fonts.bold, fontSize: 15 }}>{m.available ? money(m.price, m.currency) : t('Not sold here')}</Text>
              {m.available && <View style={[s.plus, { backgroundColor: cart[m.id] ? c.red : c.soft }]}>
                <Text style={{ color: cart[m.id] ? c.on : c.ink, fontFamily: fonts.bold }}>{cart[m.id] ? cart[m.id] : '+'}</Text>
              </View>}
            </View>
          </Pressable>
        ))}
      </View>
      </View>

      <View onLayout={e => { const cart = e.nativeEvent.layout.y; setCartTop(p => ({ ...p, cart })); }} style={[s.cart, { backgroundColor: c.card, borderColor: c.line }, wide && { marginTop: 0, flex: 1 }]}>
        <View style={s.cartHead}>
          <Text style={[s.h, { color: c.ink, marginBottom: 0 }]}>{t('Current order')}</Text>
          {lines.length > 0 && <Text style={[s.count, { backgroundColor: c.tint, color: c.deep }]}>{count === 1 ? t('1 item') : t('{n} items', { n: count })}</Text>}
        </View>
        {!tabId && <View style={s.row}>{TYPES.filter(([k]) => k !== 'Delivery' || riders || channels.length > 0).map(([k, l]) =>
          <Choice key={k} label={t(l)} on={type === k} onPress={() => { setType(k); if (k === 'Delivery' && !riders && !channel) setChannel(channels[0].code); }} />)}</View>}
        {!tabId && type === 'Delivery' && channels.length > 0 && (
          <View style={{ marginBottom: 8 }}>
            <View style={[s.row, { flexWrap: 'wrap' }]}>
              {riders && <Choice label={t('Our delivery')} on={!channel} onPress={() => setChannel(null)} />}
              {channels.map(x => <Choice key={x.code} label={x.name} on={channel === x.code} onPress={() => setChannel(x.code)} />)}
            </View>
            {fromApp && <TextInput value={channelOrderId} onChangeText={setChannelOrderId} placeholder={t('{app} order number', { app: fromApp.name })}
              placeholderTextColor={c.mute} accessibilityLabel={t('Delivery app order number')} autoCapitalize="characters"
              style={{ minHeight: 48, borderWidth: 1, borderColor: c.line, borderRadius: radius.control, paddingHorizontal: 12, fontSize: 16, color: c.ink, backgroundColor: c.card }} />}
          </View>
        )}
        {own && (
          <View style={{ marginBottom: 8, gap: 8 }}>
            <View style={[s.row, { alignItems: 'center', marginBottom: 0 }]}>
              <TextInput value={offer.phone} onChangeText={phone => setOffer({ ...offer, phone, member: null, usePoints: false })} placeholder={t("Customer's mobile number")}
                placeholderTextColor={c.mute} keyboardType="phone-pad" accessibilityLabel={t("Customer's mobile number")} style={[s.input, { flex: 1, borderColor: c.line, color: c.ink, backgroundColor: c.card }]} />
              <Btn small label={finding ? '…' : t('Find')} onPress={findCustomer} disabled={finding || offline || offer.phone.trim().length < 10} />
            </View>
            <TextInput value={offer.name} onChangeText={name => setOffer({ ...offer, name })} placeholder={t('Name (optional)')} placeholderTextColor={c.mute}
              accessibilityLabel={t('Customer name')} style={[s.input, { borderColor: c.line, color: c.ink, backgroundColor: c.card }]} />
            <TextInput value={address} onChangeText={setAddress} placeholder={t('Delivery address')} placeholderTextColor={c.mute} multiline maxLength={200}
              accessibilityLabel={t('Delivery address')} style={[s.input, { minHeight: 64, borderColor: c.line, color: c.ink, backgroundColor: c.card }]} />
            <TextInput value={directions} onChangeText={setDirections} placeholder={t('Directions for the rider (optional)')} placeholderTextColor={c.mute} maxLength={200}
              accessibilityLabel={t('Directions for the rider')} style={[s.input, { borderColor: c.line, color: c.ink, backgroundColor: c.card }]} />
            <View style={[s.row, { flexWrap: 'wrap', marginBottom: 0 }]}>
              {zones.filter(z => z.active).map(z => <Choice key={z.id} label={`${z.name} · ${money(z.fee, outlet.currency)}`} on={zoneId === z.id} onPress={() => setZoneId(z.id)} />)}
            </View>
            {zones.filter(z => z.active).length === 0 && <Text style={{ color: c.bad }}>{t('No delivery areas yet. A manager adds them under Deliveries.')}</Text>}
            {zone && <Text style={{ color: belowMin ? c.bad : c.mute }}>
              {belowMin ? t('Delivery to {area} needs an order of at least {amount}.', { area: zone.name, amount: money(zone.minOrder, outlet.currency) })
                : t('Promised in {n} minutes.', { n: zone.minutes })}</Text>}
          </View>
        )}
        {lines.length === 0 && <Text style={{ color: c.mute, paddingVertical: 12 }}>{t('Tap items to add them.')}</Text>}
        {lines.map(l => (
          <View key={l.item.id} style={s.line}>
            <Text style={{ color: c.ink, flex: 1 }}>{l.item.name}</Text>
            <Btn small label="−" onPress={() => add(l.item.id, -1)} />
            <Text style={{ color: c.ink, width: 28, textAlign: 'center' }}>{l.qty}</Text>
            <Btn small label="+" onPress={() => add(l.item.id, 1)} />
            <Text style={{ color: c.ink, width: 80, textAlign: 'right' }}>{money(l.item.price * l.qty, outlet.currency)}</Text>
          </View>
        ))}
        {fee > 0 && <View style={s.line}>
          <Text style={{ color: c.ink, flex: 1 }}>{t('Delivery charge')}</Text>
          <Text style={{ color: c.ink, width: 80, textAlign: 'right' }}>{money(fee, outlet.currency)}</Text>
        </View>}
        <View style={s.total}>
          <Text style={[s.h, { color: c.ink }]}>{t('Total')}</Text>
          <Text style={[s.h, { color: c.ink }]}>{money(bill.total, outlet.currency)}</Text>
        </View>
        <Text style={{ color: c.mute, marginBottom: 12 }}>{t(bill.taxNote, { amount: money(bill.tax, outlet.currency) })}</Text>
        {fromApp && <Text style={{ color: c.mute, marginBottom: 8 }}>{t('Paid through {app}.', { app: fromApp.name })}{fromApp.collectsTax ? ` ${t('{app} pays the GST on this order.', { app: fromApp.name })}` : ''}</Text>}
        {!tabId && !fromApp && <>
          <OfferPanel outlet={outlet} discounts={discounts} menuSum={sum} offer={offer} onChange={setOffer} offline={offline} phoneElsewhere={own} />
          <Text style={{ color: c.ink, fontWeight: '600', marginBottom: 6 }}>{t('Payment')}</Text>
          <View style={[s.row, { flexWrap: 'wrap' }]}>
            {outlet.paymentMethods.map(p => <Choice key={p} label={t(p)} on={pay === p} disabled={offline && !IMMEDIATE.includes(p)} onPress={() => setPay(p)} />)}
            <Choice label={t('Our QR')} on={pay === 'QR'} disabled={offline} onPress={() => setPay('QR')} />
            <Choice label={t('Khata')} on={pay === 'Credit'} disabled={offline} onPress={() => setPay('Credit')} />
            {outlet.hotel && !own && <Choice label={t('Hotel room')} on={pay === 'Room'} disabled={offline} onPress={() => setPay('Room')} />}
            {regulars && <Choice label={t('Gift card')} on={gift} disabled={offline} onPress={() => setPay('GiftCard')} />}
            {regulars && offer.member && !offline && <Choice label={t('Wallet')} on={wallet} disabled={!walletBalance} onPress={() => setPay('Wallet')} />}
          </View>
          <PayExtra outletId={outlet.id} pay={pay} total={bill.total} currency={outlet.currency} value={more} onChange={setMore} />
          {regulars && offer.member && !offline && <View style={[s.row, { alignItems: 'center', marginBottom: 8 }]}>
            <Text style={{ color: c.mute, flex: 1 }}>{walletBalance === null ? t('Nepali Grains wallet') : t('Wallet: {amount}', { amount: money(walletBalance, outlet.currency) })}</Text>
            <Btn small label={t('Wallet & top-up')} onPress={() => setWalletOpen(true)} />
          </View>}
          {wallet && offer.member && <View style={[s.row, { alignItems: 'center', marginBottom: 8 }]}>
            <Btn small label={t('Text code')} onPress={() => api.walletCode(outlet.id, offer.member!.id)
              .then(r => setWalletInfo(t('Code texted to {phone}. Ask the member for it.', { phone: r.phone })))
              .catch(e => setWalletInfo(e instanceof Error ? e.message : String(e)))} />
            <TextInput value={walletCode} onChangeText={setWalletCode} placeholder={t('Wallet code')} placeholderTextColor={c.mute}
              keyboardType="number-pad" maxLength={6} accessibilityLabel={t('Wallet code')}
              style={{ flex: 1, minHeight: 48, borderWidth: 1, borderRadius: radius.control, paddingHorizontal: 12, color: c.ink, borderColor: c.line, backgroundColor: c.card }} />
          </View>}
          {wallet && walletInfo && <Text style={{ color: c.mute, marginBottom: 8 }}>{walletInfo}</Text>}
          {gift && <View style={[s.row, { alignItems: 'center', marginBottom: 8 }]}>
            <TextInput value={giftCode} onChangeText={v => { setGiftCode(v); setGiftInfo(null); }} placeholder={t('Gift card code')} placeholderTextColor={c.mute}
              autoCapitalize="characters" autoCorrect={false} accessibilityLabel={t('Gift card code')}
              style={{ flex: 1, minHeight: 48, borderWidth: 1, borderRadius: radius.control, paddingHorizontal: 12, color: c.ink, borderColor: c.line, backgroundColor: c.card }} />
            <Btn small label={t('Check')} disabled={giftCode.trim().length < 16} onPress={() => api.giftCard(outlet.id, giftCode)
              .then(g => setGiftInfo(g.status === 'Void' ? t('This gift card was cancelled.') : t('{amount} left on this card', { amount: money(g.balance, g.currency) })))
              .catch(() => setGiftInfo(t('No gift card with that code.')))} />
          </View>}
          {gift && giftInfo && <Text style={{ color: c.mute, marginBottom: 8 }}>{giftInfo}</Text>}
          {offline && <Text style={{ color: c.mute, marginBottom: 8 }}>{t('Offline: cash and card only.')}</Text>}
        </>}
        <View style={[s.row, { marginTop: 12 }]}>
          <Btn label={t('Clear')} onPress={() => setCart({})} disabled={!lines.length || busy} />
          <View style={{ flex: 1 }}><Btn primary label={busy ? t('Sending…') : tabId ? t('Send round to kitchen') : fromApp ? t('Send {app} order to kitchen', { app: fromApp.name }) : IMMEDIATE.includes(pay) || gift || wallet || extra ? t('Send to kitchen') : t('Take payment by {method}', { method: t(pay) })} onPress={send}
            disabled={!lines.length || busy || !deliveryReady || (!tabId && !fromApp && !extraReady(pay, more, bill.total)) || (gift && giftCode.trim().length < 16) || (wallet && walletCode.trim().length !== 6) || (fromApp ? !channelOrderId.trim() : !tabId && offline && !IMMEDIATE.includes(pay))} /></View>
        </View>
      </View>
      </View>
      {regulars && !tabId && !fromApp && !offline && <View style={{ marginTop: 12 }}><Btn label={t('Sell a gift card')} onPress={() => setSelling(true)} /></View>}
      {selling && <GiftCardSheet outlet={outlet} onClose={() => setSelling(false)} />}
      {walletOpen && offer.member && <WalletSheet outlet={outlet} member={offer.member} onClose={w => { setWalletOpen(false); if (w) setWalletBalance(w.balance); }} />}
      {paying && <PaymentSheet order={paying} methods={outlet.paymentMethods} onDone={o => {
        setPaying(null);
        if (o.status === 'Cancelled') { setNote(t('Order #{n} cancelled.', { n: o.number })); return; }
        setLast({ outletId: o.outletId, id: o.id, number: o.number });
        autoPrint(o);
        setNote(t('Order #{n} paid by {method} and sent to the kitchen · {amount}', { n: o.number, method: t(o.paymentMethod), amount: money(o.total, o.currency) }));
      }} />}
    </Screen>
  );
}

/** Orders still on this phone: waiting for a connection, or refused by the server and needing a decision. */
function OutboxPanel({ outletId }: { outletId: number }) {
  const c = useColors();
  const { pending, online, retryNow, discard } = useOutbox();
  const { t } = useT();
  const mine = pending.filter(p => p.outletId === outletId);
  if (!mine.length) return null;
  const waiting = mine.filter(p => p.state === 'waiting').length;
  return (
    <View style={[s.outbox, { borderColor: c.red, backgroundColor: c.card }]}>
      <Text style={{ color: c.ink, fontWeight: '700', marginBottom: 6 }}>
        {waiting ? `${waiting === 1 ? t('1 order waiting to send') : t('{n} orders waiting to send', { n: waiting })}${online ? '' : ` · ${t('offline')}`}` : t('Orders that need attention')}
      </Text>
      {mine.map(p => (
        <View key={p.clientOrderId} style={s.line}>
          <Text style={{ color: p.state === 'failed' ? c.bad : c.ink, flex: 1 }}>
            {shortCode(p.clientOrderId)} · {p.summary.map(x => `${x.quantity}× ${x.name}`).join(', ')} · {money(p.total, p.currency)}
            {p.kitchen === 'sent' ? ` · ${t('kitchen has it (Wi-Fi)')}` : ''}
            {p.error ? `\n${p.error}` : ''}
          </Text>
          {p.state === 'failed' && <Btn small label={t('Discard')} onPress={() => discard(p.clientOrderId)} />}
        </View>
      ))}
      <View style={{ marginTop: 8 }}><Btn small label={t('Send now')} onPress={retryNow} /></View>
    </View>
  );
}

const s = StyleSheet.create({
  note: { fontWeight: '600', marginBottom: 12 },
  outbox: { borderWidth: 1, borderRadius: radius.card, padding: 12, marginBottom: 14 },
  row: { flexDirection: 'row', gap: 8, marginBottom: 12 },
  pill: { paddingHorizontal: 16, minHeight: 44, alignItems: 'center', borderRadius: radius.control, borderWidth: 1, flexDirection: 'row', gap: 8 },
  pills: { gap: 8, paddingVertical: 4, marginBottom: 12 },
  pillCount: { fontSize: 12, fontFamily: fonts.semi },
  search: { flexDirection: 'row', alignItems: 'center', gap: 8, borderWidth: 1, borderRadius: radius.control, paddingHorizontal: 14, marginBottom: 10 },
  split: { flexDirection: 'row', gap: 20, alignItems: 'flex-start' },
  plate: { alignSelf: 'stretch', height: 92, borderRadius: 12, overflow: 'hidden', alignItems: 'center', justifyContent: 'center', marginBottom: 8 },
  itemFoot: { flexDirection: 'row', alignItems: 'center', justifyContent: 'space-between', marginTop: 8 },
  plus: { minWidth: 36, height: 36, borderRadius: 18, alignItems: 'center', justifyContent: 'center', paddingHorizontal: 8 },
  itemWide: { width: '31.5%' },
  cartHead: { flexDirection: 'row', alignItems: 'center', justifyContent: 'space-between', marginBottom: 12 },
  count: { fontFamily: fonts.semi, fontSize: 13, paddingHorizontal: 10, paddingVertical: 3, borderRadius: 999, overflow: 'hidden' },
  grid: { flexDirection: 'row', flexWrap: 'wrap', gap: 10 },
  item: { width: '48%', minHeight: 150, padding: 14, borderRadius: radius.card, borderWidth: 1 },
  cart: { marginTop: 16, borderWidth: 1, padding: 16, borderRadius: radius.card },
  h: { fontSize: 18, fontFamily: fonts.bold, marginBottom: 10 },
  line: { flexDirection: 'row', alignItems: 'center', gap: 6, paddingVertical: 4 },
  total: { flexDirection: 'row', justifyContent: 'space-between', marginTop: 12 },
  input: { minHeight: 48, borderWidth: 1, borderRadius: radius.control, paddingHorizontal: 12, fontSize: 16 },
});
