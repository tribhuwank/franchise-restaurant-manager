import { useCallback, useState } from 'react';
import { Alert, Modal, Pressable, ScrollView, StyleSheet, Text, TextInput, View } from 'react-native';
import { useFocusEffect } from 'expo-router';
import { Btn } from '@/components/screen';
import { api, money, type EquipmentItem, type EquipmentJob, type OutletEquipment } from '@/lib/api';
import { useT } from '@/lib/i18n';
import { useOutlet } from '@/lib/outlet';
import { useSession } from '@/lib/session';
import { useColors } from '@/lib/theme';

const err = (e: unknown) => (e instanceof Error ? e.message : String(e));
type Sheet = { kind: 'report' } | { kind: 'fix'; job: EquipmentJob } | { kind: 'service'; item: EquipmentItem };

/** Equipment on the Rota tab: anyone reports a breakdown; the manager marks repairs and services done. */
export function EquipmentCard() {
  const c = useColors();
  const { t } = useT();
  const { user } = useSession();
  const { outlet } = useOutlet();
  const [v, setV] = useState<OutletEquipment | null>(null);
  const [sheet, setSheet] = useState<Sheet | null>(null);
  const manager = user?.role === 'Manager';
  const load = useCallback(() => { if (outlet) api.equipment(outlet.id).then(setV).catch(() => setV(null)); }, [outlet]);
  useFocusEffect(load);
  if (!outlet || !v || user?.role === 'Rider') return null;
  const due = v.items.filter(i => i.daysToService !== null && i.daysToService <= 7 && i.status !== 'Broken');

  return (
    <View style={[s.card, { backgroundColor: c.card, borderColor: c.line }]}>
      <View style={s.between}>
        <Text style={[s.h, { color: c.ink, flex: 1 }]}>{t('Equipment')}{v.broken ? ` · ${t('{n} broken', { n: v.broken })}` : ' ✓'}</Text>
        <Btn small primary label={t('Report a problem')} onPress={() => setSheet({ kind: 'report' })} disabled={v.items.length === 0} />
      </View>
      {v.items.length === 0 && <Text style={{ color: c.mute }}>{t('No equipment listed yet. Head office or the manager can add it on the website.')}</Text>}
      {v.open.map(j => (
        <View key={j.id} style={[s.job, { borderColor: j.urgent ? c.bad : c.line }]}>
          <Text style={{ color: c.ink, fontWeight: '700' }}>{j.urgent ? '🚨 ' : '🔧 '}{j.equipment}</Text>
          <Text style={{ color: c.ink }}>{j.description}</Text>
          <View style={s.between}>
            <Text style={{ color: c.mute, fontSize: 13, flex: 1 }}>{t('Reported by {name}, {h} hours ago', { name: j.reportedBy ?? '?', h: j.hoursDown })}</Text>
            {manager && <Btn small label={t('Fixed')} onPress={() => setSheet({ kind: 'fix', job: j })} />}
          </View>
        </View>
      ))}
      {due.map(i => (
        <View key={i.id} style={s.between}>
          <Text style={{ color: i.daysToService! < 0 ? c.bad : c.ink, flex: 1 }}>
            🗓 {i.name}: {i.daysToService! < 0 ? t('service {n} days overdue', { n: -i.daysToService! }) : t('service due in {n} days', { n: i.daysToService! })}
          </Text>
          {manager && <Btn small label={t('Serviced')} onPress={() => setSheet({ kind: 'service', item: i })} />}
        </View>
      ))}
      {manager && v.spendThisMonth > 0 && <Text style={{ color: c.mute }}>{t('Repairs this month: {amount}', { amount: money(v.spendThisMonth, v.currency) })}</Text>}
      {sheet && <EquipmentSheet sheet={sheet} data={v} outletId={outlet.id} onClose={() => { setSheet(null); load(); }} />}
    </View>
  );
}

