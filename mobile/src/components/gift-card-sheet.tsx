import { useState } from 'react';
import { Modal, Pressable, ScrollView, StyleSheet, Text, TextInput, View } from 'react-native';
import { Btn } from '@/components/screen';
import { api, money, type GiftCard, type Outlet } from '@/lib/api';
import { useT } from '@/lib/i18n';
import { printText } from '@/lib/print';
import { fonts, useColors } from '@/lib/theme';

const AMOUNTS = [500, 1000, 2000, 5000];

/** Sell a Nepali Grains gift card at the till: take the money first, then issue the card and print or text its code. */
export function GiftCardSheet({ outlet, onClose }: { outlet: Outlet; onClose: () => void }) {
  const c = useColors();
  const { t } = useT();
  const [amount, setAmount] = useState('1000');
  const [method, setMethod] = useState('Cash');
  const [buyer, setBuyer] = useState('');
  const [recipient, setRecipient] = useState('');
  const [phone, setPhone] = useState('');
  const [message, setMessage] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [card, setCard] = useState<GiftCard | null>(null);
  const input = [s.input, { color: c.ink, borderColor: c.line, backgroundColor: c.card }];

  async function sell() {
    setBusy(true);
    setError(null);
    try {
      setCard(await api.sellGiftCard(outlet.id, { amount: Number(amount), paymentMethod: method, buyerName: buyer.trim() || undefined,
        recipientName: recipient.trim() || undefined, recipientPhone: phone.trim() || undefined, message: message.trim() || undefined }));
    } catch (e) { setError(e instanceof Error ? e.message : String(e)); } finally { setBusy(false); }
  }

  return (
    <Modal animationType="slide" presentationStyle="pageSheet" onRequestClose={onClose}>
      <ScrollView style={{ backgroundColor: c.bg }} contentContainerStyle={s.wrap} keyboardShouldPersistTaps="handled">
        <Text style={[s.h, { color: c.ink }]}>{t('Sell a gift card')}</Text>
        {card ? (
          <>
            <View style={[s.card, { borderColor: c.line, backgroundColor: c.tint }]}>
              <Text style={{ color: c.mute }}>{t('Gift card')} · {money(card.value, card.currency)}</Text>
              <Text style={{ color: c.ink, fontSize: 24, fontFamily: fonts.bold, letterSpacing: 1, marginTop: 4 }} selectable>{card.code}</Text>
              {card.recipientName && <Text style={{ color: c.ink }}>{card.recipientName}</Text>}
            </View>
            <Text style={{ color: c.ok }}>{card.texted ? t('The code was texted to the recipient.') : t('Give the customer the printed slip with the code.')}</Text>
            <Btn primary label={t('Print slip')} onPress={() => printText(card.slip).catch(e => setError(e.message))} />
            <Btn label={t('Done')} onPress={onClose} />
          </>
        ) : (
          <>
            <Text style={{ color: c.mute }}>{t('Take the money first, then issue the card. It can be spent at any outlet in this country and is not exchangeable for cash.')}</Text>
            <Text style={[s.label, { color: c.ink }]}>{t('Amount')}</Text>
            <View style={s.row}>
              {AMOUNTS.map(a => (
                <Pressable key={a} onPress={() => setAmount(String(a))} style={[s.chip, { backgroundColor: amount === String(a) ? c.red : c.soft }]}>
                  <Text style={{ color: amount === String(a) ? '#fff' : c.ink, fontFamily: fonts.semi }}>{money(a, outlet.currency)}</Text>
                </Pressable>
              ))}
            </View>
            <TextInput value={amount} onChangeText={setAmount} keyboardType="numeric" style={input} accessibilityLabel={t('Gift card amount')} />
            <Text style={[s.label, { color: c.ink }]}>{t('Paid by')}</Text>
            <View style={s.row}>
              {outlet.paymentMethods.map(m => (
                <Pressable key={m} onPress={() => setMethod(m)} style={[s.chip, { backgroundColor: method === m ? c.red : c.soft }]}>
                  <Text style={{ color: method === m ? '#fff' : c.ink, fontFamily: fonts.semi }}>{t(m)}</Text>
                </Pressable>
              ))}
            </View>
            <TextInput value={buyer} onChangeText={setBuyer} placeholder={t('From (optional)')} placeholderTextColor={c.mute} style={input} />
            <TextInput value={recipient} onChangeText={setRecipient} placeholder={t('For (optional)')} placeholderTextColor={c.mute} style={input} />
            <TextInput value={phone} onChangeText={setPhone} placeholder={t('Their mobile, to text the code (optional)')} placeholderTextColor={c.mute} keyboardType="phone-pad" style={input} />
            <TextInput value={message} onChangeText={setMessage} placeholder={t('Message (optional)')} placeholderTextColor={c.mute} style={input} maxLength={200} />
            {error && <Text style={{ color: c.bad }}>{error}</Text>}
            <Btn primary label={busy ? t('Saving…') : t('Issue card for {amount}', { amount: money(Number(amount) || 0, outlet.currency) })} onPress={sell} disabled={busy || !(Number(amount) > 0)} />
            <Btn label={t('Close')} onPress={onClose} />
          </>
        )}
      </ScrollView>
    </Modal>
  );
}

const s = StyleSheet.create({
  wrap: { padding: 20, gap: 12 },
  h: { fontSize: 24, fontFamily: fonts.bold },
  label: { fontFamily: fonts.semi, marginTop: 4 },
  row: { flexDirection: 'row', flexWrap: 'wrap', gap: 8 },
  chip: { paddingHorizontal: 14, paddingVertical: 10, borderRadius: 999 },
  input: { minHeight: 48, borderWidth: 1, borderRadius: 12, paddingHorizontal: 12, fontSize: 16 },
  card: { borderWidth: 1, borderRadius: 16, padding: 16 },
});
