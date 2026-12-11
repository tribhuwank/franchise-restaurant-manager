import { useCallback, useEffect, useState } from 'react';
import { StyleSheet, Text, View } from 'react-native';
import { Btn, Screen } from '@/components/screen';
import { api, type PurchaseOrder, type Stock } from '@/lib/api';
import { useOutlet } from '@/lib/outlet';
import { useColors } from '@/lib/theme';

export default function StockScreen() {
  const c = useColors();
  const { outlet } = useOutlet();
  const [stock, setStock] = useState<Stock[]>([]);
  const [pos, setPos] = useState<PurchaseOrder[]>([]);

  const load = useCallback(() => {
    if (!outlet) return;
    api.stock(outlet.id).then(setStock).catch(() => {});
    api.purchaseOrders(outlet.id).then(setPos).catch(() => {});
  }, [outlet]);
  useEffect(load, [load]);

  const open = (id: number) => pos.find(p => p.ingredientId === id && p.status === 'Ordered');
  const low = stock.filter(x => x.low).length;

  return (
    <Screen title="Stock">
      <Text style={{ color: c.mute, marginBottom: 12 }}>{low ? `${low} items are below 40% of par.` : 'Everything is above 40% of par.'} Stock goes down as orders go through the POS.</Text>
      <Btn label="Refresh" onPress={load} />
      <View style={{ height: 12 }} />
      {stock.map(x => {
        const ratio = Math.min(x.quantity / x.parLevel, 1.4) / 1.4;
        const po = open(x.ingredientId);
        return (
          <View key={x.ingredientId} style={[s.row, { borderColor: c.line }]}>
            <View style={s.top}>
              <Text style={{ color: c.ink, fontWeight: '600', flex: 1 }}>{x.name}</Text>
              <Text style={{ color: x.low ? c.bad : c.ink }}>{x.quantity} {x.unit}</Text>
            </View>
            <View style={[s.track, { backgroundColor: c.soft }]}>
              <View style={{ width: `${ratio * 100}%`, height: '100%', borderRadius: 6, backgroundColor: x.low ? c.red : c.ok }} />
              <View style={[s.par, { left: `${100 / 1.4}%`, backgroundColor: c.ink }]} />
            </View>
            {po
              ? <Btn small label={`Receive ${po.quantity} ${x.unit}`} onPress={() => api.receive(outlet!.id, po.id).then(load)} />
              : <Btn small label="Order to par" disabled={x.quantity >= x.parLevel} onPress={() => api.reorder(outlet!.id, x.ingredientId).then(load)} />}
          </View>
        );
      })}
    </Screen>
  );
}

const s = StyleSheet.create({
  row: { paddingVertical: 12, borderBottomWidth: 1, gap: 8 },
  top: { flexDirection: 'row', gap: 8 },
  track: { height: 18, borderRadius: 6, position: 'relative' },
  par: { position: 'absolute', top: -3, bottom: -3, width: 2 },
});
