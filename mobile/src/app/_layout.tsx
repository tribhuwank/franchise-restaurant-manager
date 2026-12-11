import { ActivityIndicator, View } from 'react-native';
import { Tabs } from 'expo-router/tabs';
import { Login, MustChangePassword } from '@/components/login';
import { OutboxProvider } from '@/lib/outbox';
import { OutletProvider } from '@/lib/outlet';
import { SessionProvider, useSession } from '@/lib/session';
import { useColors } from '@/lib/theme';

export default function Layout() {
  return (
    <SessionProvider>
      <OutboxProvider>
        <Gate />
      </OutboxProvider>
    </SessionProvider>
  );
}

function Gate() {
  const c = useColors();
  const { user, ready, can } = useSession();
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
          tabBarLabelStyle: { fontSize: 15, fontWeight: '600' },
          tabBarLabelPosition: 'below-icon',
        }}>
        <Tabs.Screen name="index" options={{ title: 'POS', ...show(can('Manager', 'Cashier')) }} />
        <Tabs.Screen name="tables" options={{ title: 'Tables', ...show(can('Manager', 'Cashier')) }} />
        <Tabs.Screen name="orders" options={{ title: 'Orders', ...show(can('Manager', 'Cashier')) }} />
        <Tabs.Screen name="kitchen" options={{ title: 'Kitchen' }} />
        <Tabs.Screen name="stock" options={{ title: 'Stock', ...show(can('Manager', 'Cook')) }} />
        <Tabs.Screen name="rota" options={{ title: 'Rota' }} />
        <Tabs.Screen name="sales" options={{ title: 'Sales', ...show(can('Manager')) }} />
        <Tabs.Screen name="printer" options={{ title: 'Printer', href: null }} />
        <Tabs.Screen name="staff" options={{ title: 'Staff', ...show(can('Manager')) }} />
      </Tabs>
    </OutletProvider>
  );
}
