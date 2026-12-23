"use client";
import { useAccount } from "./gate";
import { useOutlets, type OutletInfo } from "./outlets";

/** The outlet the signed-in person works at, and whether they run it (their team signs in here too). The server only ever answers for this outlet. */
export function useOutletScope() {
  const account = useAccount();
  const outletId = account?.user.outletId ?? null;
  const { outlets } = useOutlets();
  const outlet: OutletInfo | undefined = outlets?.find(o => o.id === outletId);
  const role = account?.user.role;
  return { role, manager: role === "Manager", unlinked: !!account && !outletId, outletId, outlet };
}

/** A page's heading on the outlet site. */
export function OutletPicker({ scope, title }: { scope: ReturnType<typeof useOutletScope>; title?: string }) {
  return <h1>{title ?? scope.outlet?.name ?? "Your outlet"}</h1>;
}
