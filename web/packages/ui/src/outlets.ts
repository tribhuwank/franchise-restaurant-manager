"use client";
import { useEffect, useState } from "react";
import { call } from "./api";

export type OutletInfo = { id: number; name: string; city: string; countryCode: "NP" | "IN"; currency: string; off?: string[] };

/** Every outlet head office can see, loaded once per page. */
export function useOutlets() {
  const [outlets, setOutlets] = useState<OutletInfo[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  useEffect(() => { call<OutletInfo[]>("/api/outlets").then(setOutlets).catch(e => setError(String(e?.message ?? e))); }, []);
  return { outlets, error };
}

/** Minutes or hours since a time, for "opened 12 min ago" style labels. */
export function since(when: string, now = Date.now()) {
  const m = Math.max(0, Math.round((now - Date.parse(when)) / 60000));
  return m < 1 ? "just now" : m < 60 ? `${m} min` : m < 1440 ? `${Math.floor(m / 60)} h ${m % 60} min` : `${Math.round(m / 1440)} d`;
}
