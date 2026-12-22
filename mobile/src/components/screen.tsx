import type { ComponentRef, ReactNode, RefObject } from 'react';
import { useEffect, useRef, useState } from 'react';
import { ActivityIndicator, Animated, Easing, Image, Modal, Pressable, ScrollView, StyleSheet, View } from 'react-native';
import { PasswordForm } from '@/components/password-form';
import { Text } from '@/components/text';
import { SafeAreaView } from 'react-native-safe-area-context';
import { LangSwitch, useT } from '@/lib/i18n';
import { useOutlet } from '@/lib/outlet';
import { useSession } from '@/lib/session';
import { fonts, MAIN_NAME, radius, useBrand, useBrandName, useColors } from '@/lib/theme';

// The app's shared pieces. Rules, the same as the web's design.css: one solid (primary) button per view; Tabs switch what
// you are looking at (dark when chosen); Choice picks a value (tinted when chosen); cards are white with a thin line.

/** Common screen frame: one header row (logo, title, account), the outlet switcher, and loading or error states.
 *  `footer` stays in view above the bottom bar; `scrollRef` lets a screen scroll itself,
 *  and `onScrollTo` says how far down the lowest visible point is. */
export function Screen({ title, children, scroll = true, footer, scrollRef, onScrollTo }: {
  title: string; children: ReactNode; scroll?: boolean; footer?: ReactNode; scrollRef?: RefObject<ComponentRef<typeof ScrollView> | null>; onScrollTo?: (bottom: number) => void;
}) {
  const c = useColors();
  const { outlets, outlet, select, error, reload } = useOutlet();
  const { user } = useSession();
  const [account, setAccount] = useState(false);
  const offset = useRef(0);
  const { t } = useT();
  const initials = (user?.displayName ?? '').split(/\s+/).filter(Boolean).slice(0, 2).map(w => w[0].toUpperCase()).join('');
  const body = error ? (
    <View style={s.center}>
      <Text style={{ color: c.ink, fontSize: 16, textAlign: 'center' }}>{t("Can't reach the server.")}{'\n'}{error}</Text>
      <Btn label={t('Try again')} onPress={reload} />
    </View>
  ) : !outlet ? <ActivityIndicator style={{ marginTop: 40 }} /> : <Rise key={outlet.id}>{children}</Rise>;

  return (
    <SafeAreaView edges={['top']} style={{ flex: 1, backgroundColor: c.card }}>
      <View style={[s.head, { backgroundColor: c.card, borderColor: c.line }]}>
        <Emblem />
        <Text style={[s.title, { color: c.ink }]} numberOfLines={1} accessibilityRole="header">{title}</Text>
        <Pressable onPress={() => setAccount(true)} accessibilityRole="button" accessibilityLabel={t('Your account')} hitSlop={4}
          style={({ pressed }) => [s.avatar, { backgroundColor: c.tint, opacity: pressed ? 0.7 : 1 }]}>
          <Text style={{ color: c.deep, fontFamily: fonts.bold }}>{initials}</Text>
        </Pressable>
      </View>
      <View style={{ flex: 1, backgroundColor: c.page }}>
        {outlets.length > 1 && <View><ScrollView horizontal showsHorizontalScrollIndicator={false} contentContainerStyle={s.outlets}>
          {outlets.map(o => <Choice key={o.id} on={o.id === outlet?.id} label={`${o.name}, ${o.city}`} onPress={() => select(o.id)} />)}
        </ScrollView></View>}
        {scroll ? <ScrollView ref={scrollRef} scrollEventThrottle={100}
          onScroll={onScrollTo && (e => { offset.current = e.nativeEvent.contentOffset.y; onScrollTo(offset.current + e.nativeEvent.layoutMeasurement.height); })}
          onLayout={onScrollTo && (e => onScrollTo(offset.current + e.nativeEvent.layout.height))}
          keyboardShouldPersistTaps="handled" contentContainerStyle={s.body}>{body}</ScrollView> : <View style={{ flex: 1 }}>{body}</View>}
        {footer && <View style={[s.footer, { backgroundColor: c.card, borderColor: c.line }]}>{footer}</View>}
      </View>
      {account && <AccountSheet onClose={() => setAccount(false)} />}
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
      <Text style={{ color: c.on, fontSize: 20, fontFamily: fonts.bold }}>{name.charAt(0).toUpperCase()}</Text>
    </View>
  );
  return <Image source={logo ? { uri: logo } : require('../../assets/images/icon.png')} style={s.emblem} accessibilityLabel={name} />;
}

/** Who is signed in, the language, a new password and signing out. */
function AccountSheet({ onClose }: { onClose: () => void }) {
  const c = useColors();
  const { user, signOut } = useSession();
  const { t } = useT();
  const [changing, setChanging] = useState(false);
  if (changing) return (
    <Sheet title={t('Change password')} onClose={onClose}>
      <PasswordForm intro={t('Other phones signed in as you will be signed out.')} onDone={onClose} />
    </Sheet>
  );
  return (
    <Sheet title={t('Your account')} onClose={onClose}>
      <View style={[s.panel, { backgroundColor: c.card, borderColor: c.line }]}>
        <Text style={{ color: c.ink, fontSize: 18, fontFamily: fonts.bold }}>{user?.displayName}</Text>
        <Text style={{ color: c.mute }}>{user ? t(user.role) : ''}</Text>
      </View>
      <Text style={{ color: c.ink, fontFamily: fonts.semi, marginTop: 8 }}>{t('Language')}</Text>
      <LangSwitch />
      <View style={{ gap: 8, marginTop: 16 }}>
        <Btn label={t('Change password')} onPress={() => setChanging(true)} />
        <Btn label={t('Sign out')} onPress={signOut} />
      </View>
    </Sheet>
  );
}

