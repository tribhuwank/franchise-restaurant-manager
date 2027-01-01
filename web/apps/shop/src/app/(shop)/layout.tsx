import Link from "next/link";
import { ShopLangPicker, ShopLangProvider, Tagline, Tr } from "@/lib/shop-i18n";
import { BrandLogo, BrandName } from "@ng/ui/brand-boot";
import { OfflineNote } from "./app-parts";
import { ComplaintLink } from "./offered";
import "./shop.css";

export default function ShopLayout({ children }: { children: React.ReactNode }) {
  return (
    <ShopLangProvider>
      <div className="shop">
        <header className="shop-head">
          <Link href="/order" className="shop-brand">
            <BrandLogo />
            <span><BrandName /><Tagline /></span>
          </Link>
          <span className="shop-head-right">
            <ShopLangPicker />
            <Link href="/account" className="shop-account"><Tr>Account</Tr></Link>
          </span>
        </header>
        <OfflineNote />
        <div className="shop-body">{children}</div>
        <footer className="shop-foot">
          <Link href="/about"><Tr>Who we are</Tr></Link>
          <Link href="/terms"><Tr>Terms</Tr></Link>
          <Link href="/privacy"><Tr>Privacy</Tr></Link>
          <ComplaintLink />
        </footer>
      </div>
    </ShopLangProvider>
  );
}
