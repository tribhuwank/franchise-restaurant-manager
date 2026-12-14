import { useCallback, useEffect, useState } from 'react';
import { Alert, Modal, Pressable, RefreshControl, ScrollView, StyleSheet, Text, TextInput, View } from 'react-native';
import { Btn, Screen } from '@/components/screen';
import { ClockCard } from '@/components/clock-card';
import { OpsCard } from '@/components/ops-card';
import { TrainingCard } from '@/components/training-card';
import { EquipmentCard } from '@/components/equipment-card';
import { ComplaintsCard } from '@/components/complaints-card';
import { SwapCard } from '@/components/swap-card';
import { TempCard } from '@/components/temp-card';
import { api, money, type Rota, type RotaShift } from '@/lib/api';
import { dateLocale, useT } from '@/lib/i18n';
import { useOutlet } from '@/lib/outlet';
import { useSession } from '@/lib/session';
import { useColors } from '@/lib/theme';

const addDays = (iso: string, n: number) => {
  const d = new Date(iso + 'T00:00:00');
  d.setDate(d.getDate() + n);
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
};
const dayName = (iso: string, lang = 'en') => new Date(iso + 'T00:00:00').toLocaleDateString(dateLocale(lang), { weekday: 'short', day: 'numeric', month: 'short' });
const hm = (t: string) => t.slice(0, 5);
const BADGE: Record<string, string> = { OnTime: 'On time', Late: 'Late', NoShow: 'No-show', NotIn: 'Not in yet', OnShift: 'On shift', Upcoming: '' };
// BADGE texts go through t() when shown; strings.ts lists them as dynamic keys.

/** The week's rota. Everyone sees the published shifts; managers plan, copy and publish, and see cost and warnings. */
export default function RotaScreen() {
  const c = useColors();
  const { outlet } = useOutlet();
  const { can } = useSession();
  const manager = can('Manager');
  const { t, lang } = useT();
  const day = (iso: string) => dayName(iso, lang);
  const [week, setWeek] = useState<string | undefined>(undefined);
  const [r, setR] = useState<Rota | null>(null);
  const [loading, setLoading] = useState(false);
  const [adding, setAdding] = useState<string | null>(null);
  const load = useCallback(() => {
    if (!outlet) return;
    setLoading(true);
    api.rota(outlet.id, week).then(setR).catch(e => Alert.alert(t('Rota'), e.message)).finally(() => setLoading(false));
  }, [outlet, week]);
  useEffect(load, [load]);

  const act = async (f: () => Promise<string | void>) => {
    try { const msg = await f(); if (msg) Alert.alert(t('Rota'), msg); load(); } catch (e) { Alert.alert(t('Rota'), e instanceof Error ? e.message : String(e)); }
  };
  const remove = (s: RotaShift) => Alert.alert(t('Remove shift'), `${s.staffName}, ${day(s.date)} ${hm(s.start)}–${hm(s.end)}?`, [
    { text: t('Keep'), style: 'cancel' },
    { text: t('Remove'), style: 'destructive', onPress: () => act(() => api.removeShift(outlet!.id, s.id)) },
  ]);

  const days = r ? Array.from({ length: 7 }, (_, i) => addDays(r.weekStart, i)) : [];
  return (
    <Screen title={t('Rota')} scroll={false}>
      <ScrollView contentContainerStyle={{ padding: 16, paddingBottom: 120, gap: 10 }} refreshControl={<RefreshControl refreshing={loading} onRefresh={load} />}>
        <ClockCard />
        <SwapCard />
        <TempCard />
        <ComplaintsCard />
        <OpsCard />
        <TrainingCard />
        <EquipmentCard />
        {r && (
          <>
            <View style={s.row}>
              <Btn small label={`‹ ${t('Week')}`} onPress={() => setWeek(addDays(r.weekStart, -7))} />
              <Text style={{ color: c.ink, fontWeight: '700', flex: 1, textAlign: 'center' }}>{day(r.weekStart)} – {day(r.weekEnd)}</Text>
              <Btn small label={`${t('Week')} ›`} onPress={() => setWeek(addDays(r.weekStart, 7))} />
            </View>
            {manager && (
              <>
                <Text style={{ color: c.mute }}>
                  {t('{n} hours planned', { n: r.hours })}{r.labourCost !== null ? ` · ${t('{amount} labour', { amount: money(r.labourCost, r.currency) })}` : ''}
                  {r.labourShare !== null ? ` · ${t("{n}% of last week's sales", { n: Math.round(r.labourShare * 100) })}` : ''}
                </Text>
                <View style={[s.row, { flexWrap: 'wrap' }]}>
                  <Btn small label={t('Copy last week')} onPress={() => act(async () => {
                    const x = await api.copyWeek(outlet!.id, addDays(r.weekStart, -7), r.weekStart);
                    return t('Shifts copied: {n}.', { n: x.copied }) + (x.skipped ? ` ${t('Skipped {n} that clashed.', { n: x.skipped })}` : '');
                  })} />
                  <Btn small primary disabled={r.unpublished === 0} label={r.unpublished ? t('Publish drafts ({n})', { n: r.unpublished }) : t('All published')}
                    onPress={() => act(async () => { await api.publishWeek(outlet!.id, r.weekStart); return t('Published. Staff can now see this week.'); })} />
                </View>
                {r.warnings.length > 0 && (
                  <View style={[s.box, { borderColor: c.bad }]}>
                    {r.warnings.map(w => <Text key={w} style={{ color: c.ink }}>⚠ {w}</Text>)}
                  </View>
                )}
              </>
            )}
            {!manager && r.shifts.length === 0 && <Text style={{ color: c.mute }}>{t("The rota for this week isn't published yet.")}</Text>}
            {days.map(d => {
              const list = r.shifts.filter(x => x.date === d);
              if (!manager && list.length === 0) return null;
              return (
                <View key={d} style={[s.day, { borderColor: c.line }]}>
                  <View style={s.row}>
                    <Text style={{ color: c.ink, fontSize: 16, fontWeight: '700', flex: 1 }}>{day(d)}</Text>
                    {manager && <Btn small label={`+ ${t('Shift')}`} onPress={() => setAdding(d)} />}
                  </View>
                  {list.length === 0 && <Text style={{ color: c.mute }}>{t('Nobody on')}</Text>}
                  {list.map(x => (
                    <Pressable key={x.id} onLongPress={manager ? () => remove(x) : undefined} style={s.shift} accessibilityHint={manager ? t('Long-press a shift to remove it.') : undefined}>
                      <Text style={{ color: c.ink, flex: 1 }}>
                        {x.staffName}{x.published ? '' : ` (${t('draft')})`}{x.note ? ` · ${x.note}` : ''}
                      </Text>
                      <Text style={{ color: c.ink }}>{hm(x.start)}–{hm(x.end)}</Text>
                      {BADGE[x.attendance.status] ? (
                        <Text style={[s.badge, { color: ['Late', 'NoShow'].includes(x.attendance.status) ? c.bad : x.attendance.status === 'NotIn' ? c.mute : c.ok }]}>
                          {t(BADGE[x.attendance.status])}{x.attendance.lateMinutes ? ` ${x.attendance.lateMinutes}m` : ''}
                        </Text>
                      ) : null}
                    </Pressable>
                  ))}
                </View>
              );
            })}
            {manager && <Text style={{ color: c.mute }}>{t('Long-press a shift to remove it.')}</Text>}
          </>
        )}
      </ScrollView>
      {adding && r && <AddShift date={adding} staff={r.staff} onClose={() => setAdding(null)} onSave={input => act(async () => {
        await api.addShift(outlet!.id, input);
        setAdding(null);
      })} />}
    </Screen>
  );
}

