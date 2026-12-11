export const API_URL = process.env.NEXT_PUBLIC_API_URL ?? "http://localhost:5080";

export type OutletDay = {
  outletId: number; outlet: string; countryCode: "NP" | "IN"; currency: string; sales: number; salesInr: number;
  orders: number; target: number; targetInr: number; lowStockLines: number; staffOnShift: number;
};
export type FranchiseDay = { date: string; reportingCurrency: string; salesInr: number; targetInr: number; orders: number; outlets: OutletDay[] };
export type CentralMenuItem = { id: number; name: string; category: string; foodCostInr: number; active: boolean; prices: Record<string, number> };

export type User = { id: number; username: string; displayName: string; role: string; outletId: number | null; active?: boolean; mustChangePassword?: boolean };
export type Session = { token: string; expiresAt: string; user: User };
const KEY = "franchise.session";

/** The session lives for this browser tab only. */
export const session = {
  get: (): { token: string; expiresAt: string; user: User } | null => {
    try {
      const s = JSON.parse(sessionStorage.getItem(KEY) ?? "null");
      return s && Date.parse(s.expiresAt) > Date.now() ? s : null;
    } catch { return null; }
  },
  set: (v: unknown) => sessionStorage.setItem(KEY, JSON.stringify(v)),
  clear: () => sessionStorage.removeItem(KEY),
};

export class SignedOut extends Error {}

export async function call<T>(path: string, init?: RequestInit): Promise<T> {
  const token = session.get()?.token;
  const res = await fetch(API_URL + path, {
    ...init,
    headers: { "Content-Type": "application/json", ...(token ? { Authorization: `Bearer ${token}` } : {}) },
    cache: "no-store",
  });
  if (res.status === 401 && token) { session.clear(); throw new SignedOut("Signed out"); }
  if (!res.ok) {
    let msg = `${res.status}`;
    try { const b = await res.json(); msg = b.detail ?? b.title ?? msg; } catch { /* not JSON */ }
    throw new Error(msg);
  }
  return res.status === 204 ? (undefined as T) : res.json();
}

const SYMBOL: Record<string, string> = { INR: "₹", NPR: "Rs" };
export const money = (n: number, cur = "INR") => `${SYMBOL[cur] ?? cur} ${Math.round(n).toLocaleString("en-IN")}`;
export const pct = (n: number) => `${Math.round(n * 100)}%`;
