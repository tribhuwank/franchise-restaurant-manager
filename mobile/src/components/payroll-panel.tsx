import { useCallback, useEffect, useState } from 'react';
import { Alert, Pressable, StyleSheet, View } from 'react-native';
import { Text, TextInput } from '@/components/text';
import { Btn } from '@/components/screen';
import { api, money, PAY_METHODS, type PayLine, type PayrollSettings, type PayRun } from '@/lib/api';
import { dateLocale, useT } from '@/lib/i18n';
import { useOutlet } from '@/lib/outlet';
import { radius, useColors } from '@/lib/theme';

const pad = (n: number) => String(n).padStart(2, '0');
const firstOf = (d: Date) => `${d.getFullYear()}-${pad(d.getMonth() + 1)}-01`;
const shift = (iso: string, n: number) => { const d = new Date(iso + 'T00:00:00'); d.setMonth(d.getMonth() + n); return firstOf(d); };
const monthName = (iso: string, lang = 'en') => new Date(iso + 'T00:00:00').toLocaleDateString(dateLocale(lang), { month: 'long', year: 'numeric' });
const pct = (v: number) => `${Math.round(v * 10000) / 100}%`;

/** Monthly pay worked out from clock-ins: overtime, fund contributions, bonus and advances, then made final and paid. */
export function PayrollPanel() {
  const c = useColors();
  const { outlet } = useOutlet();
  const { t, lang } = useT();
  const thisMonth = firstOf(new Date());
  const [month, setMonth] = useState(shift(thisMonth, -1));
  const [run, setRun] = useState<PayRun | null>(null);
  const [open, setOpen] = useState<number | null>(null);
  const [terms, setTerms] = useState<PayrollSettings | null>(null);
  const [showTerms, setShowTerms] = useState(false);

  const load = useCallback(() => {
    if (!outlet) return;
    api.payRun(outlet.id, month).then(setRun).catch(e => Alert.alert(t('Payroll'), e.message));
    api.payrollTerms(outlet.id).then(setTerms).catch(() => {});
  }, [outlet, month]);
  useEffect(load, [load]);

  const act = async (f: () => Promise<PayRun>) => {
    try { setRun(await f()); } catch (e) { Alert.alert(t('Payroll'), e instanceof Error ? e.message : String(e)); }
  };
  const finalize = () => Alert.alert(t('Make {month} final?', { month: monthName(month, lang) }), t('Pay and clock records for the month can no longer change. Staff then see their payslips.'), [
    { text: t('Not yet'), style: 'cancel' },
    { text: t('Make final'), onPress: () => act(() => api.finalizePayRun(outlet!.id, run!.id)) },
  ]);

  return (
      <View style={{ gap: 10 }}>
        <View style={s.row}>
          <Btn small label="‹" onPress={() => setMonth(shift(month, -1))} />
          <Text style={{ color: c.ink, fontWeight: '700', fontSize: 18, flex: 1, textAlign: 'center' }}>{monthName(month, lang)}</Text>
          <Btn small label="›" disabled={month >= thisMonth} onPress={() => setMonth(shift(month, 1))} />
        </View>
        {run && (
          <>
            <View style={[s.box, { borderColor: c.line, backgroundColor: c.card }]}>
              <Text style={{ color: run.status === 'Final' ? c.ok : c.mute, fontWeight: '700' }}>
                {run.status === 'Final' ? `${t('Final')} · ${run.unpaid ? t('{n} not paid yet', { n: run.unpaid }) : t('everyone paid')}` : month >= thisMonth ? t('Draft · month still running') : t('Draft · worked out from clock-ins')}
              </Text>
              <View style={s.row}><Text style={[s.k, { color: c.mute }]}>{t('Take-home pay')}</Text><Text style={{ color: c.ink, fontWeight: '700' }}>{money(run.net, run.currency)}</Text></View>
              <View style={s.row}><Text style={[s.k, { color: c.mute }]}>{t('Employer funds')}</Text><Text style={{ color: c.ink }}>{money(run.employerContributions, run.currency)}</Text></View>
              <View style={s.row}><Text style={[s.k, { color: c.mute }]}>{t('Total cost')}</Text><Text style={{ color: c.ink }}>{money(run.employerCost, run.currency)}</Text></View>
            </View>
            {run.warnings.map(w => <Text key={w} style={{ color: c.bad }}>⚠ {w}</Text>)}
            {run.lines.length === 0 && <Text style={{ color: c.mute }}>{t('No clock-ins or salaried staff this month.')}</Text>}
            {run.lines.map(l => (
              <Line key={l.id} l={l} run={run} open={open === l.id} onToggle={() => setOpen(open === l.id ? null : l.id)}
                onEdit={b => act(() => api.editPayLine(outlet!.id, run.id, l.id, b))}
                onPaid={m => act(() => api.payLinePaid(outlet!.id, run.id, l.id, m))} />
            ))}
            {run.status === 'Draft' && (
              <View style={s.row}>
                <Btn label={t('Work out again')} onPress={load} />
                <View style={{ flex: 1 }}><Btn primary label={t('Make final')} disabled={month >= thisMonth || run.lines.length === 0} onPress={finalize} /></View>
              </View>
            )}
          </>
        )}
        {terms && (
          <View style={{ marginTop: 12, gap: 8 }}>
            <Pressable onPress={() => setShowTerms(!showTerms)} accessibilityRole="button">
              <Text style={{ color: c.ink, fontSize: 18, fontWeight: '700' }}>{t('Pay rules')} {showTerms ? '▾' : '▸'}</Text>
            </Pressable>
            <Text style={{ color: c.mute }}>
              {t('Overtime after {day} h a day or {week} h a week, at {rate}×.', { day: terms.terms.dayHours, week: terms.terms.weekHours, rate: terms.terms.overtimeRate })}{' '}
              {terms.terms.contributions.map(x => `${x.name} ${pct(x.employeePct)} + ${pct(x.employerPct)}`).join(', ')}.
              {terms.default ? ` ${t('These are starting values from national rules; check them with your accountant.')}` : ''}
            </Text>
            {showTerms && <TermsEditor value={terms} onSaved={x => { setTerms(x); load(); }} />}
          </View>
        )}
      </View>
  );
}

