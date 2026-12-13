import { useCallback, useEffect, useState } from 'react';
import { Alert, Pressable, StyleSheet, Switch, Text, TextInput, View } from 'react-native';
import { Btn, Screen } from '@/components/screen';
import { ClockSheet, StaffEditor } from '@/components/staff-sheets';
import { PayrollPanel } from '@/components/payroll-panel';
import { api, money, type Role, type Staff, type User } from '@/lib/api';
import { useSession } from '@/lib/session';
import { useOutlet } from '@/lib/outlet';
import { useColors } from '@/lib/theme';

export default function StaffScreen() {
  const c = useColors();
  const { outlet } = useOutlet();
  const [staff, setStaff] = useState<Staff[]>([]);
  const load = useCallback(() => { if (outlet) api.staff(outlet.id).then(setStaff).catch(() => {}); }, [outlet]);
  useEffect(load, [load]);
  const { user: me } = useSession();
  const [outletAccounts, setOutletAccounts] = useState<User[]>([]);
  const accounts = outletAccounts.filter(x => x.id !== me?.id);
  const loadAccounts = useCallback(() => { api.users().then(u => setOutletAccounts(u.filter(x => x.outletId === outlet?.id))).catch(() => {}); }, [outlet]);
  useEffect(loadAccounts, [loadAccounts]);
  // A new sign-in for a cashier, cook or rider. They choose their own password the first time they sign in.
  const [adding, setAdding] = useState<{ displayName: string; username: string; password: string; phone: string; role: Role } | null>(null);
  const [phoneFor, setPhoneFor] = useState<{ id: number; value: string } | null>(null);
  async function savePhone() {
    if (!phoneFor) return;
    try { await api.setUserPhone(phoneFor.id, phoneFor.value.trim()); setPhoneFor(null); loadAccounts(); }
    catch (e) { Alert.alert('Not saved', e instanceof Error ? e.message : String(e)); }
  }
  const add = async () => {
    if (!adding || !outlet) return;
    try {
      await api.addUser({ ...adding, username: adding.username.trim().toLowerCase(), displayName: adding.displayName.trim(), outletId: outlet.id });
      Alert.alert('Sign-in added', `${adding.displayName.trim()} signs in as ${adding.username.trim().toLowerCase()} with the password you set, then picks their own.`);
      setAdding(null);
      loadAccounts();
    } catch (e) { Alert.alert('Not added', e instanceof Error ? e.message : String(e)); }
  };

  // Forgot password: the manager reads out a one-time code; the person types it on the sign-in screen.
  const giveCode = async (u: User) => {
    try {
      const r = await api.resetCode(u.id);
      const until = new Date(r.expiresAt).toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' });
      Alert.alert(`Reset code for ${u.displayName}`, `${r.code.slice(0, 4)} ${r.code.slice(4)}\n\nOn the sign-in screen they tap "Forgot password?" and enter it with a new password. It works once, until ${until}.`);
    } catch (e) { Alert.alert('No code', e instanceof Error ? e.message : String(e)); }
  };

  const [view, setView] = useState<'people' | 'payroll'>('people');
  const [editing, setEditing] = useState<Staff | null>(null);
  const [clocksOf, setClocksOf] = useState<Staff | null>(null);
  const toggle = async (p: Staff, on: boolean) => {
    await api.clock(outlet!.id, p.id, on ? 'in' : 'out');
    load();
  };

  return (
    <Screen title="Staff">
      <View style={{ flexDirection: 'row', gap: 8, marginBottom: 12 }}>
        <Btn small primary={view === 'people'} label="People" onPress={() => setView('people')} />
        <Btn small primary={view === 'payroll'} label="Payroll" onPress={() => setView('payroll')} />
      </View>
      {view === 'payroll' ? <PayrollPanel /> : <>
      <Text style={{ color: c.mute, marginBottom: 8 }}>{staff.filter(p => p.clockedIn).length} of {staff.length} clocked in</Text>
      {staff.map(p => (
        <View key={p.id} style={[s.row, { borderColor: c.line }]}>
          <View style={{ flex: 1 }}>
            <Text style={{ color: c.ink, fontSize: 16, fontWeight: '600' }}>{p.name}</Text>
            <Text style={{ color: c.mute }}>{p.role} · {p.monthlySalary ? `${money(p.monthlySalary, p.currency)} a month` : `${money(p.hourlyRate, p.currency)} an hour`}
              {p.userId ? ` · ${outletAccounts.find(a => a.id === p.userId)?.username ?? 'linked'}` : ''}{p.since ? ` · in since ${new Date(p.since).toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' })}` : ''}</Text>
          </View>
          <Btn small label="Edit" onPress={() => setEditing(p)} />
          <Btn small label="Clocks" onPress={() => setClocksOf(p)} />
          <Switch value={p.clockedIn} onValueChange={v => toggle(p, v)} trackColor={{ true: c.ok }} accessibilityLabel={`${p.name} clocked in`} />
        </View>
      ))}
      {editing && outlet && <StaffEditor outletId={outlet.id} person={editing} accounts={outletAccounts}
        linked={staff.filter(x => x.userId !== null).map(x => x.userId!)} onClose={() => setEditing(null)} onSaved={() => { setEditing(null); load(); }} />}
      {clocksOf && outlet && <ClockSheet outletId={outlet.id} person={clocksOf} onClose={() => { setClocksOf(null); load(); }} />}
      {accounts.length > 0 && <Text style={{ color: c.ink, fontSize: 18, fontWeight: '700', marginTop: 24 }}>Sign-in accounts</Text>}
      {accounts.map(u => (
        <View key={u.id} style={[s.row, { borderColor: c.line }]}>
          <View style={{ flex: 1 }}>
            <Text style={{ color: c.ink, fontSize: 16, fontWeight: '600' }}>{u.displayName}</Text>
            <Text style={{ color: c.mute }}>{u.username} · {u.role}{u.phone ? ` · ${u.phone}` : ''}{u.active ? '' : ' · disabled'}</Text>
            {phoneFor?.id === u.id && (
              <View style={{ flexDirection: 'row', gap: 8, marginTop: 8 }}>
                <TextInput value={phoneFor.value} onChangeText={v => setPhoneFor({ id: u.id, value: v })} keyboardType="phone-pad" placeholder="Mobile number" placeholderTextColor={c.mute}
                  accessibilityLabel="Mobile number" style={[s.input, { flex: 1, borderColor: c.line, color: c.ink, backgroundColor: c.card }]} />
                <Btn small primary label="Save" onPress={savePhone} />
              </View>
            )}
          </View>
          {u.active && u.role === 'Rider' && phoneFor?.id !== u.id && <Btn small label="Phone" onPress={() => setPhoneFor({ id: u.id, value: u.phone ?? '' })} />}
          {u.active && (u.role === 'Cashier' || u.role === 'Cook' || u.role === 'Rider' || me?.role === 'Owner' || me?.role === 'HeadOffice') &&
            <Btn small label="Reset code" onPress={() => giveCode(u)} />}
        </View>
      ))}
      {!adding && <View style={{ marginTop: 16 }}><Btn label="Add a sign-in" onPress={() => setAdding({ displayName: '', username: '', password: '', phone: '', role: 'Rider' })} /></View>}
      {adding && (
        <View style={{ marginTop: 16, gap: 8 }}>
          <Text style={{ color: c.ink, fontSize: 18, fontWeight: '700' }}>Add a sign-in</Text>
          <View style={{ flexDirection: 'row', gap: 8 }}>
            {(['Cashier', 'Cook', 'Rider'] as Role[]).map(r => (
              <Pressable key={r} onPress={() => setAdding({ ...adding, role: r })} accessibilityRole="radio" accessibilityState={{ checked: adding.role === r }}
                style={[s.chip, { backgroundColor: adding.role === r ? c.red : c.soft }]}>
                <Text style={{ color: adding.role === r ? c.bg : c.ink, fontWeight: '600' }}>{r}</Text>
              </Pressable>
            ))}
          </View>
          {(['displayName', 'username', 'password', 'phone'] as const).map(k => (
            <TextInput key={k} value={adding[k]} onChangeText={v => setAdding({ ...adding, [k]: v })} autoCapitalize={k === 'displayName' ? 'words' : 'none'}
              secureTextEntry={k === 'password'} placeholderTextColor={c.mute} accessibilityLabel={k} keyboardType={k === 'phone' ? 'phone-pad' : 'default'}
              placeholder={k === 'displayName' ? 'Name, for example Ram Gurung' : k === 'username' ? 'Username, for example thamel.ram'
                : k === 'password' ? 'Starting password (8 or more characters)' : 'Mobile number (customers see a rider\'s)'}
              style={[s.input, { borderColor: c.line, color: c.ink, backgroundColor: c.card }]} />
          ))}
          <View style={{ flexDirection: 'row', gap: 8 }}>
            <Btn label="Cancel" onPress={() => setAdding(null)} />
            <View style={{ flex: 1 }}><Btn primary label="Add" onPress={add} disabled={!adding.displayName.trim() || adding.username.trim().length < 3 || adding.password.length < 8} /></View>
          </View>
        </View>
      )}
      </>}
    </Screen>
  );
}

const s = StyleSheet.create({
  row: { flexDirection: 'row', alignItems: 'center', paddingVertical: 12, borderBottomWidth: 1, gap: 12 },
  chip: { minHeight: 40, paddingHorizontal: 14, borderRadius: 10, justifyContent: 'center' },
  input: { minHeight: 48, borderWidth: 1, borderRadius: 10, paddingHorizontal: 12, fontSize: 16 },
});
