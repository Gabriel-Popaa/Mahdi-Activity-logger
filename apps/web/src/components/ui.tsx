"use client";

import { useEffect, useId, useRef, useState } from "react";

/* ───────────────────────── icons (24px, stroke) ───────────────────────── */

const PATHS = {
  overview: "M3 13h8V3H3v10Zm0 8h8v-6H3v6Zm10 0h8V11h-8v10Zm0-18v6h8V3h-8Z",
  activity: "M22 12h-4l-3 9L9 3l-3 9H2",
  apps: "M4 4h6v6H4V4Zm10 0h6v6h-6V4ZM4 14h6v6H4v-6Zm10 0h6v6h-6v-6Z",
  system: "M9 3v2m6-2v2M9 19v2m6-2v2M3 9h2m-2 6h2m14-6h2m-2 6h2M7 5h10a2 2 0 0 1 2 2v10a2 2 0 0 1-2 2H7a2 2 0 0 1-2-2V7a2 2 0 0 1 2-2Zm2 4h6v6H9V9Z",
  updates: "M21 12a9 9 0 1 1-2.64-6.36M21 3v6h-6",
  account: "M20 21a8 8 0 0 0-16 0M12 13a5 5 0 1 0 0-10 5 5 0 0 0 0 10Z",
  settings: "M12 15a3 3 0 1 0 0-6 3 3 0 0 0 0 6Zm7.4-3a7.4 7.4 0 0 0-.1-1.2l2-1.6-2-3.4-2.4 1a7.6 7.6 0 0 0-2-1.2L14.5 3h-5l-.4 2.6a7.6 7.6 0 0 0-2 1.2l-2.4-1-2 3.4 2 1.6a7.4 7.4 0 0 0 0 2.4l-2 1.6 2 3.4 2.4-1a7.6 7.6 0 0 0 2 1.2l.4 2.6h5l.4-2.6a7.6 7.6 0 0 0 2-1.2l2.4 1 2-3.4-2-1.6c.1-.4.1-.8.1-1.2Z",
  search: "m21 21-4.3-4.3M11 18a7 7 0 1 0 0-14 7 7 0 0 0 0 14Z",
  pause: "M8 5v14m8-14v14",
  play: "M7 4v16l13-8L7 4Z",
  download: "M12 3v12m0 0-5-5m5 5 5-5M4 21h16",
  external: "M14 4h6v6m0-6L10 14M19 14v5a1 1 0 0 1-1 1H5a1 1 0 0 1-1-1V6a1 1 0 0 1 1-1h5",
  check: "M5 12.5 10 17 19 7",
  alert: "M12 9v4m0 4h.01M10.3 3.9 2.4 18a2 2 0 0 0 1.7 3h15.8a2 2 0 0 0 1.7-3L13.7 3.9a2 2 0 0 0-3.4 0Z",
  folder: "M3 7a2 2 0 0 1 2-2h4l2 2h8a2 2 0 0 1 2 2v8a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V7Z",
  shield: "M12 3 4 6v6c0 5 3.4 8.4 8 9 4.6-.6 8-4 8-9V6l-8-3Z",
  power: "M12 3v9m6.4-5.4a9 9 0 1 1-12.8 0",
  logout: "M15 17l5-5-5-5m5 5H9m3 9H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h7",
  copy: "M9 9h10v12H9V9Zm-4 6H4V3h11v1",
  bolt: "M13.2 2.5 4.6 13.4h6.1l-1.1 8.1 8.8-11.2h-6.2l1-7.8Z",
  clock: "M12 7v5l3 2m6-2a9 9 0 1 1-18 0 9 9 0 0 1 18 0Z",
  terminal: "m5 8 4 4-4 4m6 0h8M3 4h18v16H3V4Z",
  globe: "M12 21a9 9 0 1 0 0-18 9 9 0 0 0 0 18Zm0 0c2.5-2.4 3.8-5.4 3.8-9S14.5 5.4 12 3m0 18c-2.5-2.4-3.8-5.4-3.8-9S9.5 5.4 12 3M3.5 9h17m-17 6h17",
  devices: "M4 5h16v10H4V5Zm-2 14h20M9 15v4m6-4v4",
  sparkles: "M12 3l1.8 4.7L18.5 9.5l-4.7 1.8L12 16l-1.8-4.7L5.5 9.5l4.7-1.8L12 3Zm7 11 .9 2.1L22 17l-2.1.9L19 20l-.9-2.1L16 17l2.1-.9L19 14Z",
} as const;

