import { useCallback, useEffect, useState } from 'react';
import { StyleSheet, Text, View } from 'react-native';
import { HubConnectionBuilder, LogLevel } from '@microsoft/signalr';
import { Btn, Screen } from '@/components/screen';
import { CateringCard } from '@/components/catering-card';
import { API_URL, api, getToken, type Order, type OrderStatus } from '@/lib/api';
import { useT } from '@/lib/i18n';
import { useOutlet } from '@/lib/outlet';
import { useColors } from '@/lib/theme';

const COLS: [OrderStatus, string, string][] = [['New', 'New', 'Start'], ['Preparing', 'Preparing', 'Ready'], ['Ready', 'Ready to serve', 'Served']];
const LATE_MIN = 15;
const TYPE_LABEL: Record<string, string> = { DineIn: 'Dine in', Takeaway: 'Takeaway', Delivery: 'Delivery' };
// Column titles and buttons above go through t() when shown; strings.ts lists them so the translation check finds them.

export default function Kitchen() {
  const c = useColors();
  const { outlet } = useOutlet();
  const [orders, setOrders] = useState<Order[]>([]);
  const [live, setLive] = useState(false);
  const [, tick] = useState(0);
  const { t } = useT();

  const load = useCallback(() => { if (outlet) api.openOrders(outlet.id).then(setOrders).catch(() => {}); }, [outlet]);

  useEffect(() => {
    if (!outlet) return;
    load();
    // Live updates: the API pushes every new or changed order to this outlet's group.
    const hub = new HubConnectionBuilder().withUrl(`${API_URL}/hubs/kitchen`, { accessTokenFactory: () => getToken() ?? '' }).withAutomaticReconnect().configureLogging(LogLevel.Warning).build();
    hub.on('orderChanged', (o: Order) => setOrders(cur => [o, ...cur.filter(x => x.id !== o.id)]));
    hub.onreconnected(() => { hub.invoke('JoinOutlet', outlet.id); load(); });
    hub.onclose(() => setLive(false));
    hub.start().then(() => hub.invoke('JoinOutlet', outlet.id)).then(() => setLive(true)).catch(() => setLive(false));
    const timer = setInterval(() => tick(n => n + 1), 30_000);
    return () => { clearInterval(timer); hub.stop(); };
  }, [outlet, load]);

  const advance = async (o: Order) => {
    const next = await api.advance(o.outletId, o.id);
    setOrders(cur => cur.map(x => (x.id === next.id ? next : x)));
  };

  return (
    <Screen title={t('Kitchen')}>
      <Text style={{ color: live ? c.ok : c.mute, marginBottom: 12 }}>{live ? t('Live: new orders appear automatically') : t('Not live. Pull the latest with Refresh.')}</Text>
      {!live && <View style={{ marginBottom: 12 }}><Btn label={t('Refresh')} onPress={load} /></View>}
      <CateringCard />
      {COLS.map(([status, label, action]) => {
        const list = orders.filter(o => o.status === status).sort((a, b) => a.createdAt.localeCompare(b.createdAt));
        return (
          <View key={status} style={[s.col, { backgroundColor: c.soft }]}>
            <Text style={[s.h, { color: c.ink }]}>{t(label)} · {list.length}</Text>
            {list.length === 0 && <Text style={{ color: c.mute }}>{t('No tickets.')}</Text>}
            {list.map(o => {
              const mins = Math.floor((Date.now() - Date.parse(o.createdAt)) / 60000);
              return (
                <View key={o.id} style={[s.ticket, { backgroundColor: c.card, borderColor: mins >= LATE_MIN ? c.bad : c.line, borderWidth: mins >= LATE_MIN ? 2 : 1 }]}>
                  <View style={s.meta}>
                    <Text style={{ color: c.ink, fontWeight: '800', fontSize: 18 }}>#{o.number}</Text>
                    <Text style={{ color: mins >= LATE_MIN ? c.bad : c.mute }}>{o.online ? `${t('Website')} · ` : ''}{o.tableName ? t('Table {name}', { name: o.tableName }) : o.channel ? `${o.channel} ${o.channelOrderId}` : t(TYPE_LABEL[o.type] ?? o.type)} · {t('{n} min', { n: mins })}</Text>
                  </View>
                  {o.lines.map(l => <Text key={l.menuItemId} style={{ color: c.ink, fontSize: 16 }}>{l.quantity} × {l.name}</Text>)}
                  <View style={{ marginTop: 10 }}><Btn primary small label={t(action)} onPress={() => advance(o)} /></View>
                </View>
              );
            })}
          </View>
        );
      })}
    </Screen>
  );
}

const s = StyleSheet.create({
  col: { borderRadius: 16, padding: 14, marginBottom: 14 },
  h: { fontSize: 18, fontWeight: '800', marginBottom: 10 },
  ticket: { borderRadius: 12, padding: 12, marginBottom: 10 },
  meta: { flexDirection: 'row', justifyContent: 'space-between', alignItems: 'center', marginBottom: 6 },
});
