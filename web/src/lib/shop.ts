import { API_URL } from "@/lib/api";

// The customer website. No sign-in: the API's /api/shop endpoints are public.
export type ShopOutletSummary = { id: number; name: string; city: string; countryCode: "NP" | "IN"; address: string | null; open: boolean };
export type ShopItem = { id: number; name: string; category: string; price: number };
export type ShopZone = { id: number; name: string; fee: number; minOrder: number; minutes: number };
export type ShopOutlet = ShopOutletSummary & {
  currency: string; taxMode: "Inclusive" | "Exclusive"; taxRate: number; taxName: string;
  menu: ShopItem[]; zones: ShopZone[]; paymentMethods: string[];
};
export type Quote = { items: number; deliveryFee: number; subtotal: number; tax: number; total: number; currency: string; problem: string | null };
export type Track = {
  code: string; outletId: number; outletName: string; outletCity: string; outletPhone: string | null; number: number; type: "Delivery" | "Pickup"; status: string;
  currency: string; lines: { menuItemId: number; name: string; quantity: number; unitPrice: number }[];
  deliveryFee: number; subtotal: number; tax: number; total: number; paymentMethod: string;
  payment: { method: string; status: string; checkoutUrl: string | null; qrImageUrl: string | null; error: string | null } | null;
  createdAt: string; name: string;
  delivery: { status: string; zone: string; address: string; promisedMinutes: number; riderName: string | null; riderPhone: string | null; failReason: string | null } | null;
  /** Progress, with the time each step happened; step is the one the order is at now. */
  steps: { label: string; at: string | null }[]; step: number;
  etaAt: string | null; late: boolean; canCancel: boolean;
  map: { outletLat: number | null; outletLng: number | null; dropLat: number | null; dropLng: number | null;
    riderLat: number | null; riderLng: number | null; riderAt: string | null } | null;
};

/** Calls the public shop API and turns a validation problem into a plain sentence. */
export async function shop<T>(path: string, init?: { method?: string; body?: unknown }): Promise<T> {
  const res = await fetch(`${API_URL}/api/shop${path}`, {
    method: init?.method ?? "GET",
    headers: init?.body === undefined ? undefined : { "content-type": "application/json" },
    body: init?.body === undefined ? undefined : JSON.stringify(init.body),
  });
  if (!res.ok) {
    let msg = res.status === 429 ? "Too many tries. Please wait a minute." : res.status === 404 ? "Not found." : "Something went wrong. Please try again.";
    try {
      const b = await res.json();
      const first = b.errors ? Object.values(b.errors as Record<string, string[]>).flat()[0] : null;
      msg = first ?? b.detail ?? b.title ?? msg;
    } catch { /* not JSON */ }
    throw new Error(msg);
  }
  return res.json() as Promise<T>;
}

export const rupees = (n: number, currency: string) =>
  `${currency === "INR" ? "₹" : "Rs"} ${n.toLocaleString(currency === "INR" ? "en-IN" : "en-IN", { maximumFractionDigits: 2 })}`;

export const methodLabel = (m: string, delivery: boolean) =>
  m === "Cash" ? (delivery ? "Cash on delivery" : "Pay at the counter") : m === "UPI" ? "UPI (GPay, PhonePe, Paytm)" : m;

/** Remembered on this phone so a returning customer doesn't type it all again. */
export const remembered = {
  get: <T,>(key: string, fallback: T): T => {
    try { return JSON.parse(localStorage.getItem(`ng.${key}`) ?? "null") ?? fallback; } catch { return fallback; }
  },
  set: (key: string, v: unknown) => { try { localStorage.setItem(`ng.${key}`, JSON.stringify(v)); } catch { /* private mode */ } },
};
