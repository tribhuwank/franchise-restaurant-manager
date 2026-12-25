import { useState, type ReactNode } from 'react';
import { ActivityIndicator, KeyboardAvoidingView, Pressable, RefreshControl, ScrollView, StyleSheet, View, type TextInputProps } from 'react-native';
import { router } from 'expo-router';
import { SafeAreaView } from 'react-native-safe-area-context';
import { Icon, type IconName } from '@/components/icon';
import { Text, TextInput } from '@/components/text';
import { useT } from '@/lib/i18n';
import { fonts, radius, useColors } from '@/lib/theme';

// The app's shared pieces, to the same rules as the website and the staff app: one solid button per view,
// a chosen option is tinted, cards are white with a thin line.

/** A screen: title row (with Back when it was opened from another), the page, and a footer that stays in view. */
export function Page({ title, sub, back, children, footer, onRefresh }: {
  title: string; sub?: string; back?: boolean; children: ReactNode; footer?: ReactNode; onRefresh?: () => Promise<unknown>;
}) {
  const c = useColors();
  const { t } = useT();
  const [refreshing, setRefreshing] = useState(false);
  const refresh = async () => { setRefreshing(true); try { await onRefresh?.(); } finally { setRefreshing(false); } };
  return (
    <SafeAreaView edges={back ? ['top', 'bottom'] : ['top']} style={{ flex: 1, backgroundColor: c.card }}>
      <View style={[s.head, { borderColor: c.line }]}>
        {back && (
          <Pressable onPress={() => (router.canGoBack() ? router.back() : router.replace('/'))} accessibilityRole="button" accessibilityLabel={t('Back')} hitSlop={6} style={s.back}>
            <Icon name="ChevronLeft" color={c.ink} size={26} />
          </Pressable>
        )}
        <View style={{ flex: 1 }}>
          <Text style={{ color: c.ink, fontSize: 21, fontFamily: fonts.bold }} numberOfLines={1} accessibilityRole="header">{title}</Text>
          {!!sub && <Text style={{ color: c.mute, fontSize: 13 }} numberOfLines={1}>{sub}</Text>}
        </View>
      </View>
      <KeyboardAvoidingView behavior="padding" style={{ flex: 1, backgroundColor: c.page }}>
        <ScrollView keyboardShouldPersistTaps="handled" contentContainerStyle={s.body}
          refreshControl={onRefresh && <RefreshControl refreshing={refreshing} onRefresh={refresh} tintColor={c.red} colors={[c.red]} />}>
          {children}
        </ScrollView>
        {footer && <View style={[s.footer, { backgroundColor: c.card, borderColor: c.line }]}>{footer}</View>}
      </KeyboardAvoidingView>
    </SafeAreaView>
  );
}

export function Card({ children, onPress, label }: { children: ReactNode; onPress?: () => void; label?: string }) {
  const c = useColors();
  const look = [s.card, { backgroundColor: c.card, borderColor: c.line }];
  if (!onPress) return <View style={look}>{children}</View>;
  return <Pressable onPress={onPress} accessibilityRole="button" accessibilityLabel={label} style={({ pressed }) => [look, { opacity: pressed ? 0.75 : 1 }]}>{children}</Pressable>;
}

export function H2({ children }: { children: ReactNode }) {
  const c = useColors();
  return <Text style={{ color: c.ink, fontSize: 18, fontFamily: fonts.bold, marginTop: 12 }} accessibilityRole="header">{children}</Text>;
}
export function Mute({ children, small }: { children: ReactNode; small?: boolean }) {
  const c = useColors();
  return <Text style={{ color: c.mute, fontSize: small ? 13 : 15 }}>{children}</Text>;
}
export function Problem({ children }: { children: ReactNode }) {
  const c = useColors();
  return <Text style={{ color: c.bad, fontFamily: fonts.medium }} accessibilityRole="alert" accessibilityLiveRegion="polite">{children}</Text>;
}

