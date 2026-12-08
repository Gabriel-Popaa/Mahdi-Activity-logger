import path from "node:path";
import type { NextConfig } from "next";

const nextConfig: NextConfig = {
  // Self-contained server bundle, used by scripts/install.sh to run the dashboard as a LaunchAgent.
  output: "standalone",
  // Monorepo: dependencies are hoisted to the repo root, so trace from there.
  // The server then lives at .next/standalone/apps/web/server.js.
  outputFileTracingRoot: path.join(__dirname, "../../"),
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
