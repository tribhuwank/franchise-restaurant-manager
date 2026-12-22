import type { ReactNode } from 'react';
import { useEffect, useRef, useState } from 'react';
import { ActivityIndicator, Animated, Easing, Image, Modal, Pressable, ScrollView, StyleSheet, Text, View } from 'react-native';
import { PasswordForm } from '@/components/password-form';
import { SafeAreaView } from 'react-native-safe-area-context';
import { LangSwitch, useT } from '@/lib/i18n';
import { useOutlet } from '@/lib/outlet';
import { useSession } from '@/lib/session';
import { fonts, shadow, MAIN_NAME, useBrand, useBrandName, useColors } from '@/lib/theme';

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
  ) : !outlet ? <ActivityIndicator style={{ marginTop: 40 }} /> : <Rise key={outlet.id}>{children}</Rise>;

  return (
    <SafeAreaView edges={['top']} style={{ flex: 1, backgroundColor: c.page }}>
      <View style={[s.head, shadow, { backgroundColor: c.card, borderColor: c.line }]}>
        <View style={s.titleRow}>
          <Emblem />
          <Text style={[s.title, { color: c.ink }]} numberOfLines={1}>{title}</Text>
          <Text style={[s.who, { color: c.mute }]} numberOfLines={1}>{user?.displayName}</Text>
        </View>
        <View style={s.toolRow}>
          <LangSwitch light />
          <View style={{ flexDirection: 'row', gap: 14, marginLeft: 'auto' }}>
            <Pressable onPress={() => setChanging(true)} accessibilityRole="button" style={s.out}>
              <Text style={{ color: c.red, fontSize: 14, fontFamily: fonts.semi }}>{t('Password')}</Text>
            </Pressable>
            <Pressable onPress={signOut} accessibilityRole="button" style={s.out}>
              <Text style={{ color: c.red, fontSize: 14, fontFamily: fonts.semi }} numberOfLines={1}>{t('Sign out')}</Text>
            </Pressable>
          </View>
        </View>
        {outlets.length > 1 && <ScrollView horizontal showsHorizontalScrollIndicator={false} contentContainerStyle={{ gap: 8 }}>
          {outlets.map(o => (
            <Pressable key={o.id} onPress={() => select(o.id)} accessibilityRole="button" accessibilityState={{ selected: o.id === outlet?.id }}
              style={[s.chip, { borderColor: c.line }, o.id === outlet?.id && { backgroundColor: c.red, borderColor: c.red }]}>
              <Text style={{ color: o.id === outlet?.id ? '#fff' : c.ink, fontFamily: fonts.semi }}>{o.name}, {o.city}</Text>
            </Pressable>
          ))}
        </ScrollView>}
      </View>
      {scroll ? <ScrollView contentContainerStyle={{ padding: 16, paddingBottom: 120 }}>{body}</ScrollView> : <View style={{ flex: 1 }}>{body}</View>}
      {changing && (
        <Modal animationType="slide" presentationStyle="pageSheet" onRequestClose={() => setChanging(false)}>
          <ScrollView style={{ backgroundColor: c.bg }} contentContainerStyle={{ padding: 20, gap: 12 }} keyboardShouldPersistTaps="handled">
            <Text style={{ color: c.ink, fontSize: 22, fontFamily: fonts.bold }}>{t('Change password')}</Text>
            <PasswordForm intro={t('Other phones signed in as you will be signed out.')} onDone={() => setChanging(false)} />
            <Btn label={t('Close')} onPress={() => setChanging(false)} />
          </ScrollView>
        </Modal>
      )}
    </SafeAreaView>
  );
}

/** The restaurant's logo; without one, our icon for Nepali Grains and the first letter for anyone else. */
function Emblem() {
  const c = useColors();
  const logo = useBrand()?.logoUrl;
  const name = useBrandName();
  if (!logo && name !== MAIN_NAME) return (
    <View style={[s.emblem, { backgroundColor: c.red, alignItems: 'center', justifyContent: 'center' }]} accessible accessibilityLabel={name}>
      <Text style={{ color: '#fff', fontSize: 20, fontFamily: fonts.bold }}>{name.charAt(0).toUpperCase()}</Text>
    </View>
  );
  return <Image source={logo ? { uri: logo } : require('../../assets/images/icon.png')} style={s.emblem} accessibilityLabel={name} />;
}

export function Btn({ label, onPress, primary, disabled, small }: { label: string; onPress: () => void; primary?: boolean; disabled?: boolean; small?: boolean }) {
  const c = useColors();
  return (
    <Pressable onPress={onPress} disabled={disabled} accessibilityRole="button"
      style={({ pressed }) => [s.btn, small && s.small, primary && !disabled && shadow, { backgroundColor: primary ? c.red : c.soft, opacity: disabled ? 0.4 : 1,
        transform: [{ scale: pressed ? 0.97 : 1 }] }]}>
      <Text style={{ color: primary ? '#fff' : c.ink, fontFamily: fonts.semi, fontSize: small ? 14 : 16 }}>{label}</Text>
    </Pressable>
  );
}

/** Content eases in (fade and a short rise) when a screen opens or the outlet changes. */
function Rise({ children }: { children: ReactNode }) {
  const v = useRef(new Animated.Value(0)).current;
  useEffect(() => {
    Animated.timing(v, { toValue: 1, duration: 380, easing: Easing.out(Easing.cubic), useNativeDriver: true }).start();
  }, [v]);
  return <Animated.View style={{ flex: 1, opacity: v, transform: [{ translateY: v.interpolate({ inputRange: [0, 1], outputRange: [10, 0] }) }] }}>{children}</Animated.View>;
}

const s = StyleSheet.create({
  head: { marginHorizontal: 10, marginTop: 6, marginBottom: 4, borderWidth: 1, borderRadius: 18, paddingHorizontal: 14, paddingTop: 10, paddingBottom: 10, gap: 8 },
  title: { fontSize: 24, fontFamily: fonts.bold, flexShrink: 1 },
  who: { fontSize: 14, fontFamily: fonts.regular, marginLeft: 'auto', flexShrink: 1, textAlign: 'right' },
  emblem: { width: 40, height: 40, borderRadius: 10, backgroundColor: '#fff' },
  titleRow: { flexDirection: 'row', alignItems: 'center', gap: 10 },
  toolRow: { flexDirection: 'row', alignItems: 'center', flexWrap: 'wrap', gap: 8 },
  out: { minHeight: 44, justifyContent: 'center', flexShrink: 1 },
  chip: { paddingHorizontal: 14, paddingVertical: 8, borderRadius: 99, borderWidth: 1 },
  center: { alignItems: 'center', gap: 16, marginTop: 40 },
  btn: { minHeight: 44, paddingHorizontal: 18, borderRadius: 999, alignItems: 'center', justifyContent: 'center' },
  small: { minHeight: 36, paddingHorizontal: 12 },
});
