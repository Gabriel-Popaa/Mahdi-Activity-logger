"use client";

import { useMemo, useState } from "react";
import { assetUrl, platformLabel } from "@/lib/api";
import { colorOf, describe, formatDuration, formatTime, labelOf, presenceFrom } from "@/lib/events";
import { useStore } from "@/lib/store";
import { Avatar, Badge, Card, CardHeader, CountUp, Donut, Empty, Icon, Ring, type IconName } from "../ui";
import type { View } from "../AppShell";

export const APP_COLORS = ["#ffc94d", "#fb923c", "#f472b6", "#c4a7ff", "#7dd3fc", "#5eead4", "#a3e635", "#a8a29e"];
const DAY_GOAL_MS = 8 * 3600_000;

function greeting(hour: number) {
  if (hour < 5) return "Burning the midnight oil";
  if (hour < 12) return "Good morning";
  if (hour < 18) return "Good afternoon";
  return "Good evening";
}

/** Today's numbers that several pages share. */
export function useToday() {
  const { events, stats, now } = useStore();
  const presence = useMemo(() => presenceFrom(events), [events]);
  const lastSwitch = useMemo(() => events.find((e) => e.type === "app_activated"), [events]);
  const lastWindow = useMemo(
    () => events.find((e) => e.type === "window_changed" && e.app === lastSwitch?.app && (!lastSwitch || e.timestamp >= lastSwitch.timestamp)),
    [events, lastSwitch],
  );
  const inCurrentMs = now && lastSwitch && presence.label === "Active"
    ? Math.max(0, now - new Date(lastSwitch.timestamp).getTime()) : 0;
  const trackedMs = (stats?.topApps.reduce((s, a) => s + a.totalMs, 0) ?? 0) + inCurrentMs;
  const count = (pred: (t: string) => boolean) => stats?.byType.filter((t) => pred(t.type)).reduce((s, t) => s + t.count, 0) ?? 0;
  return {
    presence, lastSwitch, lastWindow, inCurrentMs, trackedMs,
    files: count((t) => t.startsWith("file_")),
    switches: count((t) => t === "app_activated"),
    commands: count((t) => t === "terminal_command"),
    pages: count((t) => t === "browser_navigation"),
  };
}

