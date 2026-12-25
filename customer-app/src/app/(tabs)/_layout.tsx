import { Tabs } from 'expo-router/tabs';
import { useSafeAreaInsets } from 'react-native-safe-area-context';
import { Icon, type IconName } from '@/components/icon';
import { useT } from '@/lib/i18n';
import { fonts, useColors } from '@/lib/theme';

export default function TabLayout() {
  const c = useColors();
  const { t, lang } = useT();
  const insets = useSafeAreaInsets();
  const tab = (title: string, icon: IconName) => ({ title, tabBarIcon: ({ color }: { color: unknown }) => <Icon name={icon} color={String(color)} /> });
  return (
    <Tabs screenOptions={{
      headerShown: false,
      tabBarActiveTintColor: c.red,
      tabBarInactiveTintColor: c.mute,
      tabBarStyle: { backgroundColor: c.card, borderTopWidth: 1, borderTopColor: c.line, height: 68 + insets.bottom, paddingTop: 6, paddingBottom: 8 + insets.bottom },
      // Devanagari letters reach above and below the line, so it needs a taller one.
      tabBarLabelStyle: { fontSize: 12, lineHeight: 20, fontFamily: lang === 'en' ? fonts.semi : undefined },
      tabBarLabelPosition: 'below-icon',
    }}>
      <Tabs.Screen name="index" options={tab(t('Order'), 'UtensilsCrossed')} />
      <Tabs.Screen name="orders" options={tab(t('Your orders'), 'ReceiptText')} />
      <Tabs.Screen name="account" options={tab(t('Account'), 'User')} />
    </Tabs>
  );
}
