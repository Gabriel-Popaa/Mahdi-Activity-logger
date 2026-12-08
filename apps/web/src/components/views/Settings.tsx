"use client";

import { platformLabel } from "@/lib/api";
import { sendNative, type DataSourceSettings } from "@/lib/native";
import { useStore } from "@/lib/store";
import { Badge, Button, Card, CardHeader, Icon, Toggle, type IconName } from "../ui";

/** Defaults the agents use when a key was never set. Keep in sync with the agents' Config. */
const DEFAULTS: Required<DataSourceSettings> = {
  collectSystemMetrics: true,
  collectTerminal: false,
  collectNetwork: false,
  collectExtensions: true,
  redactTerminal: true,
  metricsIntervalSeconds: 10,
  networkIntervalSeconds: 30,
};

const SOURCES: { key: keyof DataSourceSettings; icon: IconName; title: string; text: string; child?: boolean }[] = [
  { key: "collectSystemMetrics", icon: "system", title: "System metrics", text: "CPU, memory, disk, network speed, battery and temperatures, for the System page." },
  { key: "collectTerminal", icon: "terminal", title: "Terminal commands", text: "Commands you run in your shell, with their folder, exit code and duration. Needs the shell integration." },
  { key: "redactTerminal", icon: "shield", title: "Hide secrets in commands", text: "Masks passwords, tokens and keys before a command is saved.", child: true },
  { key: "collectNetwork", icon: "globe", title: "Network connections", text: "Which apps connect to which servers (host and port only, never the content)." },
  { key: "collectExtensions", icon: "sparkles", title: "Browser & VS Code extensions", text: "Accept pages visited and files edited from the Activity Logger browser and VS Code extensions." },
];

