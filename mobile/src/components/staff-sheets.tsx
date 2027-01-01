import { useCallback, useEffect, useState } from 'react';
import { Alert, Pressable, StyleSheet, View } from 'react-native';
import { Switch } from '@/components/switch';
import { Text, TextInput } from '@/components/text';
import { Btn, Choice, Sheet } from '@/components/screen';
import { api, type ClockRecord, type Staff, type User } from '@/lib/api';
import { useT } from '@/lib/i18n';
import { radius, useColors } from '@/lib/theme';

const pad = (n: number) => String(n).padStart(2, '0');
/** "2026-12-05 09:30" in the phone's time, which is the outlet's. */
export const localText = (iso: string) => { const d = new Date(iso); return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())} ${pad(d.getHours())}:${pad(d.getMinutes())}`; };
export function parseLocal(text: string): string | null {
  const m = /^(\d{4})-(\d{2})-(\d{2})\s+(\d{1,2}):(\d{2})$/.exec(text.trim());
  if (!m) return null;
  const d = new Date(+m[1], +m[2] - 1, +m[3], +m[4], +m[5]);
  return isNaN(d.getTime()) ? null : d.toISOString();
}
const SOURCE: Record<ClockRecord['source'], string> = { manager: 'by manager', phone: 'own phone', fixed: 'fixed by manager' };

/** Name, pay and the sign-in a person clocks in with. */
export function StaffEditor({ outletId, person, accounts, linked, onClose, onSaved }: {
  outletId: number; person: Staff; accounts: User[]; linked: number[]; onClose: () => void; onSaved: () => void;
}) {
  const c = useColors();
  const { t } = useT();
  const [name, setName] = useState(person.name);
  const [rate, setRate] = useState(String(person.hourlyRate));
  const [salary, setSalary] = useState(person.monthlySalary ? String(person.monthlySalary) : '');
  const [fund, setFund] = useState(person.inContributions);
  const [userId, setUserId] = useState<number | null>(person.userId);
  const [joined, setJoined] = useState(person.joinedOn ?? '');
  const [left, setLeft] = useState(person.leftOn ?? '');
  const input = [s.input, { borderColor: c.line, color: c.ink, backgroundColor: c.card }];
  const save = async () => {
    const dates = [joined.trim(), left.trim()];
    if (dates.some(d => d && !/^\d{4}-\d{2}-\d{2}$/.test(d))) { Alert.alert(t('Check the dates'), t('Write them like 2026-12-05.')); return; }
    try {
      await api.updateStaff(outletId, person.id, { name: name.trim(), role: person.role, hourlyRate: Number(rate) || 0,
        monthlySalary: salary.trim() ? Number(salary) : null, inContributions: fund, userId });
      if (dates[0] !== (person.joinedOn ?? '') || dates[1] !== (person.leftOn ?? '')) await api.staffDates(outletId, person.id, dates[0] || null, dates[1] || null);
      onSaved();
    } catch (e) { Alert.alert(t('Not saved'), e instanceof Error ? e.message : String(e)); }
  };
  const free = accounts.filter(a => a.active && (a.id === person.userId || !linked.includes(a.id)));
  return (
    <Sheet title={person.name} onClose={onClose}>
        <TextInput style={input} value={name} onChangeText={setName} placeholder={t('Name')} placeholderTextColor={c.mute} accessibilityLabel={t('Name')} />
        <Text style={{ color: c.ink, fontWeight: '600' }}>{t('Pay ({currency})', { currency: person.currency })}</Text>
        <View style={s.row}>
          <TextInput style={[input, { flex: 1, minWidth: 0 }]} value={rate} onChangeText={setRate} keyboardType="decimal-pad" placeholder={t('Per hour')} placeholderTextColor={c.mute} accessibilityLabel={t('Hourly rate')} />
          <TextInput style={[input, { flex: 1, minWidth: 0 }]} value={salary} onChangeText={setSalary} keyboardType="decimal-pad" placeholder={t('Monthly salary')} placeholderTextColor={c.mute} accessibilityLabel={t('Monthly salary')} />
        </View>
        <Text style={{ color: c.mute }}>{t('With a monthly salary the person gets it every month, plus overtime; leave it empty to pay by the hour worked.')}</Text>
        <View style={s.row}>
          <Text style={{ color: c.ink, flex: 1 }}>{t('Pays into the fund (SSF or PF/ESI)')}</Text>
          <Switch value={fund} onValueChange={setFund} accessibilityLabel={t('Pays into the fund')} />
        </View>
        <Text style={{ color: c.ink, fontWeight: '600' }}>{t('First and last day at work')}</Text>
        <View style={s.row}>
          <TextInput style={[input, { flex: 1, minWidth: 0 }]} value={joined} onChangeText={setJoined} placeholder="2026-12-05" placeholderTextColor={c.mute} accessibilityLabel={t('First day')} />
          <TextInput style={[input, { flex: 1, minWidth: 0 }]} value={left} onChangeText={setLeft} placeholder={t('Still works here')} placeholderTextColor={c.mute} accessibilityLabel={t('Last day')} />
        </View>
        <Text style={{ color: c.mute }}>{t('Someone who leaves is paid up to their last day, then comes off the team, the rota and payroll. Ask the owner to switch off their sign-in too.')}</Text>
        <Text style={{ color: c.ink, fontWeight: '600' }}>{t('Clocks in on their phone as')}</Text>
        <View style={[s.row, { flexWrap: 'wrap' }]}>
          <Choice on={userId === null} label={t('Not linked')} onPress={() => setUserId(null)} />
          {free.map(a => <Choice key={a.id} on={userId === a.id} label={`${a.displayName} (${a.username})`} onPress={() => setUserId(a.id)} />)}
        </View>
        <View style={s.row}>
          <Btn label={t('Cancel')} onPress={onClose} />
          <View style={{ flex: 1 }}><Btn primary label={t('Save')} onPress={save} disabled={!name.trim()} /></View>
        </View>
      </Sheet>
  );
}

/** This month's clock records for one person. Managers fix a missed clock-out or add a missed shift, with a reason. */
export function ClockSheet({ outletId, person, onClose }: { outletId: number; person: Staff; onClose: () => void }) {
  const c = useColors();
  const { t } = useT();
  const [rows, setRows] = useState<ClockRecord[]>([]);
  const [edit, setEdit] = useState<{ id: number | null; inText: string; outText: string; note: string } | null>(null);
  const load = useCallback(() => { api.clocks(outletId, person.id).then(setRows).catch(e => Alert.alert(t('Clock records'), e.message)); }, [outletId, person.id]);
  useEffect(load, [load]);
  const input = [s.input, { borderColor: c.line, color: c.ink, backgroundColor: c.card }];
  const save = async () => {
    if (!edit) return;
    const clockIn = parseLocal(edit.inText);
    const clockOut = edit.outText.trim() ? parseLocal(edit.outText) : null;
    if (!clockIn || (edit.outText.trim() && !clockOut)) { Alert.alert(t('Check the times'), t('Write them like 2026-12-05 09:30.')); return; }
    try {
      if (edit.id === null) {
        if (!clockOut) { Alert.alert(t('Check the times'), t('A missed shift needs a clock-out time.')); return; }
        await api.addClock(outletId, person.id, { clockIn, clockOut, note: edit.note });
      } else await api.fixClock(outletId, edit.id, { clockIn, clockOut, note: edit.note });
      setEdit(null);
      load();
    } catch (e) { Alert.alert(t('Not saved'), e instanceof Error ? e.message : String(e)); }
  };
  const now = localText(new Date().toISOString());
  return (
    <Sheet title={t('{name}: clock records', { name: person.name })} onClose={onClose}>
        <Text style={{ color: c.mute }}>{t('This month, plus anyone still clocked in. Changes need a reason and go in the audit log.')}</Text>
        {rows.length === 0 && <Text style={{ color: c.mute }}>{t('No clock records this month.')}</Text>}
        {rows.map(r => (
          <Pressable key={r.id} onPress={() => setEdit({ id: r.id, inText: localText(r.clockIn), outText: r.clockOut ? localText(r.clockOut) : '', note: '' })}
            accessibilityRole="button" accessibilityHint={t('Fix this record')} style={[s.rec, { borderColor: r.clockOut ? c.line : c.bad }]}>
            <View style={{ flex: 1 }}>
              <Text style={{ color: c.ink, fontWeight: '600' }}>{localText(r.clockIn)} → {r.clockOut ? localText(r.clockOut).slice(11) : t('no clock-out')}</Text>
              <Text style={{ color: c.mute, fontSize: 13 }}>{t(SOURCE[r.source])}{r.located ? ` · ${t('at the outlet')}` : ''}{r.editNote ? ` · ${r.editNote}` : ''}</Text>
            </View>
            <Text style={{ color: r.clockOut ? c.ink : c.bad, fontWeight: '700' }}>{r.hours !== null ? `${r.hours} h` : t('Fix')}</Text>
          </Pressable>
        ))}
        {!edit && <Btn label={t('Add a missed shift')} onPress={() => setEdit({ id: null, inText: now.slice(0, 11) + '09:00', outText: now.slice(0, 11) + '17:00', note: '' })} />}
        {edit && (
          <View style={{ gap: 8, marginTop: 8 }}>
            <Text style={{ color: c.ink, fontSize: 18, fontWeight: '700' }}>{edit.id === null ? t('Add a missed shift') : t('Fix this record')}</Text>
            <TextInput style={input} value={edit.inText} onChangeText={v => setEdit({ ...edit, inText: v })} placeholder={t('In: 2026-12-05 09:30')} placeholderTextColor={c.mute} accessibilityLabel={t('Clock-in time')} />
            <TextInput style={input} value={edit.outText} onChangeText={v => setEdit({ ...edit, outText: v })} placeholder={t('Out: 2026-12-05 17:30')} placeholderTextColor={c.mute} accessibilityLabel={t('Clock-out time')} />
            <TextInput style={input} value={edit.note} onChangeText={v => setEdit({ ...edit, note: v })} placeholder={t('Reason, e.g. forgot to clock out')} placeholderTextColor={c.mute} accessibilityLabel={t('Reason')} />
            <View style={s.row}>
              <Btn label={t('Cancel')} onPress={() => setEdit(null)} />
              {edit.id !== null && <Btn label={t('Delete')} onPress={() => Alert.alert(t('Delete this record?'), t('It stops counting towards pay.'), [
                { text: t('Keep'), style: 'cancel' },
                { text: t('Delete'), style: 'destructive', onPress: () => api.removeClock(outletId, edit.id!).then(() => { setEdit(null); load(); }).catch(e => Alert.alert(t('Not deleted'), e.message)) },
              ])} />}
              <View style={{ flex: 1 }}><Btn primary label={t('Save')} onPress={save} disabled={edit.note.trim().length < 3} /></View>
            </View>
          </View>
        )}
      </Sheet>
  );
}

const s = StyleSheet.create({
  row: { flexDirection: 'row', alignItems: 'center', gap: 8 },
  input: { minHeight: 48, borderWidth: 1, borderRadius: radius.control, paddingHorizontal: 12, fontSize: 16 },
  rec: { flexDirection: 'row', alignItems: 'center', borderWidth: 1, borderRadius: radius.control, padding: 12, gap: 8 },
});
