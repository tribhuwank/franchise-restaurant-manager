"use client";
import NextLink from "next/link";
import { useRouter } from "next/navigation";
import type { ComponentProps, ReactNode } from "react";

/** The first part of this app's addresses: the outlet site and the hotel's desk are separate apps. */
const BASE = process.env.NEXT_PUBLIC_ZONE === "hotel" ? "/hotel-desk" : "/outlet";
const here = (href: string) => href === BASE || href.startsWith(`${BASE}/`) || href.startsWith(`${BASE}?`);

/** A link that moves instantly inside this site, and loads the page normally when it's on the other one. */
export default function SiteLink({ href, ...rest }: Omit<ComponentProps<"a">, "href"> & { href: string; children: ReactNode }) {
  return here(href) ? <NextLink href={href} {...rest} /> : <a href={href} {...rest} />;
}

/** The same for moving by code. */
export function useGo() {
  const router = useRouter();
  return (href: string, replace = false) => {
    if (here(href)) { if (replace) router.replace(href); else router.push(href); }
    else if (replace) window.location.replace(href);
    else window.location.assign(href);
  };
}
