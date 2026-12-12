import { useCallback, useEffect, useState } from 'react';
import { Alert, Pressable, StyleSheet, Switch, Text, TextInput, View } from 'react-native';
import { Btn, Screen } from '@/components/screen';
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
  const [accounts, setAccounts] = useState<User[]>([]);
  const loadAccounts = useCallback(() => { api.users().then(u => setAccounts(u.filter(x => x.outletId === outlet?.id && x.id !== me?.id))).catch(() => {}); }, [outlet, me]);
  useEffect(loadAccounts, [loadAccounts]);
  // A new sign-in for a cashier, cook or rider. They choose their own password the first time they sign in.
  const [adding, setAdding] = useState<{ displayName: string; username: string; password: string; role: Role } | null>(null);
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

  const toggle = async (p: Staff, on: boolean) => {
    await api.clock(outlet!.id, p.id, on ? 'in' : 'out');
    load();
  };

  return (
    <Screen title="Staff">
      <Text style={{ color: c.mute, marginBottom: 8 }}>{staff.filter(p => p.clockedIn).length} of {staff.length} clocked in</Text>
      {staff.map(p => (
        <View key={p.id} style={[s.row, { borderColor: c.line }]}>
          <View style={{ flex: 1 }}>
            <Text style={{ color: c.ink, fontSize: 16, fontWeight: '600' }}>{p.name}</Text>
            <Text style={{ color: c.mute }}>{p.role} · {money(p.hourlyRate, p.currency)} an hour{p.since ? ` · in since ${new Date(p.since).toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' })}` : ''}</Text>
          </View>
          <Switch value={p.clockedIn} onValueChange={v => toggle(p, v)} trackColor={{ true: c.ok }} accessibilityLabel={`${p.name} clocked in`} />
        </View>
      ))}
      {accounts.length > 0 && <Text style={{ color: c.ink, fontSize: 18, fontWeight: '700', marginTop: 24 }}>Sign-in accounts</Text>}
      {accounts.map(u => (
        <View key={u.id} style={[s.row, { borderColor: c.line }]}>
          <View style={{ flex: 1 }}>
            <Text style={{ color: c.ink, fontSize: 16, fontWeight: '600' }}>{u.displayName}</Text>
            <Text style={{ color: c.mute }}>{u.username} · {u.role}{u.active ? '' : ' · disabled'}</Text>
          </View>
          {u.active && (u.role === 'Cashier' || u.role === 'Cook' || u.role === 'Rider' || me?.role === 'Owner' || me?.role === 'HeadOffice') &&
            <Btn small label="Reset code" onPress={() => giveCode(u)} />}
        </View>
      ))}
      {!adding && <View style={{ marginTop: 16 }}><Btn label="Add a sign-in" onPress={() => setAdding({ displayName: '', username: '', password: '', role: 'Rider' })} /></View>}
      {adding && (
        <View style={{ marginTop: 16, gap: 8 }}>
          <Text style={{ color: c.ink, fontSize: 18, fontWeight: '700' }}>Add a sign-in</Text>
          <View style={{ flexDirection: 'row', gap: 8 }}>
            {(['Cashier', 'Cook', 'Rider'] as Role[]).map(r => (
              <Pressable key={r} onPress={() => setAdding({ ...adding, role: r })} accessibilityRole="radio" accessibilityState={{ checked: adding.role === r }}
                style={[s.chip, { backgroundColor: adding.role === r ? c.ink : c.soft }]}>
                <Text style={{ color: adding.role === r ? c.bg : c.ink, fontWeight: '600' }}>{r}</Text>
              </Pressable>
            ))}
          </View>
          {(['displayName', 'username', 'password'] as const).map(k => (
            <TextInput key={k} value={adding[k]} onChangeText={v => setAdding({ ...adding, [k]: v })} autoCapitalize={k === 'displayName' ? 'words' : 'none'}
              secureTextEntry={k === 'password'} placeholderTextColor={c.mute} accessibilityLabel={k}
              placeholder={k === 'displayName' ? 'Name, for example Ram Gurung' : k === 'username' ? 'Username, for example thamel.ram' : 'Starting password (8 or more characters)'}
              style={[s.input, { borderColor: c.line, color: c.ink, backgroundColor: c.card }]} />
          ))}
          <View style={{ flexDirection: 'row', gap: 8 }}>
            <Btn label="Cancel" onPress={() => setAdding(null)} />
            <View style={{ flex: 1 }}><Btn primary label="Add" onPress={add} disabled={!adding.displayName.trim() || adding.username.trim().length < 3 || adding.password.length < 8} /></View>
          </View>
        </View>
      )}
    </Screen>
  );
}

const s = StyleSheet.create({
  row: { flexDirection: 'row', alignItems: 'center', paddingVertical: 12, borderBottomWidth: 1, gap: 12 },
  chip: { minHeight: 40, paddingHorizontal: 14, borderRadius: 10, justifyContent: 'center' },
  input: { minHeight: 48, borderWidth: 1, borderRadius: 10, paddingHorizontal: 12, fontSize: 16 },
});
