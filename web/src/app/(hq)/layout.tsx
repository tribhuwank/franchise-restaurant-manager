import type { Metadata } from "next";
import Link from "next/link";
import { Gate } from "@/components/gate";

export const metadata: Metadata = { title: "Nepali Grains head office", description: "Head office dashboard for Nepali Grains restaurants" };

export default function HeadOfficeLayout({ children }: { children: React.ReactNode }) {
  return (
    <>
      <header>
        {/* eslint-disable-next-line @next/next/no-img-element */}
        <strong><img src="/emblem.png" alt="" />Nepali Grains head office</strong>
        <nav>
          <Link href="/">Today</Link>
          <Link href="/sales">Sales</Link>
          <Link href="/insights">Owner dashboard</Link>
          <Link href="/menu">Central menu</Link>
          <Link href="/ar-menu">AR menu</Link>
          <Link href="/offers">Offers</Link>
          <Link href="/catering-orders">Catering</Link>
          <Link href="/complaints">Complaints</Link>
          <Link href="/gift-cards">Gift cards</Link>
          <Link href="/wallets">Wallets</Link>
          <Link href="/campaigns">Campaigns</Link>
          <Link href="/accounts">Accounts</Link>
          <Link href="/royalties">Royalties</Link>
          <Link href="/delivery">Delivery</Link>
          <Link href="/live">Live map</Link>
          <Link href="/areas">Delivery areas</Link>
          <Link href="/ratings">Ratings</Link>
          <Link href="/table-qr">Table QR</Link>
          <Link href="/costing">Recipe costs</Link>
          <Link href="/payroll">Payroll</Link>
          <Link href="/franchise-sales">Franchise sales</Link>
          <Link href="/central-kitchen">Central kitchen</Link>
          <Link href="/ready-to-cook">Ready to Cook</Link>
          <Link href="/suppliers">Suppliers</Link>
          <Link href="/waste">Waste</Link>
          <Link href="/operations">Operations</Link>
          <Link href="/training">Training</Link>
          <Link href="/equipment">Equipment</Link>
          <Link href="/outlets">Outlets</Link>
          <Link href="/users">Users</Link>
          <Link href="/settings">Settings</Link>
          <Link href="/audit">Audit log</Link>
        </nav>
      </header>
      <main><Gate>{children}</Gate></main>
    </>
  );
}
