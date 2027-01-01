import { API_URL } from "@ng/ui/api";
import type { Refund } from "./refund";

// The customer website. No sign-in: the API's /api/shop endpoints are public.
export type ShopOutletSummary = { id: number; name: string; city: string; countryCode: "NP" | "IN"; address: string | null; open: boolean;
  /** When it takes online orders, like 10:00-22:00. Empty: at any time. */
  orderHours?: string | null };
export type ShopAr = { modelUrl: string; sizeCm: number | null; aroma: string | null; taste: string | null; spice: number | null; portion: string | null };
export type ShopItem = { id: number; name: string; category: string; price: number; ar: ShopAr | null;
  /** A photo of the dish. photoIsSample: a stock photo, not the restaurant's own, so the page must say so. */
  photoUrl?: string | null; photoIsSample?: boolean;
  /** As the restaurant marked them. An empty list is not a promise that there are none. */
  allergens?: string[] | null; diet?: string | null };
/** Who a customer is buying from, as the law wants it shown. */
export type Seller = { name: string; address: string | null; taxLabel: string; taxNumber: string | null; foodLicence: string | null; phone: string | null };
export type ShopZone = { id: number; name: string; fee: number; minOrder: number; minutes: number;
  shape: [number, number][] | null; maxKm: number | null; feePerKm: number };
export type ShopOutlet = ShopOutletSummary & {
  currency: string; taxMode: "Inclusive" | "Exclusive"; taxRate: number; taxName: string;
  menu: ShopItem[]; zones: ShopZone[]; paymentMethods: string[]; tipChoices: number[] | null;
  latitude: number | null; longitude: number | null;
  /** Delivery orders are refused without a place on the map. */
  needsPin?: boolean;
  seller?: Seller | null;
};
export type Quote = { items: number; deliveryFee: number; subtotal: number; tax: number; total: number; currency: string; problem: string | null;
  zoneId: number | null; km: number | null };
export type Track = {
  code: string; outletId: number; outletName: string; outletCity: string; outletPhone: string | null; number: number; type: "Delivery" | "Pickup"; status: string;
  currency: string; lines: { menuItemId: number; name: string; quantity: number; unitPrice: number }[];
  deliveryFee: number; subtotal: number; tax: number; total: number; paymentMethod: string;
  payment: { method: string; status: string; checkoutUrl: string | null; qrImageUrl: string | null; error: string | null;
    /** The payment service's number for it, once paid. */
    reference?: string | null; paidAt?: string | null } | null;
  seller?: Seller | null;
  createdAt: string; name: string;
  delivery: { status: string; zone: string; address: string; promisedMinutes: number; riderName: string | null; riderPhone: string | null; failReason: string | null } | null;
  /** Progress, with the time each step happened; step is the one the order is at now. */
  steps: { label: string; at: string | null }[]; step: number;
  etaAt: string | null; late: boolean; canCancel: boolean;
  map: { outletLat: number | null; outletLng: number | null; dropLat: number | null; dropLng: number | null;
    riderLat: number | null; riderLng: number | null; riderAt: string | null } | null;
  rating: { food: number; rider: number | null; comment: string | null } | null; canRate: boolean; tip: number;
  refunds: Refund[];
};
/** A hotel that takes requests on the website, its rooms and its trips, halls and services. */
export type ShopHotel = { id: number; name: string; city: string };
export type ShopHotelRoom = { id: number; name: string; sleeps: number; rate: number; note: string | null; free: boolean | null };
export type ShopHotelService = { id: number; kind: string; name: string; description: string | null; price: number; per: "Person" | "Booking" | "Hour"; capacity: number | null; minutes: number; times: string[]; noticeHours: number;
  partner: string | null; licenceNo: string | null };
export type ShopHotelPage = ShopHotel & { legalName: string; address: string; phone: string; taxLabel: string; taxNumber: string; terms: string; checkIn: string; checkOut: string; currency: string; today: string;
  rooms: ShopHotelRoom[]; services: ShopHotelService[] };
/** Rules head office sets on the Settings page. */
export type ShopRules = { cateringMinGuests: number; cateringLeadDays: number; cateringDepositPercent: number; complaintUrgentHours: number; complaintNormalHours: number };
export type Address = { id: number; label: string; address: string; note: string | null; latitude: number | null; longitude: number | null };
export type Account = { id: number; countryCode: "NP" | "IN"; phone: string; name: string; addresses: Address[]; phoneVerified: boolean; hasPassword: boolean };
/** needed is false when no text can be sent right now: then a password signs in, and a new account's wallet stays closed. */
export type PhoneCode = { needed: boolean; validMinutes: number; resendSeconds: number };
export type CustomerSession = { token: string; account: Account };
/** need: what else to ask first. "name" for a new customer, "password" for an older account that never proved this number. */
export type SignInAnswer = { need: "name" | "password" | null; session: CustomerSession | null };
export type PastOrder = { code: string; outletId: number; outletName: string; number: number; type: string; status: string; total: number; currency: string;
  createdAt: string; lines: { menuItemId: number; name: string; quantity: number; unitPrice: number }[]; food: number | null; delivered: boolean };