/** A page that slides up over the screen, with its title and Close in the same place every time. */
export function Sheet({ title, onClose, children }: { title: string; onClose: () => void; children: ReactNode }) {
  const c = useColors();
  return (
    <Modal animationType="slide" presentationStyle="pageSheet" onRequestClose={onClose}>
      <SafeAreaView edges={['top', 'bottom']} style={{ flex: 1, backgroundColor: c.page }}>
        <ScrollView contentContainerStyle={s.sheet} keyboardShouldPersistTaps="handled">
          <SheetHead title={title} onClose={onClose} />
          {children}
        </ScrollView>
      </SafeAreaView>
    </Modal>
  );
}

export function SheetHead({ title, onClose }: { title: string; onClose: () => void }) {
  const c = useColors();
  const { t } = useT();
  return (
    <View style={s.sheetHead}>
      <Text style={{ color: c.ink, fontSize: 22, fontFamily: fonts.bold, flex: 1 }} accessibilityRole="header">{title}</Text>
      <Btn small label={t('Close')} onPress={onClose} />
    </View>
  );
}

export function Btn({ label, onPress, primary, disabled, small }: { label: string; onPress: () => void; primary?: boolean; disabled?: boolean; small?: boolean }) {
  const c = useColors();
  return (
    <Pressable onPress={onPress} disabled={disabled} accessibilityRole="button" accessibilityState={{ disabled: !!disabled }} hitSlop={small ? 4 : 0}
      style={({ pressed }) => [s.btn, small && s.small, { backgroundColor: primary ? c.red : c.card, borderColor: primary ? c.red : c.line, opacity: disabled ? 0.45 : 1,
        transform: [{ scale: pressed ? 0.97 : 1 }] }]}>
      <Text style={{ color: primary ? c.on : c.ink, fontFamily: fonts.semi, fontSize: small ? 15 : 16, textAlign: 'center' }}>{label}</Text>
    </Pressable>
  );
}

/** Pick a value: an order type, a payment method, a reason. `toggle` is for one that switches on and off by itself. */
export function Choice({ label, on, onPress, disabled, toggle }: { label: string; on: boolean; onPress: () => void; disabled?: boolean; toggle?: boolean }) {
  const c = useColors();
  return (
    <Pressable onPress={onPress} disabled={disabled} accessibilityRole={toggle ? 'checkbox' : 'radio'} accessibilityState={{ checked: on, disabled: !!disabled }}
      style={({ pressed }) => [s.choice, { backgroundColor: on ? c.tint : c.card, borderColor: on ? c.red : c.line, opacity: disabled ? 0.45 : pressed ? 0.8 : 1 }]}>
      <Text style={{ color: on ? c.deep : c.ink, fontFamily: fonts.semi }}>{label}</Text>
    </Pressable>
  );
}

/** Switch between views of the same screen, or date ranges. */
export function Tabs<T extends string | number>({ value, options, onChange }: { value: T; options: [T, string][]; onChange: (v: T) => void }) {
  const c = useColors();
  return (
    <View style={[s.tabs, { backgroundColor: c.card, borderColor: c.line }]} accessibilityRole="tablist">
      {options.map(([k, label]) => {
        const on = k === value;
        return (
          <Pressable key={k} onPress={() => onChange(k)} accessibilityRole="tab" accessibilityState={{ selected: on }} style={[s.tab, on && { backgroundColor: c.ink }]}>
            <Text style={{ color: on ? c.bg : c.ink, fontFamily: fonts.semi, textAlign: 'center' }} numberOfLines={1}>{label}</Text>
          </Pressable>
        );
      })}
    </View>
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
  head: { flexDirection: 'row', alignItems: 'center', gap: 10, minHeight: 60, paddingHorizontal: 16, borderBottomWidth: 1 },
  title: { flex: 1, fontSize: 22, fontFamily: fonts.bold },
  emblem: { width: 36, height: 36, borderRadius: 10, backgroundColor: '#fff' },
  avatar: { width: 40, height: 40, borderRadius: 20, alignItems: 'center', justifyContent: 'center' },
  outlets: { gap: 8, paddingHorizontal: 16, paddingTop: 12 },
  body: { padding: 16, paddingBottom: 32 },
  footer: { borderTopWidth: 1, paddingHorizontal: 16, paddingVertical: 10 },
  center: { alignItems: 'center', gap: 16, marginTop: 40 },
  panel: { borderWidth: 1, borderRadius: radius.card, padding: 16, gap: 4 },
  sheet: { padding: 20, gap: 12, paddingBottom: 60 },
  sheetHead: { flexDirection: 'row', alignItems: 'center', gap: 12, marginBottom: 4 },
  btn: { minHeight: 48, paddingHorizontal: 18, borderRadius: radius.control, borderWidth: 1, alignItems: 'center', justifyContent: 'center' },
  small: { minHeight: 40, paddingHorizontal: 14 },
  choice: { minHeight: 44, paddingHorizontal: 14, borderRadius: radius.control, borderWidth: 1, alignItems: 'center', justifyContent: 'center' },
  tabs: { flexDirection: 'row', borderWidth: 1, borderRadius: radius.control, padding: 4, gap: 4, marginBottom: 12 },
  tab: { flex: 1, minHeight: 40, paddingHorizontal: 8, borderRadius: 9, alignItems: 'center', justifyContent: 'center' },
});
