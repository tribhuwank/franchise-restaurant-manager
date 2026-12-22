import { useEffect, useState } from 'react';
import { StyleSheet, View } from 'react-native';
import { Text, TextInput } from '@/components/text';
import { Btn, Choice, Sheet } from '@/components/screen';
import { api, money, type Customer, type Outlet, type Wallet } from '@/lib/api';
import { useT } from '@/lib/i18n';
import { fonts, radius, useColors } from '@/lib/theme';

const AMOUNTS = [500, 1000, 2000, 5000];

/** A member's Nepali Grains wallet at the till: balance, top-up (take the money first) and what happened to it. */
export function WalletSheet({ outlet, member, onClose }: { outlet: Outlet; member: Customer; onClose: (w: Wallet | null) => void }) {
  const c = useColors();
  const { t } = useT();
  const [wallet, setWallet] = useState<Wallet | null>(null);
  const [amount, setAmount] = useState('1000');
  const [method, setMethod] = useState('Cash');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [note, setNote] = useState<string | null>(null);

  useEffect(() => { api.wallet(outlet.id, member.id).then(setWallet).catch(e => setError(e.message)); }, [outlet.id, member.id]);

  async function topUp() {
    setBusy(true);
    setError(null);
    try {
      const w = await api.topUpWallet(outlet.id, member.id, Number(amount), method);
      setWallet(w);
      setNote(t('{amount} added.', { amount: money(Number(amount), w.currency) }) + (w.texted ? ` ${t('The member got a text.')}` : ''));
    } catch (e) { setError(e instanceof Error ? e.message : String(e)); } finally { setBusy(false); }
  }

  const kind = (k: string) => ({ TopUp: t('Top-up'), Spent: t('Spent'), Refund: t('Refund'), Cashback: t('Cashback') } as Record<string, string>)[k] ?? k;
  return (
    <Sheet title={t('Nepali Grains wallet')} onClose={() => onClose(wallet)}>
        <View style={[s.card, { backgroundColor: c.red }]}>
          <Text style={{ color: '#ffffffcc' }}>{member.name ?? member.phone}</Text>
          <Text style={{ color: '#fff', fontSize: 30, fontFamily: fonts.bold, marginTop: 4 }}>{wallet ? money(wallet.balance, wallet.currency) : '…'}</Text>
          {wallet && <Text style={{ color: '#ffffffcc' }}>{t('Holds up to {amount}', { amount: money(wallet.maxBalance, wallet.currency) })}</Text>}
        </View>
        <Text style={{ color: c.mute }}>{t('Take the money first, then add it. Wallet money can only be spent at our restaurants: it is never paid out in cash or sent to anyone else.')}</Text>
        <Text style={[s.label, { color: c.ink }]}>{t('Top up')}</Text>
        <View style={s.row}>
          {AMOUNTS.map(a => (
            <Choice key={a} on={amount === String(a)} label={money(a, outlet.currency)} onPress={() => setAmount(String(a))} />
          ))}
        </View>
        <TextInput value={amount} onChangeText={setAmount} keyboardType="numeric" style={[s.input, { color: c.ink, borderColor: c.line, backgroundColor: c.card }]} accessibilityLabel={t('Top-up amount')} />
        <Text style={[s.label, { color: c.ink }]}>{t('Paid by')}</Text>
        <View style={s.row}>
          {outlet.paymentMethods.map(m => (
            <Choice key={m} on={method === m} label={t(m)} onPress={() => setMethod(m)} />
          ))}
        </View>
        {note && <Text style={{ color: c.ok }}>{note}</Text>}
        {error && <Text style={{ color: c.bad }}>{error}</Text>}
        <Btn primary label={busy ? t('Saving…') : t('Add {amount}', { amount: money(Number(amount) || 0, outlet.currency) })} onPress={topUp} disabled={busy || !(Number(amount) > 0)} />
        {wallet && wallet.entries.length > 0 && <Text style={[s.label, { color: c.ink }]}>{t('History')}</Text>}
        {wallet?.entries.map((e, i) => (
          <View key={i} style={[s.entry, { borderColor: c.line }]}>
            <View style={{ flex: 1 }}>
              <Text style={{ color: c.ink, fontFamily: fonts.semi }}>{kind(e.kind)}{e.method ? ` · ${t(e.method)}` : ''}{e.orderNumber ? ` · #${e.orderNumber}` : ''}</Text>
              <Text style={{ color: c.mute, fontSize: 12 }}>{new Date(e.at).toLocaleString()}{e.outlet ? ` · ${e.outlet}` : ''}</Text>
            </View>
            <Text style={{ color: e.amount < 0 ? c.ink : c.ok, fontFamily: fonts.semi }}>{e.amount > 0 ? '+' : '−'}{money(Math.abs(e.amount), wallet.currency)}</Text>
          </View>
        ))}
      </Sheet>
  );
}

const s = StyleSheet.create({
  label: { fontFamily: fonts.semi, marginTop: 4 },
  row: { flexDirection: 'row', flexWrap: 'wrap', gap: 8 },
  input: { minHeight: 48, borderWidth: 1, borderRadius: radius.control, paddingHorizontal: 12, fontSize: 16 },
  card: { borderRadius: radius.card, borderWidth: 1, padding: 16 },
  entry: { flexDirection: 'row', alignItems: 'center', gap: 8, borderBottomWidth: 1, paddingVertical: 8 },
});
