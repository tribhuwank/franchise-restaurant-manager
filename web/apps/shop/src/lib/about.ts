"use client";
import { useEffect, useState } from "react";
import type { Part } from "@ng/ui/part-pages";
import { shop, type Seller } from "./shop";

/** The company behind the website in one country. Anything head office hasn't filled in is null, and pages leave it out. */
export type Company = { countryCode: "NP" | "IN"; name: string | null; address: string | null; registration: string | null; taxLabel: string; taxNumber: string | null;
  ecommerceListing: string | null; supportPhone: string | null; supportEmail: string | null;
  grievanceName: string | null; grievancePhone: string | null; grievanceEmail: string | null;
  outlets: { id: number; name: string; city: string; seller: Seller }[] };
export type About = { companies: Company[]; keep: { spotsDays: number; messagesDays: number; contactYears: number }; refundDays: number;
  /** What the restaurant doesn't offer. Null until the server has said. */
  off?: string[] | null };

let last: About | null = null;
/** Whether the restaurant offers a part. No until the server has said, so nothing flashes up or is asked for in vain. */
export const has = (off: string[] | null | undefined, part: Part) => !!off && !off.includes(part);

const UNKNOWN: About = { companies: [], keep: { spotsDays: 90, messagesDays: 365, contactYears: 6 }, refundDays: 7, off: null };
/** Who runs the website, whom to complain to, and how long things are kept. The numbers are the server's own defaults until it answers. */
export function useAbout(): About & { loaded: boolean } {
  const [about, setAbout] = useState<About | null>(last);
  useEffect(() => { shop<About>("/about").then(a => setAbout(last = { ...a, off: a.off ?? [] })).catch(() => setAbout(a => a ?? { ...UNKNOWN, off: [] })); }, []);
  return { ...(about ?? UNKNOWN), loaded: about !== null };
}
