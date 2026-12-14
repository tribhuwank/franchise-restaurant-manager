import type { Metadata, Viewport } from "next";
import { OutletLayout } from "@ng/ui/outlet-layout";

export const metadata: Metadata = { title: "Nepali Grains outlet", description: "Nepali Grains outlet manager: dashboard, staff, payroll and accounts" };
export const viewport: Viewport = { width: "device-width", initialScale: 1, themeColor: "#8a3d14" };

export default function Layout({ children }: { children: React.ReactNode }) {
  return <OutletLayout>{children}</OutletLayout>;
}
