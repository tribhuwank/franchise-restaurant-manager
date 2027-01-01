import { useCallback, useEffect, useState } from 'react';
import { RefreshControl, ScrollView, StyleSheet, View } from 'react-native';
import { Text } from '@/components/text';
import { Btn, Screen, Tabs } from '@/components/screen';
import { api, money, type AccountsPnl, type OutletInsight, type SalesSummary } from '@/lib/api';
import { useT } from '@/lib/i18n';
import { has } from '@/lib/nav';
import { useOutlet } from '@/lib/outlet';
import { fonts, useColors } from '@/lib/theme';

const isoDaysAgo = (n: number) => {
  const d = new Date();
  d.setDate(d.getDate() - n);
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
};
const RANGES: [string, number][] = [['7 days', 6], ['30 days', 29]];
const hour = (h: number) => `${(h % 12) || 12}${h < 12 ? 'am' : 'pm'}`;

/** A manager's view of their outlet's recent sales: day by day, against the previous period, best sellers and busy hours. */
export default function SalesScreen() {
  const c = useColors();
  const { outlet } = useOutlet();
  const { t } = useT();
  const [range, setRange] = useState(6);
  const [r, setR] = useState<SalesSummary | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);
  const [ahead, setAhead] = useState<{ o: OutletInsight; slow: string[] } | null>(null);
  const [books, setBooks] = useState<{ pnl: AccountsPnl; cash: number; taxName: string; tax: number } | null>(null);
  const load = useCallback(() => {
    if (!outlet) return;
    setLoading(true);
    api.sales(outlet.id, isoDaysAgo(range), isoDaysAgo(0)).then(x => { setR(x); setError(null); })
      .catch(e => setError(e.message)).finally(() => setLoading(false));
    api.insights().then(x => { const o = x.outlets.find(y => y.outletId === outlet.id); setAhead(o ? { o, slow: x.worst.slice(0, 3).map(w => w.name) } : null); }).catch(() => setAhead(null));
    // The outlet's own books for this financial year (managers only; others get 403 and see nothing).
    if (has(outlet, 'Accounts')) Promise.all([api.accountsPnl(outlet.id), api.accountsCash(outlet.id), api.accountsTax(outlet.id)])
      .then(([pnl, cash, tax]) => setBooks({ pnl, cash: cash.closing, taxName: tax.taxName, tax: tax.net })).catch(() => setBooks(null));
  }, [outlet, range]);
  useEffect(load, [load]);

  const mine = r?.outlets[0];
  const days = r ? [...r.periods].reverse() : [];
  const max = Math.max(...days.map(d => d.outlets[0]?.net ?? 0), 1);
  const busy = r ? [...r.hours].sort((a, b) => b.orders - a.orders).filter(h => h.orders > 0).slice(0, 3) : [];
  const cur = mine?.currency ?? outlet?.currency ?? 'INR';

  return (
    <Screen title={t('Sales')} scroll={false}>
      <ScrollView contentContainerStyle={{ padding: 16, paddingBottom: 32, gap: 12 }} refreshControl={<RefreshControl refreshing={loading} onRefresh={load} />}>
        <Tabs value={range} onChange={setRange} options={RANGES.map(([l, n]) => [n, t(l)])} />
        {error && <Text style={{ color: c.bad }}>{error}</Text>}
        {r && mine && (
          <>
            <Text style={{ color: c.ink, fontSize: 30, fontWeight: '800' }}>{money(mine.net, cur)}</Text>
            <Text style={{ color: r.netChange === null ? c.mute : r.netChange >= 0 ? c.ok : c.bad }}>
              {r.netChange === null ? t('No sales in the period before to compare') :
                `${r.netChange >= 0 ? '▲' : '▼'} ${t('{n}% on the {days} days before', { n: Math.round(Math.abs(r.netChange) * 100), days: range + 1 })}`}
            </Text>
            <Text style={{ color: c.mute }}>
              {t('{n} orders', { n: mine.orders })} · {t('average {amount}', { amount: money(mine.averageTicket, cur) })} · {t('refunds {amount}', { amount: money(mine.refunds, cur) })} · {t('{n}% of target', { n: Math.round(mine.ofTarget * 100) })}
            </Text>

            <Text style={[s.h, { color: c.ink }]}>{t('Day by day')}</Text>
            {days.map(d => {
              const net = d.outlets[0]?.net ?? 0;
              return (
                <View key={d.start} style={s.dayRow} accessible accessibilityLabel={`${d.label}: ${money(net, cur)}, ${t('{n} orders', { n: d.orders })}`}>
                  <Text style={{ color: c.ink, width: 86 }}>{d.label}</Text>
                  <View style={[s.track, { backgroundColor: c.line }]}>
                    <View style={{ width: `${(net / max) * 100}%`, height: '100%', backgroundColor: c.red, borderRadius: 4 }} />
                  </View>
                  <Text style={{ color: c.ink, width: 92, textAlign: 'right', fontVariant: ['tabular-nums'] }}>{money(net, cur)}</Text>
                </View>
              );
            })}

            <Text style={[s.h, { color: c.ink }]}>{t('Best sellers')}</Text>
            {r.topItems.slice(0, 5).map(i => (
              <View key={i.name} style={[s.line, { borderColor: c.line }]}>
                <Text style={{ color: c.ink, flex: 1 }}>{i.name}</Text>
                <Text style={{ color: c.ink }}>{t('{n} sold', { n: i.quantity })}</Text>
              </View>
            ))}
            {ahead && ahead.o.forecast.some(f => f.sales !== null) && <>
              <Text style={[s.h, { color: c.ink }]}>{t('Next 7 days (forecast)')}</Text>
              {ahead.o.forecast.map(f => (
                <View key={f.date} style={[s.line, { borderColor: c.line }]}>
                  <Text style={{ color: c.ink, width: 60 }}>{f.weekday}</Text>
                  <Text style={{ color: c.ink, flex: 1 }}>{f.sales === null ? '—' : money(f.sales, cur)}</Text>
                  <Text style={{ color: c.mute }}>{f.low !== null && f.high !== null ? `${money(f.low, cur)}–${money(f.high, cur)}` : ''}</Text>
                </View>
              ))}
              <Text style={{ color: c.mute }}>{t('From the same weekday over the last 8 weeks, recent weeks counted more.')}</Text>
            </>}
            {ahead && ahead.o.prep.length > 0 && <>
              <Text style={[s.h, { color: c.ink }]}>{t('Prep for tomorrow')}</Text>
              {ahead.o.prep.map(p => (
                <View key={p.menuItemId} style={[s.line, { borderColor: c.line }]}>
                  <Text style={{ color: c.ink, flex: 1 }}>{p.name}</Text>
                  <Text style={{ color: c.ink, fontWeight: '700' }}>{p.quantity}</Text>
                </View>
              ))}
            </>}
            {ahead && ahead.slow.length > 0 && <Text style={{ color: c.mute, marginTop: 8 }}>{t('Slowest dishes: {list}', { list: ahead.slow.join(', ') })}</Text>}
            {books && <>
              <Text style={[s.h, { color: c.ink }]}>{t('Accounts this financial year')}</Text>
              <Text style={{ color: c.mute }}>{t("Since {date}, from the outlet's own books", { date: books.pnl.from })}</Text>
              {([[t('Income'), books.pnl.totalIncome], [t('Expenses'), books.pnl.totalExpenses], [books.pnl.profit >= 0 ? t('Profit') : t('Loss'), books.pnl.profit],
                [t('Cash in till (books)'), books.cash], [t('{tax} to pay', { tax: books.taxName }), books.tax]] as [string, number][]).map(([l, v]) => (
                <View key={l} style={[s.line, { borderColor: c.line }]}>
                  <Text style={{ color: c.ink, flex: 1 }}>{l}</Text>
                  <Text style={{ color: c.ink, fontVariant: ['tabular-nums'] }}>{money(v, books.pnl.currency)}</Text>
                </View>
              ))}
              {books.pnl.foodCostShare !== null && <Text style={{ color: c.mute }}>{t('Food purchases {n}% of sales', { n: Math.round(books.pnl.foodCostShare * 100) })}{books.pnl.labourShare !== null ? ` · ${t('staff and riders {n}%', { n: Math.round(books.pnl.labourShare * 100) })}` : ''}</Text>}
            </>}
            {busy.length > 0 && <>
              <Text style={[s.h, { color: c.ink }]}>{t('Busiest hours')}</Text>
              <Text style={{ color: c.ink }}>{busy.map(h => `${hour(h.hour)} (${t('{n} orders', { n: h.orders })})`).join(' · ')}</Text>
            </>}
          </>
        )}
      </ScrollView>
    </Screen>
  );
}

const s = StyleSheet.create({
  h: { fontSize: 18, fontFamily: fonts.bold, marginTop: 12 },
  dayRow: { flexDirection: 'row', alignItems: 'center', gap: 8, minHeight: 32 },
  track: { flex: 1, height: 16, borderRadius: 4, overflow: 'hidden' },
  line: { flexDirection: 'row', paddingVertical: 8, borderBottomWidth: 1 },
});
