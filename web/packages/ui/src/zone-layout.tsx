import "@fontsource-variable/josefin-sans";
import "./globals.css";
import "./outlet.css";
import "./design.css";
import type { ReactNode } from "react";
import { ThemeBoot, ThemeScript } from "./brand-boot";
import { Gate } from "./gate";
import { Shell } from "./shell";

/** The page frame every head office area app uses: sign-in, area pills, the area's sidebar. */
export function ZoneLayout({ children }: { children: ReactNode }) {
  return (
    <html lang="en" suppressHydrationWarning>
      <body><ThemeScript /><ThemeBoot /><Gate><Shell>{children}</Shell></Gate></body>
    </html>
  );
}
