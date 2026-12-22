import { useCallback, useState } from 'react';
import { Alert, Image, Modal, Pressable, ScrollView, StyleSheet, Text, TextInput, View } from 'react-native';
import { useFocusEffect } from 'expo-router';
import * as ImagePicker from 'expo-image-picker';
import { Btn } from '@/components/screen';
import { withRestaurant } from '@/lib/restaurant';
import { api, API_URL, type OpsAction, type OpsRun, type OutletOps, type Photo } from '@/lib/api';
import { useT } from '@/lib/i18n';
import { useOutlet } from '@/lib/outlet';
import { useSession } from '@/lib/session';
import { useColors } from '@/lib/theme';

const err = (e: unknown) => (e instanceof Error ? e.message : String(e));

/** Takes a photo with the camera, or picks one where there's no camera (the web). Null if cancelled. */
async function takePhoto(): Promise<Photo | null> {
  const opts: ImagePicker.ImagePickerOptions = { mediaTypes: ['images'], quality: 0.6 };
  let res: ImagePicker.ImagePickerResult;
  try {
    const perm = await ImagePicker.requestCameraPermissionsAsync();
    res = perm.granted ? await ImagePicker.launchCameraAsync(opts) : await ImagePicker.launchImageLibraryAsync(opts);
  } catch {
    res = await ImagePicker.launchImageLibraryAsync(opts);
  }
  return res.canceled || !res.assets?.[0] ? null : res.assets[0];
}

/** Today's opening and closing lists, things to put right, and onboarding steps, at the top of the Rota tab. */
export function OpsCard() {
  const c = useColors();
  const { outlet } = useOutlet();
  const { t } = useT();
  const { user } = useSession();
  const [ops, setOps] = useState<OutletOps | null>(null);
  const [open, setOpen] = useState<OpsRun | null>(null);
  const load = useCallback(() => {
    if (outlet) api.ops(outlet.id).then(setOps).catch(() => setOps(null));
  }, [outlet]);
  useFocusEffect(load);
  if (!outlet || !ops) return null;

  const start = (templateId: number) => api.startOps(outlet.id, templateId).then(setOpen).catch(e => Alert.alert(t('Not saved'), err(e)));
  const resume = (runId: number) => api.opsRun(outlet.id, runId).then(setOpen).catch(e => Alert.alert(t('Not saved'), err(e)));
  const lastAudit = ops.audits.find(a => a.completedAt);
  const manager = user?.role === 'Manager';

  return (
    <View style={[s.card, { backgroundColor: c.card, borderColor: c.line }]}>
      <Text style={[s.h, { color: c.ink }]}>{t('Checklists')}</Text>
      {ops.daily.map(d => {
        const r = d.run;
        const done = !!r?.completedAt;
        return (
          <View key={d.template.id} style={s.between}>
            <Text style={{ color: c.ink, flex: 1 }}>
              {done ? '✅ ' : r ? '⏳ ' : '⬜ '}{t(d.template.name)}{r && !done ? ` · ${r.answered}/${r.total}` : ''}
            </Text>
            {done ? <Text style={{ color: c.ok }}>{Math.round((r!.score ?? 0) * 100)}%</Text>
              : <Btn small primary={!r} label={r ? t('Continue') : t('Start')} onPress={() => (r ? resume(r.id) : start(d.template.id))} />}
          </View>
        );
      })}
      {ops.onboarding && !ops.onboarding.completedAt && manager && (
        <View style={s.between}>
          <Text style={{ color: c.ink, flex: 1 }}>🏗 {ops.onboarding.name} · {ops.onboarding.answered}/{ops.onboarding.total}</Text>
          <Btn small label={t('Open')} onPress={() => resume(ops.onboarding!.id)} />
        </View>
      )}
      {lastAudit && (
        <Text style={{ color: lastAudit.criticalFails ? c.bad : c.mute }}>
          {t('Last audit {date}: {score}%', { date: lastAudit.date, score: Math.round((lastAudit.score ?? 0) * 100) })}
          {lastAudit.criticalFails ? ` · ${t('{n} critical', { n: lastAudit.criticalFails })}` : ''}
        </Text>
      )}
      {ops.actions.length > 0 && <>
        <Text style={[s.h, { color: c.ink, fontSize: 16 }]}>{t('To put right ({n})', { n: ops.actions.length })}</Text>
        {ops.actions.map(a => <ActionRow key={a.id} a={a} onDone={load} />)}
      </>}
      {open && <RunSheet run={open} onClose={() => { setOpen(null); load(); }} />}
    </View>
  );
}

