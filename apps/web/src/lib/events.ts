import type { ActivityEvent } from "./api";

export type Category =
  | "apps" | "windows" | "files" | "terminal" | "browser" | "editor" | "network" | "input" | "clipboard" | "system";

export const CATEGORIES: { id: Category; label: string; color: string }[] = [
  { id: "apps", label: "Apps", color: "#ffc94d" },
  { id: "windows", label: "Windows", color: "#c4a7ff" },
  { id: "files", label: "Files", color: "#5eead4" },
  { id: "terminal", label: "Terminal", color: "#a3e635" },
  { id: "browser", label: "Browser", color: "#7dd3fc" },
  { id: "editor", label: "Editor", color: "#818cf8" },
  { id: "network", label: "Network", color: "#fb923c" },
  { id: "input", label: "Input", color: "#fde68a" },
  { id: "clipboard", label: "Clipboard", color: "#f9a8d4" },
  { id: "system", label: "System", color: "#a8a29e" },
];

/** Sampled every few seconds: charted on the System page, kept out of the live feed. */
export const HIGH_FREQUENCY = new Set(["system_metrics"]);

export function categoryOf(type: string): Category {
  if (type.startsWith("app_")) return "apps";
  if (type === "window_changed") return "windows";
  if (type.startsWith("file_")) return "files";
  if (type === "terminal_command") return "terminal";
  if (type === "browser_navigation") return "browser";
  if (type === "editor_activity") return "editor";
  if (type === "network_connection") return "network";
  if (type === "input_activity") return "input";
  if (type === "clipboard_copy") return "clipboard";
  return "system";
}

export const colorOf = (type: string) => CATEGORIES.find((c) => c.id === categoryOf(type))!.color;

const LABELS: Record<string, string> = {
  app_activated: "Switched to",
  app_launched: "Opened",
  app_terminated: "Quit",
  app_session: "Used",
  window_changed: "Window",
  file_created: "Created",
  file_modified: "Modified",
  file_deleted: "Deleted",
  file_renamed: "Renamed / moved",
  input_activity: "Input",
  clipboard_copy: "Copied",
  terminal_command: "Ran command",
  browser_navigation: "Visited",
  editor_activity: "Edited",
  network_connection: "Connected to",
  system_metrics: "System sample",
  idle_start: "Went idle",
  idle_end: "Back from idle",
  screen_locked: "Screen locked",
  screen_unlocked: "Screen unlocked",
  system_sleep: "Went to sleep",
  system_wake: "Woke up",
  display_sleep: "Display off",
  display_wake: "Display on",
  session_inactive: "Switched user away",
  session_active: "User session active",
  agent_started: "Agent started",
  agent_stopped: "Agent stopped",
  recording_paused: "Recording paused",
  recording_resumed: "Recording resumed",
};

export const labelOf = (type: string) => LABELS[type] ?? type.replaceAll("_", " ");

/** Main line of text shown for an event. */
export function describe(e: ActivityEvent): string {
  const d = e.detail ?? {};
  switch (e.type) {
    case "window_changed":
      return e.title ?? "";
    case "file_created":
    case "file_modified":
    case "file_deleted":
    case "file_renamed":
      return shortPath(e.path ?? e.title ?? "");
    case "input_activity":
      return `${d.keys ?? 0} keys · ${d.clicks ?? 0} clicks · ${d.scrolls ?? 0} scrolls`;
    case "clipboard_copy":
      return `${d.kind ?? "something"}${e.app ? ` in ${e.app}` : ""}`;
    case "terminal_command":
      return e.title ?? "";
    case "browser_navigation":
      return e.title || String(d.domain ?? d.url ?? e.path ?? "");
    case "editor_activity":
      return shortPath(e.title ?? e.path ?? "");
    case "network_connection":
      return e.title ?? `${d.host ?? ""}${d.port ? `:${d.port}` : ""}`;
    default:
      return e.app ?? "";
  }
}

export function shortPath(p: string) {
  return p.replace(/^\/Users\/[^/]+/, "~").replace(/^[A-Za-z]:\\Users\\[^\\]+/, "~");
}

export function formatDuration(ms?: number | null) {
  if (!ms || ms < 1000) return "";
  const s = Math.round(ms / 1000);
  const h = Math.floor(s / 3600);
  const m = Math.floor((s % 3600) / 60);
  if (h) return `${h}h ${m}m`;
  if (m) return `${m}m ${s % 60}s`;
  return `${s}s`;
}

export function formatTime(iso: string) {
  return new Date(iso).toLocaleTimeString([], { hour: "2-digit", minute: "2-digit", second: "2-digit" });
}

export type Presence = { label: string; tone: "green" | "amber" | "slate" | "red" };

/** Works out what the user is doing right now from the newest state-changing event. */
export function presenceFrom(events: ActivityEvent[]): Presence {
  for (const e of events) {
    switch (e.type) {
      case "idle_start": return { label: "Idle", tone: "amber" };
      case "screen_locked": return { label: "Locked", tone: "slate" };
      case "system_sleep": return { label: "Asleep", tone: "slate" };
      case "recording_paused": return { label: "Paused", tone: "amber" };
      case "agent_stopped": return { label: "Agent stopped", tone: "red" };
      case "idle_end": case "screen_unlocked": case "system_wake": case "recording_resumed":
      case "agent_started": case "app_activated": case "window_changed": case "input_activity":
        return { label: "Active", tone: "green" };
    }
  }
  return { label: "No data yet", tone: "slate" };
}
