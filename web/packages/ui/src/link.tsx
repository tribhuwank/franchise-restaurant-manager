"use client";
import NextLink from "next/link";
import type { ComponentProps } from "react";
import { areaFor } from "./areas";

/**
 * A link that knows the head office is split into separate apps: inside this area it moves instantly,
 * and to another area it does a normal page load so that area's own app opens.
 */
export default function Link(props: ComponentProps<typeof NextLink>) {
  const { href, prefetch, replace, scroll, shallow, passHref, legacyBehavior, onNavigate, ...rest } = props;
  void passHref; void legacyBehavior; void shallow;
  const path = typeof href === "string" ? href : href.pathname ?? "/";
  if (sameZone(path)) return <NextLink href={href} prefetch={prefetch} replace={replace} scroll={scroll} onNavigate={onNavigate} {...rest} />;
  return <a href={typeof href === "string" ? href : path + (href.search ?? "")} {...rest} />;
}

/** True when the path belongs to the area app this page was built for. */
export function sameZone(path: string) {
  const zone = process.env.NEXT_PUBLIC_ZONE;
  if (!zone || !path.startsWith("/")) return !path.startsWith("/");
  return areaFor(path.split(/[?#]/)[0]).key === zone;
}
