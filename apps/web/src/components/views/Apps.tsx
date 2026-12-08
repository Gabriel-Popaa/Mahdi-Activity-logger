"use client";

import { useMemo, useState } from "react";
import { formatDuration } from "@/lib/events";
import { useStore } from "@/lib/store";
import { Card, CardHeader, Empty, Icon } from "../ui";
import { APP_COLORS } from "./Overview";

type Sort = "time" | "sessions" | "avg";

export default function AppsView() {
  const { stats } = useStore();
  const [sort, setSort] = useState<Sort>("time");
  const [query, setQuery] = useState("");

  const apps = useMemo(() => {
    const list = (stats?.topApps ?? []).map((a, i) => ({
      ...a, color: APP_COLORS[i % APP_COLORS.length], avg: a.sessions ? a.totalMs / a.sessions : 0,
    }));
    const key = { time: (a: (typeof list)[0]) => a.totalMs, sessions: (a: (typeof list)[0]) => a.sessions, avg: (a: (typeof list)[0]) => a.avg }[sort];
    const q = query.trim().toLowerCase();
    return list.filter((a) => !q || a.app.toLowerCase().includes(q)).sort((a, b) => key(b) - key(a));
  }, [stats, sort, query]);

  const total = (stats?.topApps ?? []).reduce((s, a) => s + a.totalMs, 0);
  const max = Math.max(1, ...apps.map((a) => a.totalMs));
  const top = stats?.topApps[0];

  return (
    <div className="grid gap-5">
      <div className="grid gap-5 md:grid-cols-3">
        <Summary label="Total app time" value={formatDuration(total) || "0s"} sub="today, while active" />
        <Summary label="Most used" value={top?.app ?? "—"} sub={top ? `${formatDuration(top.totalMs)} · ${Math.round((top.totalMs / (total || 1)) * 100)}% of your day` : "nothing yet"} />
        <Summary label="Sessions" value={(stats?.topApps.reduce((s, a) => s + a.sessions, 0) ?? 0).toLocaleString()} sub={`across ${stats?.topApps.length ?? 0} apps`} />
      </div>

      <Card className="p-6">
        <CardHeader title="Apps today" icon="apps"
          right={
            <div className="flex flex-wrap items-center gap-2">
              <label className="flex items-center gap-2 rounded-xl border border-line bg-black/20 px-3 py-1.5 focus-within:border-amber/50">
                <Icon name="search" size={14} className="text-dim" />
                <input value={query} onChange={(e) => setQuery(e.target.value)} placeholder="Filter apps"
                  className="w-32 bg-transparent text-sm outline-none placeholder:text-dim" />
              </label>
              <div className="flex rounded-xl border border-line bg-black/20 p-0.5 text-xs">
                {(["time", "sessions", "avg"] as const).map((s) => (
                  <button key={s} type="button" onClick={() => setSort(s)}
                    className={`rounded-lg px-3 py-1.5 transition ${sort === s ? "bg-amber/15 text-amber" : "text-muted hover:text-fg"}`}>
                    {{ time: "Time", sessions: "Sessions", avg: "Avg session" }[s]}
                  </button>
                ))}
              </div>
            </div>
          } />
        {apps.length === 0 ? (
          <Empty icon="apps" title={query ? "No app matches" : "No app time yet"}>App time appears after you switch between apps.</Empty>
        ) : (
          <ul className="space-y-1">
            {apps.map((a, i) => (
              <li key={a.app} className="group grid grid-cols-[2rem_minmax(8rem,14rem)_1fr_5.5rem_5rem] items-center gap-4 rounded-xl px-2 py-2.5 text-sm transition hover:bg-white/[0.04]">
                <span className="font-mono text-xs text-dim">{String(i + 1).padStart(2, "0")}</span>
                <span className="flex items-center gap-2.5 truncate">
                  <span className="grid h-7 w-7 shrink-0 place-items-center rounded-lg text-xs font-semibold text-[#1b1410]" style={{ background: a.color }}>
                    {a.app.slice(0, 1).toUpperCase()}
                  </span>
                  <span className="truncate" title={a.bundleId ?? a.app}>{a.app}</span>
                </span>
                <span className="h-2 overflow-hidden rounded-full bg-white/[0.05]">
                  <span className="block h-full rounded-full transition-[width] duration-700"
                    style={{ width: `${(a.totalMs / max) * 100}%`, background: `linear-gradient(90deg, ${a.color}66, ${a.color})` }} />
                </span>
                <span className="text-right font-mono text-xs">{formatDuration(a.totalMs) || "<1s"}</span>
                <span className="text-right text-xs text-dim">{a.sessions}× · {formatDuration(a.avg) || "<1s"}</span>
              </li>
            ))}
          </ul>
        )}
      </Card>
    </div>
  );
}

function Summary({ label, value, sub }: { label: string; value: string; sub: string }) {
  return (
    <Card className="p-5">
      <div className="text-xs uppercase tracking-[0.12em] text-dim">{label}</div>
      <div className="mt-2 truncate text-2xl font-semibold tracking-tight">{value}</div>
      <div className="mt-1 truncate text-sm text-muted">{sub}</div>
    </Card>
  );
}
