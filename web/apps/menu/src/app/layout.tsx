import type { Metadata, Viewport } from "next";
import { ZoneLayout } from "@ng/ui/zone-layout";

export const metadata: Metadata = { title: "Menu & supply · Nepali Grains head office", description: "Nepali Grains head office: Menu & supply" };
export const viewport: Viewport = { width: "device-width", initialScale: 1, viewportFit: "cover", themeColor: "#f2621c" };

export default function Layout({ children }: { children: React.ReactNode }) {
  return <ZoneLayout>{children}</ZoneLayout>;
}
