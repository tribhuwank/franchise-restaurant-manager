import { useEffect, useState } from 'react';
import { Image, StyleSheet, View } from 'react-native';
import { Text, TextInput } from '@/components/text';
import { Btn } from '@/components/screen';
import { api, API_URL, money, type Khata } from '@/lib/api';
import { useT } from '@/lib/i18n';
import { restaurantHeader } from '@/lib/restaurant';
import { radius, useColors } from '@/lib/theme';

export type Extra = { reference: string; khata: Khata | null };
export const noExtra: Extra = { reference: '', khata: null };
/** Paid to the outlet's own QR, or put on a regular's khata. The server checks both at once, so there's no payment to wait for. */
export const EXTRA_METHODS = ['QR', 'Credit'];
export const extraFields = (pay: string, x: Extra) =>
  pay === 'QR' ? { paymentReference: x.reference.trim() } : pay === 'Credit' ? { creditAccountId: x.khata?.id } : {};
export const extraReady = (pay: string, x: Extra, total: number) =>
  pay === 'QR' ? x.reference.trim().length >= 4 : pay === 'Credit' ? !!x.khata && x.khata.available >= total : true;

/** What the cashier fills in for those two: the transaction number, or whose khata it is. */
export function PayExtra({ outletId, pay, total, currency, value, onChange }:
  { outletId: number; pay: string; total: number; currency: string; value: Extra; onChange: (x: Extra) => void }) {
  const c = useColors();
  const { t } = useT();
  const [qr, setQr] = useState<{ url: string | null; name: string | null } | null>(null);
  const [list, setList] = useState<Khata[] | null>(null);
  const [find, setFind] = useState('');
  const [error, setError] = useState<string | null>(null);
  useEffect(() => {
    setError(null);
    const fail = (e: unknown) => setError(e instanceof Error ? e.message : String(e));
    if (pay === 'QR') api.payQr(outletId).then(setQr).catch(fail);
    if (pay === 'Credit') api.khata(outletId).then(b => setList(b.accounts.filter(a => a.active))).catch(fail);
  }, [outletId, pay]);
  if (!EXTRA_METHODS.includes(pay)) return null;
  const input = [s.input, { color: c.ink, borderColor: c.line, backgroundColor: c.card }];
  const words = find.trim().toLowerCase();
  const shown = (list ?? []).filter(a => !words || a.name.toLowerCase().includes(words) || a.phone.includes(words)).slice(0, 6);

  return (
    <View style={{ gap: 8, marginBottom: 8 }}>
      {error && <Text style={{ color: c.bad }}>{error}</Text>}
      {pay === 'QR' && qr && !qr.url && <Text style={{ color: c.mute }}>{t('No payment QR yet. A manager adds it on the outlet website, under Bills & cash.')}</Text>}
      {pay === 'QR' && qr?.url && <>
        <View style={s.qr}><Image source={{ uri: API_URL + qr.url, headers: restaurantHeader() }} style={{ width: 220, height: 220 }} resizeMode="contain" accessibilityLabel={t('Our payment QR')} /></View>
        <Text style={{ color: c.ink, textAlign: 'center' }}>{t('Ask the customer to scan and pay {amount}.', { amount: money(total, currency) })}{qr.name ? ` ${qr.name}` : ''}</Text>
        <Text style={{ color: c.mute }}>{t('Check that your bank or wallet app shows the money, then type its transaction number.')}</Text>
        <TextInput style={input} value={value.reference} onChangeText={reference => onChange({ ...value, reference })} placeholder={t('Transaction number')} placeholderTextColor={c.mute}
          autoCapitalize="characters" autoCorrect={false} maxLength={40} accessibilityLabel={t('Transaction number')} />
      </>}
      {pay === 'Credit' && list && (list.length === 0
        ? <Text style={{ color: c.mute }}>{t('Nobody has a khata yet. A manager opens one on the outlet website.')}</Text>
        : <>
          {list.length > 6 && <TextInput style={input} value={find} onChangeText={setFind} placeholder={t('Name or phone')} placeholderTextColor={c.mute} accessibilityLabel={t('Name or phone')} />}
          {shown.map(a => {
            const on = value.khata?.id === a.id, short = a.available < total;
            return (
              <View key={a.id} style={[s.row, { borderColor: on ? c.red : c.line, backgroundColor: c.card }]}>
                <View style={{ flex: 1 }}>
                  <Text style={{ color: c.ink, fontWeight: '700' }}>{a.name}</Text>
                  <Text style={{ color: short ? c.bad : c.mute }}>{t('Owes {owed}, {left} left of the limit', { owed: money(a.balance, currency), left: money(Math.max(0, a.available), currency) })}</Text>
                </View>
                <Btn small primary={on} label={on ? t('Chosen') : t('Choose')} disabled={short} onPress={() => onChange({ ...value, khata: a })} />
              </View>
            );
          })}
        </>)}
    </View>
  );
}

const s = StyleSheet.create({
  qr: { alignSelf: 'center', padding: 12, backgroundColor: '#fff', borderRadius: 16 },
  row: { flexDirection: 'row', alignItems: 'center', gap: 8, padding: 10, borderWidth: 1, borderRadius: radius.control },
  input: { minHeight: 48, borderWidth: 1, borderRadius: radius.control, paddingHorizontal: 12, fontSize: 16 },
});
