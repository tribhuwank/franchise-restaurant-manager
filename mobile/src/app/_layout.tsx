import { useEffect } from 'react';
import { ActivityIndicator, View } from 'react-native';
import { router } from 'expo-router';
import { Tabs } from 'expo-router/tabs';
import { Login, MustChangePassword } from '@/components/login';
import { LangProvider, useT } from '@/lib/i18n';
import { OutboxProvider } from '@/lib/outbox';
import { OutletProvider, useOutlet } from '@/lib/outlet';
import { onPushTap } from '@/lib/push';
import { useRestaurant } from '@/lib/restaurant';
import { SessionProvider, useSession } from '@/lib/session';
import { useFonts, JosefinSans_400Regular, JosefinSans_500Medium, JosefinSans_600SemiBold, JosefinSans_700Bold } from '@expo-google-fonts/josefin-sans';
import { useSafeAreaInsets } from 'react-native-safe-area-context';
import { fonts, useColors, useBrandLoader } from '@/lib/theme';
import { Icon } from '@/components/icon';
import { barFor, moreFor, screenAt, type ScreenKey } from '@/lib/nav';

const OFF_BAR = { tabBarButton: () => null, tabBarItemStyle: { display: 'none' as const } };

export default function Layout() {
  // Josefin Sans is bundled with the app; screens use the system font for the moment it takes to load.
  useFonts({ JosefinSans_400Regular, JosefinSans_500Medium, JosefinSans_600SemiBold, JosefinSans_700Bold });
  useBrandLoader();
  const restaurant = useRestaurant();
  // Each restaurant has its own session, outlets and waiting orders: start them afresh when the phone changes restaurant.
  if (restaurant === null) return null;
  return (
    <LangProvider key={restaurant}>
      <SessionProvider>
        <OutboxProvider>
          <Gate />
        </OutboxProvider>
      </SessionProvider>
    </LangProvider>
  );
}

function Gate() {
  const c = useColors();
  const { user, ready } = useSession();
  // Tapping a notification opens its screen, for example Deliveries.
  useEffect(() => onPushTap(url => router.push(url as never)), []);
  if (!ready) return <View style={{ flex: 1, justifyContent: 'center', backgroundColor: c.bg }}><ActivityIndicator /></View>;
  if (!user) return <Login />;
  if (user.mustChangePassword) return <MustChangePassword />;
  return <OutletProvider><Screens role={user.role} /></OutletProvider>;
}

function Screens({ role }: { role: string }) {
  const c = useColors();
  const { t } = useT();
  const { outlet } = useOutlet();
  const insets = useSafeAreaInsets();
  // Each role gets its own bottom bar: up to four busiest screens, then More for the rest (lib/nav.ts). A hotel without a restaurant has fewer.
  // The rest stay off the bar by drawing no button. Not with href: null: since SDK 58 that sends every visit back to the first tab.
  const bar = barFor(role, outlet);
  const more = moreFor(role, outlet);
  const tab = (key: ScreenKey) => ({
    title: t(screenAt(key, outlet).title),
    tabBarIcon: ({ color }: { color: unknown }) => <Icon name={screenAt(key, outlet).icon} color={String(color)} />,
    ...(bar.includes(key) ? {} : OFF_BAR),
  });
  return (
    <Tabs
      screenOptions={{
        headerShown: false,
        tabBarActiveTintColor: c.red,
        tabBarInactiveTintColor: c.mute,
        tabBarStyle: { backgroundColor: c.card, borderTopWidth: 1, borderTopColor: c.line, height: 64 + insets.bottom, paddingTop: 6, paddingBottom: 8 + insets.bottom },
        tabBarLabelStyle: { fontSize: 12, fontFamily: fonts.semi },
        tabBarLabelPosition: 'below-icon',
      }}>
      {(['index', 'hotel', 'tables', 'orders', 'deliveries', 'kitchen', 'stock', 'rota', 'sales', 'staff', 'printer'] as ScreenKey[]).map(k =>
        <Tabs.Screen key={k} name={k} options={tab(k)} />)}
      <Tabs.Screen name="more" options={{ title: t('More'), tabBarIcon: ({ color }) => <Icon name="Ellipsis" color={String(color)} />, ...(more.length ? {} : OFF_BAR) }} />
    </Tabs>
  );
}
