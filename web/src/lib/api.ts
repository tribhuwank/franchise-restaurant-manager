export const API_URL = process.env.NEXT_PUBLIC_API_URL ?? "http://localhost:5080";

export type OutletDay = {
  outletId: number; outlet: string; countryCode: "NP" | "IN"; currency: string; sales: number; salesInr: number;
  orders: number; target: number; targetInr: number; lowStockLines: number; staffOnShift: number;
};
export type FranchiseDay = { date: string; reportingCurrency: string; salesInr: number; targetInr: number; orders: number; outlets: OutletDay[] };
export type CentralMenuItem = { id: number; name: string; category: string; foodCostInr: number; active: boolean; prices: Record<string, number> };

export async function call<T>(path: string, init?: RequestInit): Promise<T> {
  const res = await fetch(API_URL + path, { ...init, headers: { "Content-Type": "application/json" }, cache: "no-store" });
  if (!res.ok) throw new Error(`${res.status} ${await res.text()}`);
  return res.status === 204 ? (undefined as T) : res.json();
}

const SYMBOL: Record<string, string> = { INR: "₹", NPR: "Rs" };
export const money = (n: number, cur = "INR") => `${SYMBOL[cur] ?? cur} ${Math.round(n).toLocaleString("en-IN")}`;
export const pct = (n: number) => `${Math.round(n * 100)}%`;
