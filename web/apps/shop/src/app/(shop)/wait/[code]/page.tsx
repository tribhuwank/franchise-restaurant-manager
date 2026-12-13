import { Suspense } from "react";
import WaitPage from "./client";

export default function Page() {
  return <Suspense fallback={<p className="muted">Loading…</p>}><WaitPage /></Suspense>;
}
