"use client";
import { useEffect, useState } from "react";
import type { Part } from "./part-pages";
import { call } from "./api";

let last: string[] | null = null;
/** What this restaurant doesn't have (the server's Hosting/Parts.cs), or null until the server has said. @param who Who is signed in: asked again when that changes. */
export function useOff(who: string | undefined) {
  const [off, setOff] = useState(last);
  useEffect(() => {
    if (!who) return;
    // If it can't be asked, nothing is hidden: the server still refuses what isn't there.
    call<{ off?: string[] }[]>("/api/outlets").then(o => setOff(last = o[0]?.off ?? [])).catch(() => setOff(o => o ?? []));
  }, [who]);
  return off;
}

/** For a head office page that has something of a part on it. No until the server has said, so nothing flashes up or is asked for in vain. */
export function useHas() {
  const off = useOff("page");
  return (part: Part) => !!off && !off.includes(part);
}
