import { useEffect } from 'react';
import { ActivityIndicator, View } from 'react-native';
import { router } from 'expo-router';
import { Tabs } from 'expo-router/tabs';
import { Login, MustChangePassword } from '@/components/login';
import { LangProvider, useT } from '@/lib/i18n';
import { OutboxProvider } from '@/lib/outbox';
import { OutletProvider } from '@/lib/outlet';
import { onPushTap } from '@/lib/push';
import { SessionProvider, useSession } from '@/lib/session';
import { useFonts, JosefinSans_400Regular, JosefinSans_500Medium, JosefinSans_600SemiBold, JosefinSans_700Bold } from '@expo-google-fonts/josefin-sans';
import { fonts, useColors } from '@/lib/theme';

export default function Layout() {
  // Josefin Sans is bundled with the app; screens use the system font for the moment it takes to load.
  useFonts({ JosefinSans_400Regular, JosefinSans_500Medium, JosefinSans_600SemiBold, JosefinSans_700Bold });
  return (
    <LangProvider>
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
  const { user, ready, can } = useSession();
  const { t } = useT();
  // Tapping a notification opens its screen, for example Deliveries.
  useEffect(() => onPushTap(url => router.push(url as never)), []);
  if (!ready) return <View style={{ flex: 1, justifyContent: 'center', backgroundColor: c.bg }}><ActivityIndicator /></View>;
  if (!user) return <Login />;
  if (user.mustChangePassword) return <MustChangePassword />;

  // Each tab shows only for the roles the API lets use it. href: null hides a tab.
  const show = (ok: boolean) => (ok ? {} : { href: null });
  return (
    <OutletProvider>
      <Tabs
        screenOptions={{
          headerShown: false,
          tabBarActiveTintColor: c.red,
          tabBarInactiveTintColor: c.mute,
          tabBarStyle: { backgroundColor: c.bg, borderTopColor: c.line },
          tabBarIconStyle: { display: 'none' },
          tabBarLabelStyle: { fontSize: 12, fontFamily: fonts.semi },
          tabBarLabelPosition: 'below-icon',
        }}>
        <Tabs.Screen name="index" options={{ title: t('POS'), ...show(can('Manager', 'Cashier')) }} />
        <Tabs.Screen name="tables" options={{ title: t('Tables'), ...show(can('Manager', 'Cashier')) }} />
        <Tabs.Screen name="orders" options={{ title: t('Orders'), ...show(can('Manager', 'Cashier')) }} />
        <Tabs.Screen name="deliveries" options={{ title: t('Deliveries'), ...show(can('Manager', 'Cashier', 'Rider')) }} />
        <Tabs.Screen name="kitchen" options={{ title: t('Kitchen'), ...show(!can('Rider')) }} />
        <Tabs.Screen name="stock" options={{ title: t('Stock'), ...show(can('Manager', 'Cook')) }} />
        <Tabs.Screen name="rota" options={{ title: t('Rota') }} />
        <Tabs.Screen name="sales" options={{ title: t('Sales'), ...show(can('Manager')) }} />
        <Tabs.Screen name="printer" options={{ title: t('Printer'), href: null }} />
        <Tabs.Screen name="staff" options={{ title: t('Staff'), ...show(can('Manager')) }} />
      </Tabs>
    </OutletProvider>
  );
}