export type IconName = keyof typeof PATHS;

export function Icon({ name, size = 18, className = "", strokeWidth = 1.8 }: {
  name: IconName; size?: number; className?: string; strokeWidth?: number;
}) {
  return (
    <svg viewBox="0 0 24 24" width={size} height={size} fill="none" stroke="currentColor" strokeWidth={strokeWidth}
      strokeLinecap="round" strokeLinejoin="round" aria-hidden="true" className={`shrink-0 ${className}`}>
      <path d={PATHS[name]} />
    </svg>
  );
}

/** The app mark: an eye keeping watch, with the mahdi-code bolt as its pupil. */
export function Logo({ size = 34 }: { size?: number }) {
  const id = useId();
  return (
    <svg viewBox="0 0 64 64" width={size} height={size} aria-hidden="true">
      <defs>
        <linearGradient id={`${id}bg`} x1="0" y1="0" x2="0" y2="1">
          <stop offset="0" stopColor="#3a302a" /><stop offset="1" stopColor="#1e1916" />
        </linearGradient>
        <radialGradient id={`${id}iris`} cx="0.5" cy="0.4" r="0.6">
          <stop offset="0" stopColor="#ffd77a" /><stop offset="1" stopColor="#e09a00" />
        </radialGradient>
        <clipPath id={`${id}eye`}><path d="M8 32 Q32 9 56 32 Q32 55 8 32Z" /></clipPath>
      </defs>
      <rect x="1" y="1" width="62" height="62" rx="15" fill={`url(#${id}bg)`} stroke="rgba(255,255,255,.1)" />
      <path d="M8 32 Q32 9 56 32 Q32 55 8 32Z" fill="#fffaf2" />
      <g clipPath={`url(#${id}eye)`}>
        <circle cx="32" cy="32" r="10.5" fill={`url(#${id}iris)`} stroke="#1e1916" strokeWidth="1.2" />
        <path d={PATHS.bolt} transform="translate(24.2 23.6) scale(.7)" fill="#1e1916" />
      </g>
      <path d="M8 32 Q32 9 56 32 Q32 55 8 32Z" fill="none" stroke="#1e1916" strokeWidth="1.4" />
    </svg>
  );
}

/* ───────────────────────── surfaces ───────────────────────── */

export function Card({ className = "", children, glow = false }: {
  className?: string; children?: React.ReactNode; glow?: boolean;
}) {
  return <section className={`glass rounded-3xl ${glow ? "glass-glow" : ""} ${className}`}>{children}</section>;
}

export function CardHeader({ title, icon, right, subtitle }: {
  title: string; icon?: IconName; right?: React.ReactNode; subtitle?: string;
}) {
  return (
    <div className="mb-4 flex flex-wrap items-start justify-between gap-3">
      <div className="min-w-0">
        <h2 className="flex items-center gap-2 text-[13px] font-semibold uppercase tracking-[0.12em] text-muted">
          {icon && <Icon name={icon} size={15} className="text-amber" />}
          {title}
        </h2>
        {subtitle && <p className="mt-1 text-sm text-dim">{subtitle}</p>}
      </div>
      {right}
    </div>
  );
}

