"use client";

import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { HubConnectionBuilder, LogLevel } from "@microsoft/signalr";
import { API_URL, api, platformLabel, startOfTodayIso, type ActivityEvent, type Device, type Stats } from "@/lib/api";
import {
  CATEGORIES, type Category, categoryOf, colorOf, describe, formatDuration, formatTime, HIDDEN_FROM_FEED, labelOf, presenceFrom,
} from "@/lib/events";
import { SystemPanel } from "./SystemPanel";

type Conn = "connecting" | "live" | "reconnecting" | "offline";
const MAX_FEED = 500;

function merge(incoming: ActivityEvent[], prev: ActivityEvent[]) {
  const seen = new Set<number>();
  return [...incoming].sort((a, b) => b.timestamp.localeCompare(a.timestamp) || b.id - a.id)
    .concat(prev)
    .filter((e) => (seen.has(e.id) ? false : (seen.add(e.id), true)))
    .slice(0, MAX_FEED);
}

export default function Dashboard() {
  const [events, setEvents] = useState<ActivityEvent[]>([]);
  const [stats, setStats] = useState<Stats | null>(null);
  const [devices, setDevices] = useState<Device[]>([]);
  const [deviceId, setDeviceId] = useState("");
  const [conn, setConn] = useState<Conn>("connecting");
  const [error, setError] = useState<string | null>(null);
  const [filters, setFilters] = useState<Set<Category>>(() => new Set(CATEGORIES.map((c) => c.id)));
  const [query, setQuery] = useState("");
  const [frozen, setFrozen] = useState<ActivityEvent[] | null>(null);
  const [now, setNow] = useState(0); // set after mount (no clock reads during prerender)

  const loadStats = useCallback(async () => {
    try {
      setStats(await api.stats({ from: startOfTodayIso(), deviceId: deviceId || undefined }));
    } catch { /* surfaced by the events load */ }
  }, [deviceId]);

  const loadAll = useCallback(async () => {
    try {
      const [ev, dev] = await Promise.all([
        api.events({ deviceId: deviceId || undefined, limit: 300 }),
        api.devices(),
      ]);
      setEvents(ev);
      setDevices(dev);
      setError(null);
    } catch (e) {
      setError(`Cannot reach the Activity Logger API${API_URL ? ` at ${API_URL}` : ""} (${e instanceof Error ? e.message : e})`);
    }
    void loadStats();
  }, [deviceId, loadStats]);

  // Keep the latest callbacks reachable from the long-lived SignalR connection.
  const deviceRef = useRef(deviceId);
  const loadStatsRef = useRef(loadStats);
  const loadAllRef = useRef(loadAll);
  const statsTimer = useRef<ReturnType<typeof setTimeout> | null>(null);
  useEffect(() => {
    deviceRef.current = deviceId;
    loadStatsRef.current = loadStats;
    loadAllRef.current = loadAll;
  }, [deviceId, loadStats, loadAll]);

  useEffect(() => {
    // eslint-disable-next-line react-hooks/set-state-in-effect -- initial fetch on mount / device change
    void loadAll();
  }, [loadAll]);

  useEffect(() => {
    const tick = () => setNow(Date.now());
    tick();
    const t = setInterval(tick, 1000);
    const s = setInterval(() => void loadStatsRef.current(), 60_000);
    return () => { clearInterval(t); clearInterval(s); };
  }, []);

  useEffect(() => {
    let stopped = false;
    const connection = new HubConnectionBuilder()
      .withUrl(`${API_URL}/hubs/activity`)
      .withAutomaticReconnect({ nextRetryDelayInMilliseconds: () => 3000 })
      .configureLogging(LogLevel.None)
      .build();

    connection.on("events", (incoming: ActivityEvent[]) => {
      const dev = deviceRef.current;
      const mine = dev ? incoming.filter((e) => e.deviceId === dev) : incoming;
      if (!mine.length) return;
      setEvents((prev) => merge(mine, prev));
      statsTimer.current ??= setTimeout(() => {
        statsTimer.current = null;
        void loadStatsRef.current();
      }, 2000);
    });
    connection.on("device", (d: Device) => setDevices((prev) => [d, ...prev.filter((x) => x.id !== d.id)]));
    connection.onreconnecting(() => setConn("reconnecting"));
    connection.onreconnected(() => { setConn("live"); void loadAllRef.current(); });
    connection.onclose(() => { if (!stopped) setConn("offline"); });

    const start = async () => {
      try {
        await connection.start();
        if (!stopped) { setConn("live"); void loadAllRef.current(); }
      } catch {
        if (!stopped) { setConn("offline"); setTimeout(() => { if (!stopped) void start(); }, 5000); }
      }
    };
    void start();
    return () => { stopped = true; void connection.stop(); };
  }, []);

  // ---- derived state ----
  const presence = useMemo(() => presenceFrom(events), [events]);
  const lastSwitch = useMemo(() => events.find((e) => e.type === "app_activated"), [events]);
  const lastWindow = useMemo(
    () => events.find((e) => e.type === "window_changed" && e.app === lastSwitch?.app && (!lastSwitch || e.timestamp >= lastSwitch.timestamp)),
    [events, lastSwitch],
  );
  const inCurrentMs = now && lastSwitch && presence.label === "Active"
    ? Math.max(0, now - new Date(lastSwitch.timestamp).getTime()) : 0;
  const trackedMs = (stats?.topApps.reduce((s, a) => s + a.totalMs, 0) ?? 0) + inCurrentMs;
  const filesToday = stats?.byType.filter((t) => t.type.startsWith("file_")).reduce((s, t) => s + t.count, 0) ?? 0;

  const shown = frozen ?? events;
  const visible = useMemo(() => {
    const q = query.trim().toLowerCase();
    return shown.filter((e) => !HIDDEN_FROM_FEED.has(e.type) && filters.has(categoryOf(e.type)) &&
      (!q || [e.type, e.app, e.title, e.path].some((v) => v?.toLowerCase().includes(q))));
  }, [shown, filters, query]);

  const toggle = (c: Category) =>
    setFilters((prev) => {
      const next = new Set(prev);
      if (next.has(c)) next.delete(c); else next.add(c);
      return next;
    });

  const device = devices.find((d) => d.id === deviceId) ?? devices[0];

  return (
    <div className="mx-auto w-full max-w-7xl px-6 py-8">
      <header className="mb-8 flex flex-wrap items-center justify-between gap-4">
        <div>
          <h1 className="text-2xl font-semibold tracking-tight">Activity Logger</h1>
          <p className="text-sm text-muted">
            {device
              ? `${platformLabel(device.platform)} · ${device.name} · ${device.userName}${device.osVersion ? ` · ${device.osVersion}` : ""}`
              : "Waiting for an agent (macOS or Windows)…"}
          </p>
        </div>
        <div className="flex items-center gap-3">
          {devices.length > 1 && (
            <select value={deviceId} onChange={(e) => setDeviceId(e.target.value)}
              className="rounded-lg border border-line bg-card px-3 py-1.5 text-sm">
              <option value="">All devices</option>
              {devices.map((d) => <option key={d.id} value={d.id}>{d.name} ({d.userName}, {platformLabel(d.platform)})</option>)}
            </select>
          )}
          <ConnBadge conn={conn} />
        </div>
      </header>

      {error && (
        <div className="mb-6 rounded-xl border border-red-500/30 bg-red-500/10 px-4 py-3 text-sm text-red-200">
          {error}. Make sure the Activity Logger app is running.
        </div>
      )}

      <section className="mb-6 grid grid-cols-2 gap-4 lg:grid-cols-4">
        <Card label="Status">
          <span className="flex items-center gap-2">
            <span className={`h-2.5 w-2.5 rounded-full ${TONES[presence.tone]} ${presence.tone === "green" ? "animate-pulse" : ""}`} />
            {presence.label}
          </span>
        </Card>
        <Card label="Current app" sub={lastWindow?.title ?? (inCurrentMs ? `for ${formatDuration(inCurrentMs)}` : undefined)}>
          {lastSwitch?.app ?? "—"}
        </Card>
        <Card label="Tracked today" sub={`${stats?.topApps.length ?? 0} apps used`}>
          {formatDuration(trackedMs) || "0s"}
        </Card>
        <Card label="Events today" sub={`${filesToday} file changes`}>
          {(stats?.totalEvents ?? 0).toLocaleString()}
        </Card>
      </section>

      <SystemPanel deviceId={deviceId} />

      <section className="mb-6 grid gap-4 lg:grid-cols-5">
        <Panel title="Top apps today" className="lg:col-span-3">
          <TopApps stats={stats} />
        </Panel>
        <Panel title="Activity by hour" className="lg:col-span-2">
          <HourChart stats={stats} currentHour={now ? new Date(now).getHours() : -1} />
        </Panel>
      </section>

      <Panel
        title="Live feed"
        right={
          <div className="flex flex-wrap items-center gap-2">
            <input value={query} onChange={(e) => setQuery(e.target.value)} placeholder="Search app, title, path…"
              className="w-52 rounded-lg border border-line bg-bg px-3 py-1.5 text-sm outline-none focus:border-sky-500/60" />
            <button onClick={() => setFrozen(frozen ? null : events)}
              className="rounded-lg border border-line px-3 py-1.5 text-sm hover:bg-white/5">
              {frozen ? "Resume feed" : "Pause feed"}
            </button>
          </div>
        }
      >
        <div className="mb-3 flex flex-wrap gap-2">
          {CATEGORIES.map((c) => (
            <button key={c.id} onClick={() => toggle(c.id)}
              className={`flex items-center gap-1.5 rounded-full border px-3 py-1 text-xs transition ${
                filters.has(c.id) ? "border-line bg-white/5 text-fg" : "border-transparent text-muted line-through"}`}>
              <span className="h-2 w-2 rounded-full" style={{ background: c.color }} />
              {c.label}
            </button>
          ))}
        </div>
        <ul className="max-h-[560px] divide-y divide-line overflow-y-auto">
          {visible.length === 0 && (
            <li className="py-10 text-center text-sm text-muted">
              No events yet. Make sure “Activity Logger” is running (menu bar on macOS, system tray on Windows).
            </li>
          )}
          {visible.map((e) => <FeedRow key={e.id} e={e} />)}
        </ul>
      </Panel>
    </div>
  );
}

