/** Empty = same origin (the packaged app, where the API serves this dashboard). */
export const API_URL = (process.env.NEXT_PUBLIC_API_URL ?? "").replace(/\/$/, "");

export const apiBase = () => API_URL || window.location.origin;

export type ActivityEvent = {
  id: number;
  clientId: string;
  deviceId: string;
  type: string;
  timestamp: string;
  app?: string | null;
  bundleId?: string | null;
  title?: string | null;
  path?: string | null;
  durationMs?: number | null;
  detail?: Record<string, unknown> | null;
};

export type Device = {
  id: string;
  name: string;
  userName: string;
  platform?: "macos" | "windows" | null;
  osVersion?: string | null;
  agentVersion?: string | null;
  firstSeen: string;
  lastSeen: string;
};

export type Stats = {
  from: string;
  to: string;
  totalEvents: number;
  byType: { type: string; count: number }[];
  topApps: { app: string; bundleId?: string | null; totalMs: number; sessions: number }[];
  byHour: { hour: number; count: number }[];
};

export type AppInfo = { version: string; os: "macos" | "windows" | "other"; arch: string; dataDirectory: string };

export type UpdateStatus = {
  currentVersion: string;
  latestVersion?: string | null;
  updateAvailable: boolean;
  publishedAt?: string | null;
  releaseName?: string | null;
  notes?: string | null;
  releaseUrl?: string | null;
  downloadUrl?: string | null;
  downloadName?: string | null;
  downloadSize?: number | null;
  checkedAt: string;
  error?: string | null;
};

export type Account = {
  configured: boolean;
  signedIn: boolean;
  name?: string | null;
  givenName?: string | null;
  email?: string | null;
  emailVerified: boolean;
  avatarUrl?: string | null;
  signedInAt?: string | null;
};

/** One system_metrics sample. Every field is optional: macOS and Windows report different ones. */
export type MetricSample = {
  t: string;
  cpuPct?: number;
  memUsedPct?: number;
  memUsedMb?: number;
  memTotalMb?: number;
  disks?: { mount: string; usedPct: number; freeGb?: number; totalGb?: number }[];
  netRxKbps?: number;
  netTxKbps?: number;
  thermal?: string;
  batteryPct?: number;
  charging?: boolean;
  gpuPct?: number;
  cpuTempC?: number;
  gpuTempC?: number;
  fanRpm?: number;
};

export type Metrics = { latest: MetricSample | null; samples: MetricSample[] };

export class HttpError extends Error {
  constructor(public status: number, text: string) { super(`${status} ${text}`); }
}

async function get<T>(path: string, params: Record<string, string | number | boolean | undefined> = {}): Promise<T> {
  const url = new URL(path, apiBase());
  for (const [k, v] of Object.entries(params)) if (v !== undefined && v !== "") url.searchParams.set(k, String(v));
  const res = await fetch(url, { cache: "no-store" });
  if (!res.ok) throw new HttpError(res.status, res.statusText);
  return res.json() as Promise<T>;
}

async function post<T>(path: string): Promise<T> {
  const res = await fetch(new URL(path, apiBase()), { method: "POST", headers: { "X-Activity-Logger": "1" } });
  if (!res.ok) throw new HttpError(res.status, res.statusText);
  return res.json() as Promise<T>;
}

export const api = {
  events: (p: { deviceId?: string; type?: string; q?: string; limit?: number; beforeId?: number } = {}) =>
    get<ActivityEvent[]>("/api/events", p),
  stats: (p: { from: string; deviceId?: string }) => get<Stats>("/api/stats", p),
  devices: () => get<Device[]>("/api/devices"),
  app: () => get<AppInfo>("/api/app"),
  updates: (force = false) => get<UpdateStatus>("/api/updates", { force: force || undefined }),
  account: () => get<Account>("/api/account"),
  signOut: () => post<Account>("/api/account/signout"),
  metrics: (p: { deviceId?: string; minutes?: number }) => get<Metrics>("/api/metrics", p),
};

/** Opened in the system browser: Google doesn't allow sign-in inside embedded web views. */
export const googleSignInUrl = () => `${apiBase()}/auth/google/start`;

export const assetUrl = (path?: string | null) =>
  !path ? undefined : /^https?:/.test(path) ? path : `${apiBase()}${path}`;

export function startOfTodayIso() {
  const d = new Date();
  d.setHours(0, 0, 0, 0);
  return d.toISOString();
}

export function platformLabel(p?: string | null) {
  return p === "windows" ? "Windows" : p === "macos" ? "macOS" : "Unknown OS";
}
