import type { NextConfig } from "next";

/**
 * Next.js settings for one head office area app ("zone").
 * Each zone is built on its own into plain files (static export) that the gateway serves,
 * so the areas cost no extra memory on the server. Its files live under /_z/<zone>/ so builds never clash.
 */
export function zoneConfig(zone: string): NextConfig {
  return {
    output: "export",
    assetPrefix: `/_z/${zone}`,
    images: { unoptimized: true },
    poweredByHeader: false,
    transpilePackages: ["@ng/ui"],
    env: { NEXT_PUBLIC_ZONE: zone },
  };
}
