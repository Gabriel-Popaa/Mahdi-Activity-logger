"use client";

import { useEffect, useState } from "react";
import { api, type MetricSample } from "@/lib/api";

/** Live hardware stats (CPU, RAM, disk, GPU, temperature, network) from the system_metrics samples. */
export function SystemPanel({ deviceId }: { deviceId: string }) {
  const [m, setM] = useState<MetricSample | null>(null);
  const [has, setHas] = useState(true);

  useEffect(() => {
    let stop = false;
    const load = async () => {
      try {
        const res = await api.metrics({ deviceId: deviceId || undefined, minutes: 5 });
        if (!stop) { setM(res.latest); setHas(res.samples.length > 0); }
      } catch { if (!stop) setHas(false); }
    };
    void load();
    const t = setInterval(load, 5000);
    return () => { stop = true; clearInterval(t); };
  }, [deviceId]);

  if (!has) return null;

  return (
    <section className="mb-6 rounded-2xl border border-line bg-card p-5">
      <div className="mb-4 flex items-center justify-between">
        <h2 className="text-sm font-semibold text-muted">System</h2>
        {m?.thermal && <span className="text-xs text-muted">Thermal: {m.thermal}</span>}
      </div>

      {!m ? (
        <p className="text-sm text-muted">Waiting for the first sample…</p>
      ) : (
        <>
          <div className="grid grid-cols-2 gap-4 sm:grid-cols-3 lg:grid-cols-6">
            <Meter label="CPU" value={m.cpuPct} unit="%" />
            <Meter label="Memory" value={m.memUsedPct} unit="%"
              sub={m.memUsedMb && m.memTotalMb ? `${gb(m.memUsedMb)} / ${gb(m.memTotalMb)} GB` : undefined} />
            {m.gpuPct !== undefined && <Meter label="GPU" value={m.gpuPct} unit="%" />}
            {m.cpuTempC !== undefined && <Stat label="CPU temp" value={`${Math.round(m.cpuTempC)}°C`} />}
            {m.gpuTempC !== undefined && <Stat label="GPU temp" value={`${Math.round(m.gpuTempC)}°C`} />}
            {m.fanRpm !== undefined && <Stat label="Fan" value={`${m.fanRpm} rpm`} />}
            <Stat label="Network" value={`↓ ${rate(m.netRxKbps)}  ↑ ${rate(m.netTxKbps)}`} />
            {m.batteryPct !== undefined && (
              <Stat label="Battery" value={`${m.batteryPct}%${m.charging ? " ⚡" : ""}`} />
            )}
          </div>

          {m.disks && m.disks.length > 0 && (
            <div className="mt-4 space-y-2">
              {m.disks.map((d) => (
                <div key={d.mount} className="flex items-center gap-3 text-sm">
                  <span className="w-24 shrink-0 truncate text-muted" title={d.mount}>{d.mount}</span>
                  <Bar pct={d.usedPct} />
                  <span className="w-28 shrink-0 text-right text-xs text-muted">
                    {d.usedPct.toFixed(0)}%{d.freeGb !== undefined ? ` · ${d.freeGb.toFixed(0)} GB free` : ""}
                  </span>
                </div>
              ))}
            </div>
          )}
        </>
      )}
    </section>
  );
}

function Meter({ label, value, unit, sub }: { label: string; value?: number; unit: string; sub?: string }) {
  return (
    <div>
      <div className="flex items-baseline justify-between">
        <span className="text-xs text-muted">{label}</span>
        <span className="text-sm font-semibold tabular-nums">{value === undefined ? "–" : `${value.toFixed(0)}${unit}`}</span>
      </div>
      <Bar pct={value ?? 0} />
      {sub && <p className="mt-1 text-[11px] text-muted">{sub}</p>}
    </div>
  );
}

function Stat({ label, value }: { label: string; value: string }) {
  return (
    <div>
      <p className="text-xs text-muted">{label}</p>
      <p className="text-sm font-semibold tabular-nums">{value}</p>
    </div>
  );
}

function Bar({ pct }: { pct: number }) {
  const p = Math.max(0, Math.min(100, pct));
  const color = p > 90 ? "#f87171" : p > 70 ? "#fbbf24" : "#60a5fa";
  return (
    <div className="mt-1 h-1.5 w-full overflow-hidden rounded-full bg-line">
      <div className="h-full rounded-full transition-all" style={{ width: `${p}%`, backgroundColor: color }} />
    </div>
  );
}

const gb = (mb: number) => (mb / 1024).toFixed(1);
const rate = (kbps?: number) => {
  if (!kbps) return "0 KB/s";
  return kbps >= 1024 ? `${(kbps / 1024).toFixed(1)} MB/s` : `${kbps.toFixed(0)} KB/s`;
};
