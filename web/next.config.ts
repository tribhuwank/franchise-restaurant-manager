import type { NextConfig } from "next";

const nextConfig: NextConfig = {
  cacheComponents: true,
  partialPrefetching: true,
  poweredByHeader: false,
  // Docker builds set STANDALONE=1 to get a small self-contained server (see web/Dockerfile).
  ...(process.env.STANDALONE ? { output: "standalone" as const } : {}),
};

export default nextConfig;
