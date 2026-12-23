import { useCallback, useState } from 'react';
import { Alert, StyleSheet, View } from 'react-native';
import { Text, TextInput } from '@/components/text';
import { useFocusEffect } from 'expo-router';
import { Btn, Sheet } from '@/components/screen';
import { api, type OutletTemps, type TempUnit } from '@/lib/api';
import { useT } from '@/lib/i18n';
import { useOutlet } from '@/lib/outlet';
import { useSession } from '@/lib/session';
import { fonts, radius, useColors } from '@/lib/theme';

const err = (e: unknown) => (e instanceof Error ? e.message : String(e));

/** Fridge and hot-hold temperatures on the Rota tab: see what's out of range and log a probe reading. */
export function TempCard() {
  const c = useColors();
  const { t } = useT();
  const { user } = useSession();
  const { outlet } = useOutlet();
  const [v, setV] = useState<OutletTemps | null>(null);
  const [unit, setUnit] = useState<TempUnit | null>(null);
  const away = ['Rider', 'FrontDesk', 'TableManager'].includes(user?.role ?? ''); // not their work, and the server says no
  const load = useCallback(() => { if (outlet && !away) api.temps(outlet.id).then(setV).catch(() => setV(null)); }, [outlet, away]);
  useFocusEffect(load);
  if (!outlet || !v || v.sensors.length === 0 || away) return null;
  const label: Record<string, string> = { ok: t('Safe'), alarm: t('Out of range'), due: t('Check due'), stale: t('Check due'), none: t('Check due') };

  return (
    <View style={[s.card, { backgroundColor: c.card, borderColor: v.inAlarm ? c.bad : c.line }]}>
      <Text style={[s.h, { color: c.ink }]}>{t('Fridge temperatures')}{v.inAlarm ? ` · ${v.inAlarm} ⚠️` : ''}</Text>
      {v.sensors.filter(x => x.active).map(x => (
        <View key={x.id} style={s.between}>
          <View style={{ flex: 1 }}>
            <Text style={{ color: c.ink, fontWeight: '700' }}>{x.name} {x.last ? `· ${x.last.celsius.toFixed(1)} °C` : ''}</Text>
            <Text style={{ color: x.status === 'alarm' ? c.bad : x.status === 'ok' ? c.ok : c.mute, fontSize: 13 }}>
              {label[x.status] ?? ''} · {x.minC}–{x.maxC} °C</Text>
          </View>
          <Btn small primary={x.status !== 'ok'} label={t('Log temp')} onPress={() => setUnit(x)} />
        </View>
      ))}
      {unit && <LogSheet unit={unit} outletId={outlet.id} onClose={() => { setUnit(null); load(); }} />}
    </View>
  );
}

function LogSheet({ unit, outletId, onClose }: { unit: TempUnit; outletId: number; onClose: () => void }) {
  const c = useColors();
  const { t } = useT();
  const [value, setValue] = useState('');
  const [note, setNote] = useState('');
  const [busy, setBusy] = useState(false);
  const n = Number(value);
  const out = value !== '' && !Number.isNaN(n) && (n < unit.minC || n > unit.maxC);
  const input = [s.input, { color: c.ink, borderColor: c.line, backgroundColor: c.bg }];
  async function save() {
    setBusy(true);
    try { await api.logTemp(outletId, unit.id, n, note.trim() || null); onClose(); }
    catch (e) { Alert.alert(t('Not saved'), err(e)); setBusy(false); }
  }
  return (
    <Sheet title={unit.name} onClose={onClose}>
        <TextInput value={value} onChangeText={x => setValue(x.replace(/[^0-9.-]/g, ''))} keyboardType="numbers-and-punctuation" autoFocus
          placeholder={t('Probe reading in °C')} placeholderTextColor={c.mute} accessibilityLabel={t('Probe reading in °C')} style={input} />
        {out && <Text style={{ color: c.bad }}>{t('Out of range. Say what you did: moved food, threw it away, called for repair.')}</Text>}
        {out && <TextInput value={note} onChangeText={setNote} placeholder={t('What did you do about it?')} placeholderTextColor={c.mute}
          accessibilityLabel={t('What did you do about it?')} style={input} />}
        <Btn primary label={busy ? '…' : t('Save')} onPress={save} disabled={busy || value === '' || Number.isNaN(n) || (out && !note.trim())} />
      </Sheet>
  );
}

const s = StyleSheet.create({
  card: { padding: 16, borderRadius: radius.card, borderWidth: 1, gap: 8, marginBottom: 12 },
  h: { fontSize: 18, fontFamily: fonts.bold },
  between: { flexDirection: 'row', justifyContent: 'space-between', alignItems: 'center', gap: 8, minHeight: 44 },
  input: { borderWidth: 1, borderRadius: radius.control, paddingHorizontal: 12, minHeight: 48, fontSize: 16 },
});
