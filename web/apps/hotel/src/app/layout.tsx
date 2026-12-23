import type { Metadata, Viewport } from "next";
import { HotelLayout } from "@ng/ui/hotel-layout";

export const metadata: Metadata = { title: "Nepali Grains hotel", description: "The hotel's own desk: rooms, trips, events, services and the guest register" };
export const viewport: Viewport = { width: "device-width", initialScale: 1, viewportFit: "cover", themeColor: "#f2621c" };

export default function Layout({ children }: { children: React.ReactNode }) {
  return <HotelLayout>{children}</HotelLayout>;
}
