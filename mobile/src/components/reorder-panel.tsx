import { useCallback, useEffect, useState } from 'react';
import { Alert, Linking, Share, StyleSheet, View } from 'react-native';
import { Switch } from '@/components/switch';
import { Text, TextInput } from '@/components/text';
import { Btn } from '@/components/screen';
import { api, money, type DraftLine, type Reorder } from '@/lib/api';
import { useT } from '@/lib/i18n';
import { fonts, radius, useColors } from '@/lib/theme';

const err = (e: unknown) => (e instanceof Error ? e.message : String(e));
const qty = (n: number) => String(Math.round(n * 1000) / 1000);

/**
 * Draft orders the app made because stock fell to its reorder point, grouped by supplier (the cheapest that sells each item).
 * The manager checks the amounts, approves, and calls or messages the supplier.
 */
export function ReorderPanel({ outletId, changed, onChange }: { outletId: number; changed: number; onChange: () => void }) {
  const c = useColors();
  const { t } = useT();
  const [r, setR] = useState<Reorder | null>(null);
  const load = useCallback(() => { api.drafts(outletId).then(setR).catch(() => {}); }, [outletId]);
  useEffect(load, [load, changed]);
  const act = async (f: () => Promise<Reorder | void>) => {
    try { const x = await f(); if (x) setR(x); else load(); onChange(); } catch (e) { Alert.alert(t('Not done'), err(e)); }
  };
  if (!r) return null;
  return (
    <View style={[s.box, { backgroundColor: c.card, borderColor: c.line }]}>
      <View style={s.row}>
        <Text style={[s.h, { color: c.ink, flex: 1 }]}>{t('Suggested orders')}</Text>
        <Switch value={r.autoReorder} onValueChange={v => act(() => api.setAutoReorder(outletId, v))} accessibilityLabel={t('Draft orders automatically')} />
      </View>
      <Text style={{ color: c.mute }}>
        {r.autoReorder ? t('When stock falls to its reorder point, the app drafts an order to par from the cheapest supplier. Nothing is ordered until you approve.')
          : t('Automatic drafts are off. Tap Check now to draft orders for low stock.')}
      </Text>
      {r.groups.length === 0 && <Text style={{ color: c.ink, marginTop: 6 }}>{t('No draft orders.')}</Text>}
      {r.groups.map(g => (
        <View key={g.supplierId ?? 0} style={[s.group, { backgroundColor: c.card, borderColor: c.line }]}>
          <View style={s.row}>
            <Text style={{ color: c.ink, fontWeight: '800', fontSize: 16, flex: 1 }}>{t(g.supplier)}</Text>
            {g.total > 0 && <Text style={{ color: c.ink, fontWeight: '700' }}>{money(g.total, r.currency)}</Text>}
          </View>
          <Text style={{ color: c.mute, fontSize: 13 }}>{g.leadDays === 1 ? t('next day') : t('{n} days', { n: g.leadDays })}{g.phone ? ` · ${g.phone}` : ''}</Text>
          {g.lines.map(l => <Line key={l.id} l={l} currency={r.currency}
            onSave={n => act(() => api.editDraft(outletId, l.id, n, g.supplierId))}
            onDiscard={() => act(() => api.discardDraft(outletId, l.id))} />)}
          <View style={[s.row, { flexWrap: 'wrap' }]}>
            <Btn small primary label={t('Approve {n}', { n: g.lines.length })} onPress={() => act(() => api.approveDrafts(outletId, g.lines.map(l => l.id)))} />
            {g.phone && <Btn small label={t('Call')} onPress={() => Linking.openURL(`tel:${g.phone}`)} />}
            <Btn small label={t('Share order')} onPress={() => Share.share({ message: g.message }).catch(() => {})} />
          </View>
        </View>
      ))}
      <Btn small label={t('Check now')} onPress={() => act(() => api.suggestOrders(outletId))} />
    </View>
  );
}

function Line({ l, currency, onSave, onDiscard }: { l: DraftLine; currency: string; onSave: (n: number) => void; onDiscard: () => void }) {
  const c = useColors();
  const { t } = useT();
  const [n, setN] = useState(qty(l.quantity));
  const v = Number(n.replace(',', '.'));
  return (
    <View style={{ gap: 4, paddingVertical: 6 }}>
      <Text style={{ color: c.ink, fontWeight: '600' }}>{l.ingredient}</Text>
      <Text style={{ color: c.mute, fontSize: 13 }}>
        {t('{n} {unit} left · reorder at {r} · par {p}', { n: qty(l.stock), unit: l.unit, r: qty(l.reorderAt), p: qty(l.parLevel) })}
        {l.unitPrice !== null ? ` · ${money(l.unitPrice, currency)}/${l.unit}` : ''}
      </Text>
      <View style={s.row}>
        <TextInput value={n} onChangeText={setN} keyboardType="decimal-pad" accessibilityLabel={t('Amount to order')}
          style={[s.input, { color: c.ink, borderColor: c.line, backgroundColor: c.card }]} />
        <Text style={{ color: c.ink }}>{l.unit}</Text>
        {v > 0 && v !== l.quantity && <Btn small label={t('Save')} onPress={() => onSave(v)} />}
        <Btn small label={t('Discard')} onPress={onDiscard} />
      </View>
    </View>
  );
}

const s = StyleSheet.create({
  box: { borderRadius: radius.card, borderWidth: 1, padding: 16, marginTop: 14, gap: 8 },
  h: { fontSize: 18, fontFamily: fonts.bold },
  row: { flexDirection: 'row', alignItems: 'center', gap: 8 },
  group: { borderWidth: 1, borderRadius: radius.card, padding: 12, gap: 4 },
  input: { width: 90, minHeight: 48, borderWidth: 1, borderRadius: radius.control, paddingHorizontal: 10, fontSize: 16 },
});