function ActionRow({ a, onDone }: { a: OpsAction; onDone: () => void }) {
  const c = useColors();
  const { outlet } = useOutlet();
  const { t } = useT();
  const [note, setNote] = useState('');
  const [photo, setPhoto] = useState(a.donePhotoUrl);
  const [busy, setBusy] = useState(false);
  if (!outlet) return null;
  const snap = async () => {
    const p = await takePhoto();
    if (!p) return;
    setBusy(true);
    try { setPhoto((await api.actionPhoto(outlet.id, a.id, p)).donePhotoUrl); } catch (e) { Alert.alert(t('Not saved'), err(e)); }
    setBusy(false);
  };
  const done = () => api.actionDone(outlet.id, a.id, note.trim()).then(onDone).catch(e => Alert.alert(t('Not saved'), err(e)));
  return (
    <View style={[s.action, { borderColor: a.overdue ? c.bad : c.line }]}>
      <Text style={{ color: c.ink, fontWeight: '600' }}>{a.critical ? '⚠️ ' : ''}{a.text}</Text>
      <Text style={{ color: a.overdue ? c.bad : c.mute }}>{a.overdue ? t('Overdue since {date}', { date: a.due }) : t('Due {date}', { date: a.due })}{a.note ? ` · ${a.note}` : ''}</Text>
      <View style={s.row}>
        <TextInput value={note} onChangeText={setNote} placeholder={t('What was done?')} placeholderTextColor={c.mute} accessibilityLabel={t('What was done?')}
          style={[s.input, { flex: 1, minWidth: 0, color: c.ink, borderColor: c.line, backgroundColor: c.bg }]} />
        {photo ? <Image source={{ uri: withRestaurant(API_URL + photo) }} style={s.thumb} accessibilityLabel={t('Photo')} />
          : <Btn small label={busy ? '…' : '📷'} onPress={snap} disabled={busy} />}
        <Btn small primary label={t('Done')} onPress={done} disabled={!note.trim()} />
      </View>
    </View>
  );
}

