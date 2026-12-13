import { useCallback, useState } from 'react';
import { Alert, Modal, Pressable, ScrollView, StyleSheet, Text, TextInput, View } from 'react-native';
import { useFocusEffect } from 'expo-router';
import { Btn } from '@/components/screen';
import { api, money, type Complaint, type OutletComplaints } from '@/lib/api';
import { useT } from '@/lib/i18n';
import { useOutlet } from '@/lib/outlet';
import { useSession } from '@/lib/session';
import { useColors } from '@/lib/theme';

const err = (e: unknown) => (e instanceof Error ? e.message : String(e));
const REMEDY: Record<string, string> = { None: 'Nothing', Apology: 'Apology', Replacement: 'Replacement', Refund: 'Refund', WalletCredit: 'Wallet credit', GiftCard: 'Gift card' };

/** Complaints on the Rota tab for the manager and cashiers: log one from the counter or a call, reply, and (manager) put it right. */
export function ComplaintsCard() {
  const c = useColors();
  const { t } = useT();
  const { user } = useSession();
  const { outlet } = useOutlet();
  const [v, setV] = useState<OutletComplaints | null>(null);
  const [sheet, setSheet] = useState<Complaint | 'new' | null>(null);
  const load = useCallback(() => { if (outlet) api.complaints(outlet.id).then(setV).catch(() => setV(null)); }, [outlet]);
  useFocusEffect(load);
  if (!outlet || !v || !(user?.role === 'Manager' || user?.role === 'Cashier')) return null;

  return (
    <View style={[s.card, { backgroundColor: c.card, borderColor: c.line }]}>
      <View style={s.between}>
        <Text style={[s.h, { color: c.ink, flex: 1 }]}>{t('Complaints')}{v.open.length ? ` · ${t('{n} open', { n: v.open.length })}` : ' ✓'}</Text>
        <Btn small label={t('Log a complaint')} onPress={() => setSheet('new')} />
      </View>
      {v.open.length === 0 && <Text style={{ color: c.mute }}>{t('No open complaints.')}</Text>}
      {v.open.map(x => (
        <Pressable key={x.id} onPress={() => setSheet(x)} accessibilityRole="button" style={[s.job, { borderColor: x.overdue ? c.bad : c.line }]}>
          <Text style={{ color: c.ink, fontWeight: '700' }}>{x.urgent ? '⚠️ ' : ''}{t(x.category)} · {x.name}{x.orderNumber ? ` · #${x.orderNumber}` : ''}</Text>
          <Text style={{ color: c.ink }} numberOfLines={2}>{x.details}</Text>
          <Text style={{ color: x.overdue ? c.bad : c.mute, fontSize: 13 }}>
            {x.overdue ? t('Past target time') : t('Put it right by {time}', { time: new Date(x.dueAt).toLocaleTimeString([], { hour: 'numeric', minute: '2-digit' }) })}
            {x.assignedTo ? ` · ${x.assignedTo}` : ''}
          </Text>
        </Pressable>
      ))}
      {sheet && <ComplaintSheet sheet={sheet} data={v} outletId={outlet.id} manager={user?.role === 'Manager'} onClose={() => { setSheet(null); load(); }} />}
    </View>
  );
}