/** The button. With `end`, the text sits left and a price right. */
export function Btn({ label, end, onPress, primary, disabled, small, busy, icon }: {
  label: string; end?: string; onPress: () => void; primary?: boolean; disabled?: boolean; small?: boolean; busy?: boolean; icon?: IconName;
}) {
  const c = useColors();
  const ink = primary ? c.on : c.ink;
  const text = { color: ink, fontFamily: fonts.semi, fontSize: small ? 15 : 16 };
  return (
    <Pressable onPress={onPress} disabled={disabled || busy} accessibilityRole="button" accessibilityState={{ disabled: !!disabled, busy: !!busy }} hitSlop={small ? 4 : 0}
      style={({ pressed }) => [s.btn, small && s.small, !!end && { justifyContent: 'space-between' }, { backgroundColor: primary ? c.red : c.card, borderColor: primary ? c.red : c.line,
        opacity: disabled ? 0.45 : 1, transform: [{ scale: pressed ? 0.98 : 1 }] }]}>
      {busy ? <ActivityIndicator color={ink} /> : icon && <Icon name={icon} color={ink} size={18} />}
      <Text style={[text, { flexShrink: 1 }]}>{label}</Text>
      {!!end && <Text style={text}>{end}</Text>}
    </Pressable>
  );
}

/** Pick one of a few short options. */
export function Choice({ label, on, onPress }: { label: string; on: boolean; onPress: () => void }) {
  const c = useColors();
  return (
    <Pressable onPress={onPress} accessibilityRole="radio" accessibilityState={{ checked: on }}
      style={({ pressed }) => [s.choice, { backgroundColor: on ? c.tint : c.card, borderColor: on ? c.red : c.line, opacity: pressed ? 0.8 : 1 }]}>
      <Text style={{ color: on ? c.deep : c.ink, fontFamily: fonts.semi }}>{label}</Text>
    </Pressable>
  );
}
export const Chips = ({ children }: { children: ReactNode }) => <View style={s.chips}>{children}</View>;

/** Pick one from a list where each needs a line of its own. */
export function Radio({ label, sub, end, on, onPress, disabled }: { label: string; sub?: string; end?: string; on: boolean; onPress: () => void; disabled?: boolean }) {
  const c = useColors();
  return (
    <Pressable onPress={onPress} disabled={disabled} accessibilityRole="radio" accessibilityState={{ checked: on, disabled: !!disabled }}
      style={[s.radio, { backgroundColor: on ? c.tint : c.card, borderColor: on ? c.red : c.line, opacity: disabled ? 0.5 : 1 }]}>
      <View style={[s.dot, { borderColor: on ? c.red : c.mute }]}>{on && <View style={[s.dotIn, { backgroundColor: c.red }]} />}</View>
      <View style={{ flex: 1 }}>
        <Text style={{ color: c.ink, fontFamily: fonts.semi }}>{label}</Text>
        {!!sub && <Text style={{ color: c.mute, fontSize: 13 }}>{sub}</Text>}
      </View>
      {!!end && <Text style={{ color: c.ink, fontFamily: fonts.semi }}>{end}</Text>}
    </Pressable>
  );
}

export function Field({ label, optional, ...input }: { label: string; optional?: boolean } & TextInputProps) {
  const c = useColors();
  const { t } = useT();
  return (
    <View style={{ gap: 6 }}>
      <Text style={{ color: c.ink, fontFamily: fonts.semi }}>{label}{optional && <Text style={{ color: c.mute, fontWeight: '400' }}> {t('(optional)')}</Text>}</Text>
      <TextInput {...input} accessibilityLabel={label} placeholderTextColor={c.mute}
        style={[s.input, { color: c.ink, backgroundColor: c.card, borderColor: c.line }, input.multiline && { minHeight: 76, textAlignVertical: 'top', paddingTop: 12 }]} />
    </View>
  );
}

/** Less, how many, more. */
export function Qty({ name, count, onChange }: { name: string; count: number; onChange: (by: number) => void }) {
  const c = useColors();
  const { t } = useT();
  const button = (by: number, label: string) => (
    <Pressable onPress={() => onChange(by)} accessibilityRole="button" accessibilityLabel={label} hitSlop={4}
      style={({ pressed }) => [s.step, { backgroundColor: by > 0 ? c.red : c.tint, opacity: pressed ? 0.7 : 1 }]}>
      <Icon name={by > 0 ? 'Plus' : 'Minus'} color={by > 0 ? c.on : c.deep} size={18} />
    </Pressable>
  );
  return (
    <View style={s.qty}>
      {button(-1, t('One less {name}', { name }))}
      <Text style={{ color: c.ink, fontFamily: fonts.bold, minWidth: 22, textAlign: 'center' }} accessibilityLiveRegion="polite">{count}</Text>
      {button(1, t('One more {name}', { name }))}
    </View>
  );
}

