import { useCallback, useState } from 'react';
import { Alert, StyleSheet, View } from 'react-native';
import { Text } from '@/components/text';
import { useFocusEffect } from 'expo-router';
import { Btn } from '@/components/screen';
import { api, type MySwaps } from '@/lib/api';
import { dateLocale, useT } from '@/lib/i18n';
import { fonts, radius, useColors } from '@/lib/theme';

const err = (e: unknown) => (e instanceof Error ? e.message : String(e));

/** Shift swaps on the Rota tab: offer one of my shifts, take a colleague's. The manager approves before the rota changes. */
export function SwapCard() {
  const c = useColors();
  const { t, lang } = useT();
  const [v, setV] = useState<MySwaps | null>(null);
  const load = useCallback(() => { api.mySwaps().then(setV).catch(() => setV(null)); }, []);
  useFocusEffect(load);
  if (!v || v.staffId === null) return null;
  const day = (iso: string) => new Date(iso + 'T00:00:00').toLocaleDateString(dateLocale(lang), { weekday: 'short', day: 'numeric', month: 'short' });
  const span = (a: string, b: string) => `${a.slice(0, 5)}–${b.slice(0, 5)}`;
  const run = (p: Promise<unknown>) => p.then(load).catch(e => Alert.alert(t('Not saved'), err(e)));
  const offer = (id: number) => Alert.alert(t('Offer this shift?'), t('Your manager approves before the rota changes.'), [
    { text: t('Close'), style: 'cancel' }, { text: t('Offer'), onPress: () => run(api.offerShift(id, null)) }]);
  const waiting = v.mine.filter(m => m.status === 'Taken' && m.takenBy && !v.shifts.some(s => s.swapId === m.id));

  return (
    <View style={[s.card, { backgroundColor: c.card, borderColor: c.line }]}>
      <Text style={[s.h, { color: c.ink }]}>{t('Shift swaps')}</Text>
      {v.shifts.length === 0 && <Text style={{ color: c.mute }}>{t('No published shifts in the next 3 weeks.')}</Text>}
      {v.shifts.map(x => (
        <View key={x.id} style={s.between}>
          <Text style={{ color: c.ink, flex: 1 }}>{day(x.date)} · {span(x.start, x.end)}</Text>
          {x.swapStatus === 'Open' ? <Btn small label={t('Withdraw')} onPress={() => run(api.withdrawSwap(x.swapId!))} />
            : x.swapStatus === 'Taken' ? <Text style={{ color: c.mute }}>{t('Waiting for manager')}</Text>
            : <Btn small label={t('Offer')} onPress={() => offer(x.id)} />}
        </View>
      ))}
      {waiting.map(m => <Text key={m.id} style={{ color: c.mute }}>{t('You took the shift of {name} on {day}. Waiting for manager.', { name: m.from, day: day(m.date) })}</Text>)}
      {v.open.length > 0 && <Text style={{ color: c.mute, marginTop: 4 }}>{t('Shifts colleagues offered')}</Text>}
      {v.open.map(x => (
        <View key={x.id} style={s.between}>
          <Text style={{ color: c.ink, flex: 1 }}>{day(x.date)} · {span(x.start, x.end)} · {x.from}{x.note ? ` · ${x.note}` : ''}</Text>
          <Btn small primary label={t('Take')} onPress={() => run(api.takeShift(x.id))} />
        </View>
      ))}
    </View>
  );
}

const s = StyleSheet.create({
  card: { padding: 16, borderRadius: radius.card, borderWidth: 1, gap: 8, marginBottom: 12 },
  h: { fontSize: 18, fontFamily: fonts.bold },
  between: { flexDirection: 'row', justifyContent: 'space-between', alignItems: 'center', gap: 8, minHeight: 40 },
});
