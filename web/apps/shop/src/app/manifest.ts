import type { MetadataRoute } from "next";
import { headers } from "next/headers";
import { siteTheme } from "@/lib/site-theme";

/** Lets phones add the ordering website to the home screen, where it opens like an app. Name, colour and icon are the restaurant's own. */
export default async function manifest(): Promise<MetadataRoute.Manifest> {
  const t = await siteTheme((await headers()).get("host"));
  const v = encodeURIComponent(t.version);
  const icon = (size: number, purpose: "any" | "maskable") =>
    ({ src: `/app-icon/${purpose === "maskable" ? "maskable-" : ""}${size}?v=${v}`, sizes: `${size}x${size}`, type: "image/png", purpose });
  return {
    id: "/order",
    name: t.name,
    short_name: t.name,
    description: `Order from ${t.name} for delivery or pickup`,
    start_url: "/order",
    // The customer pages share no common beginning (/order, /track, /book ...), so the app covers the whole address.
    scope: "/",
    display: "standalone",
    background_color: "#ffffff",
    theme_color: t.primary,
    icons: [icon(192, "any"), icon(512, "any"), icon(192, "maskable"), icon(512, "maskable")],
    shortcuts: [
      { name: "Your account and orders", short_name: "Account", url: "/account" },
      { name: "Book a table", url: "/book" },
    ],
  };
}
