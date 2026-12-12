import type { ReactNode } from 'react';
import { useState } from 'react';
import { ActivityIndicator, Image, Modal, Pressable, ScrollView, StyleSheet, Text, View } from 'react-native';
import { PasswordForm } from '@/components/password-form';
import { SafeAreaView } from 'react-native-safe-area-context';
import { LangSwitch, useT } from '@/lib/i18n';
import { useOutlet } from '@/lib/outlet';
import { useSession } from '@/lib/session';
import { useColors } from '@/lib/theme';

/** Common screen frame: title, outlet switcher, and loading or error states. */
export function Screen({ title, children, scroll = true }: { title: string; children: ReactNode; scroll?: boolean }) {
  const c = useColors();
  const { outlets, outlet, select, error, reload } = useOutlet();
  const { user, signOut } = useSession();
  const [changing, setChanging] = useState(false);
  const { t } = useT();
  const body = error ? (
    <View style={s.center}>
      <Text style={{ color: c.ink, fontSize: 16, textAlign: 'center' }}>{t("Can't reach the server.")}{'\n'}{error}</Text>
      <Btn label={t('Try again')} onPress={reload} />
    </View>
  ) : !outlet ? <ActivityIndicator style={{ marginTop: 40 }} /> : children;

  return (
    <SafeAreaView edges={['top']} style={{ flex: 1, backgroundColor: c.bg }}>
      <View style={[s.head, { backgroundColor: c.red }]}>
        <View style={s.titleRow}>
          <Image source={require('../../assets/images/icon.png')} style={s.emblem} accessibilityLabel="Nepali Grains" />
          <Text style={s.title} numberOfLines={1}>{title}</Text>
          <Text style={s.who} numberOfLines={1}>{user?.displayName}</Text>
        </View>
        <View style={s.toolRow}>
          <LangSwitch />
          <View style={{ flexDirection: 'row', gap: 14, marginLeft: 'auto' }}>
            <Pressable onPress={() => setChanging(true)} accessibilityRole="button" style={s.out}>
              <Text style={{ color: '#fff', fontSize: 14 }}>{t('Password')}</Text>
            </Pressable>
            <Pressable onPress={signOut} accessibilityRole="button" style={s.out}>
              <Text style={{ color: '#fff', fontSize: 14 }} numberOfLines={1}>{t('Sign out')}</Text>
            </Pressable>
          </View>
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
      {changing && (
        <Modal animationType="slide" presentationStyle="pageSheet" onRequestClose={() => setChanging(false)}>
          <ScrollView style={{ backgroundColor: c.bg }} contentContainerStyle={{ padding: 20, gap: 12 }} keyboardShouldPersistTaps="handled">
            <Text style={{ color: c.ink, fontSize: 22, fontWeight: '800' }}>{t('Change password')}</Text>
            <PasswordForm intro={t('Other phones signed in as you will be signed out.')} onDone={() => setChanging(false)} />
            <Btn label={t('Close')} onPress={() => setChanging(false)} />
          </ScrollView>
        </Modal>
      )}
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
  title: { color: '#fff', fontSize: 26, fontWeight: '800', flexShrink: 1 },
  who: { color: '#fff', opacity: 0.85, fontSize: 14, marginLeft: 'auto', flexShrink: 1, textAlign: 'right' },
  emblem: { width: 36, height: 36, borderRadius: 8 },
  titleRow: { flexDirection: 'row', alignItems: 'center', gap: 10 },
  toolRow: { flexDirection: 'row', alignItems: 'center', flexWrap: 'wrap', gap: 8 },
  out: { minHeight: 44, justifyContent: 'center', flexShrink: 1 },
  chip: { paddingHorizontal: 14, paddingVertical: 8, borderRadius: 99, backgroundColor: 'rgba(255,255,255,.18)' },
  center: { alignItems: 'center', gap: 16, marginTop: 40 },
  btn: { minHeight: 44, paddingHorizontal: 16, borderRadius: 10, alignItems: 'center', justifyContent: 'center' },
  small: { minHeight: 36, paddingHorizontal: 12 },
});
