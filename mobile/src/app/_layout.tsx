import { Tabs } from 'expo-router/tabs';
import { OutletProvider } from '@/lib/outlet';
import { useColors } from '@/lib/theme';

export default function Layout() {
  const c = useColors();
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
        <Tabs.Screen name="index" options={{ title: 'POS' }} />
        <Tabs.Screen name="kitchen" options={{ title: 'Kitchen' }} />
        <Tabs.Screen name="stock" options={{ title: 'Stock' }} />
        <Tabs.Screen name="staff" options={{ title: 'Staff' }} />
      </Tabs>
    </OutletProvider>
  );
}
