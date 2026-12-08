"use client";

import { Fragment } from "react";
import { platformLabel } from "@/lib/api";
import { openExternal } from "@/lib/native";
import { useStore } from "@/lib/store";
import { Badge, Button, Card, CardHeader, Icon, Ring } from "../ui";

export default function UpdatesView() {
  const { updates: u, checkUpdates, checkingUpdates, app, now } = useStore();
  const ago = u && now ? Math.max(0, Math.round((now - new Date(u.checkedAt).getTime()) / 60000)) : null;

  const state = !u ? "loading" : u.error ? "error" : u.updateAvailable ? "available" : "current";
  const hero = {
    loading: { title: "Checking for updates…", text: "Asking GitHub for the latest release.", icon: "updates" as const },
    error: { title: "Couldn't check for updates", text: u?.error ?? "", icon: "alert" as const },
    available: { title: `Version ${u?.latestVersion} is ready`, text: `You have ${u?.currentVersion}. Download the update and run it: your data and settings stay as they are.`, icon: "sparkles" as const },
    current: { title: "You're up to date", text: `Activity Logger ${u?.currentVersion} is the newest version.`, icon: "check" as const },
  }[state];

  return (
    <div className="grid gap-5">
      <Card glow={state === "available"} className="relative overflow-hidden p-7">
        <div className="pointer-events-none absolute -left-24 -top-24 h-72 w-72 rounded-full bg-amber/10 blur-3xl" />
        <div className="relative flex flex-wrap items-center gap-7">
          <Ring value={state === "current" || state === "available" ? 1 : checkingUpdates || state === "loading" ? 0.35 : 0} size={112} stroke={8}
            color={state === "error" ? "#f87171" : state === "current" ? "#34d399" : "url(#ring-amber)"}>
            <span className={`grid h-14 w-14 place-items-center rounded-full ${
              state === "current" ? "bg-emerald-400/15 text-emerald-300" : state === "error" ? "bg-red-400/15 text-red-300" : "bg-amber/15 text-amber"}`}>
              {checkingUpdates ? <span className="spinner" /> : <Icon name={hero.icon} size={26} />}
            </span>
          </Ring>
          <div className="min-w-0 flex-1">
            <div className="mb-2 flex flex-wrap gap-2">
              <Badge>Installed {u?.currentVersion ?? app?.version ?? "…"}</Badge>
              {u?.latestVersion && <Badge tone={state === "available" ? "amber" : "green"}>Latest {u.latestVersion}</Badge>}
              {app && <Badge>{platformLabel(app.os)} · {app.arch}</Badge>}
            </div>
            <h2 className="text-2xl font-semibold tracking-tight">{hero.title}</h2>
            <p className="mt-1 max-w-xl text-muted">{hero.text}</p>
            <div className="mt-5 flex flex-wrap items-center gap-3">
              {state === "available" && u?.downloadUrl && (
                <Button variant="primary" icon="download" onClick={() => openExternal(u.downloadUrl!)}>
                  Download {u.downloadName ?? "update"}{u.downloadSize ? ` · ${(u.downloadSize / 1048576).toFixed(0)} MB` : ""}
                </Button>
              )}
              <Button icon="updates" busy={checkingUpdates} onClick={() => void checkUpdates(true)}>Check now</Button>
              {u?.releaseUrl && <Button icon="external" onClick={() => openExternal(u.releaseUrl!)}>View on GitHub</Button>}
              {ago !== null && <span className="text-xs text-dim">Checked {ago < 1 ? "just now" : `${ago} min ago`}</span>}
            </div>
          </div>
        </div>
      </Card>

      <div className="grid gap-5 xl:grid-cols-3">
        <Card className="p-6 xl:col-span-2">
          <CardHeader title={u?.releaseName ? `What's in ${u.releaseName}` : "Release notes"} icon="sparkles"
            subtitle={u?.publishedAt ? `Published ${new Date(u.publishedAt).toLocaleDateString([], { dateStyle: "long" })}` : undefined} />
          {u?.notes ? <Markdown text={u.notes} /> : <p className="text-sm text-dim">No release notes.</p>}
        </Card>
        <Card className="p-6">
          <CardHeader title="How updating works" icon="shield" />
          <ol className="space-y-4 text-sm text-muted">
            {[
              ["Automatic checks", "Activity Logger checks GitHub when it opens and every 6 hours. A dot on Updates means something new is out."],
              ["You decide", "Nothing installs by itself. Download the installer for your computer and run it."],
              ["Nothing is lost", "Your recorded activity, settings and Google sign-in stay on this device across updates."],
            ].map(([t, d], i) => (
              <li key={t} className="flex gap-3">
                <span className="grid h-6 w-6 shrink-0 place-items-center rounded-full bg-amber/15 font-mono text-xs text-amber">{i + 1}</span>
                <span><b className="block text-fg">{t}</b>{d}</span>
              </li>
            ))}
          </ol>
        </Card>
      </div>
    </div>
  );
}

/** Just enough Markdown for GitHub release notes: headings, lists, tables, **bold**, `code`, [links](…). */
function Markdown({ text }: { text: string }) {
  const lines = text.replace(/\r/g, "").split("\n");
  const out: React.ReactNode[] = [];
  for (let i = 0; i < lines.length; i++) {
    const line = lines[i];
    if (!line.trim()) continue;
    if (line.startsWith("|")) {
      const rows: string[][] = [];
      while (i < lines.length && lines[i].startsWith("|")) {
        const cells = lines[i].split("|").slice(1, -1).map((c) => c.trim());
        if (!cells.every((c) => /^:?-+:?$/.test(c) || c === "")) rows.push(cells);
        i++;
      }
      i--;
      out.push(
        <div key={i} className="my-3 overflow-x-auto rounded-xl border border-line">
          <table className="w-full text-sm">
            <tbody>{rows.map((r, ri) => (
              <tr key={ri} className="border-b border-line last:border-0">{r.map((c, ci) => <td key={ci} className="px-3 py-2">{inline(c)}</td>)}</tr>
            ))}</tbody>
          </table>
        </div>,
      );
    } else if (/^#{1,4} /.test(line)) {
      out.push(<h3 key={i} className="mb-1 mt-4 font-semibold text-fg first:mt-0">{inline(line.replace(/^#+ /, ""))}</h3>);
    } else if (/^\s*[-*] /.test(line)) {
      out.push(<li key={i} className="ml-5 list-disc text-muted marker:text-amber">{inline(line.replace(/^\s*[-*] /, ""))}</li>);
    } else {
      out.push(<p key={i} className="my-2 text-muted">{inline(line)}</p>);
    }
  }
  return <div className="text-sm leading-relaxed">{out}</div>;
}

function inline(s: string): React.ReactNode {
  const parts = s.split(/(\*\*[^*]+\*\*|`[^`]+`|\[[^\]]+\]\([^)]+\))/g);
  return parts.map((p, i) => {
    if (p.startsWith("**")) return <b key={i} className="text-fg">{p.slice(2, -2)}</b>;
    if (p.startsWith("`")) return <code key={i} className="rounded bg-white/[0.06] px-1 py-0.5 font-mono text-[12px] text-amber">{p.slice(1, -1)}</code>;
    const link = /^\[([^\]]+)\]\(([^)]+)\)$/.exec(p);
    if (link && /^https?:\/\//.test(link[2])) {
      return <button key={i} type="button" onClick={() => openExternal(link[2])} className="text-amber hover:underline">{link[1]}</button>;
    }
    return <Fragment key={i}>{p}</Fragment>;
  });
}
