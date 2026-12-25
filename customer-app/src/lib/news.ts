// Works out what to tell the customer when their order moves on. The words match the server's own alerts (AlertSender.cs).
import type { Track } from './api';

export type Stage = 'placed' | 'cooking' | 'ready' | 'onway' | 'done' | 'failed' | 'cancelled';
export type News = { title: string; body: string; vars: Record<string, string | number> };
/** Stop following an order after this long, whatever state it is in. */
export const FOLLOW_MS = 12 * 60 * 60_000;

type Seen = Pick<Track, 'status' | 'type' | 'number' | 'outletName' | 'steps'> & { delivery: Pick<NonNullable<Track['delivery']>, 'status' | 'riderName'> | null };

export function stageOf(t: Seen): Stage {
  if (t.status === 'Cancelled') return 'cancelled';
  if (t.delivery?.status === 'Failed') return 'failed';
  if (t.steps.length > 0 && t.steps[t.steps.length - 1].at !== null) return 'done';
  if (t.delivery?.status === 'OnTheWay') return 'onway';
  if (t.status === 'Ready' || t.status === 'Served') return t.type === 'Pickup' ? 'ready' : 'cooking';
  return t.status === 'Preparing' ? 'cooking' : 'placed';
}

export const isOver = (s: Stage) => s === 'done' || s === 'failed' || s === 'cancelled';

/** The alert for an order that was at `before`, or null when nothing changed that they need to hear. */
export function newsFor(before: Stage, t: Seen): News | null {
  const now = stageOf(t);
  if (now === before) return null;
  const vars = { n: t.number, outlet: t.outletName, name: t.delivery?.riderName ?? '' };
  switch (now) {
    case 'cooking': return { title: 'Order #{n} confirmed', body: '{outlet} is making your food.', vars };
    case 'ready': return { title: 'Order #{n} is ready', body: 'Collect it at Nepali Grains {outlet}.', vars };
    case 'onway': return { title: 'Order #{n} is on the way', body: vars.name ? '{name} is bringing it now.' : 'Your rider is bringing it now.', vars };
    // They have just been handed a pickup order, so only a delivery is news.
    case 'done': return t.type === 'Delivery' ? { title: 'Order #{n} delivered', body: 'Enjoy your meal! Tap to rate it.', vars } : null;
    case 'failed': return { title: "We couldn't deliver order #{n}", body: 'The restaurant will call you.', vars };
    case 'cancelled': return { title: 'Order #{n} was cancelled', body: 'Tap to see it, or call the restaurant.', vars };
    default: return null;
  }
}
