import Link from "next/link";
import "./shop.css";

export default function ShopLayout({ children }: { children: React.ReactNode }) {
  return (
    <div className="shop">
      <header className="shop-head">
        <Link href="/order" className="shop-brand">
          {/* eslint-disable-next-line @next/next/no-img-element */}
          <img src="/emblem.png" alt="" />
          <span>Nepali Grains<small>Himalayan grain kitchen</small></span>
        </Link>
        <Link href="/account" className="shop-account">Account</Link>
      </header>
      <div className="shop-body">{children}</div>
    </div>
  );
}
