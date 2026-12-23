import type { Metadata, Viewport } from "next";
import { OutletLayout } from "@ng/ui/outlet-layout";

export const metadata: Metadata = { title: "Nepali Grains outlet", description: "Nepali Grains outlet: one sign-in for the manager, table manager, cook, cashier, rider and front desk, each with their own dashboard" };
export const viewport: Viewport = { width: "device-width", initialScale: 1, viewportFit: "cover", themeColor: "#f2621c" };

export default function Layout({ children }: { children: React.ReactNode }) {
  return <OutletLayout>{children}</OutletLayout>;
}
