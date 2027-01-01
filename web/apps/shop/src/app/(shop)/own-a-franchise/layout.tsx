import type { ReactNode } from "react";
import { Offered } from "../offered";

export default function Layout({ children }: { children: ReactNode }) {
  return <Offered need="Franchise">{children}</Offered>;
}
