import "@fontsource-variable/josefin-sans";
import "./globals.css";
import type { ReactNode } from "react";
import { Gate } from "./gate";
import { Shell } from "./shell";

/** The page frame every head office area app uses: sign-in, area pills, the area's sidebar. */
export function ZoneLayout({ children }: { children: ReactNode }) {
  return (
    <html lang="en">
      <body><Gate><Shell>{children}</Shell></Gate></body>
    </html>
  );
}
