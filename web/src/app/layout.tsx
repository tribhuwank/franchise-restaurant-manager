import type { Metadata } from "next";
import Link from "next/link";
import { Gate } from "@/components/gate";
import "./globals.css";

export const metadata: Metadata = { title: "Nepali Grains head office", description: "Head office dashboard for Nepali Grains restaurants" };

export default function RootLayout({ children }: { children: React.ReactNode }) {
  return (
    <html lang="en">
      <body>
        <header>
          {/* eslint-disable-next-line @next/next/no-img-element */}
          <strong><img src="/emblem.png" alt="" />Nepali Grains head office</strong>
          <nav>
            <Link href="/">Today</Link>
            <Link href="/sales">Sales</Link>
            <Link href="/menu">Central menu</Link>
            <Link href="/offers">Offers</Link>
            <Link href="/royalties">Royalties</Link>
            <Link href="/delivery">Delivery</Link>
            <Link href="/suppliers">Suppliers</Link>
            <Link href="/waste">Waste</Link>
            <Link href="/users">Users</Link>
            <Link href="/audit">Audit log</Link>
          </nav>
        </header>
        <main><Gate>{children}</Gate></main>
      </body>
    </html>
  );
}