export default function Overview({ go }: { go: (v: View) => void }) {
  const { account, devices, deviceId, stats, now, events, updates } = useStore();
  const t = useToday();
  const [hoverApp, setHoverApp] = useState<string | null>(null);
  const device = devices.find((d) => d.id === deviceId) ?? devices[0];
  const hour = now ? new Date(now).getHours() : 12;
  const name = account?.signedIn ? (account.givenName ?? account.name?.split(" ")[0]) : null;

  const apps = (stats?.topApps ?? []).slice(0, 7);
  const rest = (stats?.topApps ?? []).slice(7).reduce((s, a) => s + a.totalMs, 0);
  const parts = [
    ...apps.map((a, i) => ({ key: a.app, value: a.totalMs, color: APP_COLORS[i % APP_COLORS.length] })),
    ...(rest > 0 ? [{ key: "Other", value: rest, color: "#57534e" }] : []),
  ];
  const appTotal = parts.reduce((s, p) => s + p.value, 0);
  const focused = parts.find((p) => p.key === hoverApp) ?? parts[0];

  const tone = { green: "green", amber: "amber", slate: "neutral", red: "red" } as const;

  return (
    <div className="grid gap-5">
      {updates?.updateAvailable && (
        <button type="button" onClick={() => go("updates")}
          className="flex items-center gap-3 rounded-2xl border border-amber/30 bg-amber/10 px-4 py-3 text-left text-sm transition hover:bg-amber/15">
          <Icon name="sparkles" className="text-amber" />
          <span className="flex-1"><b>Activity Logger {updates.latestVersion}</b> is available. You have {updates.currentVersion}.</span>
          <span className="font-medium text-amber">See what&apos;s new →</span>
        </button>
      )}

      {/* Hero */}
      <Card glow className="relative overflow-hidden p-6 md:p-7">
        <div className="pointer-events-none absolute -right-20 -top-24 h-72 w-72 rounded-full bg-amber/10 blur-3xl" />
        <div className="relative flex flex-wrap items-center gap-6">
          <Avatar src={account?.signedIn ? assetUrl(account.avatarUrl) : undefined} name={account?.signedIn ? account.name : null} size={64} />
          <div className="min-w-0 flex-1">
            <p className="text-sm text-muted">{greeting(hour)}{name ? "," : ""}</p>
            <h2 className="text-3xl font-semibold tracking-tight md:text-4xl">
              <span className="text-gradient">{name ?? "Welcome back"}</span>
            </h2>
            <div className="mt-3 flex flex-wrap items-center gap-2">
              <Badge tone={tone[t.presence.tone]} pulse={t.presence.tone === "green"}>{t.presence.label}</Badge>
              {device && <Badge>{platformLabel(device.platform)} · {device.name}</Badge>}
              {!account?.signedIn && (
                <button type="button" onClick={() => go("account")} className="text-xs font-medium text-amber hover:underline">
                  Sign in with Google →
                </button>
              )}
            </div>
          </div>
          <div className="min-w-[220px] max-w-sm flex-1 rounded-2xl border border-line bg-black/20 p-4">
            <div className="text-xs uppercase tracking-[0.12em] text-dim">Right now</div>
            <div className="mt-1 truncate text-lg font-semibold">{t.lastSwitch?.app ?? "Nothing yet"}</div>
            <div className="truncate text-sm text-muted" title={t.lastWindow?.title ?? undefined}>
              {t.lastWindow?.title ?? (t.lastSwitch ? "No window title" : "Switch apps to start tracking")}
            </div>
            {t.inCurrentMs > 0 && (
              <div className="mt-2 flex items-center gap-1.5 font-mono text-xs text-amber">
                <Icon name="clock" size={13} /> for {formatDuration(t.inCurrentMs)}
              </div>
            )}
          </div>
        </div>
      </Card>

      {/* KPIs */}
      <div className="grid gap-5 lg:grid-cols-[minmax(0,320px)_1fr]">
        <Card className="flex items-center gap-5 p-6">
          <Ring value={t.trackedMs / DAY_GOAL_MS} size={132} stroke={12}>
            <div>
              <div className="text-2xl font-semibold">{Math.round((t.trackedMs / DAY_GOAL_MS) * 100)}%</div>
              <div className="text-[11px] uppercase tracking-wider text-dim">of 8h</div>
            </div>
          </Ring>
          <div>
            <div className="text-xs uppercase tracking-[0.12em] text-dim">Tracked today</div>
            <div className="mt-1 text-3xl font-semibold tracking-tight">{formatDuration(t.trackedMs) || "0s"}</div>
            <div className="mt-1 text-sm text-muted">{stats?.topApps.length ?? 0} apps used</div>
          </div>
        </Card>
        <div className="grid grid-cols-2 gap-5 xl:grid-cols-4">
          <Kpi icon="activity" label="Events" value={stats?.totalEvents ?? 0} sub="recorded today" />
          <Kpi icon="apps" label="App switches" value={t.switches} sub="context changes" />
          <Kpi icon="folder" label="File changes" value={t.files} sub="Desktop · Documents · Downloads" />
          {t.commands || t.pages
            ? <Kpi icon={t.commands ? "terminal" : "globe"} label={t.commands ? "Commands" : "Pages visited"} value={t.commands || t.pages} sub="today" />
            : <Kpi icon="devices" label="Devices" value={devices.length} sub="reporting here" />}
        </div>
      </div>

      {/* App time + hours */}
      <div className="grid gap-5 xl:grid-cols-5">
        <Card className="p-6 xl:col-span-3">
          <CardHeader title="Where your time went" icon="apps"
            right={<button type="button" onClick={() => go("apps")} className="text-xs font-medium text-amber hover:underline">All apps →</button>} />
          {parts.length === 0 ? (
            <Empty title="No app time yet">App time appears after you switch between apps.</Empty>
          ) : (
            <div className="flex flex-wrap items-center gap-8">
              <Donut parts={parts} active={hoverApp} onHover={setHoverApp} size={196}>
                <div className="max-w-[120px]">
                  <div className="truncate text-sm font-medium">{focused?.key}</div>
                  <div className="text-xl font-semibold">{formatDuration(focused?.value) || "—"}</div>
                  <div className="text-xs text-dim">{focused ? Math.round((focused.value / (appTotal || 1)) * 100) : 0}%</div>
                </div>
              </Donut>
              <ul className="min-w-[220px] flex-1 space-y-1">
                {parts.map((p) => (
                  <li key={p.key} onMouseEnter={() => setHoverApp(p.key)} onMouseLeave={() => setHoverApp(null)}
                    className={`flex cursor-default items-center gap-3 rounded-lg px-2 py-1.5 text-sm transition ${
                      hoverApp === p.key ? "bg-white/[0.06]" : ""}`}>
                    <span className="h-2.5 w-2.5 rounded-full" style={{ background: p.color }} />
                    <span className="flex-1 truncate">{p.key}</span>
                    <span className="font-mono text-xs text-muted">{formatDuration(p.value)}</span>
                  </li>
                ))}
              </ul>
            </div>
          )}
        </Card>
        <Card className="p-6 xl:col-span-2">
          <CardHeader title="Activity by hour" icon="clock" />
          <HourChart byHour={stats?.byHour ?? []} currentHour={now ? hour : -1} />
        </Card>
      </div>

      {/* Recent */}
      <Card className="p-6">
        <CardHeader title="Just now" icon="activity"
          right={<button type="button" onClick={() => go("activity")} className="text-xs font-medium text-amber hover:underline">Open live feed →</button>} />
        {events.length === 0 ? (
          <Empty title="Waiting for activity">Make sure Activity Logger is running (menu bar on macOS, system tray on Windows).</Empty>
        ) : (
          <ol className="relative ml-2 border-l border-line">
            {events.slice(0, 8).map((e) => (
              <li key={e.id} className="feed-row relative flex items-center gap-4 py-2 pl-5 text-sm">
                <span className="absolute -left-[5px] h-2.5 w-2.5 rounded-full ring-4 ring-[#120e0b]" style={{ background: colorOf(e.type) }} />
                <span className="w-16 shrink-0 font-mono text-xs text-dim">{formatTime(e.timestamp).slice(0, 5)}</span>
                <span className="w-28 shrink-0 truncate text-muted">{labelOf(e.type)}</span>
                <span className="min-w-0 flex-1 truncate">{describe(e) || e.app}</span>
              </li>
            ))}
          </ol>
        )}
      </Card>
    </div>
  );
}