function ComplaintSheet({ sheet, data, outletId, manager, onClose }: { sheet: Complaint | 'new'; data: OutletComplaints; outletId: number; manager: boolean; onClose: () => void }) {
  const c = useColors();
  const { t } = useT();
  const [f, setF] = useState({ name: '', phone: '', bill: '', category: '', details: '', channel: 'Till' });
  const [text, setText] = useState('');
  const [fixText, setFixText] = useState('');
  const [remedy, setRemedy] = useState('Apology');
  const [amount, setAmount] = useState('');
  const [busy, setBusy] = useState(false);
  const input = [s.input, { color: c.ink, borderColor: c.line, backgroundColor: c.bg }];
  const isNew = sheet === 'new';
  const needsAmount = ['Refund', 'WalletCredit', 'GiftCard'].includes(remedy);

  async function run(fn: () => Promise<unknown>) {
    setBusy(true);
    try { await fn(); onClose(); } catch (e) { Alert.alert(t('Not saved'), err(e)); setBusy(false); }
  }
  const chip = (on: boolean, label: string, onPress: () => void) => (
    <Pressable key={label} onPress={onPress} accessibilityRole="radio" accessibilityState={{ selected: on }}
      style={[s.chip, { borderColor: on ? c.red : c.line, backgroundColor: on ? c.red : c.card }]}>
      <Text style={{ color: on ? '#fff' : c.ink, fontWeight: '600' }}>{label}</Text>
    </Pressable>
  );

  return (
    <Modal animationType="slide" presentationStyle="pageSheet" onRequestClose={onClose}>
      <ScrollView style={{ backgroundColor: c.bg }} contentContainerStyle={{ padding: 20, gap: 12, paddingBottom: 80 }} keyboardShouldPersistTaps="handled">
        <View style={s.between}>
          <Text style={{ color: c.ink, fontSize: 22, fontWeight: '800', flex: 1 }}>{isNew ? t('Log a complaint') : t(sheet.category)}</Text>
          <Text onPress={onClose} accessibilityRole="button" style={{ color: c.red, fontSize: 16, fontWeight: '600' }}>{t('Close')}</Text>
        </View>
        {isNew ? <>
          <View style={s.wrap}>{[['Till', t('At the counter')], ['Phone', t('On the phone')]].map(([k, l]) => chip(f.channel === k, l, () => setF({ ...f, channel: k })))}</View>
          <Text style={{ color: c.mute }}>{t('What is it about?')}</Text>
          <View style={s.wrap}>{data.categories.map(k => chip(f.category === k, t(k), () => setF({ ...f, category: k })))}</View>
          <TextInput value={f.details} onChangeText={x => setF({ ...f, details: x })} multiline placeholder={t('What happened?')} placeholderTextColor={c.mute}
            accessibilityLabel={t('What happened?')} style={[...input, { minHeight: 90, textAlignVertical: 'top', paddingTop: 10 }]} />
          <TextInput value={f.name} onChangeText={x => setF({ ...f, name: x })} placeholder={t('Customer name')} placeholderTextColor={c.mute} accessibilityLabel={t('Customer name')} style={input} />
          <TextInput value={f.phone} onChangeText={x => setF({ ...f, phone: x })} keyboardType="phone-pad" placeholder={t('Mobile number (optional)')} placeholderTextColor={c.mute}
            accessibilityLabel={t('Mobile number (optional)')} style={input} />
          <TextInput value={f.bill} onChangeText={x => setF({ ...f, bill: x.replace(/\D/g, '') })} keyboardType="number-pad" placeholder={t('Bill number (optional)')} placeholderTextColor={c.mute}
            accessibilityLabel={t('Bill number (optional)')} style={input} />
          <Btn primary label={busy ? '…' : t('Save')} disabled={busy || !f.category || !f.details.trim()}
            onPress={() => run(() => api.logComplaint(outletId, { name: f.name.trim(), phone: f.phone.trim() || null, category: f.category, details: f.details.trim(),
              orderNumber: f.bill ? Number(f.bill) : null, channel: f.channel }))} />
        </> : <>
          <Text style={{ color: c.mute }}>{sheet.name}{sheet.phone ? ` · ${sheet.phone}` : ''} · {sheet.channel}{sheet.orderNumber ? ` · #${sheet.orderNumber}` : ''}</Text>
          <Text style={{ color: c.ink }}>{sheet.details}</Text>
          {sheet.notes.map(n => (
            <View key={n.id} style={[s.note, { borderColor: n.public ? c.line : '#f59e0b' }]}>
              <Text style={{ color: c.mute, fontSize: 12 }}>{n.author ?? ''}{n.public ? '' : ` · ${t('staff only')}`}</Text>
              <Text style={{ color: c.ink }}>{n.text}</Text>
            </View>
          ))}
          {sheet.phone && <>
            <TextInput value={text} onChangeText={setText} multiline placeholder={t('Reply to the customer (sent by SMS)')} placeholderTextColor={c.mute}
              accessibilityLabel={t('Reply to the customer (sent by SMS)')} style={[...input, { minHeight: 70, textAlignVertical: 'top', paddingTop: 10 }]} />
            <Btn label={t('Send reply')} disabled={busy || !text.trim()} onPress={() => run(() => api.replyComplaint(outletId, sheet.id, text.trim()))} />
          </>}
          {manager && <>
            <Text style={[s.h, { color: c.ink, marginTop: 8 }]}>{t('Put it right')}</Text>
            <View style={s.wrap}>{data.remedies.filter(k => k !== 'WalletCredit' || sheet.phone).map(k => chip(remedy === k, t(REMEDY[k]), () => setRemedy(k)))}</View>
            {needsAmount && <TextInput value={amount} onChangeText={x => setAmount(x.replace(/[^0-9.]/g, ''))} keyboardType="decimal-pad" placeholder={t('Amount')}
              placeholderTextColor={c.mute} accessibilityLabel={t('Amount')} style={input} />}
            {remedy !== 'Refund' && needsAmount && <Text style={{ color: c.mute }}>{t('Up to {amount} without head office.', { amount: money(data.maxGoodwill, data.currency) })}</Text>}
            <TextInput value={fixText} onChangeText={setFixText} multiline placeholder={t('What did you do? The customer sees this.')} placeholderTextColor={c.mute}
              accessibilityLabel={t('What did you do? The customer sees this.')} style={[...input, { minHeight: 70, textAlignVertical: 'top', paddingTop: 10 }]} />
            <Btn primary label={busy ? '…' : t('Mark resolved')} disabled={busy || !fixText.trim() || (needsAmount && !(Number(amount) > 0))}
              onPress={() => run(() => api.resolveComplaint(outletId, sheet.id, { resolution: fixText.trim(), remedy, amount: needsAmount ? Number(amount) : null }))} />
          </>}
        </>}
      </ScrollView>
    </Modal>
  );
}

const s = StyleSheet.create({
  card: { padding: 14, borderRadius: 14, borderWidth: 1, gap: 8, marginBottom: 12 },
  h: { fontSize: 18, fontWeight: '800' },
  between: { flexDirection: 'row', justifyContent: 'space-between', alignItems: 'center', gap: 8, minHeight: 40 },
  wrap: { flexDirection: 'row', flexWrap: 'wrap', gap: 8 },
  chip: { borderWidth: 1, borderRadius: 99, paddingHorizontal: 14, minHeight: 40, justifyContent: 'center' },
  job: { borderWidth: 1, borderRadius: 10, padding: 10, gap: 4 },
  note: { borderLeftWidth: 3, paddingLeft: 10, gap: 2 },
  input: { borderWidth: 1, borderRadius: 10, paddingHorizontal: 12, minHeight: 44, fontSize: 16 },
});
