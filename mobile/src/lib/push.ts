import { Platform } from 'react-native';
import Constants from 'expo-constants';
import * as Device from 'expo-device';
import * as Notifications from 'expo-notifications';
import { api } from '@/lib/api';

/**
 * Push notifications through Expo's free push service: new website orders for the kitchen, new and ready deliveries for riders.
 * Needs the app's Expo project id (EAS), from app.json extra.eas.projectId or EXPO_PUBLIC_EAS_PROJECT_ID, and a real phone.
 */
let current: string | null = null;

Notifications.setNotificationHandler({
  handleNotification: async () => ({ shouldShowBanner: true, shouldShowList: true, shouldPlaySound: true, shouldSetBadge: false }),
});

export async function registerPush(): Promise<string | null> {
  if (Platform.OS === 'web' || !Device.isDevice) return null;
  const projectId = (Constants.expoConfig?.extra?.eas as { projectId?: string } | undefined)?.projectId ?? process.env.EXPO_PUBLIC_EAS_PROJECT_ID;
  if (!projectId) return null;
  try {
    if (Platform.OS === 'android')
      await Notifications.setNotificationChannelAsync('orders', { name: 'Orders and deliveries', importance: Notifications.AndroidImportance.HIGH, sound: 'default' });
    let { status } = await Notifications.getPermissionsAsync();
    if (status !== 'granted') status = (await Notifications.requestPermissionsAsync()).status;
    if (status !== 'granted') return null;
    const token = (await Notifications.getExpoPushTokenAsync({ projectId })).data;
    await api.registerDevice(token, Platform.OS);
    current = token;
    return token;
  } catch {
    return null; // no network or no Google Play services: the app works without push
  }
}

/** Called before signing out, while the token still works, so the next person on this phone doesn't get the alerts. */
export async function unregisterPush() {
  if (!current) return;
  const token = current;
  current = null;
  await api.unregisterDevice(token).catch(() => {});
}

/** Opens the screen a notification points to when it's tapped. */
export function onPushTap(open: (url: string) => void) {
  const sub = Notifications.addNotificationResponseReceivedListener(r => {
    const url = (r.notification.request.content.data as { url?: string } | undefined)?.url;
    if (url) open(url);
  });
  return () => sub.remove();
}
