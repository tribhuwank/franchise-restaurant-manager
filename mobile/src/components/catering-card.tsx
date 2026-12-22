import { useCallback, useEffect, useState } from 'react';
import { Alert, Pressable, StyleSheet, View } from 'react-native';
import { Text } from '@/components/text';
import { Btn } from '@/components/screen';
import { api, type CateringPrep } from '@/lib/api';
import { useT } from '@/lib/i18n';
import { useOutlet } from '@/lib/outlet';
import { useSession } from '@/lib/session';
import { fonts, radius, useColors } from '@/lib/theme';

const day = (s: string) => new Date(s + 'T00:00').toLocaleDateString('en-IN', { weekday: 'short', day: 'numeric', month: 'short' });

/** Confirmed catering in the next 7 days and what to prepare for it, at the top of the Kitchen tab. */
export function CateringCard() {
  const c = useColors();
  const { t } = useT();
  const { user } = useSession();
  const { outlet } = useOutlet();
  const [p, setP] = useState<CateringPrep | null>(null);
  const [open, setOpen] = useState(false);
  const load = useCallback(() => { if (outlet) api.cateringPrep(outlet.id).then(setP).catch(() => setP(null)); }, [outlet]);
  useEffect(() => { load(); }, [load]);
  if (!outlet || !p || p.events.length === 0) return null;
  const delivered = (id: number) => api.cateringDelivered(outlet.id, id).then(load).catch(e => Alert.alert(t('Not saved'), e instanceof Error ? e.message : String(e)));

  return (
    <View style={[s.card, { backgroundColor: c.card, borderColor: c.line }]}>
      <Text style={[s.h, { color: c.ink }]}>🍱 {t('Catering this week')} · {p.events.length}</Text>
      {p.events.map(e => (
        <View key={e.id} style={{ gap: 2 }}>
          <View style={s.between}>
            <Text style={{ color: c.ink, fontWeight: '700', flex: 1 }}>{day(e.eventDate)}{e.eventTime ? ` ${e.eventTime.slice(0, 5)}` : ''} · {e.customerName} · {t('{n} guests', { n: e.guests })}{e.delivery ? ' 🚚' : ''}</Text>
            {user?.role === 'Manager' && <Btn small label={t('Delivered')} onPress={() => delivered(e.id)} />}
          </View>
          <Text style={{ color: c.mute }}>{e.lines.map(l => `${l.quantity} × ${l.name}`).join(', ')}</Text>
        </View>
      ))}
      <Pressable onPress={() => setOpen(v => !v)} accessibilityRole="button" style={s.between}>
        <Text style={{ color: c.red, fontWeight: '700' }}>{open ? '▲' : '▼'} {t('Ingredients to prepare')}</Text>
      </Pressable>
      {open && p.ingredients.map(i => (
        <View key={i.ingredientId} style={s.between}>
          <Text style={{ color: c.ink, flex: 1 }}>{i.name}</Text>
          <Text style={{ color: c.ink, fontWeight: '700' }}>{i.quantity.toLocaleString('en-IN', { maximumFractionDigits: 3 })} {i.unit}</Text>
        </View>
      ))}
    </View>
  );
}

const s = StyleSheet.create({
  card: { padding: 16, borderRadius: radius.card, borderWidth: 1, gap: 8, marginBottom: 12 },
  h: { fontSize: 18, fontFamily: fonts.bold },
  between: { flexDirection: 'row', justifyContent: 'space-between', alignItems: 'center', gap: 8, minHeight: 36 },
});