export default function SettingsView() {
  const { native, app } = useStore();
  const s = { ...DEFAULTS, ...native?.settings };
  const set = (key: string, value: boolean | number) => sendNative("setSetting", { key, value });
  const disabled = !native;

  return (
    <div className="grid gap-5">
      {!native && (
        <div className="flex items-center gap-3 rounded-2xl border border-line bg-white/[0.03] px-4 py-3 text-sm text-muted">
          <Icon name="alert" size={18} className="text-amber" />
          These settings change the app on this computer, so they work inside the Activity Logger window. Open it from the
          {app?.os === "windows" ? " system tray icon" : " menu bar icon, Finder or Spotlight"}.
        </div>
      )}

      <div className="grid gap-5 xl:grid-cols-2">
        <Card className="p-6">
          <CardHeader title="This device" icon="devices"
            right={native && <Badge tone={native.recording ? "red" : "neutral"} pulse={native.recording}>{native.recording ? "Recording" : "Paused"}</Badge>} />
          <div className="divide-y divide-line">
            <Row icon="activity" title="Record activity" text="Pause any time. Nothing is recorded while paused.">
              <Toggle label="Record activity" checked={native?.recording ?? true} disabled={disabled} onChange={() => sendNative("togglePause")} />
            </Row>
            <Row icon="power" title={native?.platform === "windows" ? "Start with Windows" : "Launch at login"}
              text="Start quietly in the background when you sign in to your computer.">
              <Toggle label="Launch at login" checked={native?.launchAtLogin ?? false} disabled={disabled} onChange={() => sendNative("toggleLaunchAtLogin")} />
            </Row>
            {native?.platform === "macos" && (
              <Row icon="shield" title="Accessibility access"
                text={native.accessibility ? "Granted: window titles and keystroke counts are recorded." : "Needed for window titles and keystroke counts."}>
                {native.accessibility
                  ? <Badge tone="green">Granted</Badge>
                  : <Button variant="primary" onClick={() => sendNative("grantAccessibility")}>Grant…</Button>}
              </Row>
            )}
            <Row icon="folder" title="Data folder" text={app?.dataDirectory ?? "Where your activity database lives."}>
              <Button icon="folder" disabled={disabled} onClick={() => sendNative("showDataFolder")}>Show</Button>
            </Row>
          </div>
          {native && (
            <div className="mt-4 grid grid-cols-3 gap-3 text-center text-xs">
              <Mini label="Events today" value={native.eventsToday.toLocaleString()} />
              <Mini label="Waiting to sync" value={native.pending.toLocaleString()} />
              <Mini label="Agent" value={`${platformLabel(native.platform)} ${native.agentVersion}`} />
            </div>
          )}
          {native?.syncError && <p className="mt-3 text-xs text-red-300">Sync problem: {native.syncError}</p>}
        </Card>

        <Card className="p-6">
          <CardHeader title="Data sources" icon="sparkles" subtitle="Choose what Activity Logger records. Changes apply right away." />
          <div className="divide-y divide-line">
            {SOURCES.map((src) => (
              <Row key={src.key} icon={src.icon} title={src.title} text={src.text} indent={src.child}>
                <Toggle label={src.title} checked={Boolean(s[src.key])}
                  disabled={disabled || (src.key === "redactTerminal" && !s.collectTerminal)}
                  onChange={(v) => set(src.key, v)} />
              </Row>
            ))}
            <Row icon="clock" title="Sampling" text="How often system metrics and network connections are recorded.">
              <div className="flex items-center gap-2">
                <Interval label="Metrics" value={s.metricsIntervalSeconds} options={[5, 10, 15, 30, 60]} disabled={disabled || !s.collectSystemMetrics}
                  onChange={(v) => set("metricsIntervalSeconds", v)} />
                <Interval label="Network" value={s.networkIntervalSeconds} options={[15, 30, 60, 300]} disabled={disabled || !s.collectNetwork}
                  onChange={(v) => set("networkIntervalSeconds", v)} />
              </div>
            </Row>
          </div>
        </Card>
      </div>

      <Card className="p-6">
        <CardHeader title="Never recorded" icon="shield" />
        <div className="grid gap-3 text-sm text-muted md:grid-cols-3">
          {["Which keys you type: only how many", "What you copy: only whether it was text, an image, a file or a link",
            "Screenshots, page contents or file contents"].map((t) => (
            <div key={t} className="flex gap-2 rounded-2xl border border-line bg-black/20 p-4">
              <Icon name="check" size={16} className="mt-0.5 text-emerald-300" />{t}
            </div>
          ))}
        </div>
      </Card>
    </div>
  );
}

function Row({ icon, title, text, children, indent }: {
  icon: IconName; title: string; text: string; children: React.ReactNode; indent?: boolean;
}) {
  return (
    <div className={`flex items-center gap-4 py-3.5 ${indent ? "pl-8" : ""}`}>
      <span className="grid h-9 w-9 shrink-0 place-items-center rounded-xl bg-white/[0.05] text-amber"><Icon name={icon} size={17} /></span>
      <div className="min-w-0 flex-1">
        <div className="font-medium">{title}</div>
        <div className="text-sm text-dim">{text}</div>
      </div>
      {children}
    </div>
  );
}

function Interval({ label, value, options, onChange, disabled }: {
  label: string; value: number; options: number[]; onChange: (v: number) => void; disabled?: boolean;
}) {
  return (
    <label className="flex flex-col text-[11px] text-dim">
      {label}
      <select value={value} disabled={disabled} onChange={(e) => onChange(Number(e.target.value))}
        className="mt-0.5 rounded-lg border border-line bg-black/30 px-2 py-1 text-sm text-fg outline-none disabled:opacity-40">
        {options.map((o) => <option key={o} value={o}>{o < 60 ? `${o}s` : `${o / 60} min`}</option>)}
      </select>
    </label>
  );
}

function Mini({ label, value }: { label: string; value: string }) {
  return (
    <div className="rounded-xl border border-line bg-black/20 px-2 py-2.5">
      <div className="truncate font-medium text-fg">{value}</div>
      <div className="mt-0.5 text-dim">{label}</div>
    </div>
  );
}
