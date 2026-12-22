import type { Metadata, Viewport } from "next";
import "@fontsource-variable/josefin-sans";
import "@ng/ui/globals.css";
import "@ng/ui/design.css";
import { ThemeBoot, ThemeScript } from "@ng/ui/brand-boot";

export const metadata: Metadata = { title: "Nepali Grains", description: "Order Nepali Grains for delivery or pickup" };
export const viewport: Viewport = { width: "device-width", initialScale: 1, viewportFit: "cover", themeColor: "#f2621c" };

export default function RootLayout({ children }: { children: React.ReactNode }) {
  return (
    <html lang="en" suppressHydrationWarning>
      <body><ThemeScript /><ThemeBoot />{children}</body>
    </html>
  );
}