const TOKEN = "ng.token";
/** The customer's sign-in on this browser, kept until they sign out. */
export const customerToken = {
  get: () => { try { return localStorage.getItem(TOKEN); } catch { return null; } },
  set: (t: string | null) => { try { if (t) localStorage.setItem(TOKEN, t); else localStorage.removeItem(TOKEN); } catch { /* private mode */ } },
};

/** Calls the public shop API and turns a validation problem into a plain sentence. */
export async function shop<T>(path: string, init?: { method?: string; body?: unknown }): Promise<T> {
  const token = customerToken.get();
  const headers: Record<string, string> = {};
  if (init?.body !== undefined) headers["content-type"] = "application/json";
  if (token) headers["X-Customer-Token"] = token;
  const res = await fetch(`${API_URL}/api/shop${path}`, {
    method: init?.method ?? "GET",
    headers,
    body: init?.body === undefined ? undefined : JSON.stringify(init.body),
  });
  if (!res.ok) {
    if (res.status === 401 && path.startsWith("/account") && path !== "/account/login") customerToken.set(null);
    let msg = res.status === 429 ? "Too many tries. Please wait a minute." : res.status === 404 ? "Not found." : "Something went wrong. Please try again.";
    try {
      const b = await res.json();
      const first = b.errors ? Object.values(b.errors as Record<string, string[]>).flat()[0] : null;
      msg = first ?? b.detail ?? b.title ?? msg;
    } catch { /* not JSON */ }
    throw new Error(msg);
  }
  return (res.status === 204 ? undefined : res.json()) as Promise<T>;
}

export const rupees = (n: number, currency: string) =>
  `${currency === "INR" ? "₹" : "Rs"} ${n.toLocaleString(currency === "INR" ? "en-IN" : "en-IN", { maximumFractionDigits: 2 })}`;

export const methodLabel = (m: string, delivery: boolean) =>
  m === "Cash" ? (delivery ? "Cash on delivery" : "Pay at the counter") : m === "UPI" ? "UPI (GPay, PhonePe, Paytm)" : m === "Wallet" ? "Nepali Grains wallet" : m;

/** Remembered on this phone so a returning customer doesn't type it all again. */
export const remembered = {
  get: <T,>(key: string, fallback: T): T => {
    try { return JSON.parse(localStorage.getItem(`ng.${key}`) ?? "null") ?? fallback; } catch { return fallback; }
  },
  set: (key: string, v: unknown) => { try { localStorage.setItem(`ng.${key}`, JSON.stringify(v)); } catch { /* private mode */ } },
};

/** Browser notifications for one order (standard Web Push). False when this browser or the server can't do it. */
export async function canNotify(): Promise<string | null> {
  if (typeof window === "undefined" || !("serviceWorker" in navigator) || !("PushManager" in window) || !("Notification" in window)) return null;
  try { return (await shop<{ publicKey: string }>("/push-key")).publicKey; } catch { return null; }
}

export async function notifyMe(code: string, publicKey: string): Promise<"on" | "denied"> {
  if ((await Notification.requestPermission()) !== "granted") return "denied";
  const reg = await navigator.serviceWorker.register("/sw.js");
  await navigator.serviceWorker.ready;
  const pad = "=".repeat((4 - (publicKey.length % 4)) % 4);
  const key = Uint8Array.from(atob((publicKey + pad).replace(/-/g, "+").replace(/_/g, "/")), ch => ch.charCodeAt(0));
  const sub = (await reg.pushManager.getSubscription()) ?? await reg.pushManager.subscribe({ userVisibleOnly: true, applicationServerKey: key });
  const json = sub.toJSON() as { endpoint: string; keys: { p256dh: string; auth: string } };
  await shop(`/track/${code}/subscribe`, { method: "POST", body: { endpoint: json.endpoint, keys: json.keys } });
  return "on";
}

export type ShopWallet = { currency: string; balance: number; maxBalance: number;
  entries: { kind: string; amount: number; balanceAfter: number; outlet: string | null; orderNumber: number | null; method: string | null; at: string }[] };
