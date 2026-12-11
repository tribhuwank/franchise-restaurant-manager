import { useCallback, useEffect, useState } from 'react';
import { StyleSheet, Switch, Text, View } from 'react-native';
import { Screen } from '@/components/screen';
import { api, money, type Staff } from '@/lib/api';
import { useOutlet } from '@/lib/outlet';
import { useColors } from '@/lib/theme';

export default function StaffScreen() {
  const c = useColors();
  const { outlet } = useOutlet();
  const [staff, setStaff] = useState<Staff[]>([]);
  const load = useCallback(() => { if (outlet) api.staff(outlet.id).then(setStaff).catch(() => {}); }, [outlet]);
  useEffect(load, [load]);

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
    </Screen>
  );
}

const s = StyleSheet.create({ row: { flexDirection: 'row', alignItems: 'center', paddingVertical: 12, borderBottomWidth: 1, gap: 12 } });
