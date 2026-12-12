import { useCallback, useEffect, useState } from 'react';
import { Alert, Pressable, StyleSheet, Text, TextInput, View } from 'react-native';
import { Btn } from '@/components/screen';
import { api, money, PAY_METHODS, type PayLine, type PayrollSettings, type PayRun } from '@/lib/api';
import { useOutlet } from '@/lib/outlet';
import { useColors } from '@/lib/theme';

const pad = (n: number) => String(n).padStart(2, '0');
const firstOf = (d: Date) => `${d.getFullYear()}-${pad(d.getMonth() + 1)}-01`;
const shift = (iso: string, n: number) => { const d = new Date(iso + 'T00:00:00'); d.setMonth(d.getMonth() + n); return firstOf(d); };
const monthName = (iso: string) => new Date(iso + 'T00:00:00').toLocaleDateString('en-IN', { month: 'long', year: 'numeric' });
const pct = (v: number) => `${Math.round(v * 10000) / 100}%`;

/** Monthly pay worked out from clock-ins: overtime, fund contributions, bonus and advances, then made final and paid. */
export function PayrollPanel() {
  const c = useColors();
  const { outlet } = useOutlet();
  const thisMonth = firstOf(new Date());
  const [month, setMonth] = useState(shift(thisMonth, -1));
  const [run, setRun] = useState<PayRun | null>(null);
  const [open, setOpen] = useState<number | null>(null);
  const [terms, setTerms] = useState<PayrollSettings | null>(null);
  const [showTerms, setShowTerms] = useState(false);

  const load = useCallback(() => {
    if (!outlet) return;
    api.payRun(outlet.id, month).then(setRun).catch(e => Alert.alert('Payroll', e.message));
    api.payrollTerms(outlet.id).then(setTerms).catch(() => {});
  }, [outlet, month]);
  useEffect(load, [load]);

  const act = async (f: () => Promise<PayRun>) => {
    try { setRun(await f()); } catch (e) { Alert.alert('Payroll', e instanceof Error ? e.message : String(e)); }
  };
  const finalize = () => Alert.alert(`Make ${monthName(month)} final?`, 'Pay and clock records for the month can no longer change. Staff then see their payslips.', [
    { text: 'Not yet', style: 'cancel' },
    { text: 'Make final', onPress: () => act(() => api.finalizePayRun(outlet!.id, run!.id)) },
  ]);

  return (
      <View style={{ gap: 10 }}>
        <View style={s.row}>
          <Btn small label="‹" onPress={() => setMonth(shift(month, -1))} />
          <Text style={{ color: c.ink, fontWeight: '700', fontSize: 18, flex: 1, textAlign: 'center' }}>{monthName(month)}</Text>
          <Btn small label="›" disabled={month >= thisMonth} onPress={() => setMonth(shift(month, 1))} />
        </View>
        {run && (
          <>
            <View style={[s.box, { borderColor: c.line, backgroundColor: c.card }]}>
              <Text style={{ color: run.status === 'Final' ? c.ok : c.mute, fontWeight: '700' }}>
                {run.status === 'Final' ? `Final${run.unpaid ? ` · ${run.unpaid} not paid yet` : ' · everyone paid'}` : month >= thisMonth ? 'Draft · month still running' : 'Draft · worked out from clock-ins'}
              </Text>
              <View style={s.row}><Text style={[s.k, { color: c.mute }]}>Take-home pay</Text><Text style={{ color: c.ink, fontWeight: '700' }}>{money(run.net, run.currency)}</Text></View>
              <View style={s.row}><Text style={[s.k, { color: c.mute }]}>Employer funds</Text><Text style={{ color: c.ink }}>{money(run.employerContributions, run.currency)}</Text></View>
              <View style={s.row}><Text style={[s.k, { color: c.mute }]}>Total cost</Text><Text style={{ color: c.ink }}>{money(run.employerCost, run.currency)}</Text></View>
            </View>
            {run.warnings.map(w => <Text key={w} style={{ color: c.bad }}>⚠ {w}</Text>)}
            {run.lines.length === 0 && <Text style={{ color: c.mute }}>No clock-ins or salaried staff this month.</Text>}
            {run.lines.map(l => (
              <Line key={l.id} l={l} run={run} open={open === l.id} onToggle={() => setOpen(open === l.id ? null : l.id)}
                onEdit={b => act(() => api.editPayLine(outlet!.id, run.id, l.id, b))}
                onPaid={m => act(() => api.payLinePaid(outlet!.id, run.id, l.id, m))} />
            ))}
            {run.status === 'Draft' && (
              <View style={s.row}>
                <Btn label="Work out again" onPress={load} />
                <View style={{ flex: 1 }}><Btn primary label="Make final" disabled={month >= thisMonth || run.lines.length === 0} onPress={finalize} /></View>
              </View>
            )}
          </>
        )}
        {terms && (
          <View style={{ marginTop: 12, gap: 8 }}>
            <Pressable onPress={() => setShowTerms(!showTerms)} accessibilityRole="button">
              <Text style={{ color: c.ink, fontSize: 18, fontWeight: '700' }}>Pay rules {showTerms ? '▾' : '▸'}</Text>
            </Pressable>
            <Text style={{ color: c.mute }}>
              Overtime after {terms.terms.dayHours} h a day or {terms.terms.weekHours} h a week, at {terms.terms.overtimeRate}×.{' '}
              {terms.terms.contributions.map(x => `${x.name} ${pct(x.employeePct)} + ${pct(x.employerPct)}`).join(', ')}.
              {terms.default ? ' These are starting values from national rules; check them with your accountant.' : ''}
            </Text>
            {showTerms && <TermsEditor value={terms} onSaved={t => { setTerms(t); load(); }} />}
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
            {l.role} · {l.daysWorked} days · {l.regularHours} h{l.overtimeHours ? ` + ${l.overtimeHours} h overtime` : ''}
            {l.paidAt ? ` · paid by ${l.paidMethod}` : ''}
          </Text>
        </View>
        <Text style={{ color: c.ink, fontWeight: '700', fontSize: 16 }}>{m(l.net)}</Text>
      </Pressable>
      {open && (
        <View style={{ gap: 4 }}>
          {row(l.monthlySalary ? 'Salary' : `Regular (${m(l.hourlyRate)}/h)`, m(l.regularPay))}
          {l.overtimePay > 0 && row(`Overtime at ${run.terms.overtimeRate}×`, m(l.overtimePay))}
          {l.bonus > 0 && row('Bonus', m(l.bonus))}
          {row('Gross', m(l.gross))}
          {l.contributions.map(x => row(`${x.name} (staff / employer)`, `−${m(x.employee)} / ${m(x.employer)}`))}
          {l.advance > 0 && row('Advance', `−${m(l.advance)}`)}
          {row('Take-home', m(l.net))}
          {l.note && <Text style={{ color: c.mute }}>{l.note}</Text>}
          {run.status === 'Draft' && (
            <View style={{ gap: 8, marginTop: 8 }}>
              <View style={s.row}>
                <TextInput style={[input, { flex: 1, minWidth: 0 }]} value={bonus} onChangeText={setBonus} keyboardType="decimal-pad" placeholder="Bonus" placeholderTextColor={c.mute} accessibilityLabel="Bonus" />
                <TextInput style={[input, { flex: 1, minWidth: 0 }]} value={advance} onChangeText={setAdvance} keyboardType="decimal-pad" placeholder="Advance" placeholderTextColor={c.mute} accessibilityLabel="Advance" />
              </View>
              <TextInput style={input} value={note} onChangeText={setNote} placeholder="Note, e.g. Dashain bonus" placeholderTextColor={c.mute} accessibilityLabel="Note" />
              <Btn small label="Save bonus and advance" onPress={() => onEdit({ bonus: Number(bonus) || 0, advance: Number(advance) || 0, note: note.trim() || null })} />
            </View>
          )}
          {run.status === 'Final' && !l.paidAt && (
            <View style={{ gap: 6, marginTop: 8 }}>
              <Text style={{ color: c.ink, fontWeight: '600' }}>Mark paid by</Text>
              <View style={[s.row, { flexWrap: 'wrap' }]}>
                {PAY_METHODS.map(x => <Btn key={x} small label={x} onPress={() => onPaid(x)} />)}
              </View>
              <Text style={{ color: c.mute, fontSize: 13 }}>This records the payment; no money is sent from the app.</Text>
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
  const t = value.terms;
  const [day, setDay] = useState(String(t.dayHours));
  const [week, setWeek] = useState(String(t.weekHours));
  const [rate, setRate] = useState(String(t.overtimeRate));
  const [radius, setRadius] = useState(String(value.clockRadiusM));
  const [funds, setFunds] = useState(t.contributions.map(f => ({ ...f, emp: String(f.employeePct * 100), er: String(f.employerPct * 100),
    cap: f.wageCap ? String(f.wageCap) : '', upTo: f.onlyUpTo ? String(f.onlyUpTo) : '' })));
  const input = [s.input, { borderColor: c.line, color: c.ink, backgroundColor: c.card }];
  const save = async () => {
    try {
      onSaved(await api.savePayrollTerms(outlet!.id, {
        clockRadiusM: Number(radius) || 0,
        terms: { dayHours: Number(day), weekHours: Number(week), overtimeRate: Number(rate), salaryHours: t.salaryHours,
          contributions: funds.filter(f => f.name.trim()).map(f => ({ name: f.name.trim(), employeePct: (Number(f.emp) || 0) / 100, employerPct: (Number(f.er) || 0) / 100,
            wageCap: f.cap ? Number(f.cap) : null, onlyUpTo: f.upTo ? Number(f.upTo) : null })) },
      }));
      Alert.alert('Saved', 'Draft months use the new rules when worked out again.');
    } catch (e) { Alert.alert('Not saved', e instanceof Error ? e.message : String(e)); }
  };
  const field = (label: string, v: string, set: (x: string) => void) => (
    <View style={s.row}><Text style={[s.k, { color: c.ink }]}>{label}</Text>
      <TextInput style={[input, { width: 110 }]} value={v} onChangeText={set} keyboardType="decimal-pad" accessibilityLabel={label} /></View>
  );
  return (
    <View style={{ gap: 8 }}>
      {field('Hours a day before overtime', day, setDay)}
      {field('Hours a week before overtime', week, setWeek)}
      {field('Overtime rate (×)', rate, setRate)}
      {field('Clock-in distance (m, 0 = off)', radius, setRadius)}
      <Text style={{ color: c.ink, fontWeight: '700', marginTop: 6 }}>Funds</Text>
      {funds.map((f, i) => (
        <View key={i} style={{ gap: 6 }}>
          <View style={s.row}>
            <TextInput style={[input, { flex: 1, minWidth: 0 }]} value={f.name} onChangeText={v => setFunds(funds.map((x, j) => j === i ? { ...x, name: v } : x))} placeholder="Name" placeholderTextColor={c.mute} accessibilityLabel="Fund name" />
            <TextInput style={[input, { width: 80 }]} value={f.emp} onChangeText={v => setFunds(funds.map((x, j) => j === i ? { ...x, emp: v } : x))} keyboardType="decimal-pad" placeholder="Staff %" placeholderTextColor={c.mute} accessibilityLabel="Staff share percent" />
            <TextInput style={[input, { width: 80 }]} value={f.er} onChangeText={v => setFunds(funds.map((x, j) => j === i ? { ...x, er: v } : x))} keyboardType="decimal-pad" placeholder="Employer %" placeholderTextColor={c.mute} accessibilityLabel="Employer share percent" />
          </View>
          <View style={s.row}>
            <TextInput style={[input, { flex: 1, minWidth: 0 }]} value={f.cap} onChangeText={v => setFunds(funds.map((x, j) => j === i ? { ...x, cap: v } : x))} keyboardType="decimal-pad" placeholder="Wage cap (optional)" placeholderTextColor={c.mute} accessibilityLabel="Wage cap" />
            <TextInput style={[input, { flex: 1, minWidth: 0 }]} value={f.upTo} onChangeText={v => setFunds(funds.map((x, j) => j === i ? { ...x, upTo: v } : x))} keyboardType="decimal-pad" placeholder="Only if pay up to (optional)" placeholderTextColor={c.mute} accessibilityLabel="Only for pay up to" />
          </View>
        </View>
      ))}
      <Text style={{ color: c.mute, fontSize: 13 }}>Shares are a percent of regular pay. Clear a name to remove a fund.</Text>
      <View style={s.row}>
        {funds.length < 5 && <Btn small label="Add a fund" onPress={() => setFunds([...funds, { name: '', employeePct: 0, employerPct: 0, wageCap: null, onlyUpTo: null, emp: '', er: '', cap: '', upTo: '' }])} />}
        <View style={{ flex: 1 }}><Btn primary label="Save rules" onPress={save} /></View>
      </View>
    </View>
  );
}

const s = StyleSheet.create({
  row: { flexDirection: 'row', alignItems: 'center', gap: 8 },
  k: { flex: 1 },
  box: { borderWidth: 1, borderRadius: 12, padding: 14, gap: 6 },
  input: { minHeight: 44, borderWidth: 1, borderRadius: 10, paddingHorizontal: 12, fontSize: 16 },
});