/** One line of a bill. */
export function Row({ label, value, strong }: { label: string; value: string; strong?: boolean }) {
  const c = useColors();
  const look = { color: c.ink, fontFamily: strong ? fonts.bold : fonts.regular, fontSize: strong ? 17 : 15 };
  return <View style={s.row}><Text style={[look, { flex: 1 }]}>{label}</Text><Text style={look}>{value}</Text></View>;
}

export function Stars({ value, onChange, label }: { value: number; onChange?: (n: number) => void; label: string }) {
  const c = useColors();
  const { t } = useT();
  return (
    <View style={{ flexDirection: 'row', gap: 6 }} accessibilityLabel={label}>
      {[1, 2, 3, 4, 5].map(n => (
        <Pressable key={n} disabled={!onChange} onPress={() => onChange?.(n)} accessibilityRole="radio" accessibilityState={{ checked: value === n }}
          accessibilityLabel={`${label}: ${n === 1 ? t('1 star') : t('{n} stars', { n })}`} hitSlop={4}>
          <Icon name="Star" size={onChange ? 34 : 18} color={n <= value ? c.red : c.mute} fill={n <= value ? c.red : 'none'} />
        </Pressable>
      ))}
    </View>
  );
}

export const Loading = () => <ActivityIndicator style={{ marginTop: 40 }} />;
/** When something couldn't load. */
export function Retry({ error, onRetry }: { error: string; onRetry: () => void }) {
  const { t } = useT();
  return <View style={{ gap: 14, marginTop: 24, alignItems: 'center' }}><Problem>{t(error)}</Problem><Btn small label={t('Try again')} onPress={onRetry} /></View>;
}

const s = StyleSheet.create({
  head: { flexDirection: 'row', alignItems: 'center', gap: 8, minHeight: 60, paddingHorizontal: 16, paddingVertical: 8, borderBottomWidth: 1 },
  back: { width: 40, height: 44, marginLeft: -8, alignItems: 'center', justifyContent: 'center' },
  body: { padding: 16, paddingBottom: 32, gap: 12, width: '100%', maxWidth: 640, alignSelf: 'center' },
  footer: { borderTopWidth: 1, paddingHorizontal: 16, paddingVertical: 10, gap: 8 },
  card: { borderWidth: 1, borderRadius: radius.card, padding: 14, gap: 8 },
  btn: { flexDirection: 'row', gap: 8, minHeight: 50, paddingHorizontal: 18, borderRadius: radius.control, borderWidth: 1, alignItems: 'center', justifyContent: 'center' },
  small: { minHeight: 42, paddingHorizontal: 14 },
  chips: { flexDirection: 'row', flexWrap: 'wrap', gap: 8 },
  choice: { minHeight: 44, paddingHorizontal: 14, borderRadius: radius.control, borderWidth: 1, alignItems: 'center', justifyContent: 'center' },
  radio: { flexDirection: 'row', alignItems: 'center', gap: 12, minHeight: 54, paddingHorizontal: 14, paddingVertical: 10, borderRadius: radius.control, borderWidth: 1 },
  dot: { width: 20, height: 20, borderRadius: 10, borderWidth: 2, alignItems: 'center', justifyContent: 'center' },
  dotIn: { width: 10, height: 10, borderRadius: 5 },
  input: { minHeight: 50, borderWidth: 1, borderRadius: radius.control, paddingHorizontal: 14, fontSize: 16 },
  qty: { flexDirection: 'row', alignItems: 'center', gap: 8 },
  step: { width: 38, height: 38, borderRadius: 10, alignItems: 'center', justifyContent: 'center' },
  row: { flexDirection: 'row', justifyContent: 'space-between', gap: 12 },
});
