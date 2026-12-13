import { Suspense } from "react";
import RunPage from "./client";

export default function Page() {
  return <Suspense fallback={<p className="muted">Loading…</p>}><RunPage /></Suspense>;
}
