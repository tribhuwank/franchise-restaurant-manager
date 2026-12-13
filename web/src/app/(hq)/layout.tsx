import type { Metadata } from "next";
import { Gate } from "@/components/gate";
import { Shell } from "@/components/shell";

export const metadata: Metadata = { title: "Nepali Grains head office", description: "Head office dashboard for Nepali Grains restaurants" };

export default function HeadOfficeLayout({ children }: { children: React.ReactNode }) {
  return <Gate><Shell>{children}</Shell></Gate>;
}
