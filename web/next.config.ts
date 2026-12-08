import type { NextConfig } from "next";

const nextConfig: NextConfig = {
  // Self-contained server bundle, used by scripts/install.sh to run the dashboard as a LaunchAgent.
  output: "standalone",
  cacheComponents: true,
  partialPrefetching: true,
  turbopack: {
    rules: {
      "*.css": {
        loaders: ["@tailwindcss/turbopack"],
        as: "*.css",
      },
    },
  },
};

export default nextConfig;
