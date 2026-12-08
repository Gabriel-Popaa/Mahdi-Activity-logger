/** Empty = same origin (the packaged app, where the API serves this dashboard). */
export const API_URL = (process.env.NEXT_PUBLIC_API_URL ?? "").replace(/\/$/, "");

const apiBase = () => API_URL || window.location.origin;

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

async function get<T>(path: string, params: Record<string, string | number | undefined> = {}): Promise<T> {
  const url = new URL(path, apiBase());
  for (const [k, v] of Object.entries(params)) if (v !== undefined && v !== "") url.searchParams.set(k, String(v));
  const res = await fetch(url, { cache: "no-store" });
  if (!res.ok) throw new Error(`${res.status} ${res.statusText}`);
  return res.json() as Promise<T>;
}

/** One system_metrics sample (fields are optional; Windows adds gpuPct / temps / fan). */
export type MetricSample = {
  t: string;
  cpuPct?: number;
  memUsedPct?: number; memUsedMb?: number; memTotalMb?: number;
  disks?: { mount: string; usedPct: number; freeGb?: number; totalGb?: number }[];
  netRxKbps?: number; netTxKbps?: number;
  gpuPct?: number; cpuTempC?: number; gpuTempC?: number; fanRpm?: number;
  thermal?: string; batteryPct?: number; charging?: boolean;
};
export type Metrics = { latest: MetricSample | null; samples: MetricSample[] };

export const api = {
  events: (p: { deviceId?: string; type?: string; q?: string; limit?: number; beforeId?: number } = {}) =>
    get<ActivityEvent[]>("/api/events", p),
  stats: (p: { from: string; deviceId?: string }) => get<Stats>("/api/stats", p),
  devices: () => get<Device[]>("/api/devices"),
  metrics: (p: { deviceId?: string; minutes?: number } = {}) => get<Metrics>("/api/metrics", p),
};

export function startOfTodayIso() {
  const d = new Date();
  d.setHours(0, 0, 0, 0);
  return d.toISOString();
}

export function platformLabel(p?: string | null) {
  return p === "windows" ? "Windows" : p === "macos" ? "macOS" : "Unknown OS";
}
