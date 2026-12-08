# Activity Logger: dashboard

Next.js 16 dashboard that shows live activity from the API (`apps/api`) over SignalR.

Run it from the **repo root** (npm workspaces):

```bash
npm install
npm run dev        # API on :5080 + this dashboard on :3000
```

- `NEXT_PUBLIC_API_URL` (default `http://localhost:5080`) sets which API to use. It is read at build time; see `.env.example`.
- `output: "standalone"` with the monorepo root as the tracing root, so the production server is `.next/standalone/apps/web/server.js` (this is what the install scripts run).

See the [root README](../../README.md).