function RunSheet({ run: initial, onClose }: { run: OpsRun; onClose: () => void }) {
  const c = useColors();
  const { outlet } = useOutlet();
  const { t } = useT();
  const [run, setRun] = useState(initial);
  const [notes, setNotes] = useState<Record<number, string>>({});
  const [busy, setBusy] = useState<number | null>(null);
  if (!outlet) return null;
  const finished = !!run.completedAt;
  const answer = (i: number, ok: boolean | null) =>
    api.answerOps(outlet.id, run.id, i, ok, notes[i] ?? run.items[i].note).then(setRun).catch(e => Alert.alert(t('Not saved'), err(e)));
  const snap = async (i: number) => {
    const p = await takePhoto();
    if (!p) return;
    setBusy(i);
    try { setRun(await api.opsPhoto(outlet.id, run.id, i, p)); } catch (e) { Alert.alert(t('Not saved'), err(e)); }
    setBusy(null);
  };
  const finish = () => api.finishOps(outlet.id, run.id).then(r => { setRun(r); Alert.alert(t('Finished'), r.criticalFails
    ? t('{n} critical items failed. They are on the list to put right.', { n: r.criticalFails }) : t('Thank you.')); }).catch(e => Alert.alert(t('Not finished'), err(e)));

  return (
    <Modal animationType="slide" presentationStyle="pageSheet" onRequestClose={onClose}>
      <ScrollView style={{ backgroundColor: c.bg }} contentContainerStyle={{ padding: 20, gap: 10, paddingBottom: 80 }} keyboardShouldPersistTaps="handled">
        <View style={s.between}>
          <Text style={{ color: c.ink, fontSize: 22, fontWeight: '800', flex: 1 }}>{t(run.name)}</Text>
          <Text onPress={onClose} accessibilityRole="button" style={{ color: c.red, fontSize: 16, fontWeight: '600' }}>{t('Close')}</Text>
        </View>
        <Text style={{ color: c.mute }}>{finished ? t('Finished · score {score}%', { score: Math.round((run.score ?? 0) * 100) }) : t('{a} of {n} answered', { a: run.answered, n: run.total })}</Text>
        {run.items.map(i => (
          <View key={i.index} style={[s.item, { borderColor: i.ok === false ? c.bad : c.line, backgroundColor: c.card }]}>
            <Text style={{ color: c.ink, fontWeight: '600' }}>{i.critical ? '⚠️ ' : ''}{i.text}</Text>
            <View style={s.row}>
              <Pressable accessibilityRole="button" accessibilityLabel={t('Yes')} accessibilityState={{ selected: i.ok === true }} disabled={finished}
                onPress={() => answer(i.index, true)} style={[s.choice, { backgroundColor: i.ok === true ? c.ok : c.soft }]}>
                <Text style={{ color: i.ok === true ? '#fff' : c.ink, fontWeight: '700' }}>✓ {t('Yes')}</Text>
              </Pressable>
              <Pressable accessibilityRole="button" accessibilityLabel={t('No')} accessibilityState={{ selected: i.ok === false }} disabled={finished}
                onPress={() => answer(i.index, false)} style={[s.choice, { backgroundColor: i.ok === false ? c.bad : c.soft }]}>
                <Text style={{ color: i.ok === false ? '#fff' : c.ink, fontWeight: '700' }}>✗ {t('No')}</Text>
              </Pressable>
              {i.photo && (i.photoUrl ? <Pressable onPress={() => !finished && snap(i.index)} accessibilityLabel={t('Photo')}><Image source={{ uri: withRestaurant(API_URL + i.photoUrl) }} style={s.thumb} /></Pressable>
                : <Btn small label={busy === i.index ? '…' : `📷 ${t('Photo')}`} onPress={() => snap(i.index)} disabled={finished || busy !== null} />)}
            </View>
            {i.ok === false && !finished && (
              <TextInput value={notes[i.index] ?? i.note ?? ''} onChangeText={v => setNotes(n => ({ ...n, [i.index]: v }))} onEndEditing={() => answer(i.index, false)}
                placeholder={t('What is wrong?')} placeholderTextColor={c.mute} accessibilityLabel={t('What is wrong?')}
                style={[s.input, { color: c.ink, borderColor: c.line, backgroundColor: c.bg }]} />
            )}
            {finished && i.note && <Text style={{ color: c.mute }}>{i.note}</Text>}
          </View>
        ))}
        {!finished && <Btn primary label={t('Finish')} onPress={finish} disabled={run.answered < run.total} />}
      </ScrollView>
    </Modal>
  );
}

const s = StyleSheet.create({
  card: { padding: 14, borderRadius: 14, borderWidth: 1, gap: 8, marginBottom: 12 },
  h: { fontSize: 18, fontWeight: '800' },
  row: { flexDirection: 'row', gap: 8, alignItems: 'center' },
  between: { flexDirection: 'row', justifyContent: 'space-between', alignItems: 'center', gap: 8, minHeight: 40 },
  item: { padding: 12, borderRadius: 12, borderWidth: 1, gap: 8 },
  choice: { minHeight: 44, minWidth: 72, paddingHorizontal: 14, borderRadius: 10, alignItems: 'center', justifyContent: 'center' },
  thumb: { width: 44, height: 44, borderRadius: 8 },
  action: { borderWidth: 1, borderRadius: 10, padding: 10, gap: 6 },
  input: { borderWidth: 1, borderRadius: 10, paddingHorizontal: 12, minHeight: 44, fontSize: 16 },
});
