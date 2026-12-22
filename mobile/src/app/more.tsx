import { Pressable, StyleSheet, View } from 'react-native';
import { Text } from '@/components/text';
import { useRouter } from 'expo-router';
import { Screen } from '@/components/screen';
import { Icon } from '@/components/icon';
import { useT } from '@/lib/i18n';
import { moreFor, SCREENS } from '@/lib/nav';
import { useOutlet } from '@/lib/outlet';
import { useSession } from '@/lib/session';
import { fonts, radius, useColors } from '@/lib/theme';

/** Everything this role can open that isn't on the bottom bar, as big tiles. */
export default function More() {
  const c = useColors();
  const router = useRouter();
  const { user } = useSession();
  const { t } = useT();
  const { outlet } = useOutlet();
  // Only for an outlet with rooms. A manager switches that on on the outlet website.
  const keys = moreFor(user?.role).filter(k => k !== 'hotel' || outlet?.hotel);
  return (
    <Screen title={t('More')}>
      <View style={s.grid}>
        {keys.map(k => (
          <Pressable key={k} onPress={() => router.navigate(`/${k === 'index' ? '' : k}` as never)} accessibilityRole="button"
            style={({ pressed }) => [s.tile, { backgroundColor: c.card, borderColor: c.line, transform: [{ scale: pressed ? 0.97 : 1 }] }]}>
            <View style={[s.dot, { backgroundColor: c.tint }]}><Icon name={SCREENS[k].icon} color={c.red} size={24} /></View>
            <Text style={[s.title, { color: c.ink }]}>{t(SCREENS[k].title)}</Text>
            <Text style={{ color: c.mute, fontSize: 14 }}>{t(SCREENS[k].hint)}</Text>
          </Pressable>
        ))}
      </View>
    </Screen>
  );
}

const s = StyleSheet.create({
  grid: { flexDirection: 'row', flexWrap: 'wrap', gap: 12 },
  tile: { width: '47%', flexGrow: 1, minHeight: 130, borderWidth: 1, borderRadius: radius.card, padding: 16, gap: 6 },
  dot: { width: 44, height: 44, borderRadius: radius.control, alignItems: 'center', justifyContent: 'center', marginBottom: 4 },
  title: { fontSize: 17, fontFamily: fonts.bold },
});
