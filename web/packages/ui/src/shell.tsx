"use client";
import Link, { sameZone } from "./link";
import { usePathname, useRouter } from "next/navigation";
import type { ReactNode } from "react";
import { AREAS, areaFor } from "./areas";
import { Frame, findPage, type FrameGroup } from "./frame";
import { useAccount } from "./gate";

const ROLE: Record<string, string> = { Owner: "Owner", HeadOffice: "Head office" };
const GROUPS: FrameGroup[] = AREAS.map(a => ({ key: a.key, title: a.label, icon: a.icon, pages: a.pages }));
const BAR = ["home", "sell", "menu", "money"].map(k => AREAS.find(a => a.key === k)!)
  .map(a => ({ href: a.home, label: a.key === "home" ? "Home" : a.label.split(" ")[0], icon: a.icon, group: a.key }));

/** Head office: the shared frame with every area's pages in the menu. */
export function Shell({ children }: { children: ReactNode }) {
  const path = usePathname() ?? "/";
  const router = useRouter();
  const user = useAccount()?.user;
  const area = areaFor(path);
  // The longest match wins, so a page under another page's address lights up only itself.
  const here = area.pages.filter(p => p.href === "/" ? path === "/" : path === p.href || path.startsWith(p.href + "/")).sort((a, b) => b.href.length - a.href.length)[0]?.href;
  const search = (text: string) => {
    const page = findPage(GROUPS, text);
    if (!page) return;
    if (sameZone(page.href)) router.push(page.href); else window.location.assign(page.href);
  };
  return (
    <Frame site="Head office" home="/" place="Head office" role={ROLE[user?.role ?? ""] ?? user?.role ?? ""} groups={GROUPS} bar={BAR}
      isOn={href => href === here} path={path} link={Link} onSearch={search} searchHint="Find a page">
      {children}
    </Frame>
  );
}
