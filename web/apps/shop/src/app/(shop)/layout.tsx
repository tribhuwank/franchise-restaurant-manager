import Link from "next/link";
import { ShopLangPicker, ShopLangProvider, Tr } from "@/lib/shop-i18n";
import { BrandLogo } from "@ng/ui/brand-boot";
import "./shop.css";

export default function ShopLayout({ children }: { children: React.ReactNode }) {
  return (
    <ShopLangProvider>
      <div className="shop">
        <header className="shop-head">
          <Link href="/order" className="shop-brand">
            <BrandLogo />
            <span>Nepali Grains<small><Tr>Himalayan grain kitchen</Tr></small></span>
          </Link>
          <span className="shop-head-right">
            <ShopLangPicker />
            <Link href="/account" className="shop-account"><Tr>Account</Tr></Link>
          </span>
        </header>
        <div className="shop-body">{children}</div>
      </div>
    </ShopLangProvider>
  );
}
