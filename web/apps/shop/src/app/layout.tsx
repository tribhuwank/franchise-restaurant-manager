import type { Metadata, Viewport } from "next";
import "@fontsource-variable/josefin-sans";
import "@ng/ui/globals.css";
import "@ng/ui/design.css";
import { KEEP_PROMPT } from "@/lib/keep-prompt";
import { ThemeBoot, ThemeScript } from "@ng/ui/brand-boot";

export const metadata: Metadata = { title: "Nepali Grains", description: "Order Nepali Grains for delivery or pickup",
  // The name under the icon and the big icons come from the manifest (manifest.ts); iPhones ask for their icon here.
  appleWebApp: { capable: true, statusBarStyle: "default" }, icons: { apple: "/app-icon/180" } };
export const viewport: Viewport = { width: "device-width", initialScale: 1, viewportFit: "cover", themeColor: "#f2621c" };

export default function RootLayout({ children }: { children: React.ReactNode }) {
  return (
    <html lang="en" suppressHydrationWarning>
      <body><script dangerouslySetInnerHTML={{ __html: KEEP_PROMPT }} /><ThemeScript /><ThemeBoot />{children}</body>
    </html>
  );
}
