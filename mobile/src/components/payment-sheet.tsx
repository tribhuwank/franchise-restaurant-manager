import { useEffect, useState } from 'react';
import { Image, Modal, ScrollView, StyleSheet, View } from 'react-native';
import { Text, TextInput } from '@/components/text';
import QRCode from 'react-native-qrcode-svg';
import { Btn } from '@/components/screen';
import { api, IMMEDIATE, money, type Order } from '@/lib/api';
import { useT } from '@/lib/i18n';
import { fonts, radius, useColors } from '@/lib/theme';

const POLL_MS = 3000;

/**
 * Shown while a wallet or UPI order waits for the customer to pay. The customer scans the QR code with their own
 * phone and pays there. This screen asks the server every few seconds and closes itself once the payment is confirmed.
 */
export function PaymentSheet({ order, methods, onDone }: { order: Order; methods: string[]; onDone: (o: Order) => void }) {
  const c = useColors();
  const { t } = useT();
  const [o, setO] = useState(order);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [slip, setSlip] = useState('');
  const p = o.payment;
  const finished = o.status !== 'AwaitingPayment';

  useEffect(() => {
    if (finished || p?.status !== 'Pending') return;
    const t = setInterval(() => {
      api.checkPayment(o.outletId, o.id).then(setO).catch(() => { /* try again on the next tick */ });
    }, POLL_MS);
    return () => clearInterval(t);
  }, [o.outletId, o.id, finished, p?.status]);

  useEffect(() => { if (finished) onDone(o); }, [finished, o, onDone]);

  async function run(action: () => Promise<Order>) {
    setBusy(true);
    setError(null);
    try { setO(await action()); } catch (e) { setError(e instanceof Error ? e.message : String(e)); } finally { setBusy(false); }
  }

  const wallets = methods.filter(m => !IMMEDIATE.includes(m));
  return (
    <Modal animationType="slide" presentationStyle="pageSheet" onRequestClose={() => run(() => api.cancel(o.outletId, o.id))}>
      <ScrollView style={{ backgroundColor: c.page }} contentContainerStyle={s.wrap}>
        <Text style={[s.h, { color: c.ink }]}>{t('Order #{n}', { n: o.number })} · {money(o.total, o.currency)}</Text>
        {p?.status === 'Pending' && (
          <>
            <Text style={{ color: c.ink, fontSize: 18, textAlign: 'center' }}>{t('Ask the customer to scan this with their phone to pay by {method}.', { method: p.method })}</Text>
            <View style={s.qr}>
              {p.qrImageUrl
                ? <Image source={{ uri: p.qrImageUrl }} style={{ width: 260, height: 260 }} resizeMode="contain" accessibilityLabel={t('{method} QR code', { method: p.method })} />
                : p.checkoutUrl ? <QRCode value={p.checkoutUrl} size={240} /> : null}
            </View>
            <Text style={{ color: c.mute, textAlign: 'center' }}>{t('Waiting for the payment. This screen updates by itself.')}</Text>
          </>
        )}
        {p?.status === 'Failed' && (
          <View style={[s.box, { borderColor: c.bad }]}>
            <Text style={{ color: c.bad, fontWeight: '700' }}>{t("{method} didn't go through", { method: p.method })}</Text>
            {p.error && <Text style={{ color: c.ink }}>{p.error}</Text>}
          </View>
        )}
        {error && <Text style={{ color: c.bad }}>{error}</Text>}

        <Text style={[s.label, { color: c.ink }]}>{t('Paid another way?')}</Text>
        <View style={s.row}>
          <View style={{ flex: 1 }}><Btn label={t('Cash')} disabled={busy} onPress={() => run(() => api.settle(o.outletId, o.id, 'Cash'))} /></View>
          <View style={{ flex: 1 }}><Btn label={t('Card')} disabled={busy} onPress={() => run(() => api.settle(o.outletId, o.id, 'Card', slip))} /></View>
        </View>
        <TextInput style={[s.input, { borderColor: c.line, color: c.ink }]} placeholder={t('Card slip number (optional)')} placeholderTextColor={c.mute}
          value={slip} onChangeText={setSlip} accessibilityLabel={t('Card slip number')} />
        {wallets.length > 0 && (
          <>
            <Text style={[s.label, { color: c.ink }]}>{t('New QR code')}</Text>
            <View style={[s.row, { flexWrap: 'wrap' }]}>
              {wallets.map(m => <Btn key={m} small label={m} disabled={busy} onPress={() => run(() => api.retryPayment(o.outletId, o.id, m))} />)}
            </View>
          </>
        )}
        <View style={{ marginTop: 16 }}>
          <Btn label={t('Cancel order')} disabled={busy} onPress={() => run(() => api.cancel(o.outletId, o.id))} />
        </View>
      </ScrollView>
    </Modal>
  );
}

const s = StyleSheet.create({
  wrap: { padding: 20, gap: 14, paddingBottom: 60 },
  h: { fontSize: 22, fontFamily: fonts.bold },
  qr: { alignSelf: 'center', padding: 16, backgroundColor: '#fff', borderRadius: 16 },
  box: { borderWidth: 1, borderRadius: radius.card, padding: 16, gap: 4 },
  label: { fontWeight: '700', marginTop: 8 },
  row: { flexDirection: 'row', gap: 8 },
  input: { minHeight: 48, borderWidth: 1, borderRadius: radius.control, paddingHorizontal: 12, fontSize: 16 },
});
