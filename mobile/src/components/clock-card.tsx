import { useCallback, useEffect, useState } from 'react';
import { Alert, Pressable, StyleSheet, View } from 'react-native';
import { Text } from '@/components/text';
import * as Location from 'expo-location';
import { Btn } from '@/components/screen';
import { api, money, type MyClock, type Payslip } from '@/lib/api';
import { useT } from '@/lib/i18n';
import { radius, useColors } from '@/lib/theme';

const time = (iso: string) => new Date(iso).toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' });
const monthName = (iso: string) => new Date(iso + 'T00:00:00').toLocaleDateString('en-IN', { month: 'long', year: 'numeric' });

/** Where the phone is, or null when location is off or refused. */
async function here(): Promise<{ latitude: number; longitude: number; accuracy: number | null } | null> {
  try {
    const perm = await Location.requestForegroundPermissionsAsync();
    if (perm.status !== 'granted') return null;
    const p = await Location.getCurrentPositionAsync({ accuracy: Location.Accuracy.High });
    return { latitude: p.coords.latitude, longitude: p.coords.longitude, accuracy: p.coords.accuracy };
  } catch { return null; }
}

/** Clock in and out on your own phone, and see your payslips. Shown at the top of the Rota tab once a manager links your sign-in. */
export function ClockCard() {
  const c = useColors();
  const { t } = useT();
  const [me, setMe] = useState<MyClock | null>(null);
  const [busy, setBusy] = useState(false);
  const [slips, setSlips] = useState<Payslip[]>([]);
  const [open, setOpen] = useState<number | null>(null);
  const load = useCallback(() => {
    api.myClock().then(setMe).catch(() => {});
    api.myPayslips().then(setSlips).catch(() => {});
  }, []);
  useEffect(load, [load]);

  if (!me) return null;
  if (!me.linked) return (
    <View style={[s.card, { borderColor: c.line, backgroundColor: c.card }]}>
      <Text style={{ color: c.mute }}>{t('Ask your manager to link your sign-in so you can clock in on this phone.')}</Text>
    </View>
  );

  const go = async () => {
    setBusy(true);
    try {
      const at = await here();
      await api.clockMe(me.clockedIn ? 'out' : 'in', at);
      load();
    } catch (e) {
      Alert.alert(me.clockedIn ? t('Clock out') : t('Clock in'), e instanceof Error ? e.message : String(e));
    } finally { setBusy(false); }
  };

  return (
    <View style={{ gap: 10 }}>
      <View style={[s.card, { borderColor: me.clockedIn ? c.ok : c.line, backgroundColor: c.card }]}>
        <Text style={{ color: c.ink, fontSize: 18, fontWeight: '700' }}>
          {me.clockedIn ? t('Clocked in since {time}', { time: time(me.since!) }) : t('Not clocked in')}
        </Text>
        {me.today && <Text style={{ color: c.mute }}>{t("Today's shift: {start}–{end}", { start: me.today.start.slice(0, 5), end: me.today.end.slice(0, 5) })}</Text>}
        <Text style={{ color: c.mute }}>{t('{hours} hours this week', { hours: me.weekHours })}</Text>
        <Btn primary={!me.clockedIn} disabled={busy} label={busy ? t('Checking where you are…') : me.clockedIn ? t('Clock out') : t('Clock in')} onPress={go} />
        {me.outletOnMap && me.radiusM > 0 && !me.clockedIn &&
          <Text style={{ color: c.mute, fontSize: 13 }}>{t('Clock in at the outlet, within {m} m. Your phone shares its location only when you tap.', { m: me.radiusM })}</Text>}
      </View>
      {slips.length > 0 && (
        <View style={[s.card, { borderColor: c.line, backgroundColor: c.card }]}>
          <Text style={{ color: c.ink, fontSize: 16, fontWeight: '700' }}>{t('My payslips')}</Text>
          {slips.map(p => (
            <Pressable key={p.id} onPress={() => setOpen(open === p.id ? null : p.id)} accessibilityRole="button" style={{ paddingVertical: 8, gap: 4 }}>
              <View style={{ flexDirection: 'row' }}>
                <Text style={{ color: c.ink, flex: 1 }}>{monthName(p.month)}</Text>
                <Text style={{ color: c.ink, fontWeight: '700' }}>{money(p.line.net, p.currency)}</Text>
              </View>
              <Text style={{ color: p.line.paidAt ? c.ok : c.mute, fontSize: 13 }}>
                {p.line.paidAt ? t('Paid by {method}', { method: p.line.paidMethod ?? '' }) : t('Not paid yet')}
              </Text>
              {open === p.id && <Slip p={p} />}
            </Pressable>
          ))}
        </View>
      )}
    </View>
  );
}

function Slip({ p }: { p: Payslip }) {
  const c = useColors();
  const { t } = useT();
  const l = p.line;
  const row = (label: string, v: number, minus = false) => (
    <View key={label} style={{ flexDirection: 'row' }}>
      <Text style={{ color: c.mute, flex: 1 }}>{label}</Text>
      <Text style={{ color: c.ink }}>{minus ? '− ' : ''}{money(v, p.currency)}</Text>
    </View>
  );
  return (
    <View style={{ gap: 2, marginTop: 4 }}>
      <Text style={{ color: c.mute }}>{t('{days} days · {reg} h regular · {ot} h overtime', { days: l.daysWorked, reg: l.regularHours, ot: l.overtimeHours })}</Text>
      {row(l.monthlySalary ? t('Salary') : t('Regular pay'), l.regularPay)}
      {l.overtimePay > 0 && row(t('Overtime'), l.overtimePay)}
      {l.bonus > 0 && row(t('Bonus'), l.bonus)}
      {row(t('Gross pay'), l.gross)}
      {l.contributions.map(x => row(x.name, x.employee, true))}
      {l.advance > 0 && row(t('Advance'), l.advance, true)}
      {row(t('Net pay'), l.net)}
      {l.note && <Text style={{ color: c.mute }}>{l.note}</Text>}
    </View>
  );
}

const s = StyleSheet.create({
  card: { borderWidth: 1, borderRadius: radius.card, padding: 16, gap: 8 },
});
