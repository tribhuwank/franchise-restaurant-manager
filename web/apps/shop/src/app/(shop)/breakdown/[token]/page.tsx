import { Suspense } from "react";
import BreakdownPage from "./client";

export default function Page() {
  return <Suspense fallback={<p className="muted">Loading…</p>}><BreakdownPage /></Suspense>;
}