function EquipmentSheet({ sheet, data, outletId, onClose }: { sheet: Sheet; data: OutletEquipment; outletId: number; onClose: () => void }) {
  const c = useColors();
  const { t } = useT();
  const [item, setItem] = useState<number | null>(null);
  const [text, setText] = useState('');
  const [urgent, setUrgent] = useState(false);
  const [vendor, setVendor] = useState('');
  const [cost, setCost] = useState('');
  const [paid, setPaid] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const working = data.items.filter(i => i.status !== 'Retired' && !i.openJobId);
  const n = Number(cost) || 0;
  const title = sheet.kind === 'report' ? t('Report a problem') : sheet.kind === 'fix' ? `${t('Fixed')}: ${sheet.job.equipment}` : `${t('Serviced')}: ${sheet.item.name}`;
  const ok = sheet.kind === 'report' ? item !== null && text.trim().length > 0 : n === 0 || paid !== null;

  async function save() {
    setBusy(true);
    try {
      const body = { note: text.trim() || null, vendor: vendor.trim() || null, cost: n || null, paidWith: n ? paid : null };
      if (sheet.kind === 'report') await api.reportProblem(outletId, item!, text.trim(), urgent);
      else if (sheet.kind === 'fix') await api.fixJob(outletId, sheet.job.id, body);
      else await api.logService(outletId, sheet.item.id, body);
      onClose();
    } catch (e) { Alert.alert(t('Not saved'), err(e)); setBusy(false); }
  }
  const input = [s.input, { color: c.ink, borderColor: c.line, backgroundColor: c.bg }];

  return (
    <Modal animationType="slide" presentationStyle="pageSheet" onRequestClose={onClose}>
      <ScrollView style={{ backgroundColor: c.bg }} contentContainerStyle={{ padding: 20, gap: 12, paddingBottom: 80 }} keyboardShouldPersistTaps="handled">
        <View style={s.between}>
          <Text style={{ color: c.ink, fontSize: 22, fontWeight: '800', flex: 1 }}>{title}</Text>
          <Text onPress={onClose} accessibilityRole="button" style={{ color: c.red, fontSize: 16, fontWeight: '600' }}>{t('Close')}</Text>
        </View>
        {sheet.kind === 'report' ? <>
          <Text style={{ color: c.mute }}>{t('What is broken?')}</Text>
          <View style={s.wrap}>
            {working.map(i => (
              <Pressable key={i.id} onPress={() => setItem(i.id)} accessibilityRole="radio" accessibilityState={{ selected: item === i.id }}
                style={[s.chip, { borderColor: item === i.id ? c.red : c.line, backgroundColor: item === i.id ? c.red : c.card }]}>
                <Text style={{ color: item === i.id ? '#fff' : c.ink, fontWeight: '600' }}>{i.name}</Text>
              </Pressable>
            ))}
          </View>
          <TextInput value={text} onChangeText={setText} multiline placeholder={t('What is wrong?')} placeholderTextColor={c.mute} accessibilityLabel={t('What is wrong?')}
            style={[...input, { minHeight: 90, textAlignVertical: 'top', paddingTop: 10 }]} />
          <Pressable onPress={() => setUrgent(u => !u)} accessibilityRole="checkbox" accessibilityState={{ checked: urgent }} style={s.row}>
            <Text style={{ fontSize: 22 }}>{urgent ? '☑' : '☐'}</Text>
            <Text style={{ color: c.ink, flex: 1 }}>{t('Urgent: it stops us cooking or is unsafe')}</Text>
          </Pressable>
          {item !== null && data.items.find(i => i.id === item)?.inWarranty && <Text style={{ color: c.ok }}>{t('Still in warranty: the maker should repair it free.')}</Text>}
          {item !== null && data.items.find(i => i.id === item)?.serviceContact && <Text style={{ color: c.mute }}>{t('Service contact')}: {data.items.find(i => i.id === item)?.serviceContact}</Text>}
        </> : <>
          {sheet.kind === 'fix' && <Text style={{ color: c.ink }}>{sheet.job.description}</Text>}
          <TextInput value={text} onChangeText={setText} placeholder={t('What was done?')} placeholderTextColor={c.mute} accessibilityLabel={t('What was done?')} style={input} />
          <TextInput value={vendor} onChangeText={setVendor} placeholder={t('Who did it (optional)')} placeholderTextColor={c.mute} accessibilityLabel={t('Who did it (optional)')} style={input} />
          <TextInput value={cost} onChangeText={x => setCost(x.replace(/[^0-9.]/g, ''))} keyboardType="decimal-pad" placeholder={t('Cost (0 if free)')} placeholderTextColor={c.mute}
            accessibilityLabel={t('Cost (0 if free)')} style={input} />
          {n > 0 && <View style={s.wrap}>
            {[['Cash', t('Paid cash')], ['Bank', t('Paid by bank')], ['Owed', t('Not paid yet')]].map(([k, label]) => (
              <Pressable key={k} onPress={() => setPaid(k)} accessibilityRole="radio" accessibilityState={{ selected: paid === k }}
                style={[s.chip, { borderColor: paid === k ? c.red : c.line, backgroundColor: paid === k ? c.red : c.card }]}>
                <Text style={{ color: paid === k ? '#fff' : c.ink, fontWeight: '600' }}>{label}</Text>
              </Pressable>
            ))}
          </View>}
        </>}
        <Btn primary label={busy ? '…' : t('Save')} onPress={save} disabled={busy || !ok} />
      </ScrollView>
    </Modal>
  );
}

const s = StyleSheet.create({
  card: { padding: 14, borderRadius: 14, borderWidth: 1, gap: 8, marginBottom: 12 },
  h: { fontSize: 18, fontWeight: '800' },
  row: { flexDirection: 'row', gap: 8, alignItems: 'center', minHeight: 44 },
  between: { flexDirection: 'row', justifyContent: 'space-between', alignItems: 'center', gap: 8, minHeight: 40 },
  wrap: { flexDirection: 'row', flexWrap: 'wrap', gap: 8 },
  chip: { borderWidth: 1, borderRadius: 99, paddingHorizontal: 14, minHeight: 40, justifyContent: 'center' },
  job: { borderWidth: 1, borderRadius: 10, padding: 10, gap: 4 },
  input: { borderWidth: 1, borderRadius: 10, paddingHorizontal: 12, minHeight: 44, fontSize: 16 },
});
