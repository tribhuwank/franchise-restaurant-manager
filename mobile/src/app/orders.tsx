import { useCallback, useEffect, useState } from 'react';
import { Alert, RefreshControl, ScrollView, StyleSheet, View } from 'react-native';
import { Text } from '@/components/text';
import { Btn, Screen } from '@/components/screen';
import { InvoiceSheet } from '@/components/invoice-sheet';
import { RefundSheet } from '@/components/refund-sheet';
import { RefundsDueCard } from '@/components/refunds-due-card';
import { api, money, type Order } from '@/lib/api';
import { printReceipt } from '@/lib/print';
import { useOutlet } from '@/lib/outlet';
import { useSession } from '@/lib/session';
import { radius, useColors } from '@/lib/theme';
import { useT } from '@/lib/i18n';

/** Recent orders at this outlet: reprint a receipt, issue a tax invoice, or (managers) refund. */
export default function OrdersScreen() {
  const c = useColors();
  const { t } = useT();
  const { outlet } = useOutlet();
  const { can } = useSession();
  const [orders, setOrders] = useState<Order[]>([]);
  const [loading, setLoading] = useState(false);
  const [invoiceFor, setInvoiceFor] = useState<Order | null>(null);
  const [refundFor, setRefundFor] = useState<Order | null>(null);
  const load = useCallback(() => {
    if (!outlet) return;
    setLoading(true);
    api.orders(outlet.id).then(setOrders).catch(() => {}).finally(() => setLoading(false));
  }, [outlet]);
  useEffect(load, [load]);

  const paid = (o: Order) => o.status !== 'AwaitingPayment' && o.status !== 'Cancelled';
  return (
    <Screen title={t('Orders')} scroll={false}>
      <ScrollView contentContainerStyle={{ padding: 16, paddingBottom: 32 }} refreshControl={<RefreshControl refreshing={loading} onRefresh={load} />}>
        {outlet && can('Manager') && <RefundsDueCard outletId={outlet.id} tick={orders} onChanged={load} />}
        {orders.length === 0 && !loading && <Text style={{ color: c.mute }}>{t('No orders yet.')}</Text>}
        {orders.map(o => (
          <View key={o.id} style={[s.row, { backgroundColor: c.card, borderColor: c.line }]}>
            <Text style={{ color: c.ink, fontSize: 16, fontWeight: '600' }}>
              #{o.number} · {money(o.total, o.currency)} · {t(o.paymentMethod)}
            </Text>
            {o.online && <Text style={{ color: c.red, fontWeight: '700' }}>{t('Website order')} · {o.contactName} · {o.contactPhone}</Text>}
            <Text style={{ color: o.status === 'Cancelled' ? c.bad : c.mute }}>
              {new Date(o.createdAt).toLocaleString([], { day: 'numeric', month: 'short', hour: '2-digit', minute: '2-digit' })} · {t(o.status === 'AwaitingPayment' ? 'Awaiting payment' : o.status)}
              {' · '}{o.lines.map(l => `${l.quantity}× ${l.name}`).join(', ')}
            </Text>
            {paid(o) && (
              <View style={s.actions}>
                <Btn small label={t('Receipt')} onPress={() => printReceipt(o.outletId, o.id).catch(e => Alert.alert(t('Not printed'), e.message))} />
                <Btn small label={t('Tax invoice')} onPress={() => setInvoiceFor(o)} />
                {can('Manager') && <Btn small label={t('Refund')} onPress={() => setRefundFor(o)} />}
              </View>
            )}
          </View>
        ))}
      </ScrollView>
      {invoiceFor && outlet && <InvoiceSheet outletId={invoiceFor.outletId} orderId={invoiceFor.id} orderNumber={invoiceFor.number}
        countryCode={outlet.countryCode} onClose={() => setInvoiceFor(null)} />}
      {refundFor && <RefundSheet order={refundFor} onClose={() => { setRefundFor(null); load(); }} />}
    </Screen>
  );
}

const s = StyleSheet.create({
  row: { padding: 14, borderWidth: 1, borderRadius: radius.card, marginBottom: 10, gap: 6 },
  actions: { flexDirection: 'row', gap: 8, flexWrap: 'wrap' },
});
