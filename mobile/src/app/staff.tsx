import { useCallback, useEffect, useState } from 'react';
import { Alert, StyleSheet, Switch, Text, View } from 'react-native';
import { Btn, Screen } from '@/components/screen';
import { api, money, type Staff, type User } from '@/lib/api';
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
  useEffect(() => { api.users().then(u => setAccounts(u.filter(x => x.outletId === outlet?.id && x.id !== me?.id))).catch(() => {}); }, [outlet, me]);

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
          {u.active && (u.role === 'Cashier' || u.role === 'Cook' || me?.role === 'Owner' || me?.role === 'HeadOffice') &&
            <Btn small label="Reset code" onPress={() => giveCode(u)} />}
        </View>
      ))}
    </Screen>
  );
}

const s = StyleSheet.create({ row: { flexDirection: 'row', alignItems: 'center', paddingVertical: 12, borderBottomWidth: 1, gap: 12 } });
