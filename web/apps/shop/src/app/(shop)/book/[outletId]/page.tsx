import { Suspense } from "react";
import BookPage from "./client";

export default function Page() {
  return <Suspense fallback={<p className="muted">Loading…</p>}><BookPage /></Suspense>;
}
