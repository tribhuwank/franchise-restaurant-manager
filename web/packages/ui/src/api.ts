/** The API's address. An empty one means "the address this page came from", for a server with several restaurants (docs/RESTAURANTS.md). */
export const API_URL = process.env.NEXT_PUBLIC_API_URL ?? "http://localhost:5080";
/** One build of the web apps serves several restaurants, each at its own address. */
export const MANY_RESTAURANTS = API_URL === "";

export type OutletDay = {
  outletId: number; outlet: string; countryCode: "NP" | "IN"; currency: string; sales: number; salesInr: number;
  orders: number; target: number; targetInr: number; lowStockLines: number; staffOnShift: number;
};
export type FranchiseDay = { date: string; reportingCurrency: string; salesInr: number; targetInr: number; orders: number; outlets: OutletDay[] };
export type CentralMenuItem = { id: number; name: string; category: string; foodCostInr: number; active: boolean; prices: Record<string, number>;
  allergens?: string[] | null; diet?: string | null; photoUrl?: string | null; photoIsSample?: boolean };

export type SalesOutlet = { outletId: number; outlet: string; countryCode: "NP" | "IN"; currency: string; gross: number; refunds: number; net: number;
  tax: number; orders: number; averageTicket: number; netInr: number; target: number; ofTarget: number };
export type SalesTotals = { grossInr: number; refundsInr: number; netInr: number; taxInr: number; orders: number; averageTicketInr: number };
export type SalesReport = {
  from: string; to: string; groupBy: "Day" | "Week" | "Month"; reportingCurrency: string; totals: SalesTotals; previous: SalesTotals;
  netChange: number | null; ordersChange: number | null;
  periods: { start: string; end: string; label: string; netInr: number; orders: number }[];
  outlets: SalesOutlet[]; paymentMix: { method: string; amountInr: number; orders: number; share: number }[];
  topItems: { name: string; quantity: number; amountInr: number }[]; hours: { hour: number; orders: number; netInr: number }[];
};
export type User = { id: number; username: string; displayName: string; role: string; outletId: number | null; active?: boolean; mustChangePassword?: boolean; twoStep?: boolean };
export type Session = { token: string; expiresAt: string; user: User };
// Head office keeps its own session, so signing in there never signs you in to an outlet, or the other way round.
// The outlet site and the hotel's desk share one: a manager moves between them without signing in twice, and each site still checks the role.
const KEY = ["outlet", "hotel"].includes(process.env.NEXT_PUBLIC_ZONE ?? "") ? "outlet.session" : "franchise.session";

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
/** An answer the server refused. `need` says what's missing, such as "two-step-code" at sign-in. */
export class Refused extends Error {
  constructor(message: string, readonly status: number, readonly need?: string) { super(message); }
}
/** What to say when the server gave no words of its own. */
const plain = (status: number) => status === 404 ? "This isn't here. It may have been removed." : status === 403 ? "Your job doesn't include this. Ask your manager."
  : status === 429 ? "Too many tries. Wait a minute." : status >= 500 ? "The server has a problem. Try again in a minute." : `That didn't work (${status}).`;
async function refused(res: Response) {
  let msg = plain(res.status), need: string | undefined;
  try {
    const b = typeof res.json === "function" ? await res.json() : null;
    msg = typeof b === "string" ? b : (b?.errors ? Object.values(b.errors as Record<string, string[]>).flat()[0] : null) ?? b?.detail ?? b?.title ?? msg;
    need = b?.need;
  } catch { /* not JSON */ }
  return new Refused(msg, res.status, need);
}

/** Downloads a file from the API with the signed-in user's token. */
export async function download(path: string, filename: string, body?: unknown) {
  const token = session.get()?.token;
  const res = await fetch(API_URL + path, { cache: "no-store", ...(body === undefined ? {} : { method: "POST", body: JSON.stringify(body) }),
    headers: { ...(body === undefined ? {} : { "Content-Type": "application/json" }), ...(token ? { Authorization: `Bearer ${token}` } : {}) } });
  if (!res.ok) {
    throw await refused(res);
  }
  const url = URL.createObjectURL(await res.blob());
  const a = Object.assign(document.createElement("a"), { href: url, download: filename });
  a.click();
  URL.revokeObjectURL(url);
}

/** Sends one file as multipart form data with the signed-in user's token. */
export async function upload<T>(path: string, file: Blob, name = "photo.jpg", fields: Record<string, string> = {}): Promise<T> {
  const token = session.get()?.token;
  const form = new FormData();
  form.append("file", file, name);
  for (const [k, v] of Object.entries(fields)) form.append(k, v);
  const res = await fetch(API_URL + path, { method: "POST", body: form, headers: token ? { Authorization: `Bearer ${token}` } : {} });
  if (!res.ok) throw await refused(res);
  return res.json();
}

export async function call<T>(path: string, init?: RequestInit): Promise<T> {
  const token = session.get()?.token;
  const res = await fetch(API_URL + path, {
    ...init,
    headers: { "Content-Type": "application/json", ...(token ? { Authorization: `Bearer ${token}` } : {}) },
    cache: "no-store",
  });
  if (res.status === 401 && token) { session.clear(); throw new SignedOut("Signed out"); }
  if (!res.ok) throw await refused(res);
  return res.status === 204 ? (undefined as T) : res.json();
}

const SYMBOL: Record<string, string> = { INR: "₹", NPR: "Rs" };
export const money = (n: number, cur = "INR") => `${SYMBOL[cur] ?? cur} ${Math.round(n).toLocaleString("en-IN")}`;
export const pct = (n: number) => `${Math.round(n * 100)}%`;
