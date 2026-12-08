"use client";

import { useSyncExternalStore } from "react";
import { assetUrl, platformLabel } from "@/lib/api";
import { sendNative } from "@/lib/native";
import { StoreProvider, useStore, type Conn } from "@/lib/store";
import { Avatar, Badge, Icon, Logo, type IconName } from "./ui";
import Overview from "./views/Overview";
import ActivityView from "./views/Activity";
import AppsView from "./views/Apps";
import SystemView from "./views/System";
import UpdatesView from "./views/Updates";
import AccountView from "./views/Account";
import SettingsView from "./views/Settings";

export type View = "overview" | "activity" | "apps" | "system" | "updates" | "account" | "settings";

const NAV: { id: View; label: string; icon: IconName; blurb: string }[] = [
  { id: "overview", label: "Overview", icon: "overview", blurb: "Your day at a glance" },
  { id: "activity", label: "Activity", icon: "activity", blurb: "Everything as it happens" },
  { id: "apps", label: "Apps", icon: "apps", blurb: "Where your time went today" },
  { id: "system", label: "System", icon: "system", blurb: "How this computer is doing" },
  { id: "updates", label: "Updates", icon: "updates", blurb: "Keep Activity Logger current" },
  { id: "account", label: "Account", icon: "account", blurb: "Your Google profile on this device" },
  { id: "settings", label: "Settings", icon: "settings", blurb: "Recording, startup and data sources" },
];

const isView = (v: string): v is View => NAV.some((n) => n.id === v);

/** Hash routing (#updates, #account…): works in the static export and in the native windows. */
function subscribeHash(cb: () => void) {
  window.addEventListener("hashchange", cb);
  return () => window.removeEventListener("hashchange", cb);
}
function useView(): [View, (v: View) => void] {
  const hash = useSyncExternalStore(subscribeHash, () => window.location.hash.slice(1), () => "overview");
  return [isView(hash) ? hash : "overview", (v) => { window.location.hash = v; }];
}

export default function AppShell() {
  return (
    <StoreProvider>
      <Shell />
    </StoreProvider>
  );
}

function Shell() {
  const [view, go] = useView();
  const nav = NAV.find((n) => n.id === view)!;
  const { error } = useStore();

  return (
    <div className="flex min-h-screen">
      <Sidebar view={view} go={go} />
      <main className="min-w-0 flex-1">
        <TopBar title={nav.label} blurb={nav.blurb} />
        <div className="mx-auto w-full max-w-[1320px] px-5 pb-12 md:px-8">
          {error && (
            <div className="mb-5 flex items-center gap-3 rounded-2xl border border-red-400/25 bg-red-400/10 px-4 py-3 text-sm text-red-200">
              <Icon name="alert" size={18} />
              <span>{error}. Make sure the Activity Logger app is running.</span>
            </div>
          )}
          <div key={view} className="view-enter">
            {view === "overview" && <Overview go={go} />}
            {view === "activity" && <ActivityView />}
            {view === "apps" && <AppsView />}
            {view === "system" && <SystemView />}
            {view === "updates" && <UpdatesView />}
            {view === "account" && <AccountView />}
            {view === "settings" && <SettingsView />}
          </div>
        </div>
      </main>
    </div>
  );
}

