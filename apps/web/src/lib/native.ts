/**
 * Bridge to the native window that hosts this UI (WKWebView on macOS, WebView2 on Windows).
 * In a normal browser there is no bridge: `isShell()` is false and actions fall back to the web.
 *
 *   web → native:  { action: "getState" | "togglePause" | "toggleLaunchAtLogin" | "grantAccessibility"
 *                    | "showDataFolder" | "openExternal" | "setSetting", key?, value?, url? }
 *   native → web:  window.dispatchEvent(new CustomEvent("native-state", { detail: NativeState }))
 */

export type DataSourceSettings = {
  collectSystemMetrics?: boolean;
  collectTerminal?: boolean;
  collectNetwork?: boolean;
  collectExtensions?: boolean;
  redactTerminal?: boolean;
  metricsIntervalSeconds?: number;
  networkIntervalSeconds?: number;
};

export type NativeState = {
  platform: "macos" | "windows";
  agentVersion: string;
  recording: boolean;
  currentApp?: string | null;
  eventsToday: number;
  pending: number;
  syncError?: string | null;
  accessibility?: boolean;
  launchAtLogin: boolean;
  settings?: DataSourceSettings;
};

type Message = { action: string; key?: string; value?: unknown; url?: string };

type Bridges = {
  webkit?: { messageHandlers?: { native?: { postMessage(m: Message): void } } };
  chrome?: { webview?: { postMessage(m: Message): void } };
};

function bridge(): ((m: Message) => void) | null {
  if (typeof window === "undefined") return null;
  const w = window as unknown as Bridges;
  const mac = w.webkit?.messageHandlers?.native;
  if (mac) return (m) => mac.postMessage(m);
  const win = w.chrome?.webview;
  if (win) return (m) => win.postMessage(m);
  return null;
}

export const isShell = () => bridge() !== null;

export function sendNative(action: string, extra: Omit<Message, "action"> = {}) {
  bridge()?.({ action, ...extra });
}

/** Opens a link in the default browser (the native window would otherwise swallow it). */
export function openExternal(url: string) {
  const b = bridge();
  if (b) b({ action: "openExternal", url });
  else window.open(url, "_blank", "noopener,noreferrer");
}

export function onNativeState(fn: (s: NativeState) => void) {
  const handler = (e: Event) => fn((e as CustomEvent<NativeState>).detail);
  window.addEventListener("native-state", handler);
  sendNative("getState");
  return () => window.removeEventListener("native-state", handler);
}
