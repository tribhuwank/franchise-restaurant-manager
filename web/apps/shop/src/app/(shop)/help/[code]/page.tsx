import { Suspense } from "react";
import ComplaintPage from "./client";

export default function Page() {
  return <Suspense fallback={<p className="muted">Loading…</p>}><ComplaintPage /></Suspense>;
}
