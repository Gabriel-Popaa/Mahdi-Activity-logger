import type { NextConfig } from "next";

const nextConfig: NextConfig = {
  // The dashboard is a static site (apps/web/out). The packaged apps ship it inside the API,
  // which serves it at http://localhost:5080. No Node.js is needed on the user's machine.
  // (Cache Components / Partial Prefetching are not supported with static export.)
  output: "export",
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
