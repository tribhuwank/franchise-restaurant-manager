import { Suspense } from "react";
import StopPage from "./client";

export default function Page() {
  return <Suspense fallback={<p className="muted">Loading…</p>}><StopPage /></Suspense>;
}
