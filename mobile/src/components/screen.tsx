import type { ReactNode } from 'react';
import { ActivityIndicator, Pressable, ScrollView, StyleSheet, Text, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { useOutlet } from '@/lib/outlet';
import { useSession } from '@/lib/session';
import { useColors } from '@/lib/theme';

/** Common screen frame: title, outlet switcher, and loading or error states. */
export function Screen({ title, children, scroll = true }: { title: string; children: ReactNode; scroll?: boolean }) {
  const c = useColors();
  const { outlets, outlet, select, error, reload } = useOutlet();
  const { user, signOut } = useSession();
  const body = error ? (
    <View style={s.center}>
      <Text style={{ color: c.ink, fontSize: 16, textAlign: 'center' }}>Can't reach the server.{'\n'}{error}</Text>
      <Btn label="Try again" onPress={reload} />
    </View>
  ) : !outlet ? <ActivityIndicator style={{ marginTop: 40 }} /> : children;

  return (
    <SafeAreaView edges={['top']} style={{ flex: 1, backgroundColor: c.bg }}>
      <View style={[s.head, { backgroundColor: c.red }]}>
        <View style={s.titleRow}>
          <Text style={s.title}>{title}</Text>
          <Pressable onPress={signOut} accessibilityRole="button" style={s.out}>
            <Text style={{ color: '#fff', fontSize: 14 }}>{user?.displayName} · Sign out</Text>
          </Pressable>
        </View>
        {outlets.length > 1 && <ScrollView horizontal showsHorizontalScrollIndicator={false} contentContainerStyle={{ gap: 8 }}>
          {outlets.map(o => (
            <Pressable key={o.id} onPress={() => select(o.id)} accessibilityRole="button" accessibilityState={{ selected: o.id === outlet?.id }}
              style={[s.chip, o.id === outlet?.id && { backgroundColor: '#fff' }]}>
              <Text style={{ color: o.id === outlet?.id ? c.red : '#fff', fontWeight: '600' }}>{o.name}, {o.city}</Text>
            </Pressable>
          ))}
        </ScrollView>}
      </View>
      {scroll ? <ScrollView contentContainerStyle={{ padding: 16, paddingBottom: 120 }}>{body}</ScrollView> : <View style={{ flex: 1 }}>{body}</View>}
    </SafeAreaView>
  );
}

export function Btn({ label, onPress, primary, disabled, small }: { label: string; onPress: () => void; primary?: boolean; disabled?: boolean; small?: boolean }) {
  const c = useColors();
  return (
    <Pressable onPress={onPress} disabled={disabled} accessibilityRole="button"
      style={({ pressed }) => [s.btn, small && s.small, { backgroundColor: primary ? c.red : c.soft, opacity: disabled ? 0.4 : pressed ? 0.8 : 1 }]}>
      <Text style={{ color: primary ? '#fff' : c.ink, fontWeight: '600', fontSize: small ? 14 : 16 }}>{label}</Text>
    </Pressable>
  );
}

const s = StyleSheet.create({
  head: { paddingHorizontal: 16, paddingTop: 8, paddingBottom: 12, gap: 10 },
  title: { color: '#fff', fontSize: 28, fontWeight: '800' },
  titleRow: { flexDirection: 'row', alignItems: 'center', justifyContent: 'space-between', gap: 8 },
  out: { minHeight: 44, justifyContent: 'center', flexShrink: 1 },
  chip: { paddingHorizontal: 14, paddingVertical: 8, borderRadius: 99, backgroundColor: 'rgba(255,255,255,.18)' },
  center: { alignItems: 'center', gap: 16, marginTop: 40 },
  btn: { minHeight: 44, paddingHorizontal: 16, borderRadius: 10, alignItems: 'center', justifyContent: 'center' },
  small: { minHeight: 36, paddingHorizontal: 12 },
});
