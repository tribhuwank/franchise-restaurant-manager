"use client";
import { useEffect, useState } from "react";
import { shop, type Seller } from "./shop";

/** The company behind the website in one country. Anything head office hasn't filled in is null, and pages leave it out. */
export type Company = { countryCode: "NP" | "IN"; name: string | null; address: string | null; registration: string | null; taxLabel: string; taxNumber: string | null;
  ecommerceListing: string | null; supportPhone: string | null; supportEmail: string | null;
  grievanceName: string | null; grievancePhone: string | null; grievanceEmail: string | null;
  outlets: { id: number; name: string; city: string; seller: Seller }[] };
export type About = { companies: Company[]; keep: { spotsDays: number; messagesDays: number; contactYears: number }; refundDays: number };

/** Who runs the website, whom to complain to, and how long things are kept. The numbers are the server's own defaults until it answers. */
export function useAbout(): About & { loaded: boolean } {
  const [about, setAbout] = useState<About | null>(null);
  useEffect(() => { shop<About>("/about").then(setAbout).catch(() => {}); }, []);
  return { ...(about ?? { companies: [], keep: { spotsDays: 90, messagesDays: 365, contactYears: 6 }, refundDays: 7 }), loaded: about !== null };
}