const TONES = { green: "bg-emerald-400", amber: "bg-amber-400", slate: "bg-slate-400", red: "bg-red-400" };

function ConnBadge({ conn }: { conn: Conn }) {
  const map: Record<Conn, [string, string]> = {
    live: ["Live", "bg-emerald-400"],
    connecting: ["Connecting…", "bg-slate-400"],
    reconnecting: ["Reconnecting…", "bg-amber-400"],
    offline: ["Offline", "bg-red-400"],
  };
  const [text, dot] = map[conn];
  return (
    <span className="flex items-center gap-2 rounded-full border border-line bg-card px-3 py-1 text-xs">
      <span className={`h-2 w-2 rounded-full ${dot} ${conn === "live" ? "animate-pulse" : ""}`} />
      {text}
    </span>
  );
}

function Card({ label, sub, children }: { label: string; sub?: string; children: React.ReactNode }) {
  return (
    <div className="rounded-2xl border border-line bg-card p-4">
      <div className="text-xs uppercase tracking-wider text-muted">{label}</div>
      <div className="mt-2 truncate text-xl font-semibold">{children}</div>
      {sub && <div className="mt-1 truncate text-xs text-muted" title={sub}>{sub}</div>}
    </div>
  );
}

function Panel({ title, right, className = "", children }: {
  title: string; right?: React.ReactNode; className?: string; children: React.ReactNode;
}) {
  return (
    <section className={`rounded-2xl border border-line bg-card p-5 ${className}`}>
      <div className="mb-4 flex flex-wrap items-center justify-between gap-3">
        <h2 className="text-sm font-medium text-muted">{title}</h2>
        {right}
      </div>
      {children}
    </section>
  );
}

