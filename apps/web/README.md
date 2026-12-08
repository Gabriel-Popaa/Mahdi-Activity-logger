# Activity Logger: dashboard

Next.js 16 dashboard. It is built as a **static site** (`output: "export"` → `out/`), which the packaged apps
bundle into the API's `wwwroot/`, so it is served at http://localhost:5080 together with the API.

Development, from the **repo root**:

```bash
npm install
npm run dev        # API on :5080 + this dashboard (hot reload) on :3000
```

- `.env.development` points the dev server at the API (`NEXT_PUBLIC_API_URL=http://localhost:5080`).
- Production builds leave `NEXT_PUBLIC_API_URL` empty, so the dashboard calls the API that serves it (same origin).

See the [root README](../../README.md).
