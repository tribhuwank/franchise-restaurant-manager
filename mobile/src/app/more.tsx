import { Pressable, StyleSheet, Text, View } from 'react-native';
import { useRouter } from 'expo-router';
import { Screen } from '@/components/screen';
import { Icon } from '@/components/icon';
import { useT } from '@/lib/i18n';
import { moreFor, SCREENS } from '@/lib/nav';
import { useSession } from '@/lib/session';
import { fonts, shadow, useColors } from '@/lib/theme';

const TINTS = ['#fff1e6', '#eafbf0', '#fffbe6', '#fdeae4', '#eef2ff'];

/** Everything this role can open that isn't on the bottom bar, as big tiles. */
export default function More() {
  const c = useColors();
  const router = useRouter();
  const { user } = useSession();
  const { t } = useT();
  const keys = moreFor(user?.role);
  return (
    <Screen title={t('More')}>
      <View style={s.grid}>
        {keys.map((k, i) => (
          <Pressable key={k} onPress={() => router.navigate(`/${k === 'index' ? '' : k}` as never)} accessibilityRole="button"
            style={({ pressed }) => [s.tile, shadow, { backgroundColor: c.card, transform: [{ scale: pressed ? 0.97 : 1 }] }]}>
            <View style={[s.dot, { backgroundColor: c.bg === '#ffffff' ? TINTS[i % TINTS.length] : c.soft }]}><Icon name={SCREENS[k].icon} color={c.red} size={24} /></View>
            <Text style={[s.title, { color: c.ink }]}>{t(SCREENS[k].title)}</Text>
            <Text style={{ color: c.mute, fontSize: 13 }}>{t(SCREENS[k].hint)}</Text>
          </Pressable>
        ))}
      </View>
    </Screen>
  );
}

const s = StyleSheet.create({
  grid: { flexDirection: 'row', flexWrap: 'wrap', gap: 12 },
  tile: { width: '47%', flexGrow: 1, minHeight: 130, borderRadius: 18, padding: 16, gap: 6 },
  dot: { width: 46, height: 46, borderRadius: 23, alignItems: 'center', justifyContent: 'center', marginBottom: 4 },
  title: { fontSize: 17, fontFamily: fonts.bold },
});