function AddShift({ date, staff, onClose, onSave }: {
  date: string; staff: Rota['staff']; onClose: () => void;
  onSave: (s: { staffId: number; date: string; start: string; end: string; breakMinutes: number; note?: string }) => void;
}) {
  const c = useColors();
  const { t, lang } = useT();
  const [staffId, setStaffId] = useState<number | null>(null);
  const [start, setStart] = useState('09:00');
  const [end, setEnd] = useState('17:00');
  const [brk, setBrk] = useState('30');
  const [note, setNote] = useState('');
  const ok = staffId !== null && /^\d{1,2}:\d{2}$/.test(start) && /^\d{1,2}:\d{2}$/.test(end);
  const input = [s.input, { borderColor: c.line, color: c.ink }];
  const pad = (t: string) => t.padStart(5, '0');
  return (
    <Modal animationType="slide" presentationStyle="pageSheet" onRequestClose={onClose}>
      <ScrollView style={{ backgroundColor: c.bg }} contentContainerStyle={{ padding: 20, gap: 12 }} keyboardShouldPersistTaps="handled">
        <Text style={{ color: c.ink, fontSize: 22, fontWeight: '800' }}>{t('Shift on {day}', { day: dayName(date, lang) })}</Text>
        <View style={[s.row, { flexWrap: 'wrap' }]}>
          {staff.map(p => <Btn key={p.id} small primary={staffId === p.id} label={`${p.name} · ${p.hours}h`} onPress={() => setStaffId(p.id)} />)}
        </View>
        <View style={s.row}>
          <TextInput style={[input, { flex: 1 }]} value={start} onChangeText={setStart} placeholder={`${t('Start')} 09:00`} placeholderTextColor={c.mute} accessibilityLabel={t('Start time')} />
          <TextInput style={[input, { flex: 1 }]} value={end} onChangeText={setEnd} placeholder={`${t('End')} 17:00`} placeholderTextColor={c.mute} accessibilityLabel={t('End time')} />
          <TextInput style={[input, { width: 90 }]} value={brk} onChangeText={setBrk} keyboardType="number-pad" placeholder={t('Break min')} placeholderTextColor={c.mute} accessibilityLabel={t('Break in minutes')} />
        </View>
        <Text style={{ color: c.mute }}>{t('24-hour times. An end before the start means the shift runs past midnight.')}</Text>
        <TextInput style={input} value={note} onChangeText={setNote} placeholder={t('Note (optional), e.g. Kitchen')} placeholderTextColor={c.mute} accessibilityLabel={t('Note')} />
        <Btn primary disabled={!ok} label={t('Add shift')} onPress={() => onSave({ staffId: staffId!, date, start: pad(start), end: pad(end), breakMinutes: Number(brk) || 0, note: note || undefined })} />
        <Btn label={t('Cancel')} onPress={onClose} />
      </ScrollView>
    </Modal>
  );
}

const s = StyleSheet.create({
  row: { flexDirection: 'row', alignItems: 'center', gap: 8 },
  day: { borderTopWidth: 1, paddingTop: 10, gap: 6 },
  shift: { flexDirection: 'row', alignItems: 'center', gap: 8, minHeight: 36 },
  badge: { fontSize: 13, fontWeight: '600', minWidth: 64, textAlign: 'right' },
  box: { borderWidth: 1, borderRadius: 12, padding: 12, gap: 4 },
  input: { minHeight: 44, borderWidth: 1, borderRadius: 10, paddingHorizontal: 12, fontSize: 16 },
});
