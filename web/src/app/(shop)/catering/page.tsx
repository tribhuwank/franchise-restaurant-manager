import { Suspense } from "react";
import CateringRequest from "./request";

export default function Page() {
  return <Suspense fallback={<p className="muted">Loading…</p>}><CateringRequest /></Suspense>;
}