function TopApps({ stats }: { stats: Stats | null }) {
  const apps = stats?.topApps.slice(0, 8) ?? [];
  const max = Math.max(1, ...apps.map((a) => a.totalMs));
  if (!apps.length) return <p className="text-sm text-muted">App time appears after you switch between apps.</p>;
  return (
    <ul className="space-y-2.5">
      {apps.map((a) => (
        <li key={a.app} className="grid grid-cols-[9rem_1fr_4.5rem] items-center gap-3 text-sm">
          <span className="truncate" title={a.bundleId ?? a.app}>{a.app}</span>
          <span className="h-2 overflow-hidden rounded-full bg-white/5">
            <span className="block h-full rounded-full bg-sky-400/80" style={{ width: `${(a.totalMs / max) * 100}%` }} />
          </span>
          <span className="text-right font-mono text-xs text-muted">{formatDuration(a.totalMs)}</span>
        </li>
      ))}
    </ul>
  );
}

function HourChart({ stats, currentHour }: { stats: Stats | null; currentHour: number }) {
  const counts = Array.from({ length: 24 }, (_, h) => stats?.byHour.find((b) => b.hour === h)?.count ?? 0);
  const max = Math.max(1, ...counts);
  return (
    <div>
      <div className="flex h-36 items-end gap-1">
        {counts.map((c, h) => (
          <div key={h} className="group relative flex-1" style={{ height: "100%" }}>
            <div className={`absolute bottom-0 w-full rounded-sm ${h === currentHour ? "bg-sky-400" : "bg-sky-400/40"}`}
              style={{ height: `${Math.max(c ? 4 : 1, (c / max) * 100)}%` }} />
            <div className="pointer-events-none absolute -top-6 left-1/2 hidden -translate-x-1/2 whitespace-nowrap rounded bg-black/80 px-1.5 py-0.5 text-[10px] group-hover:block">
              {h}:00 · {c}
            </div>
          </div>
        ))}
      </div>
      <div className="mt-2 flex justify-between font-mono text-[10px] text-muted">
        <span>0</span><span>6</span><span>12</span><span>18</span><span>23</span>
      </div>
    </div>
  );
}

function FeedRow({ e }: { e: ActivityEvent }) {
  const text = describe(e);
  return (
    <li className="feed-row grid grid-cols-[5.5rem_9.5rem_1fr_auto] items-center gap-3 py-2 text-sm">
      <span className="font-mono text-xs text-muted">{formatTime(e.timestamp)}</span>
      <span className="flex items-center gap-2 truncate">
        <span className="h-2 w-2 shrink-0 rounded-full" style={{ background: colorOf(e.type) }} />
        <span className="truncate">{labelOf(e.type)}</span>
      </span>
      <span className="truncate" title={e.path ?? e.title ?? text}>
        {text}
        {e.type === "window_changed" && e.app && <span className="ml-2 text-xs text-muted">{e.app}</span>}
      </span>
      <span className="font-mono text-xs text-muted">{formatDuration(e.durationMs)}</span>
    </li>
  );
}
