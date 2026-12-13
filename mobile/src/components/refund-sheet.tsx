import { useEffect, useState } from 'react';
import { Modal, ScrollView, StyleSheet, Switch, Text, TextInput, View } from 'react-native';
import { Btn } from '@/components/screen';
import { api, money, type Order, type Refund, type RefundSummary } from '@/lib/api';
import { printText } from '@/lib/print';
import { useT } from '@/lib/i18n';
import { useColors } from '@/lib/theme';

/**
 * Manager refunds part or all of a paid order. Khalti and UPI money goes back through the provider; for cash, card,
 * eSewa and Fonepay the screen says what to hand back. A full refund before cooking starts also cancels the order.
 */
export function RefundSheet({ order, onClose }: { order: Order; onClose: () => void }) {
  const c = useColors();
  const { t } = useT();
  const [sum, setSum] = useState<RefundSummary | null>(null);
  const [amount, setAmount] = useState('');
  const [reason, setReason] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [done, setDone] = useState<Refund | null>(null);
  // A loyalty member can take the refund into their Nepali Grains wallet instead (wallet bills always go back there).
  const canWallet = order.customerId != null && order.paymentMethod !== 'Wallet' && order.paymentMethod !== 'GiftCard';
  const [toWallet, setToWallet] = useState(false);

  const load = () => api.refunds(order.outletId, order.id).then(setSum).catch(e => setError(e.message));
  useEffect(() => { load(); }, [order.outletId, order.id]); // eslint-disable-line react-hooks/exhaustive-deps

  async function submit(full: boolean) {
    const n = full ? null : Number(amount);
    if (!full && !(n! > 0)) { setError(t('Enter the amount to refund.')); return; }
    if (!reason.trim()) { setError(t('Give a reason for the refund.')); return; }
    setBusy(true);
    setError(null);
    try {
      const r = await api.refund(order.outletId, order.id, n, reason.trim(), canWallet && toWallet);
      setDone(r);
      setAmount('');
      await load();
    } catch (e) { setError(e instanceof Error ? e.message : String(e)); } finally { setBusy(false); }
  }

  return (
    <Modal animationType="slide" presentationStyle="pageSheet" onRequestClose={onClose}>
      <ScrollView style={{ backgroundColor: c.bg }} contentContainerStyle={s.wrap}>
        <Text style={[s.h, { color: c.ink }]}>{t('Refund order #{n}', { n: order.number })}</Text>
        {sum && <Text style={{ color: c.mute, textAlign: 'center' }}>
          {t('Paid {amount} by {method}', { amount: money(sum.paid, sum.currency), method: t(order.paymentMethod) })} · {t('refunded {amount}', { amount: money(sum.refunded, sum.currency) })} · {t('left {amount}', { amount: money(sum.left, sum.currency) })}
        </Text>}
        {done && (
          <View style={[s.box, { borderColor: done.status === 'Failed' ? c.bad : c.ok }]}>
            <Text style={{ color: c.ink, fontSize: 16 }}>{done.instruction}</Text>
            {done.creditNoteNumber && <Text style={{ color: c.mute }}>{t('Credit note {n}', { n: done.creditNoteNumber })}</Text>}
            {done.status !== 'Failed' && <Btn small label={t('Print refund slip')} onPress={() => printText(done.text).catch(e => setError(e.message))} />}
          </View>
        )}
        {sum && sum.left > 0 && (
          <>
            <TextInput style={[s.input, { borderColor: c.line, color: c.ink }]} placeholder={t('Reason (required)')} placeholderTextColor={c.mute}
              value={reason} onChangeText={setReason} accessibilityLabel={t('Reason')} />
            {canWallet && <View style={s.row}>
              <Switch value={toWallet} onValueChange={setToWallet} accessibilityLabel={t("Refund into the member's wallet")} />
              <Text style={{ color: c.ink, flex: 1 }}>{t("Put it in the member's Nepali Grains wallet instead")}</Text>
            </View>}
            <Btn primary label={t('Refund all {amount}', { amount: money(sum.left, sum.currency) })} disabled={busy} onPress={() => submit(true)} />
            <View style={s.row}>
              <TextInput style={[s.input, { flex: 1, borderColor: c.line, color: c.ink }]} placeholder={t('Part amount')} placeholderTextColor={c.mute}
                keyboardType="decimal-pad" value={amount} onChangeText={setAmount} accessibilityLabel={t('Part amount')} />
              <Btn label={t('Refund part')} disabled={busy} onPress={() => submit(false)} />
            </View>
          </>
        )}
        {error && <Text style={{ color: c.bad }}>{error}</Text>}
        {sum && sum.refunds.length > 0 && <Text style={[s.label, { color: c.ink }]}>{t('Refunds on this order')}</Text>}
        {sum?.refunds.map(r => (
          <Text key={r.id} style={{ color: r.status === 'Failed' ? c.bad : c.ink }}>
            {money(r.amount, r.currency)} · {t(r.status)} · {r.reason}
          </Text>
        ))}
        <Btn label={t('Close')} onPress={onClose} />
      </ScrollView>
    </Modal>
  );
}

const s = StyleSheet.create({
  wrap: { padding: 20, gap: 12, paddingBottom: 60 },
  h: { fontSize: 22, fontWeight: '800', textAlign: 'center' },
  row: { flexDirection: 'row', alignItems: 'center', gap: 8 },
  box: { borderWidth: 1, borderRadius: 12, padding: 12, gap: 8 },
  label: { fontWeight: '700', marginTop: 8 },
  input: { minHeight: 44, borderWidth: 1, borderRadius: 10, paddingHorizontal: 12, fontSize: 16 },
});