export function Badge({ children, tone = "neutral", pulse = false }: {
  children: React.ReactNode; tone?: "neutral" | "green" | "amber" | "red" | "sky"; pulse?: boolean;
}) {
  const tones = {
    neutral: "border-line bg-white/[0.04] text-muted",
    green: "border-emerald-400/25 bg-emerald-400/10 text-emerald-300",
    amber: "border-amber/30 bg-amber/10 text-amber",
    red: "border-red-400/30 bg-red-400/10 text-red-300",
    sky: "border-sky-400/25 bg-sky-400/10 text-sky-300",
  };
  const dot = { neutral: "bg-stone-400", green: "bg-emerald-400", amber: "bg-amber", red: "bg-red-400", sky: "bg-sky-400" };
  return (
    <span className={`inline-flex items-center gap-1.5 whitespace-nowrap rounded-full border px-2.5 py-1 text-xs font-medium ${tones[tone]}`}>
      <span className={`h-1.5 w-1.5 rounded-full ${dot[tone]} ${pulse ? "animate-pulse" : ""}`} />
      {children}
    </span>
  );
}

export function Button({ children, onClick, variant = "ghost", icon, disabled, busy, className = "", title }: {
  children?: React.ReactNode; onClick?: () => void; variant?: "primary" | "ghost" | "danger" | "google";
  icon?: IconName; disabled?: boolean; busy?: boolean; className?: string; title?: string;
}) {
  const styles = {
    primary: "bg-gradient-to-b from-[#ffd77a] to-[#e09a00] text-[#1b1410] font-semibold shadow-[0_8px_30px_-8px_rgba(255,180,40,.6)] hover:brightness-105",
    ghost: "border border-line bg-white/[0.04] text-fg hover:bg-white/[0.08]",
    danger: "border border-red-400/25 bg-red-400/10 text-red-200 hover:bg-red-400/15",
    google: "bg-white text-[#1f1f1f] font-medium shadow-[0_8px_30px_-10px_rgba(255,255,255,.35)] hover:bg-[#f3f3f3]",
  };
  return (
    <button type="button" onClick={onClick} disabled={disabled || busy} title={title}
      className={`inline-flex items-center justify-center gap-2 rounded-xl px-3.5 py-2 text-sm transition active:scale-[.98]
        disabled:cursor-not-allowed disabled:opacity-50 ${styles[variant]} ${className}`}>
      {busy ? <span className="spinner" /> : icon ? <Icon name={icon} size={16} /> : null}
      {children}
    </button>
  );
}

export function Toggle({ checked, onChange, disabled, label }: {
  checked: boolean; onChange: (v: boolean) => void; disabled?: boolean; label: string;
}) {
  return (
    <button type="button" role="switch" aria-checked={checked} aria-label={label} disabled={disabled}
      onClick={() => onChange(!checked)}
      className={`relative h-6 w-11 shrink-0 rounded-full border transition disabled:opacity-40 ${
        checked ? "border-amber/50 bg-amber/80" : "border-line bg-white/[0.08]"}`}>
      <span className={`absolute top-0.5 h-[18px] w-[18px] rounded-full bg-white shadow transition-all ${
        checked ? "left-[22px]" : "left-0.5"}`} />
    </button>
  );
}

export function Avatar({ src, name, size = 40 }: { src?: string; name?: string | null; size?: number }) {
  const [broken, setBroken] = useState(false);
  const initials = (name ?? "?").split(/\s+/).map((p) => p[0]).join("").slice(0, 2).toUpperCase();
  if (!name) {
    return (
      <span className="grid shrink-0 place-items-center rounded-full border border-line bg-white/[0.06] text-muted"
        style={{ width: size, height: size }}><Icon name="account" size={size * 0.5} /></span>
    );
  }
  return src && !broken ? (
    // eslint-disable-next-line @next/next/no-img-element -- local API image, static export
    <img src={src} alt="" width={size} height={size} onError={() => setBroken(true)}
      className="shrink-0 rounded-full object-cover ring-2 ring-amber/40" style={{ width: size, height: size }} />
  ) : (
    <span className="grid shrink-0 place-items-center rounded-full bg-gradient-to-br from-[#ffd77a] to-[#c2410c] font-semibold text-[#1b1410] ring-2 ring-amber/30"
      style={{ width: size, height: size, fontSize: size * 0.38 }}>{initials}</span>
  );
}

