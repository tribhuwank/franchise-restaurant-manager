import { Platform } from 'react-native';
import * as BackgroundTask from 'expo-background-task';
import * as Notifications from 'expo-notifications';
import * as TaskManager from 'expo-task-manager';
import { ApiError, shop, type Track } from './api';
import { FOLLOW_MS, isOver, newsFor, stageOf, type Stage } from './news';
import { store } from './store';
import { translate, type Lang } from './strings';

/**
 * Tells the customer when their order moves on, with no push account: the phone itself asks the server and shows the alert.
 * While the app is open that is every 20 seconds. Once it is closed Android wakes the app about every 15 minutes (its shortest
 * gap), so an alert can come late. Instant alerts to a closed app need a free Firebase account (see README).
 */
const TASK = 'order-news';
const CHANNEL = 'orders';
const phone = Platform.OS !== 'web';
type Following = Record<string, { stage: Stage; since: number }>;

if (phone) {
  Notifications.setNotificationHandler({
    handleNotification: async () => ({ shouldShowBanner: true, shouldShowList: true, shouldPlaySound: true, shouldSetBadge: false }),
  });
  TaskManager.defineTask(TASK, async () => {
    try { await checkOrders(); return BackgroundTask.BackgroundTaskResult.Success; } catch { return BackgroundTask.BackgroundTaskResult.Failed; }
  });
}

// One change at a time, so two checks at once can't tell the same news twice.
let queue: Promise<unknown> = Promise.resolve();
function update(change: (f: Following) => Promise<void>): Promise<void> {
  const next = queue.then(async () => {
    const f = (await store.get<Following>('following')) ?? {};
    await change(f);
    await store.set('following', f);
    if (phone && Object.keys(f).length === 0) await BackgroundTask.unregisterTaskAsync(TASK).catch(() => {});
  });
  queue = next.catch(() => {});
  return next;
}

export type AlertsState = 'on' | 'off' | 'blocked';
/** Whether alerts can show. 'blocked' means Android won't ask again, so only its settings can turn them on. */
export async function alertsState(): Promise<AlertsState> {
  const p = await Notifications.getPermissionsAsync();
  return p.granted ? 'on' : p.canAskAgain ? 'off' : 'blocked';
}

/** Asks to show order alerts. Allowing them is all it takes: there is no second switch. Only for the customer's own orders, never for offers. */
export async function askForAlerts(): Promise<AlertsState> {
  // Android 13 only shows the question once a channel exists.
  await Notifications.setNotificationChannelAsync(CHANNEL, { name: 'Your orders', importance: Notifications.AndroidImportance.HIGH, sound: 'default' });
  if ((await alertsState()) === 'off') await Notifications.requestPermissionsAsync();
  return alertsState();
}

/** Follow an order just placed. The first order asks to show alerts, when it is clear what they are for; after a no, only the Account tab asks again. */
export async function follow(t: Track) {
  await update(async f => { f[t.code] = { stage: stageOf(t), since: Date.now() }; });
  if (!phone) return;
  try {
    if (!(await store.get<boolean>('askedAlerts'))) { await store.set('askedAlerts', true); await askForAlerts(); }
    await BackgroundTask.registerTaskAsync(TASK, { minimumInterval: 15 });
  } catch { /* the order screen still updates by itself */ }
}

/** The customer is looking at this order, so what it shows isn't news. */
export const seen = (t: Track) => update(async f => {
  if (!f[t.code]) return;
  const stage = stageOf(t);
  if (isOver(stage)) delete f[t.code]; else f[t.code].stage = stage;
});

export const followingAny = async () => Object.keys((await store.get<Following>('following')) ?? {}).length > 0;
export const forgetAll = () => update(async f => { for (const k of Object.keys(f)) delete f[k]; });

/** Asks about every followed order and shows an alert for each that moved on. */
export const checkOrders = () => update(async f => {
  const lang = (await store.get<Lang>('lang')) ?? 'en';
  for (const [code, was] of Object.entries(f)) {
    if (Date.now() - was.since > FOLLOW_MS) { delete f[code]; continue; }
    let t: Track;
    try { t = await shop<Track>(`/track/${code}`); } catch (e) {
      if (e instanceof ApiError && e.status === 404) delete f[code];
      continue;
    }
    const news = newsFor(was.stage, t);
    if (news && phone) await Notifications.scheduleNotificationAsync({
      content: { title: translate(lang, news.title, news.vars), body: translate(lang, news.body, news.vars), data: { code } },
      trigger: Platform.OS === 'android' ? { channelId: CHANNEL } : null,
    }).catch(() => {});
    const stage = stageOf(t);
    if (isOver(stage)) delete f[code]; else was.stage = stage;
  }
});
