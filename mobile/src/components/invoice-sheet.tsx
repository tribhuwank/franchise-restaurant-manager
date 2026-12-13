import { useEffect, useState } from 'react';
import { Modal, ScrollView, StyleSheet, Switch, Text, TextInput, View } from 'react-native';
import { Btn } from '@/components/screen';
import { api, ApiError, type BuyerDetails, type Invoice } from '@/lib/api';
import { printText } from '@/lib/print';
import { useT } from '@/lib/i18n';
import { useColors } from '@/lib/theme';

/**
 * Issues a tax invoice for a paid order and prints it. The server checks the buyer rules:
 * India needs a GSTIN, name and address for a registered buyer, and full details from ₹50,000.
 * Nepal gives an abbreviated invoice under NPR 10,000 unless the buyer has a PAN or asks for a full one.
 * Asking twice for the same order returns the same invoice number.
 */
export function InvoiceSheet({ outletId, orderId, orderNumber, countryCode, onClose }:
  { outletId: number; orderId: number; orderNumber: number; countryCode: 'NP' | 'IN'; onClose: () => void }) {
  const c = useColors();
  const { t } = useT();
  const india = countryCode === 'IN';
  const taxLabel = india ? 'GSTIN' : 'PAN';
  const [buyer, setBuyer] = useState<BuyerDetails>({});
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [inv, setInv] = useState<Invoice | null>(null);
  // An invoice already issued for this order is only ever reprinted as a copy, never issued again.
  useEffect(() => {
    api.invoice(outletId, orderId).then(setInv).catch(e => { if (!(e instanceof ApiError && e.status === 404)) setError(e.message); });
  }, [outletId, orderId]);
  const set = (k: keyof BuyerDetails) => (v: string) => setBuyer(b => ({ ...b, [k]: v }));

  async function run(action: () => Promise<Invoice>) {
    setBusy(true);
    setError(null);
    try {
      const i = await action();
      setInv(i);
      await printText(i.text);
    } catch (e) { setError(e instanceof Error ? e.message : String(e)); } finally { setBusy(false); }
  }

  const field = (k: keyof BuyerDetails, placeholder: string, upper = false) => (
    <TextInput style={[s.input, { borderColor: c.line, color: c.ink }]} placeholder={placeholder} placeholderTextColor={c.mute}
      value={(buyer[k] as string) ?? ''} onChangeText={set(k)} autoCapitalize={upper ? 'characters' : 'words'} accessibilityLabel={placeholder} />
  );

  return (
    <Modal animationType="slide" presentationStyle="pageSheet" onRequestClose={onClose}>
      <ScrollView style={{ backgroundColor: c.bg }} contentContainerStyle={s.wrap}>
        <Text style={[s.h, { color: c.ink }]}>{t('Tax invoice')} · {t('Order #{n}', { n: orderNumber })}</Text>
        {inv ? (
          <>
            <Text style={{ color: c.ok, fontSize: 18, textAlign: 'center' }}>{t('{title} {n} issued', { title: inv.title, n: inv.number })}</Text>
            <Text style={{ color: c.mute, textAlign: 'center' }}>{t('Reprints are marked "copy of original".')}</Text>
            <Btn label={t('Print a copy')} disabled={busy} onPress={() => run(() => api.reprintInvoice(outletId, orderId))} />
          </>
        ) : (
          <>
            <Text style={{ color: c.mute }}>
              {india
                ? t('Leave blank for a walk-in customer. A business buyer gives their GSTIN, name and address.')
                : t('Leave blank for an abbreviated invoice (bills under NPR 10,000). A business buyer gives their PAN, name and address.')}
            </Text>
            {field('buyerTaxId', t('Buyer {tax}', { tax: taxLabel }), true)}
            {field('buyerName', t('Buyer name'))}
            {field('buyerAddress', t('Buyer address'))}
            {india && field('buyerState', t('Buyer state'))}
            {!india && (
              <View style={s.row}>
                <Text style={{ color: c.ink, flex: 1 }}>{t('Full tax invoice (customer asked)')}</Text>
                <Switch value={!!buyer.full} onValueChange={v => setBuyer(b => ({ ...b, full: v }))} accessibilityLabel={t('Full tax invoice')} />
              </View>
            )}
            <Btn label={t('Issue and print')} disabled={busy} onPress={() => run(() => api.issueInvoice(outletId, orderId, clean(buyer)))} />
          </>
        )}
        {error && <Text style={{ color: c.bad }}>{error}</Text>}
        <Btn label={t('Close')} onPress={onClose} />
      </ScrollView>
    </Modal>
  );
}

function clean(b: BuyerDetails): BuyerDetails {
  const t = (v?: string) => (v && v.trim() ? v.trim() : undefined);
  return { buyerName: t(b.buyerName), buyerAddress: t(b.buyerAddress), buyerTaxId: t(b.buyerTaxId), buyerState: t(b.buyerState), full: b.full };
}

const s = StyleSheet.create({
  wrap: { padding: 20, gap: 12, paddingBottom: 60 },
  h: { fontSize: 22, fontWeight: '800', textAlign: 'center' },
  row: { flexDirection: 'row', alignItems: 'center', gap: 8 },
  input: { minHeight: 44, borderWidth: 1, borderRadius: 10, paddingHorizontal: 12, fontSize: 16 },
});
