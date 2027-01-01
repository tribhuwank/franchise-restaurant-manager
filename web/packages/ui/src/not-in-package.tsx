"use client";
import type { ReactNode } from "react";
import { missing, PART_NAMES } from "./part-pages";

/** Shows the page, or says that this restaurant doesn't have it: an old bookmark can still lead here. */
export function NotInPackage({ path, off, children }: { path: string; off: readonly string[] | null; children: ReactNode }) {
  const part = missing(path, off);
  if (!part) return children;
  return (
    <div className="card" style={{ margin: "24px auto", maxWidth: 560, padding: 24 }}>
      <h1>{PART_NAMES[part]}</h1>
      <p>This isn&apos;t part of your package. Ask whoever set up the app for you to add it. Anything recorded here before is kept.</p>
    </div>
  );
}
