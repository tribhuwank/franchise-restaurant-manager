import { useCallback, useEffect, useState } from 'react';
import { Linking, StyleSheet, View } from 'react-native';
import { Btn, Sheet } from '@/components/screen';
import { Text } from '@/components/text';
import { api, money, type RefundDue } from '@/lib/api';
import { useT } from '@/lib/i18n';
import { fonts, radius, useColors } from '@/lib/theme';

/** For the manager: customers who paid and are still owed their money. `tick` changes when the orders were loaded again. */
export function RefundsDueCard({ outletId, tick, onChanged }: { outletId: number; tick: unknown; onChanged: () => void }) {
  const c = useColors();
  const { t } = useT();
  const [list, setList] = useState<RefundDue[]>([]);
  const [open, setOpen] = useState<RefundDue | null>(null);
  const [busy, setBusy] = useState(false);
  const [note, setNote] = useState<{ text: string; bad: boolean } | null>(null);
  // An older server doesn't have this list yet.
  const load = useCallback(() => { api.refundsDue(outletId).then(setList).catch(() => setList([])); }, [outletId]);
  useEffect(load, [load, tick]);
  const why = (d: RefundDue) => d.why === 'Cancelled' ? t('Order cancelled') : d.why === 'NotDelivered' ? t('Not delivered') : t('Refund');

  async function act(d: RefundDue) {
    setBusy(true);
    try {
      if (d.todo === 'Confirm') { await api.refundSent(outletId, d.orderId, d.refundId!); setNote(null); }
      else {
        const r = await api.refund(outletId, d.orderId, d.amount, d.why === 'Cancelled' ? 'Order cancelled' : 'Not delivered');
        setNote({ text: r.instruction, bad: r.status === 'Failed' });
      }
      onChanged();
    } catch (e) { setNote({ text: e instanceof Error ? e.message : String(e), bad: true }); } finally { setBusy(false); setOpen(null); load(); }
  }

  if (!list.length && !note) return null;
  return (
    <View style={[s.card, { backgroundColor: c.card, borderColor: c.line }]}>
      <Text style={{ color: c.ink, fontSize: 18, fontFamily: fonts.bold }} accessibilityRole="header">{t('Refunds to send back')}{list.length ? ` · ${list.length}` : ' ✓'}</Text>
      {list.length > 0 && <Text style={{ color: c.mute }}>{t('These customers paid and are waiting for their money. Send it within 7 days.')}</Text>}
      {note && <Text style={{ color: note.bad ? c.bad : c.ink }} accessibilityLiveRegion="polite">{note.text}</Text>}
      {list.map(d => {
        const soon = d.overdue || d.daysLeft <= 2;
        return (
          <View key={`${d.orderId}-${d.refundId}`} style={[s.item, { borderColor: soon ? c.bad : c.line }]}>
            <Text style={{ color: c.ink, fontFamily: fonts.semi }}>#{d.number} · {money(d.amount, d.currency)} · {t(d.method)}</Text>
            <Text style={{ color: c.mute }}>{why(d)}{d.name ? ` · ${d.name}` : ''}</Text>
            <Text style={{ color: soon ? c.bad : c.mute }}>{d.overdue ? t('Overdue') : d.daysLeft === 0 ? t('Send it today') : d.daysLeft === 1 ? t('1 day left') : t('{n} days left', { n: d.daysLeft })}</Text>
            {d.error && <Text style={{ color: c.bad }}>{d.error}</Text>}
            <View style={s.actions}>
              <Btn small primary label={d.todo === 'Confirm' ? t("I've sent it") : t('Refund')} onPress={() => setOpen(d)} />
              {d.phone && <Btn small label={t('Call')} onPress={() => Linking.openURL(`tel:${d.phone}`)} />}
            </View>
          </View>
        );
      })}
      {open && (
        <Sheet title={t('Refund order #{n}', { n: open.number })} onClose={() => setOpen(null)}>
          <Text style={{ color: c.ink, fontSize: 16 }}>{open.todo === 'Confirm'
            ? t('Confirm only after you have sent {amount} by {method}. The customer will then see that their money was returned.', { amount: money(open.amount, open.currency), method: t(open.method) })
            : t("This refunds {amount} by {method}. If the app can't send it for you, it tells you what to do next.", { amount: money(open.amount, open.currency), method: t(open.method) })}</Text>
          <Btn primary disabled={busy} label={open.todo === 'Confirm' ? t("Yes, I've sent it") : t('Refund all {amount}', { amount: money(open.amount, open.currency) })} onPress={() => act(open)} />
        </Sheet>
      )}
    </View>
  );
}

const s = StyleSheet.create({
  card: { borderWidth: 1, borderRadius: radius.card, padding: 14, gap: 8, marginBottom: 14 },
  item: { borderWidth: 1, borderRadius: radius.control, padding: 10, gap: 4 },
  actions: { flexDirection: 'row', flexWrap: 'wrap', gap: 8, marginTop: 4 },
});
