import { Platform } from 'react-native';
import * as SecureStore from 'expo-secure-store';
import { store } from './store';
import type { Refund } from '../../../web/apps/shop/src/lib/refund.ts';

// The customer's side of the API: /api/shop, the same endpoints the ordering website uses.
export const API_URL = process.env.EXPO_PUBLIC_API_URL ?? 'http://localhost:5080';
export const SHOP_URL = process.env.EXPO_PUBLIC_SHOP_URL ?? 'http://localhost:3000';

export type OutletSummary = { id: number; name: string; city: string; countryCode: 'NP' | 'IN'; address: string | null; open: boolean;
  /** When it takes online orders, like 10:00-22:00. Empty or left out: at any time. */
  orderHours?: string | null };
export type Dish = { id: number; name: string; category: string; price: number; photoUrl?: string | null; photoIsSample?: boolean;
  /** As the restaurant marked them; an older server doesn't say. An empty list is not a promise that there are none. */
  allergens?: string[] | null; diet?: string | null };
export type Seller = { name: string; address: string | null; taxLabel: string; taxNumber: string | null; foodLicence: string | null; phone: string | null };
export type Zone = { id: number; name: string; fee: number; minOrder: number; minutes: number; shape: [number, number][] | null; maxKm: number | null; feePerKm: number };
export type Outlet = OutletSummary & {
  currency: string; taxMode: 'Inclusive' | 'Exclusive'; taxRate: number; taxName: string;
  menu: Dish[]; zones: Zone[]; paymentMethods: string[]; tipChoices: number[] | null; latitude: number | null; longitude: number | null;
  /** A delivery needs a spot on the map. Older servers don't say, and don't need one. */
  needsPin?: boolean;
  seller?: Seller | null;
};
export type Line = { menuItemId: number; quantity: number };
export type BoughtLine = Line & { name: string; unitPrice: number };
export type Quote = { items: number; deliveryFee: number; subtotal: number; tax: number; total: number; currency: string; problem: string | null; zoneId: number | null; km: number | null };
export type OrderBody = {
  type: 'Delivery' | 'Pickup'; lines: Line[]; name: string; phone: string; paymentMethod: string; tip: number;
  zoneId: number | null; address: string | null; note: string | null; latitude: number | null; longitude: number | null;
};
export type Track = {
  code: string; outletId: number; outletName: string; outletCity: string; outletPhone: string | null; number: number; type: 'Delivery' | 'Pickup'; status: string;
  currency: string; lines: BoughtLine[]; deliveryFee: number; subtotal: number; tax: number; total: number; paymentMethod: string;
  payment: { method: string; status: string; checkoutUrl: string | null; qrImageUrl: string | null; error: string | null } | null;
  createdAt: string; name: string;
  delivery: { status: string; zone: string; address: string; promisedMinutes: number; riderName: string | null; riderPhone: string | null; failReason: string | null } | null;
  /** Progress, with the time each step happened; step is the one the order is at now. */
  steps: { label: string; at: string | null }[]; step: number;
  etaAt: string | null; late: boolean; canCancel: boolean;
  map: { outletLat: number | null; outletLng: number | null; dropLat: number | null; dropLng: number | null; riderLat: number | null; riderLng: number | null; riderAt: string | null } | null;
  rating: { food: number; rider: number | null; comment: string | null } | null; canRate: boolean; tip: number;
  /** Money coming back. Missing from a server that hasn't been updated yet. */
  refunds?: Refund[];
};
export type Address = { id: number; label: string; address: string; note: string | null; latitude: number | null; longitude: number | null };
export type Account = { id: number; countryCode: 'NP' | 'IN'; phone: string; name: string; addresses: Address[];
  /** False: the wallet on the number stays closed until it's confirmed. Older servers don't say. */
  phoneVerified?: boolean; hasPassword?: boolean };
/** needed is false when no text can be sent right now: then a password signs in or up instead. */
export type PhoneCode = { needed: boolean; validMinutes: number; resendSeconds: number };
export type CustomerSession = { token: string; account: Account };
/** need: what else to ask first. 'name' for a new customer, 'password' for an older account that never proved this number. */
export type SignInAnswer = { need: 'name' | 'password' | null; session: CustomerSession | null };
export type PastOrder = { code: string; outletId: number; outletName: string; number: number; type: string; status: string; total: number; currency: string; createdAt: string;
  lines: BoughtLine[]; food: number | null; delivered: boolean };
export type Wallet = { currency: string; balance: number; entries: { kind: string; amount: number; outlet: string | null; orderNumber: number | null; at: string }[] };

/** status is 0 when no answer came back, so the order may or may not have arrived. */
export class ApiError extends Error {
  constructor(message: string, readonly status: number) { super(message); }
}

// The sign-in is kept in the phone's own encrypted store. Browsers, used only while developing, have none.
const TOKEN = 'ng.token';
const web = Platform.OS === 'web';
export const token = {
  get: (): Promise<string | null> => (web ? store.get<string>('token') : SecureStore.getItemAsync(TOKEN).catch(() => null)),
  set: async (t: string | null) => {
    if (web) await store.set('token', t);
    else if (t) await SecureStore.setItemAsync(TOKEN, t);
    else await SecureStore.deleteItemAsync(TOKEN).catch(() => {});
  },
};

/** Calls the shop API and turns a refusal into a plain sentence, written in English like the server's own. */
export async function shop<T>(path: string, body?: unknown, method = body === undefined ? 'GET' : 'POST'): Promise<T> {
  const headers: Record<string, string> = {};
  if (body !== undefined) headers['content-type'] = 'application/json';
  const t = await token.get();
  if (t) headers['X-Customer-Token'] = t;
  const abort = new AbortController();
  const timer = setTimeout(() => abort.abort(), 20_000);
  try {
    const res = await fetch(`${API_URL}/api/shop${path}`, { method, headers, body: body === undefined ? undefined : JSON.stringify(body), signal: abort.signal });
    if (!res.ok) throw new ApiError(await reason(res), res.status);
    return (res.status === 204 ? undefined : await res.json()) as T;
  } catch (e) {
    if (e instanceof ApiError) throw e;
    throw new ApiError("Can't reach the restaurant. Check your internet and try again.", 0);
  } finally { clearTimeout(timer); }
}

async function reason(res: Response): Promise<string> {
  const fallback = res.status === 429 ? 'Too many tries. Please wait a minute.' : res.status === 401 ? 'Please sign in again.' : res.status === 404 ? 'Not found.' : 'Something went wrong. Please try again.';
  try {
    const b = await res.json();
    if (typeof b === 'string') return b;
    return (b.errors ? Object.values(b.errors as Record<string, string[]>).flat()[0] : null) ?? b.detail ?? b.title ?? fallback;
  } catch { return fallback; }
}

export const message = (e: unknown) => (e instanceof Error ? e.message : String(e));
