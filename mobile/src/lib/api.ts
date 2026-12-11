// Thin client for the Franchise API. Set EXPO_PUBLIC_API_URL to the API's address
// (for a phone on the same Wi-Fi, use your computer's LAN IP, not localhost).
export const API_URL = process.env.EXPO_PUBLIC_API_URL ?? 'http://localhost:5080';

export type Outlet = {
  id: number; name: string; city: string; countryCode: 'NP' | 'IN'; currency: 'NPR' | 'INR';
  dailyTarget: number; paymentMethods: string[];
};
export type MenuItem = { id: number; name: string; category: string; price: number; currency: string; available: boolean };
export type OrderType = 'DineIn' | 'Takeaway' | 'Delivery';
export type OrderStatus = 'New' | 'Preparing' | 'Ready' | 'Served' | 'Cancelled';
export type Order = {
  id: number; outletId: number; number: number; type: OrderType; status: OrderStatus; paymentMethod: string;
  currency: string; subtotal: number; tax: number; total: number; createdAt: string;
  lines: { menuItemId: number; name: string; quantity: number; unitPrice: number }[];
};
export type Stock = { ingredientId: number; name: string; unit: string; quantity: number; parLevel: number; low: boolean; onOrder: number };
export type PurchaseOrder = { id: number; ingredientId: number; ingredient: string; quantity: number; status: 'Ordered' | 'Received' };
export type Staff = { id: number; name: string; role: string; hourlyRate: number; currency: string; clockedIn: boolean; since: string | null };

export type Role = 'Owner' | 'HeadOffice' | 'Manager' | 'Cashier' | 'Cook';
export type User = { id: number; username: string; displayName: string; role: Role; outletId: number | null; active: boolean };
export type LoginResponse = { token: string; expiresAt: string; user: User };

let token: string | null = null;
let onUnauthorized: (() => void) | null = null;
/** Called by the session on sign-in and sign-out. */
export function setAuth(t: string | null, onExpired: (() => void) | null) { token = t; onUnauthorized = onExpired; }
export const getToken = () => token;

async function call<T>(path: string, init?: RequestInit): Promise<T> {
  const res = await fetch(API_URL + path, {
    ...init,
    headers: { 'Content-Type': 'application/json', ...(token ? { Authorization: `Bearer ${token}` } : {}), ...(init?.headers ?? {}) },
  });
  if (res.status === 401 && token) onUnauthorized?.();
  if (res.status === 403) throw new Error("Your role can't do that.");
  if (!res.ok) {
    let msg = `${res.status} ${res.statusText}`;
    try {
      const body = await res.json();
      msg = body?.errors ? Object.values(body.errors).flat().join(' ') : body?.detail ?? body?.title ?? body ?? msg;
    } catch { /* not JSON */ }
    throw new Error(String(msg));
  }
  return res.status === 204 ? (undefined as T) : ((await res.json()) as T);
}

const post = <T,>(path: string, body?: unknown) => call<T>(path, { method: 'POST', body: body === undefined ? undefined : JSON.stringify(body) });

export const api = {
  login: (username: string, password: string) => post<LoginResponse>('/api/auth/login', { username, password }),
  outlets: () => call<Outlet[]>('/api/outlets'),
  menu: (outletId: number) => call<MenuItem[]>(`/api/outlets/${outletId}/menu`),
  openOrders: (outletId: number) => call<Order[]>(`/api/outlets/${outletId}/orders?open=true`),
  placeOrder: (outletId: number, type: OrderType, paymentMethod: string, lines: { menuItemId: number; quantity: number }[]) =>
    post<Order>(`/api/outlets/${outletId}/orders`, { type, paymentMethod, lines }),
  advance: (outletId: number, orderId: number) => post<Order>(`/api/outlets/${outletId}/orders/${orderId}/advance`),
  stock: (outletId: number) => call<Stock[]>(`/api/outlets/${outletId}/stock`),
  purchaseOrders: (outletId: number) => call<PurchaseOrder[]>(`/api/outlets/${outletId}/purchase-orders`),
  reorder: (outletId: number, ingredientId: number) => post<PurchaseOrder>(`/api/outlets/${outletId}/purchase-orders`, { ingredientId }),
  receive: (outletId: number, poId: number) => post<PurchaseOrder>(`/api/outlets/${outletId}/purchase-orders/${poId}/receive`),
  staff: (outletId: number) => call<Staff[]>(`/api/outlets/${outletId}/staff`),
  clock: (outletId: number, staffId: number, inOut: 'in' | 'out') => post<void>(`/api/outlets/${outletId}/staff/${staffId}/clock-${inOut}`),
};

const SYMBOL: Record<string, string> = { INR: '₹', NPR: 'Rs' };
export const money = (n: number, currency: string) =>
  `${SYMBOL[currency] ?? currency} ${Math.round(n).toLocaleString('en-IN')}`;

/** Mirrors the API's billing rules, so the cart can show the total before the order is placed. */
export function billPreview(countryCode: 'NP' | 'IN', menuSum: number) {
  if (countryCode === 'IN') {
    const tax = Math.round(menuSum * 0.05 * 100) / 100;
    return { total: menuSum + tax, taxNote: `Includes 5% GST of ${money(tax, 'INR')}` };
  }
  const tax = menuSum - Math.round((menuSum / 1.13) * 100) / 100;
  return { total: menuSum, taxNote: `Includes 13% VAT of ${money(tax, 'NPR')}. No service charge.` };
}
