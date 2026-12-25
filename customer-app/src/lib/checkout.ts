// The rules of checkout that don't draw anything, so they can be tested on their own.
import type { OrderBody, Quote } from './api';

export type Contact = { name: string; phone: string; address: string; note: string };
export const NO_CONTACT: Contact = { name: '', phone: '', address: '', note: '' };

export type Attempt = { key: string; id: string };
/**
 * The id sent with an order. The same order keeps its id, so pressing the button twice, or again after the connection
 * dropped, places it once; a changed order is a new one.
 */
export function attemptFor(last: Attempt | null, body: OrderBody, newId: () => string): Attempt {
  const key = JSON.stringify(body);
  return last?.key === key ? last : { key, id: newId() };
}

/** What still stops the order, as the text to show, or null when it can be placed. */
export function missing(o: { open: boolean; count: number; delivery: boolean; zoneId: number | null; needsPin: boolean; pinned: boolean; contact: Contact; quote: Quote | null }): string | null {
  if (!o.open) return "This restaurant isn't taking online orders right now. You can still look at the menu.";
  if (o.count === 0) return 'Your basket is empty.';
  if (o.delivery && o.quote?.problem) return o.quote.problem;
  if (o.delivery && o.needsPin && !o.pinned) return 'Mark where we should deliver on the map, or share your location.';
  if (o.delivery && o.zoneId === null) return 'Choose where we should deliver.';
  if (o.delivery && o.contact.address.trim().length < 5) return 'Enter your delivery address.';
  if (o.contact.name.trim().length < 2) return 'Enter your name.';
  if (o.contact.phone.replace(/\D/g, '').length < 10) return 'Enter your mobile number.';
  return null;
}

export const rupees = (n: number, currency: string) => `${currency === 'INR' ? '₹' : 'Rs'} ${n.toLocaleString('en-IN', { maximumFractionDigits: 2 })}`;

export const methodLabel = (m: string, delivery: boolean) =>
  m === 'Cash' ? (delivery ? 'Cash on delivery' : 'Pay at the counter') : m === 'UPI' ? 'UPI (GPay, PhonePe, Paytm)' : m === 'Wallet' ? 'Nepali Grains wallet' : m;

/** A past order as a basket. The menu leaves out dishes it no longer has. */
export const basketFrom = (lines: { menuItemId: number; quantity: number }[]) => Object.fromEntries(lines.map(l => [l.menuItemId, l.quantity]));