export function Empty({ icon = "sparkles", title, children }: { icon?: IconName; title: string; children?: React.ReactNode }) {
  return (
    <div className="flex flex-col items-center justify-center gap-2 py-10 text-center">
      <span className="grid h-12 w-12 place-items-center rounded-2xl border border-line bg-white/[0.04] text-amber">
        <Icon name={icon} size={22} />
      </span>
      <p className="mt-1 font-medium">{title}</p>
      {children && <div className="max-w-md text-sm text-muted">{children}</div>}
    </div>
  );
}

/* ───────────────────────── numbers & charts ───────────────────────── */

/** Counts up to `value` smoothly (skipped under reduced motion). */
export function useCountUp(value: number, ms = 700) {
  const [shown, setShown] = useState(value);
  const from = useRef(value);
  useEffect(() => {
    const start = from.current;
    if (start === value || window.matchMedia("(prefers-reduced-motion: reduce)").matches) {
      from.current = value;
      setShown(value);
      return;
    }
    let raf = 0;
    const t0 = performance.now();
    const step = (t: number) => {
      const k = Math.min(1, (t - t0) / ms);
      const eased = 1 - Math.pow(1 - k, 3);
      setShown(Math.round(start + (value - start) * eased));
      if (k < 1) raf = requestAnimationFrame(step);
      else from.current = value;
    };
    raf = requestAnimationFrame(step);
    return () => cancelAnimationFrame(raf);
  }, [value, ms]);
  return shown;
}

export function CountUp({ value, format = (n) => n.toLocaleString() }: { value: number; format?: (n: number) => string }) {
  return <>{format(useCountUp(value))}</>;
}

/** A progress ring, 0–1. */
export function Ring({ value, size = 120, stroke = 10, color = "url(#ring-amber)", children, track = "rgba(255,255,255,.07)" }: {
  value: number; size?: number; stroke?: number; color?: string; children?: React.ReactNode; track?: string;
}) {
  const r = (size - stroke) / 2;
  const c = 2 * Math.PI * r;
  const v = Math.max(0, Math.min(1, Number.isFinite(value) ? value : 0));
  return (
    <div className="relative shrink-0" style={{ width: size, height: size }}>
      <svg width={size} height={size} className="-rotate-90">
        <defs>
          <linearGradient id="ring-amber" x1="0" y1="0" x2="1" y2="1">
            <stop offset="0" stopColor="#ffe08a" /><stop offset="1" stopColor="#e07a00" />
          </linearGradient>
        </defs>
        <circle cx={size / 2} cy={size / 2} r={r} fill="none" stroke={track} strokeWidth={stroke} />
        <circle cx={size / 2} cy={size / 2} r={r} fill="none" stroke={color} strokeWidth={stroke} strokeLinecap="round"
          strokeDasharray={c} strokeDashoffset={c * (1 - v)} className="ring-anim" />
      </svg>
      <div className="absolute inset-0 grid place-items-center text-center">{children}</div>
    </div>
  );
}

/** Donut of shares; hovering a slice reports it. */
export function Donut({ parts, size = 180, stroke = 22, active, onHover, children }: {
  parts: { key: string; value: number; color: string }[]; size?: number; stroke?: number;
  active?: string | null; onHover?: (key: string | null) => void; children?: React.ReactNode;
}) {
  const r = (size - stroke) / 2;
  const c = 2 * Math.PI * r;
  const total = parts.reduce((s, p) => s + p.value, 0) || 1;
  const lens = parts.map((p) => (p.value / total) * c);
  const starts = lens.map((_, i) => lens.slice(0, i).reduce((s, l) => s + l, 0));
  return (
    <div className="relative shrink-0" style={{ width: size, height: size }}>
      <svg width={size} height={size} className="-rotate-90" onMouseLeave={() => onHover?.(null)}>
        <circle cx={size / 2} cy={size / 2} r={r} fill="none" stroke="rgba(255,255,255,.06)" strokeWidth={stroke} />
        {parts.map((p, i) => {
          const len = lens[i];
          const gap = parts.length > 1 ? Math.min(3, len / 3) : 0;
          return (
            <circle key={p.key} cx={size / 2} cy={size / 2} r={r} fill="none" stroke={p.color}
              strokeWidth={active === p.key ? stroke + 6 : stroke}
              strokeDasharray={`${Math.max(0, len - gap)} ${c}`} strokeDashoffset={-starts[i]}
              opacity={active && active !== p.key ? 0.35 : 1}
              className="cursor-pointer transition-all duration-200" onMouseEnter={() => onHover?.(p.key)} />
          );
        })}
      </svg>
      <div className="pointer-events-none absolute inset-0 grid place-items-center text-center">{children}</div>
    </div>
  );
}

