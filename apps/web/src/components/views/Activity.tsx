"use client";

import { useMemo, useState } from "react";
import type { ActivityEvent } from "@/lib/api";
import { CATEGORIES, type Category, categoryOf, colorOf, describe, formatDuration, formatTime, labelOf } from "@/lib/events";
import { useStore } from "@/lib/store";
import { Button, Card, Empty, Icon } from "../ui";

export default function ActivityView() {
  const { events } = useStore();
  const [filters, setFilters] = useState<Set<Category>>(() => new Set(CATEGORIES.map((c) => c.id)));
  const [query, setQuery] = useState("");
  const [frozen, setFrozen] = useState<ActivityEvent[] | null>(null);
  const [open, setOpen] = useState<number | null>(null);

  const shown = frozen ?? events;
  const counts = useMemo(() => {
    const m = new Map<Category, number>();
    for (const e of shown) m.set(categoryOf(e.type), (m.get(categoryOf(e.type)) ?? 0) + 1);
    return m;
  }, [shown]);
  const visible = useMemo(() => {
    const q = query.trim().toLowerCase();
    return shown.filter((e) => filters.has(categoryOf(e.type)) &&
      (!q || [e.type, e.app, e.title, e.path].some((v) => v?.toLowerCase().includes(q))));
  }, [shown, filters, query]);

  const toggle = (c: Category) =>
    setFilters((prev) => {
      const next = new Set(prev);
      if (next.has(c)) next.delete(c); else next.add(c);
      return next;
    });
  const only = (c: Category) => setFilters(new Set([c]));
  const all = () => setFilters(new Set(CATEGORIES.map((c) => c.id)));

  return (
    <Card className="p-5 md:p-6">
      <div className="mb-4 flex flex-wrap items-center gap-3">
        <label className="flex min-w-[240px] flex-1 items-center gap-2 rounded-xl border border-line bg-black/20 px-3 py-2 focus-within:border-amber/50">
          <Icon name="search" size={16} className="text-dim" />
          <input value={query} onChange={(e) => setQuery(e.target.value)} placeholder="Search apps, window titles, files, commands…"
            className="w-full bg-transparent text-sm outline-none placeholder:text-dim" />
          {query && <button type="button" onClick={() => setQuery("")} className="text-xs text-dim hover:text-fg">Clear</button>}
        </label>
        <Button icon={frozen ? "play" : "pause"} onClick={() => setFrozen(frozen ? null : events)}>
          {frozen ? "Resume feed" : "Pause feed"}
        </Button>
        <span className="text-sm text-dim">{visible.length.toLocaleString()} shown</span>
      </div>

      <div className="mb-4 flex flex-wrap gap-2">
        <button type="button" onClick={all}
          className="rounded-full border border-line px-3 py-1 text-xs text-muted transition hover:text-fg">All</button>
        {CATEGORIES.filter((c) => counts.get(c.id) || ["apps", "windows", "files"].includes(c.id)).map((c) => (
          <button key={c.id} type="button" onClick={() => toggle(c.id)} onDoubleClick={() => only(c.id)}
            title="Click to show or hide · double-click to show only this"
            className={`flex items-center gap-1.5 rounded-full border px-3 py-1 text-xs transition ${
              filters.has(c.id) ? "border-line bg-white/[0.06] text-fg" : "border-transparent text-dim line-through"}`}>
            <span className="h-2 w-2 rounded-full" style={{ background: c.color }} />
            {c.label}
            <span className="font-mono text-[10px] text-dim">{counts.get(c.id) ?? 0}</span>
          </button>
        ))}
      </div>

      {frozen && (
        <div className="mb-3 rounded-xl border border-amber/25 bg-amber/10 px-3 py-2 text-xs text-amber">
          Feed paused. New events are still being recorded and will appear when you resume.
        </div>
      )}

      <ul className="max-h-[calc(100vh-330px)] min-h-[300px] divide-y divide-line overflow-y-auto pr-1">
        {visible.length === 0 && (
          <li><Empty icon="activity" title={shown.length ? "Nothing matches" : "No events yet"}>
            {shown.length ? "Try another search or turn more categories on." : "Make sure Activity Logger is running."}
          </Empty></li>
        )}
        {visible.map((e) => (
          <FeedRow key={e.id} e={e} open={open === e.id} onToggle={() => setOpen(open === e.id ? null : e.id)} />
        ))}
      </ul>
    </Card>
  );
}

function FeedRow({ e, open, onToggle }: { e: ActivityEvent; open: boolean; onToggle: () => void }) {
  const text = describe(e);
  return (
    <li className="feed-row">
      <button type="button" onClick={onToggle}
        className="grid w-full grid-cols-[4.75rem_9rem_1fr_auto] items-center gap-3 rounded-lg px-2 py-2.5 text-left text-sm transition hover:bg-white/[0.03]">
        <span className="font-mono text-xs text-dim">{formatTime(e.timestamp)}</span>
        <span className="flex items-center gap-2 truncate">
          <span className="h-2 w-2 shrink-0 rounded-full" style={{ background: colorOf(e.type), boxShadow: `0 0 8px ${colorOf(e.type)}` }} />
          <span className="truncate text-muted">{labelOf(e.type)}</span>
        </span>
        <span className="truncate" title={e.path ?? e.title ?? text}>
          {text || e.app}
          {e.app && text && e.app !== text && <span className="ml-2 text-xs text-dim">{e.app}</span>}
        </span>
        <span className="font-mono text-xs text-dim">{formatDuration(e.durationMs)}</span>
      </button>
      {open && (
        <dl className="mx-2 mb-3 grid grid-cols-[7rem_1fr] gap-x-4 gap-y-1 rounded-xl border border-line bg-black/25 p-3 text-xs">
          {([["Type", e.type], ["App", e.app], ["Bundle / exe", e.bundleId], ["Title", e.title], ["Path", e.path],
            ["Duration", formatDuration(e.durationMs)], ["When", new Date(e.timestamp).toLocaleString()]] as const)
            .filter(([, v]) => v)
            .map(([k, v]) => (
              <div key={k} className="contents">
                <dt className="text-dim">{k}</dt><dd className="break-all font-mono text-muted">{v}</dd>
              </div>
            ))}
          {e.detail && Object.keys(e.detail).length > 0 && (
            <div className="contents">
              <dt className="text-dim">Details</dt>
              <dd className="break-all font-mono text-muted">{JSON.stringify(e.detail)}</dd>
            </div>
          )}
        </dl>
      )}
    </li>
  );
}
