"use client";

import { useEffect, useState } from "react";
import { api, assetUrl, googleSignInUrl, platformLabel } from "@/lib/api";
import { formatDuration } from "@/lib/events";
import { openExternal } from "@/lib/native";
import { useStore } from "@/lib/store";
import { Avatar, Badge, Button, Card, CardHeader, Icon } from "../ui";
import { useToday } from "./Overview";

export default function AccountView() {
  const { account, setAccount } = useStore();
  const [waiting, setWaiting] = useState(false);

  // While the browser tab is open, poll too (SignalR also pushes the change).
  useEffect(() => {
    if (!waiting) return;
    const started = Date.now();
    const t = setInterval(async () => {
      try {
        const a = await api.account();
        if (a.signedIn) { setAccount(a); setWaiting(false); }
      } catch { /* keep waiting */ }
      if (Date.now() - started > 5 * 60_000) setWaiting(false);
    }, 2000);
    return () => clearInterval(t);
  }, [waiting, setAccount]);

  useEffect(() => {
    // eslint-disable-next-line react-hooks/set-state-in-effect -- stop the spinner once SignalR reports the sign-in
    if (account?.signedIn) setWaiting(false);
  }, [account?.signedIn]);

  if (!account) return <Card className="shimmer h-64" />;
  if (account.signedIn) return <SignedIn />;

  const signIn = () => { setWaiting(true); openExternal(googleSignInUrl()); };

  return (
    <div className="grid gap-5 xl:grid-cols-5">
      <Card glow className="relative overflow-hidden p-8 xl:col-span-3">
        <div className="pointer-events-none absolute -right-16 -top-20 h-64 w-64 rounded-full bg-amber/10 blur-3xl" />
        <div className="relative max-w-lg">
          <span className="grid h-14 w-14 place-items-center rounded-2xl border border-line bg-white/[0.05] text-amber">
            <Icon name="account" size={26} />
          </span>
          <h2 className="mt-5 text-3xl font-semibold tracking-tight">Make it <span className="text-gradient">yours</span></h2>
          <p className="mt-2 text-muted">
            Sign in with your Google account to see your name and photo across Activity Logger, on this Mac or PC.
          </p>
          {account.configured ? (
            <div className="mt-6 flex flex-wrap items-center gap-3">
              <Button variant="google" onClick={signIn} busy={waiting} className="px-5 py-2.5">
                {!waiting && <GoogleG />} {waiting ? "Waiting for Google…" : "Sign in with Google"}
              </Button>
              {waiting && (
                <button type="button" onClick={() => setWaiting(false)} className="text-sm text-dim hover:text-fg">Cancel</button>
              )}
            </div>
          ) : (
            <div className="mt-6 rounded-2xl border border-amber/25 bg-amber/10 p-4 text-sm text-amber">
              Google sign-in needs a one-time setup on this device. See the steps on the right.
            </div>
          )}
          {waiting && (
            <p className="mt-4 text-sm text-muted">
              Your browser opened Google. Choose your account there, then come back: this page updates by itself.
            </p>
          )}
        </div>
      </Card>

      <div className="grid gap-5 xl:col-span-2">
        <Card className="p-6">
          <CardHeader title="Your privacy" icon="shield" />
          <ul className="space-y-3 text-sm text-muted">
            <li className="flex gap-3"><Icon name="check" size={16} className="mt-0.5 text-emerald-300" />Only your name, email and photo are read from Google.</li>
            <li className="flex gap-3"><Icon name="check" size={16} className="mt-0.5 text-emerald-300" />They&apos;re stored on this computer only. Your activity never leaves it.</li>
            <li className="flex gap-3"><Icon name="check" size={16} className="mt-0.5 text-emerald-300" />No Google passwords or tokens are kept. Sign out any time.</li>
          </ul>
        </Card>
        {!account.configured && <SetupSteps />}
      </div>
    </div>
  );
}

