import { useEffect, useState } from 'react';
import { Alert, StyleSheet, View } from 'react-native';
import { Text, TextInput } from '@/components/text';
import { Btn } from '@/components/screen';
import { api, type KitchenDeliveries, type KitchenDelivery } from '@/lib/api';
import { useT } from '@/lib/i18n';
import { fonts, radius, useColors } from '@/lib/theme';

const qty = (n: number) => String(Math.round(n * 1000) / 1000);
const day = (d: string) => new Date(d + (d.length === 10 ? 'T00:00:00' : '')).toLocaleDateString(undefined, { day: 'numeric', month: 'short' });

/** Deliveries on their way from the central kitchen (check and receive them into stock) and kitchen-made goods to use soon. */
export function KitchenDeliveriesPanel({ outletId, changed, onChange, onLoaded }: { outletId: number; changed: number; onChange: () => void; onLoaded?: (d: KitchenDeliveries) => void }) {
  const c = useColors();
  const { t } = useT();
  const [data, setData] = useState<KitchenDeliveries | null>(null);
  const [checking, setChecking] = useState<number | null>(null);
  const [counts, setCounts] = useState<Record<number, string>>({});
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    api.kitchenDeliveries(outletId).then(d => { setData(d); onLoaded?.(d); }).catch(() => {});
  }, [outletId, changed]); // eslint-disable-line react-hooks/exhaustive-deps

  async function receive(d: KitchenDelivery, adjusted: boolean) {
    setBusy(true);
    try {
      await api.receiveKitchen(outletId, d.id, adjusted ? d.lines.map(l => ({ lineId: l.id, receivedQuantity: Number((counts[l.id] ?? String(l.quantity)).replace(',', '.')) || 0 })) : undefined);
      setChecking(null); setCounts({});
      onChange();
      setData(await api.kitchenDeliveries(outletId));
    } catch (e) { Alert.alert(t('Not done'), e instanceof Error ? e.message : String(e)); } finally { setBusy(false); }
  }

  if (!data || (!data.deliveries.some(d => d.status === 'Sent') && data.useSoon.length === 0)) return null;
  return (
    <View style={[s.box, { backgroundColor: c.tint }]}>
      {data.deliveries.filter(d => d.status === 'Sent').map(d => (
        <View key={d.id} style={{ gap: 6, marginBottom: 8 }}>
          <Text style={[s.h, { color: c.ink }]}>{t('From {kitchen}', { kitchen: d.kitchen })} · #{d.id}</Text>
          {d.lines.map(l => (
            <View key={l.id} style={s.row}>
              <Text style={{ color: c.ink, flex: 1 }}>
                {qty(l.quantity)} {l.unit} {l.item}{'\n'}
                <Text style={{ color: c.mute, fontSize: 12 }}>{l.batchCode ? `${t('Batch')} ${l.batchCode}` : ''}{l.useBy ? ` · ${t('use by {date}', { date: day(l.useBy) })}` : ''}</Text>
              </Text>
              {checking === d.id && <TextInput value={counts[l.id] ?? String(l.quantity)} onChangeText={v => setCounts({ ...counts, [l.id]: v })} keyboardType="decimal-pad"
                accessibilityLabel={`Received ${l.item}`} style={[s.input, { color: c.ink, borderColor: c.line, backgroundColor: c.card }]} />}
            </View>
          ))}
          <View style={[s.row, { flexWrap: 'wrap' }]}>
            {checking === d.id
              ? <Btn small primary label={t('Save what arrived')} disabled={busy} onPress={() => receive(d, true)} />
              : <Btn small primary label={t('Everything arrived')} disabled={busy} onPress={() => receive(d, false)} />}
            {checking !== d.id && <Btn small label={t('Something short?')} onPress={() => setChecking(d.id)} />}
          </View>
        </View>
      ))}
      {data.useSoon.length > 0 && <>
        <Text style={[s.h, { color: c.ink }]}>{t('Use soon')}</Text>
        {data.useSoon.map(l => (
          <Text key={l.id} style={{ color: c.ink }}>{l.item} · {t('batch')} {l.batchCode} · <Text style={{ color: c.bad }}>{t('use by {date}', { date: day(l.useBy!) })}</Text></Text>
        ))}
      </>}
    </View>
  );
}

const s = StyleSheet.create({
  box: { borderRadius: radius.card, borderWidth: 1, padding: 16, marginVertical: 10, gap: 4 },
  h: { fontFamily: fonts.bold, fontSize: 18 },
  row: { flexDirection: 'row', alignItems: 'center', gap: 8 },
  input: { width: 80, minHeight: 48, borderWidth: 1, borderRadius: radius.control, paddingHorizontal: 8 },
});
