"use client";

import { useEffect, useState } from "react";
import { api, HttpError, type Metrics, type MetricSample } from "@/lib/api";
import { useStore } from "@/lib/store";
import { AreaChart, Badge, Card, CardHeader, Empty, Meter, Ring } from "../ui";

const RANGES = [15, 60, 240] as const;

export default function SystemView() {
  const { deviceId, devices } = useStore();
  const [minutes, setMinutes] = useState<(typeof RANGES)[number]>(60);
  const [data, setData] = useState<Metrics | null>(null);
  const [state, setState] = useState<"loading" | "ok" | "unsupported" | "error">("loading");
  const dev = deviceId || devices[0]?.id;

  useEffect(() => {
    let stop = false;
    const load = async () => {
      try {
        const m = await api.metrics({ deviceId: dev, minutes });
        if (!stop) { setData(m); setState("ok"); }
      } catch (e) {
        if (!stop) setState(e instanceof HttpError && e.status === 404 ? "unsupported" : "error");
      }
    };
    void load();
    const t = setInterval(load, 10_000);
    return () => { stop = true; clearInterval(t); };
  }, [dev, minutes]);

  if (state === "unsupported") {
    return <Card className="p-6"><Empty icon="system" title="System health isn't available yet">
      This version of the Activity Logger service doesn&apos;t record CPU, memory or network samples. They arrive with the next update.
    </Empty></Card>;
  }

  const l = data?.latest;
  const s = data?.samples ?? [];
  const series = (f: (x: MetricSample) => number | undefined) => s.map(f).filter((v): v is number => typeof v === "number");

  if (state === "ok" && !l) {
    return <Card className="p-6"><Empty icon="system" title="No samples yet">
      Turn on <b>System metrics</b> in Settings → Data sources. Samples appear within a minute.
    </Empty></Card>;
  }

  const thermalTone = { nominal: "green", fair: "amber", serious: "red", critical: "red" } as const;

  return (
    <div className="grid gap-5">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div className="flex flex-wrap gap-2">
          {l?.thermal && l.thermal !== "unknown" && (
            <Badge tone={thermalTone[l.thermal as keyof typeof thermalTone] ?? "neutral"}>Thermal: {l.thermal}</Badge>
          )}
          {typeof l?.batteryPct === "number" && (
            <Badge tone={l.batteryPct < 20 && !l.charging ? "red" : "green"}>
              Battery {l.batteryPct}%{l.charging ? " · charging" : ""}
            </Badge>
          )}
          {l?.t && <Badge>Updated {new Date(l.t).toLocaleTimeString([], { hour: "2-digit", minute: "2-digit", second: "2-digit" })}</Badge>}
        </div>
        <div className="flex rounded-xl border border-line bg-black/20 p-0.5 text-xs">
          {RANGES.map((r) => (
            <button key={r} type="button" onClick={() => setMinutes(r)}
              className={`rounded-lg px-3 py-1.5 transition ${minutes === r ? "bg-amber/15 text-amber" : "text-muted hover:text-fg"}`}>
              {r < 60 ? `${r} min` : `${r / 60} h`}
            </button>
          ))}
        </div>
      </div>

      <div className="grid grid-cols-2 gap-5 xl:grid-cols-4">
        <Gauge label="CPU" pct={l?.cpuPct} sub={l?.cpuTempC ? `${l.cpuTempC.toFixed(0)} °C` : "processor load"} />
        <Gauge label="Memory" pct={l?.memUsedPct}
          sub={l?.memUsedMb && l.memTotalMb ? `${(l.memUsedMb / 1024).toFixed(1)} / ${(l.memTotalMb / 1024).toFixed(0)} GB` : "in use"} />
        {typeof l?.gpuPct === "number"
          ? <Gauge label="GPU" pct={l.gpuPct} sub={l.gpuTempC ? `${l.gpuTempC.toFixed(0)} °C` : "graphics load"} />
          : <Gauge label="Disk" pct={l?.disks?.[0]?.usedPct} sub={l?.disks?.[0]?.freeGb != null ? `${l.disks[0].freeGb.toFixed(0)} GB free` : "main drive"} />}
        <Card className="flex flex-col justify-center p-5">
          <div className="text-xs uppercase tracking-[0.12em] text-dim">Network</div>
          <div className="mt-3 space-y-2 font-mono text-sm">
            <div className="flex justify-between"><span className="text-sky-300">↓ in</span><span>{rate(l?.netRxKbps)}</span></div>
            <div className="flex justify-between"><span className="text-amber">↑ out</span><span>{rate(l?.netTxKbps)}</span></div>
          </div>
          {l?.fanRpm ? <div className="mt-3 text-xs text-dim">Fan {l.fanRpm.toLocaleString()} rpm</div> : null}
        </Card>
      </div>

      <div className="grid gap-5 xl:grid-cols-2">
        <Card className="p-6">
          <CardHeader title="CPU" icon="system" subtitle="percent busy" />
          <AreaChart values={series((x) => x.cpuPct)} max={100} label={(v) => `${v.toFixed(0)}%`} />
        </Card>
        <Card className="p-6">
          <CardHeader title="Memory" icon="system" subtitle="percent used" />
          <AreaChart values={series((x) => x.memUsedPct)} max={100} color="#c4a7ff" label={(v) => `${v.toFixed(0)}%`} />
        </Card>
        <Card className="p-6">
          <CardHeader title="Download" icon="globe" subtitle="received" />
          <AreaChart values={series((x) => x.netRxKbps)} color="#7dd3fc" label={rate} />
        </Card>
        <Card className="p-6">
          <CardHeader title="Upload" icon="globe" subtitle="sent" />
          <AreaChart values={series((x) => x.netTxKbps)} color="#fb923c" label={rate} />
        </Card>
      </div>

      {l?.disks && l.disks.length > 0 && (
        <Card className="p-6">
          <CardHeader title="Storage" icon="folder" />
          <ul className="grid gap-4 md:grid-cols-2">
            {l.disks.map((d) => (
              <li key={d.mount} className="rounded-2xl border border-line bg-black/20 p-4">
                <div className="mb-2 flex items-baseline justify-between text-sm">
                  <span className="font-mono">{d.mount}</span>
                  <span className="text-dim">
                    {d.freeGb != null ? `${d.freeGb.toFixed(0)} GB free` : `${d.usedPct.toFixed(0)}% used`}
                    {d.totalGb != null ? ` of ${d.totalGb.toFixed(0)} GB` : ""}
                  </span>
                </div>
                <Meter pct={d.usedPct} color={d.usedPct > 90 ? "bg-red-400" : d.usedPct > 75 ? "bg-orange-400" : "bg-amber"} />
              </li>
            ))}
          </ul>
        </Card>
      )}
    </div>
  );
}

function Gauge({ label, pct, sub }: { label: string; pct?: number; sub: string }) {
  const v = typeof pct === "number" ? pct : 0;
  const color = v > 90 ? "#f87171" : v > 75 ? "#fb923c" : "url(#ring-amber)";
  return (
    <Card className="flex items-center gap-4 p-5">
      <Ring value={v / 100} size={88} stroke={9} color={color}>
        <span className="text-lg font-semibold">{typeof pct === "number" ? `${Math.round(pct)}%` : "—"}</span>
      </Ring>
      <div className="min-w-0">
        <div className="text-xs uppercase tracking-[0.12em] text-dim">{label}</div>
        <div className="mt-1 truncate text-sm text-muted">{sub}</div>
      </div>
    </Card>
  );
}

function rate(kbps?: number) {
  if (typeof kbps !== "number") return "—";
  return kbps >= 1024 ? `${(kbps / 1024).toFixed(1)} MB/s` : `${kbps.toFixed(0)} KB/s`;
}
