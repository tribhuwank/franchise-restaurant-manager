import { useCallback, useEffect, useState } from 'react';
import { Alert, StyleSheet, View } from 'react-native';
import { Switch } from '@/components/switch';
import { Text, TextInput } from '@/components/text';
import { Btn, Choice, Screen, Tabs } from '@/components/screen';
import { ClockSheet, StaffEditor } from '@/components/staff-sheets';
import { PayrollPanel } from '@/components/payroll-panel';
import { api, money, type Role, type Staff, type User } from '@/lib/api';
import { useT } from '@/lib/i18n';
import { has, rolesToGive } from '@/lib/nav';
import { useSession } from '@/lib/session';
import { useOutlet } from '@/lib/outlet';
import { radius, useColors } from '@/lib/theme';

export default function StaffScreen() {
  const c = useColors();
  const { outlet } = useOutlet();
  const { t } = useT();
  const hhmm = (iso: string) => new Date(iso).toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' });
  const [staff, setStaff] = useState<Staff[]>([]);
  const load = useCallback(() => { if (outlet) api.staff(outlet.id).then(setStaff).catch(() => {}); }, [outlet]);
  useEffect(load, [load]);
  const { user: me } = useSession();
  const [outletAccounts, setOutletAccounts] = useState<User[]>([]);
  const accounts = outletAccounts.filter(x => x.id !== me?.id);
  const loadAccounts = useCallback(() => { api.users().then(u => setOutletAccounts(u.filter(x => x.outletId === outlet?.id))).catch(() => {}); }, [outlet]);
  useEffect(loadAccounts, [loadAccounts]);
  // A new sign-in for someone at the outlet. They choose their own password the first time they sign in.
  const [adding, setAdding] = useState<{ displayName: string; username: string; password: string; phone: string; role: Role | null } | null>(null);
  const [phoneFor, setPhoneFor] = useState<{ id: number; value: string } | null>(null);
  const [roleFor, setRoleFor] = useState<number | null>(null);
  const changeRole = async (u: User, role: Role) => {
    if (role === u.role) { setRoleFor(null); return; }
    try { await api.setUserRole(u.id, role); setRoleFor(null); loadAccounts(); Alert.alert(t('Role changed'), t('{name} is now {role} and has to sign in again.', { name: u.displayName, role: t(role) })); }
    catch (e) { Alert.alert(t('Not saved'), e instanceof Error ? e.message : String(e)); }
  };
  const mine = (u: User) => !['Manager', 'Owner', 'HeadOffice'].includes(u.role) || me?.role === 'Owner' || me?.role === 'HeadOffice';
  async function savePhone() {
    if (!phoneFor) return;
    try { await api.setUserPhone(phoneFor.id, phoneFor.value.trim()); setPhoneFor(null); loadAccounts(); }
    catch (e) { Alert.alert(t('Not saved'), e instanceof Error ? e.message : String(e)); }
  }
  const add = async () => {
    if (!adding?.role || !outlet) return;
    try {
      await api.addUser({ ...adding, role: adding.role, username: adding.username.trim().toLowerCase(), displayName: adding.displayName.trim(), outletId: outlet.id });
      Alert.alert(t('Sign-in added'), t('{name} signs in as {username} with the password you set, then picks their own.', { name: adding.displayName.trim(), username: adding.username.trim().toLowerCase() }));
      setAdding(null);
      loadAccounts();
    } catch (e) { Alert.alert(t('Not added'), e instanceof Error ? e.message : String(e)); }
  };

  // Forgot password: the manager reads out a one-time code; the person types it on the sign-in screen.
  const giveCode = async (u: User) => {
    try {
      const r = await api.resetCode(u.id);
      Alert.alert(t('Reset code for {name}', { name: u.displayName }), `${r.code.slice(0, 4)} ${r.code.slice(4)}\n\n${t('On the sign-in screen they tap "Forgot password?" and enter it with a new password. It works once, until {time}.', { time: hhmm(r.expiresAt) })}`);
    } catch (e) { Alert.alert(t('No code'), e instanceof Error ? e.message : String(e)); }
  };

  const [view, setView] = useState<'people' | 'payroll'>('people');
  const [editing, setEditing] = useState<Staff | null>(null);
  const [clocksOf, setClocksOf] = useState<Staff | null>(null);
  const toggle = async (p: Staff, on: boolean) => {
    await api.clock(outlet!.id, p.id, on ? 'in' : 'out');
    load();
  };

  const shifts = has(outlet, 'Staff');
  const now = new Date();
  const today = `${now.getFullYear()}-${String(now.getMonth() + 1).padStart(2, '0')}-${String(now.getDate()).padStart(2, '0')}`;
  const gone = staff.filter(p => p.leftOn && p.leftOn < today);
  const team = staff.filter(p => !gone.includes(p));
  return (
    <Screen title={t('Staff')}>
      {shifts && <Tabs value={view} onChange={setView} options={[['people', t('People')], ['payroll', t('Payroll')]]} />}
      {shifts && view === 'payroll' ? <PayrollPanel /> : <>
      {shifts && <Text style={{ color: c.mute, marginBottom: 8 }}>{t('{n} of {total} clocked in', { n: team.filter(p => p.clockedIn).length, total: team.length })}</Text>}
      {team.map(p => (
        <View key={p.id} style={[s.row, { backgroundColor: c.card, borderColor: c.line }]}>
          <View style={{ flexGrow: 1, flexBasis: '100%' }}>
            <Text style={{ color: c.ink, fontSize: 16, fontWeight: '600' }}>{p.name}</Text>
            <Text style={{ color: c.mute }}>{t(p.role)} · {p.monthlySalary ? t('{amount} a month', { amount: money(p.monthlySalary, p.currency) }) : t('{amount} an hour', { amount: money(p.hourlyRate, p.currency) })}
              {p.userId ? ` · ${outletAccounts.find(a => a.id === p.userId)?.username ?? t('linked')}` : ''}{shifts && p.since ? ` · ${t('in since {time}', { time: hhmm(p.since) })}` : ''}</Text>
          </View>
          <Btn small label={t('Edit')} onPress={() => setEditing(p)} />
          {shifts && <><Btn small label={t('Clocks')} onPress={() => setClocksOf(p)} />
          <View style={{ flex: 1 }} />
          <Switch value={p.clockedIn} onValueChange={v => toggle(p, v)} accessibilityLabel={t('{name} clocked in', { name: p.name })} /></>}
        </View>
      ))}
      {gone.length > 0 && <Text style={{ color: c.ink, fontSize: 18, fontWeight: '700', marginTop: 16, marginBottom: 8 }}>{t('Left')}</Text>}
      {gone.map(p => (
        <View key={p.id} style={[s.row, { backgroundColor: c.card, borderColor: c.line }]}>
          <View style={{ flex: 1 }}>
            <Text style={{ color: c.ink, fontWeight: '600' }}>{p.name}</Text>
            <Text style={{ color: c.mute }}>{t('Last day {date}', { date: p.leftOn! })}</Text>
          </View>
          <Btn small label={t('Edit')} onPress={() => setEditing(p)} />
        </View>
      ))}
      {editing && outlet && <StaffEditor outletId={outlet.id} person={editing} accounts={outletAccounts}
        linked={staff.filter(x => x.userId !== null).map(x => x.userId!)} onClose={() => setEditing(null)} onSaved={() => { setEditing(null); load(); }} />}
      {clocksOf && outlet && <ClockSheet outletId={outlet.id} person={clocksOf} onClose={() => { setClocksOf(null); load(); }} />}
      {accounts.length > 0 && <Text style={{ color: c.ink, fontSize: 18, fontWeight: '700', marginTop: 24 }}>{t('Sign-in accounts')}</Text>}
      {accounts.map(u => (
        <View key={u.id} style={[s.row, { backgroundColor: c.card, borderColor: c.line }]}>
          <View style={{ flexGrow: 1, flexBasis: '100%' }}>
            <Text style={{ color: c.ink, fontSize: 16, fontWeight: '600' }}>{u.displayName}</Text>
            <Text style={{ color: c.mute }}>{u.username} · {t(u.role)}{u.phone ? ` · ${u.phone}` : ''}{u.active ? '' : ` · ${t('disabled')}`}</Text>
            {phoneFor?.id === u.id && (
              <View style={{ flexDirection: 'row', gap: 8, marginTop: 8 }}>
                <TextInput value={phoneFor.value} onChangeText={v => setPhoneFor({ id: u.id, value: v })} keyboardType="phone-pad" placeholder={t('Mobile number')} placeholderTextColor={c.mute}
                  accessibilityLabel={t('Mobile number')} style={[s.input, { flex: 1, borderColor: c.line, color: c.ink, backgroundColor: c.card }]} />
                <Btn small primary label={t('Save')} onPress={savePhone} />
              </View>
            )}
          </View>
          {u.active && u.role === 'Rider' && phoneFor?.id !== u.id && <Btn small label={t('Phone')} onPress={() => setPhoneFor({ id: u.id, value: u.phone ?? '' })} />}
          {u.active && mine(u) && <>
            <Btn small label={t('Change role')} onPress={() => setRoleFor(roleFor === u.id ? null : u.id)} />
            <Btn small label={t('Reset code')} onPress={() => giveCode(u)} />
          </>}
          {roleFor === u.id && <View style={s.roles}>{rolesToGive(outlet).map(r => <Choice key={r} on={u.role === r} label={t(r)} onPress={() => changeRole(u, r)} />)}</View>}
        </View>
      ))}
      {!adding && <View style={{ marginTop: 16 }}><Btn label={t('Add a sign-in')} onPress={() => setAdding({ displayName: '', username: '', password: '', phone: '', role: null })} /></View>}
      {adding && (
        <View style={{ marginTop: 16, gap: 8 }}>
          <Text style={{ color: c.ink, fontSize: 18, fontWeight: '700' }}>{t('Add a sign-in')}</Text>
          <Text style={{ color: c.mute }}>{t('What is their job? The app opens on it.')}</Text>
          <View style={s.roles}>
            {rolesToGive(outlet).map(r => (
              <Choice key={r} on={adding.role === r} label={t(r)} onPress={() => setAdding({ ...adding, role: r })} />
            ))}
          </View>
          {(['displayName', 'username', 'password', 'phone'] as const).map(k => (
            <TextInput key={k} value={adding[k]} onChangeText={v => setAdding({ ...adding, [k]: v })} autoCapitalize={k === 'displayName' ? 'words' : 'none'}
              secureTextEntry={k === 'password'} placeholderTextColor={c.mute} accessibilityLabel={t(k === 'displayName' ? 'Name' : k === 'username' ? 'Username' : k === 'password' ? 'Password' : 'Mobile number')} keyboardType={k === 'phone' ? 'phone-pad' : 'default'}
              placeholder={t(k === 'displayName' ? 'Name, for example Ram Gurung' : k === 'username' ? 'Username, for example thamel.ram'
                : k === 'password' ? 'Starting password (8 or more characters)' : "Mobile number (customers see a rider's)")}
              style={[s.input, { borderColor: c.line, color: c.ink, backgroundColor: c.card }]} />
          ))}
          <View style={{ flexDirection: 'row', gap: 8 }}>
            <Btn label={t('Cancel')} onPress={() => setAdding(null)} />
            <View style={{ flex: 1 }}><Btn primary label={t('Add')} onPress={add} disabled={!adding.role || !adding.displayName.trim() || adding.username.trim().length < 3 || adding.password.length < 8} /></View>
          </View>
        </View>
      )}
      </>}
    </Screen>
  );
}

const s = StyleSheet.create({
  roles: { flexDirection: 'row', flexWrap: 'wrap', gap: 8 },
  row: { flexDirection: 'row', flexWrap: 'wrap', alignItems: 'center', padding: 14, borderWidth: 1, borderRadius: radius.card, marginBottom: 10, gap: 12 },
  input: { minHeight: 48, borderWidth: 1, borderRadius: radius.control, paddingHorizontal: 12, fontSize: 16 },
});
