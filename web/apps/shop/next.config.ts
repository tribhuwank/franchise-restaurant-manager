import type { NextConfig } from "next";

// The customer website. It's the only web app that runs a server; the head office areas are plain files.
const nextConfig: NextConfig = {
  cacheComponents: true,
  partialPrefetching: true,
  poweredByHeader: false,
  transpilePackages: ["@ng/ui"],
  // Docker builds set STANDALONE=1 to get a small self-contained server (see web/Dockerfile.shop).
  ...(process.env.STANDALONE ? { output: "standalone" as const, outputFileTracingRoot: new URL("../..", import.meta.url).pathname } : {}),
};

export default nextConfig;