function Kpi({ icon, label, value, sub }: { icon: IconName; label: string; value: number; sub: string }) {
  return (
    <Card className="group p-5 transition hover:-translate-y-0.5 hover:border-amber/25">
      <div className="flex items-center justify-between text-dim">
        <span className="text-xs uppercase tracking-[0.12em]">{label}</span>
        <span className="grid h-8 w-8 place-items-center rounded-xl bg-white/[0.05] text-amber transition group-hover:bg-amber/15">
          <Icon name={icon} size={16} />
        </span>
      </div>
      <div className="mt-3 text-3xl font-semibold tracking-tight"><CountUp value={value} /></div>
      <div className="mt-1 truncate text-xs text-dim" title={sub}>{sub}</div>
    </Card>
  );
}

export function HourChart({ byHour, currentHour }: { byHour: { hour: number; count: number }[]; currentHour: number }) {
  const counts = Array.from({ length: 24 }, (_, h) => byHour.find((b) => b.hour === h)?.count ?? 0);
  const max = Math.max(1, ...counts);
  const peak = counts.indexOf(Math.max(...counts));
  return (
    <div>
      <div className="flex h-44 items-end gap-[3px]">
        {counts.map((c, h) => (
          <div key={h} className="group relative flex h-full flex-1 items-end">
            <div className={`w-full rounded-t-md transition-all duration-500 ${
              h === currentHour ? "bg-gradient-to-t from-[#e07a00] to-[#ffd77a] shadow-[0_0_16px_rgba(255,201,77,.45)]"
                : "bg-gradient-to-t from-amber/20 to-amber/50 group-hover:to-amber/80"}`}
              style={{ height: `${Math.max(c ? 5 : 2, (c / max) * 100)}%` }} />
            <div className="pointer-events-none absolute -top-7 left-1/2 z-10 hidden -translate-x-1/2 whitespace-nowrap rounded-md bg-black/85 px-2 py-0.5 text-[11px] group-hover:block">
              {String(h).padStart(2, "0")}:00 · {c}
            </div>
          </div>
        ))}
      </div>
      <div className="mt-2 flex justify-between font-mono text-[10px] text-dim">
        <span>00</span><span>06</span><span>12</span><span>18</span><span>23</span>
      </div>
      {counts[peak] > 0 && (
        <p className="mt-3 text-sm text-muted">Busiest hour: <b className="text-fg">{String(peak).padStart(2, "0")}:00</b> with {counts[peak]} events.</p>
      )}
    </div>
  );
}
