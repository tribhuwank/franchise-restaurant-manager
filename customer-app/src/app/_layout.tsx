import { useEffect } from 'react';
import { AppState, Platform } from 'react-native';
import { router, Stack } from 'expo-router';
import { StatusBar } from 'expo-status-bar';
import * as Notifications from 'expo-notifications';
import { useFonts, JosefinSans_400Regular, JosefinSans_500Medium, JosefinSans_600SemiBold, JosefinSans_700Bold } from '@expo-google-fonts/josefin-sans';
import { checkOrders, followingAny } from '@/lib/alerts';
import { LangProvider } from '@/lib/i18n';
import { SessionProvider } from '@/lib/session';
import { useBrandLoader, useColors, useDark } from '@/lib/theme';

export default function Layout() {
  useFonts({ JosefinSans_400Regular, JosefinSans_500Medium, JosefinSans_600SemiBold, JosefinSans_700Bold });
  useBrandLoader();
  const c = useColors();
  const dark = useDark();

  // While the app is open, look for news about orders on the way every 20 seconds.
  useEffect(() => {
    const look = async () => { if (AppState.currentState === 'active' && await followingAny()) await checkOrders().catch(() => {}); };
    look();
    const id = setInterval(look, 20_000);
    return () => clearInterval(id);
  }, []);

  return (
    <LangProvider>
      <SessionProvider>
        <StatusBar style={dark ? 'light' : 'dark'} />
        <Stack screenOptions={{ headerShown: false, contentStyle: { backgroundColor: c.page } }} />
        {Platform.OS !== 'web' && <AlertTaps />}
      </SessionProvider>
    </LangProvider>
  );
}

/** Tapping an alert opens its order, also when that tap is what starts the app. */
function AlertTaps() {
  const tapped = Notifications.useLastNotificationResponse();
  const code = tapped?.notification.request.content.data?.code;
  const id = tapped?.notification.request.identifier;
  useEffect(() => {
    if (typeof code === 'string' && /^[a-z0-9]{1,16}$/.test(code)) router.push({ pathname: '/track/[code]', params: { code } });
  }, [code, id]);
  return null;
}