function Sidebar({ view, go }: { view: View; go: (v: View) => void }) {
  const { account, updates, app } = useStore();
  return (
    <aside className="sticky top-0 flex h-screen w-[72px] shrink-0 flex-col border-r border-line bg-black/20 px-3 py-5 backdrop-blur-xl lg:w-[248px] lg:px-4">
      <div className="mb-8 flex items-center gap-3 px-1">
        <Logo size={38} />
        <div className="hidden leading-tight lg:block">
          <div className="font-semibold tracking-tight">Activity Logger</div>
          <div className="text-[11px] uppercase tracking-[0.16em] text-dim">mahdi-code supervisor</div>
        </div>
      </div>

      <nav className="flex flex-1 flex-col gap-1">
        {NAV.map((n) => {
          const active = n.id === view;
          const dot = n.id === "updates" && updates?.updateAvailable;
          return (
            <button key={n.id} type="button" onClick={() => go(n.id)} title={n.label}
              className={`group relative flex items-center gap-3 rounded-xl px-3 py-2.5 text-sm transition ${
                active ? "bg-amber/[0.12] text-fg" : "text-muted hover:bg-white/[0.05] hover:text-fg"}`}>
              {active && <span className="absolute inset-y-2 left-0 w-[3px] rounded-full bg-amber shadow-[0_0_12px_#ffc94d]" />}
              <Icon name={n.icon} size={19} className={active ? "text-amber" : ""} />
              <span className="hidden lg:inline">{n.label}</span>
              {dot && <span className="absolute right-2 top-2 h-2 w-2 rounded-full bg-amber shadow-[0_0_10px_#ffc94d] lg:static lg:ml-auto" />}
            </button>
          );
        })}
      </nav>

      <button type="button" onClick={() => go("account")}
        className="mt-4 flex items-center gap-3 rounded-2xl border border-line bg-white/[0.03] p-2 text-left transition hover:bg-white/[0.06]">
        <Avatar src={account?.signedIn ? assetUrl(account.avatarUrl) : undefined} name={account?.signedIn ? account.name : null} size={34} />
        <span className="hidden min-w-0 lg:block">
          <span className="block truncate text-sm font-medium">{account?.signedIn ? account.name : "Sign in"}</span>
          <span className="block truncate text-xs text-dim">{account?.signedIn ? account.email : "with your Google account"}</span>
        </span>
      </button>
      <div className="mt-3 hidden px-1 text-[11px] text-dim lg:block">
        v{app?.version ?? "…"} {app && `· ${platformLabel(app.os)}`}
      </div>
    </aside>
  );
}

function TopBar({ title, blurb }: { title: string; blurb: string }) {
  const { devices, deviceId, setDeviceId, conn, native, now } = useStore();
  return (
    <header className="sticky top-0 z-20 mb-6 border-b border-line bg-[#0d0a08]/70 backdrop-blur-xl">
      <div className="mx-auto flex w-full max-w-[1320px] flex-wrap items-center justify-between gap-4 px-5 py-4 md:px-8">
        <div>
          <h1 className="text-xl font-semibold tracking-tight">{title}</h1>
          <p className="text-sm text-dim">{blurb}</p>
        </div>
        <div className="flex flex-wrap items-center gap-2.5">
          {now > 0 && (
            <span className="hidden font-mono text-xs text-dim md:inline">
              {new Date(now).toLocaleString([], { weekday: "short", hour: "2-digit", minute: "2-digit" })}
            </span>
          )}
          {devices.length > 1 && (
            <select value={deviceId} onChange={(e) => setDeviceId(e.target.value)}
              className="rounded-xl border border-line bg-white/[0.04] px-3 py-1.5 text-sm outline-none focus:border-amber/50">
              <option value="">All devices</option>
              {devices.map((d) => <option key={d.id} value={d.id}>{d.name} · {platformLabel(d.platform)}</option>)}
            </select>
          )}
          {native && (
            <button type="button" onClick={() => sendNative("togglePause")}
              className={`flex items-center gap-2 rounded-full border px-3 py-1 text-xs font-medium transition ${
                native.recording ? "border-red-400/30 bg-red-400/10 text-red-200 hover:bg-red-400/15"
                  : "border-line bg-white/[0.05] text-muted hover:text-fg"}`}>
              <Icon name={native.recording ? "pause" : "play"} size={13} />
              {native.recording ? "Recording · Pause" : "Paused · Resume"}
            </button>
          )}
          <ConnBadge conn={conn} />
        </div>
      </div>
    </header>
  );
}

function ConnBadge({ conn }: { conn: Conn }) {
  const map: Record<Conn, [string, "green" | "neutral" | "amber" | "red"]> = {
    live: ["Live", "green"],
    connecting: ["Connecting…", "neutral"],
    reconnecting: ["Reconnecting…", "amber"],
    offline: ["Offline", "red"],
  };
  const [text, tone] = map[conn];
  return <Badge tone={tone} pulse={conn === "live"}>{text}</Badge>;
}