function Line({ l, run, open, onToggle, onEdit, onPaid }: {
  l: PayLine; run: PayRun; open: boolean; onToggle: () => void;
  onEdit: (b: { bonus: number; advance: number; note: string | null }) => void; onPaid: (method: string) => void;
}) {
  const c = useColors();
  const { t } = useT();
  const [bonus, setBonus] = useState(String(l.bonus || ''));
  const [advance, setAdvance] = useState(String(l.advance || ''));
  const [note, setNote] = useState(l.note ?? '');
  const m = (v: number) => money(v, run.currency);
  const row = (k: string, v: string) => <View key={k} style={s.row}><Text style={[s.k, { color: c.mute }]}>{k}</Text><Text style={{ color: c.ink }}>{v}</Text></View>;
  const input = [s.input, { borderColor: c.line, color: c.ink, backgroundColor: c.card }];
  return (
    <View style={[s.box, { borderColor: l.openClocks ? c.bad : c.line, backgroundColor: c.card }]}>
      <Pressable onPress={onToggle} accessibilityRole="button" style={s.row}>
        <View style={{ flex: 1 }}>
          <Text style={{ color: c.ink, fontWeight: '700', fontSize: 16 }}>{l.name}</Text>
          <Text style={{ color: c.mute, fontSize: 13 }}>
            {t(l.role)} · {t('{n} days', { n: l.daysWorked })} · {l.regularHours} h{l.overtimeHours ? ` + ${t('{n} h overtime', { n: l.overtimeHours })}` : ''}
            {l.paidAt ? ` · ${t('paid by {method}', { method: t(l.paidMethod ?? '') })}` : ''}
          </Text>
        </View>
        <Text style={{ color: c.ink, fontWeight: '700', fontSize: 16 }}>{m(l.net)}</Text>
      </Pressable>
      {open && (
        <View style={{ gap: 4 }}>
          {row(l.monthlySalary ? t('Salary') : t('Regular ({rate}/h)', { rate: m(l.hourlyRate) }), m(l.regularPay))}
          {l.overtimePay > 0 && row(t('Overtime at {rate}×', { rate: run.terms.overtimeRate }), m(l.overtimePay))}
          {l.bonus > 0 && row(t('Bonus'), m(l.bonus))}
          {row(t('Gross'), m(l.gross))}
          {l.contributions.map(x => row(`${x.name} (${t('staff / employer')})`, `−${m(x.employee)} / ${m(x.employer)}`))}
          {l.advance > 0 && row(t('Advance'), `−${m(l.advance)}`)}
          {row(t('Take-home'), m(l.net))}
          {l.note && <Text style={{ color: c.mute }}>{l.note}</Text>}
          {run.status === 'Draft' && (
            <View style={{ gap: 8, marginTop: 8 }}>
              <View style={s.row}>
                <TextInput style={[input, { flex: 1, minWidth: 0 }]} value={bonus} onChangeText={setBonus} keyboardType="decimal-pad" placeholder={t('Bonus')} placeholderTextColor={c.mute} accessibilityLabel={t('Bonus')} />
                <TextInput style={[input, { flex: 1, minWidth: 0 }]} value={advance} onChangeText={setAdvance} keyboardType="decimal-pad" placeholder={t('Advance')} placeholderTextColor={c.mute} accessibilityLabel={t('Advance')} />
              </View>
              <TextInput style={input} value={note} onChangeText={setNote} placeholder={t('Note, e.g. Dashain bonus')} placeholderTextColor={c.mute} accessibilityLabel={t('Note')} />
              <Btn small label={t('Save bonus and advance')} onPress={() => onEdit({ bonus: Number(bonus) || 0, advance: Number(advance) || 0, note: note.trim() || null })} />
            </View>
          )}
          {run.status === 'Final' && !l.paidAt && (
            <View style={{ gap: 6, marginTop: 8 }}>
              <Text style={{ color: c.ink, fontWeight: '600' }}>{t('Mark paid by')}</Text>
              <View style={[s.row, { flexWrap: 'wrap' }]}>
                {PAY_METHODS.map(x => <Btn key={x} small label={t(x)} onPress={() => onPaid(x)} />)}
              </View>
              <Text style={{ color: c.mute, fontSize: 13 }}>{t('This records the payment; no money is sent from the app.')}</Text>
            </View>
          )}
        </View>
      )}
    </View>
  );
}