/** Smooth area chart for a time series. Values are clamped to [0, max]. */
export function AreaChart({ values, max, color = "#ffc94d", height = 120, label }: {
  values: number[]; max?: number; color?: string; height?: number; label?: (v: number) => string;
}) {
  const id = useId();
  const [hover, setHover] = useState<number | null>(null);
  const w = 600;
  const top = max ?? Math.max(1, ...values) * 1.15;
  if (values.length < 2) return <div style={{ height }} className="grid place-items-center text-sm text-dim">Collecting samples…</div>;
  const pts = values.map((v, i) => [(i / (values.length - 1)) * w, height - (Math.max(0, Math.min(top, v)) / top) * (height - 8) - 4]);
  const line = pts.map((p, i) => {
    if (i === 0) return `M${p[0]},${p[1]}`;
    const [x0, y0] = pts[i - 1];
    const cx = (x0 + p[0]) / 2;
    return `C${cx},${y0} ${cx},${p[1]} ${p[0]},${p[1]}`;
  }).join(" ");
  const area = `${line} L${w},${height} L0,${height} Z`;
  const hi = Math.max(0, Math.min(values.length - 1, hover ?? values.length - 1));
  return (
    <div className="relative">
      <svg viewBox={`0 0 ${w} ${height}`} preserveAspectRatio="none" className="block w-full" style={{ height }}
        onMouseMove={(e) => {
          const r = e.currentTarget.getBoundingClientRect();
          setHover(Math.round(((e.clientX - r.left) / r.width) * (values.length - 1)));
        }}
        onMouseLeave={() => setHover(null)}>
        <defs>
          <linearGradient id={`${id}fill`} x1="0" y1="0" x2="0" y2="1">
            <stop offset="0" stopColor={color} stopOpacity=".35" /><stop offset="1" stopColor={color} stopOpacity="0" />
          </linearGradient>
        </defs>
        {[0.25, 0.5, 0.75].map((g) => (
          <line key={g} x1="0" x2={w} y1={height * g} y2={height * g} stroke="rgba(255,255,255,.05)" vectorEffect="non-scaling-stroke" />
        ))}
        <path d={area} fill={`url(#${id}fill)`} />
        <path d={line} fill="none" stroke={color} strokeWidth="2" vectorEffect="non-scaling-stroke" />
        <line x1={pts[hi][0]} x2={pts[hi][0]} y1="0" y2={height} stroke="rgba(255,255,255,.15)" vectorEffect="non-scaling-stroke" />
      </svg>
      <span className="pointer-events-none absolute top-1 whitespace-nowrap rounded-md bg-black/70 px-1.5 py-0.5 font-mono text-[11px]"
        style={{ left: `clamp(0px, calc(${(hi / (values.length - 1)) * 100}% - 24px), calc(100% - 64px))` }}>
        {label ? label(values[hi]) : values[hi].toFixed(1)}
      </span>
    </div>
  );
}

/** Thin bar meter, 0–100. */
export function Meter({ pct, color = "bg-amber" }: { pct: number; color?: string }) {
  return (
    <span className="block h-1.5 w-full overflow-hidden rounded-full bg-white/[0.06]">
      <span className={`block h-full rounded-full ${color} transition-[width] duration-700`}
        style={{ width: `${Math.max(0, Math.min(100, pct))}%` }} />
    </span>
  );
}