function SignedIn() {
  const { account, setAccount, devices, stats, now } = useStore();
  const t = useToday();
  const [busy, setBusy] = useState(false);
  const a = account!;
  const since = a.signedInAt ? new Date(a.signedInAt).toLocaleDateString([], { dateStyle: "medium" }) : null;

  const signOut = async () => {
    setBusy(true);
    try { setAccount(await api.signOut()); } finally { setBusy(false); }
  };

  return (
    <div className="grid gap-5">
      <Card glow className="relative overflow-hidden p-7">
        <div className="pointer-events-none absolute -left-10 -top-24 h-72 w-72 rounded-full bg-amber/10 blur-3xl" />
        <div className="relative flex flex-wrap items-center gap-6">
          <Avatar src={assetUrl(a.avatarUrl)} name={a.name} size={96} />
          <div className="min-w-0 flex-1">
            <h2 className="truncate text-3xl font-semibold tracking-tight">{a.name}</h2>
            <p className="mt-1 flex flex-wrap items-center gap-2 text-muted">
              {a.email}
              {a.emailVerified && <Badge tone="green">Verified</Badge>}
            </p>
            <p className="mt-2 flex items-center gap-2 text-sm text-dim"><GoogleG size={14} /> Signed in with Google{since ? ` since ${since}` : ""}</p>
          </div>
          <Button variant="danger" icon="logout" busy={busy} onClick={() => void signOut()}>Sign out</Button>
        </div>
      </Card>

      <div className="grid gap-5 xl:grid-cols-3">
        <Card className="p-6">
          <CardHeader title="Your day" icon="sparkles" />
          <dl className="space-y-3 text-sm">
            {[
              ["Tracked", formatDuration(t.trackedMs) || "0s"],
              ["Apps used", String(stats?.topApps.length ?? 0)],
              ["Favourite app", stats?.topApps[0]?.app ?? "—"],
              ["Events", (stats?.totalEvents ?? 0).toLocaleString()],
            ].map(([k, v]) => (
              <div key={k} className="flex items-center justify-between gap-4">
                <dt className="text-dim">{k}</dt><dd className="truncate font-medium">{v}</dd>
              </div>
            ))}
          </dl>
        </Card>
        <Card className="p-6 xl:col-span-2">
          <CardHeader title="Your devices" icon="devices" subtitle="Computers that send activity to this Activity Logger" />
          <ul className="grid gap-3 md:grid-cols-2">
            {devices.map((d) => {
              const recent = now - new Date(d.lastSeen).getTime() < 5 * 60_000;
              return (
                <li key={d.id} className="flex items-center gap-3 rounded-2xl border border-line bg-black/20 p-4">
                  <span className="grid h-10 w-10 place-items-center rounded-xl bg-white/[0.05] text-amber"><Icon name="devices" size={20} /></span>
                  <span className="min-w-0 flex-1">
                    <span className="block truncate font-medium">{d.name}</span>
                    <span className="block truncate text-xs text-dim">{d.osVersion ?? platformLabel(d.platform)} · {d.userName}</span>
                  </span>
                  <Badge tone={recent ? "green" : "neutral"} pulse={recent}>{recent ? "Online" : "Idle"}</Badge>
                </li>
              );
            })}
            {devices.length === 0 && <li className="text-sm text-dim">No devices have reported yet.</li>}
          </ul>
        </Card>
      </div>
    </div>
  );
}

function SetupSteps() {
  const { app } = useStore();
  const [copied, setCopied] = useState(false);
  const file = app ? `${app.dataDirectory}${app.os === "windows" ? "\\" : "/"}google-oauth.json` : "google-oauth.json";
  const copy = async () => {
    try { await navigator.clipboard.writeText(file); setCopied(true); setTimeout(() => setCopied(false), 1500); } catch { /* ignore */ }
  };
  return (
    <Card className="p-6">
      <CardHeader title="Set up Google sign-in" icon="settings" subtitle="Once per device, about 3 minutes" />
      <ol className="space-y-3 text-sm text-muted">
        <li className="flex gap-3"><Step n={1} /><span>Open <button type="button" className="text-amber hover:underline"
          onClick={() => openExternal("https://console.cloud.google.com/apis/credentials")}>Google Cloud → Credentials</button> and create an <b className="text-fg">OAuth client ID</b> of type <b className="text-fg">Desktop app</b>.</span></li>
        <li className="flex gap-3"><Step n={2} /><span>Click <b className="text-fg">Download JSON</b> for the new client.</span></li>
        <li className="flex gap-3"><Step n={3} /><span className="min-w-0">Save it as:
          <button type="button" onClick={() => void copy()} title="Copy path"
            className="mt-1.5 flex w-full items-center gap-2 rounded-lg border border-line bg-black/30 px-2.5 py-1.5 text-left font-mono text-[11px] text-fg hover:border-amber/40">
            <span className="min-w-0 flex-1 truncate">{file}</span>
            <Icon name={copied ? "check" : "copy"} size={14} className={copied ? "text-emerald-300" : "text-dim"} />
          </button></span></li>
        <li className="flex gap-3"><Step n={4} /><span>Quit and reopen Activity Logger, then come back here.</span></li>
      </ol>
    </Card>
  );
}

const Step = ({ n }: { n: number }) => (
  <span className="grid h-6 w-6 shrink-0 place-items-center rounded-full bg-amber/15 font-mono text-xs text-amber">{n}</span>
);

function GoogleG({ size = 18 }: { size?: number }) {
  return (
    <svg width={size} height={size} viewBox="0 0 48 48" aria-hidden="true">
      <path fill="#FFC107" d="M43.6 20.5H42V20H24v8h11.3C33.7 32.7 29.2 36 24 36c-6.6 0-12-5.4-12-12s5.4-12 12-12c3.1 0 5.8 1.2 7.9 3.1l5.7-5.7C34 6.1 29.3 4 24 4 12.9 4 4 12.9 4 24s8.9 20 20 20 20-8.9 20-20c0-1.3-.1-2.4-.4-3.5Z" />
      <path fill="#FF3D00" d="m6.3 14.7 6.6 4.8C14.7 15.1 19 12 24 12c3.1 0 5.8 1.2 7.9 3.1l5.7-5.7C34 6.1 29.3 4 24 4 16.3 4 9.7 8.3 6.3 14.7Z" />
      <path fill="#4CAF50" d="M24 44c5.2 0 9.9-2 13.4-5.2l-6.2-5.2C29.2 35.1 26.7 36 24 36c-5.2 0-9.6-3.3-11.3-8l-6.5 5C9.5 39.6 16.2 44 24 44Z" />
      <path fill="#1976D2" d="M43.6 20.5H42V20H24v8h11.3c-.8 2.2-2.2 4.2-4.1 5.6l6.2 5.2C37 39.2 44 34 44 24c0-1.3-.1-2.4-.4-3.5Z" />
    </svg>
  );
}