function TermsEditor({ value, onSaved }: { value: PayrollSettings; onSaved: (t: PayrollSettings) => void }) {
  const c = useColors();
  const { outlet } = useOutlet();
  const { t } = useT();
  const tm = value.terms;
  const [day, setDay] = useState(String(tm.dayHours));
  const [week, setWeek] = useState(String(tm.weekHours));
  const [rate, setRate] = useState(String(tm.overtimeRate));
  const [radius, setRadius] = useState(String(value.clockRadiusM));
  const [funds, setFunds] = useState(tm.contributions.map(f => ({ ...f, emp: String(f.employeePct * 100), er: String(f.employerPct * 100),
    cap: f.wageCap ? String(f.wageCap) : '', upTo: f.onlyUpTo ? String(f.onlyUpTo) : '' })));
  const input = [s.input, { borderColor: c.line, color: c.ink, backgroundColor: c.card }];
  const save = async () => {
    try {
      onSaved(await api.savePayrollTerms(outlet!.id, {
        clockRadiusM: Number(radius) || 0,
        terms: { dayHours: Number(day), weekHours: Number(week), overtimeRate: Number(rate), salaryHours: tm.salaryHours,
          contributions: funds.filter(f => f.name.trim()).map(f => ({ name: f.name.trim(), employeePct: (Number(f.emp) || 0) / 100, employerPct: (Number(f.er) || 0) / 100,
            wageCap: f.cap ? Number(f.cap) : null, onlyUpTo: f.upTo ? Number(f.upTo) : null })) },
      }));
      Alert.alert(t('Saved'), t('Draft months use the new rules when worked out again.'));
    } catch (e) { Alert.alert(t('Not saved'), e instanceof Error ? e.message : String(e)); }
  };
  const field = (label: string, v: string, set: (x: string) => void) => (
    <View style={s.row}><Text style={[s.k, { color: c.ink }]}>{t(label)}</Text>
      <TextInput style={[input, { width: 110 }]} value={v} onChangeText={set} keyboardType="decimal-pad" accessibilityLabel={t(label)} /></View>
  );
  return (
    <View style={{ gap: 8 }}>
      {field('Hours a day before overtime', day, setDay)}
      {field('Hours a week before overtime', week, setWeek)}
      {field('Overtime rate (×)', rate, setRate)}
      {field('Clock-in distance (m, 0 = off)', radius, setRadius)}
      <Text style={{ color: c.ink, fontWeight: '700', marginTop: 6 }}>{t('Funds')}</Text>
      {funds.map((f, i) => (
        <View key={i} style={{ gap: 6 }}>
          <View style={s.row}>
            <TextInput style={[input, { flex: 1, minWidth: 0 }]} value={f.name} onChangeText={v => setFunds(funds.map((x, j) => j === i ? { ...x, name: v } : x))} placeholder={t('Name')} placeholderTextColor={c.mute} accessibilityLabel={t('Fund name')} />
            <TextInput style={[input, { width: 80 }]} value={f.emp} onChangeText={v => setFunds(funds.map((x, j) => j === i ? { ...x, emp: v } : x))} keyboardType="decimal-pad" placeholder={t('Staff %')} placeholderTextColor={c.mute} accessibilityLabel={t('Staff %')} />
            <TextInput style={[input, { width: 80 }]} value={f.er} onChangeText={v => setFunds(funds.map((x, j) => j === i ? { ...x, er: v } : x))} keyboardType="decimal-pad" placeholder={t('Employer %')} placeholderTextColor={c.mute} accessibilityLabel={t('Employer %')} />
          </View>
          <View style={s.row}>
            <TextInput style={[input, { flex: 1, minWidth: 0 }]} value={f.cap} onChangeText={v => setFunds(funds.map((x, j) => j === i ? { ...x, cap: v } : x))} keyboardType="decimal-pad" placeholder={t('Wage cap (optional)')} placeholderTextColor={c.mute} accessibilityLabel={t('Wage cap (optional)')} />
            <TextInput style={[input, { flex: 1, minWidth: 0 }]} value={f.upTo} onChangeText={v => setFunds(funds.map((x, j) => j === i ? { ...x, upTo: v } : x))} keyboardType="decimal-pad" placeholder={t('Only if pay up to (optional)')} placeholderTextColor={c.mute} accessibilityLabel={t('Only if pay up to (optional)')} />
          </View>
        </View>
      ))}
      <Text style={{ color: c.mute, fontSize: 13 }}>{t('Shares are a percent of regular pay. Clear a name to remove a fund.')}</Text>
      <View style={s.row}>
        {funds.length < 5 && <Btn small label={t('Add a fund')} onPress={() => setFunds([...funds, { name: '', employeePct: 0, employerPct: 0, wageCap: null, onlyUpTo: null, emp: '', er: '', cap: '', upTo: '' }])} />}
        <View style={{ flex: 1 }}><Btn primary label={t('Save rules')} onPress={save} /></View>
      </View>
    </View>
  );
}

const s = StyleSheet.create({
  row: { flexDirection: 'row', alignItems: 'center', gap: 8 },
  k: { flex: 1 },
  box: { borderWidth: 1, borderRadius: radius.card, padding: 16, gap: 6 },
  input: { minHeight: 48, borderWidth: 1, borderRadius: radius.control, paddingHorizontal: 12, fontSize: 16 },
});
