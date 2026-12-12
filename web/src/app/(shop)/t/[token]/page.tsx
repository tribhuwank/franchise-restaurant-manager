import { Suspense } from "react";
import TablePage from "./client";

export default function Page() {
  return <Suspense fallback={<p className="muted">Loading…</p>}><TablePage /></Suspense>;
}
