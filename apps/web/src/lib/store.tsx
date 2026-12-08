"use client";

import { createContext, useCallback, useContext, useEffect, useMemo, useRef, useState } from "react";
import { HubConnectionBuilder, LogLevel } from "@microsoft/signalr";
import {
  API_URL, api, startOfTodayIso,
  type Account, type ActivityEvent, type AppInfo, type Device, type Stats, type UpdateStatus,
} from "./api";
import { HIGH_FREQUENCY } from "./events";
import { onNativeState, type NativeState } from "./native";

export type Conn = "connecting" | "live" | "reconnecting" | "offline";
const MAX_FEED = 600;

function merge(incoming: ActivityEvent[], prev: ActivityEvent[]) {
  const seen = new Set<number>();
  return [...incoming].sort((a, b) => b.timestamp.localeCompare(a.timestamp) || b.id - a.id)
    .concat(prev)
    .filter((e) => (seen.has(e.id) ? false : (seen.add(e.id), true)))
    .slice(0, MAX_FEED);
}

type Store = {
  events: ActivityEvent[];
  stats: Stats | null;
  devices: Device[];
  deviceId: string;
  setDeviceId: (id: string) => void;
  conn: Conn;
  error: string | null;
  now: number;
  app: AppInfo | null;
  account: Account | null;
  setAccount: (a: Account) => void;
  updates: UpdateStatus | null;
  checkUpdates: (force?: boolean) => Promise<void>;
  checkingUpdates: boolean;
  native: NativeState | null;
};

const Ctx = createContext<Store | null>(null);

export function useStore() {
  const s = useContext(Ctx);
  if (!s) throw new Error("useStore outside <StoreProvider>");
  return s;
}

/** Loads everything once, then keeps it live over SignalR. One instance for the whole app. */
export function StoreProvider({ children }: { children: React.ReactNode }) {
  const [events, setEvents] = useState<ActivityEvent[]>([]);
  const [stats, setStats] = useState<Stats | null>(null);
  const [devices, setDevices] = useState<Device[]>([]);
  const [deviceId, setDeviceId] = useState("");
  const [conn, setConn] = useState<Conn>("connecting");
  const [error, setError] = useState<string | null>(null);
  const [now, setNow] = useState(0); // set after mount (no clock reads during prerender)
  const [app, setApp] = useState<AppInfo | null>(null);
  const [account, setAccount] = useState<Account | null>(null);
  const [updates, setUpdates] = useState<UpdateStatus | null>(null);
  const [checkingUpdates, setChecking] = useState(false);
  const [native, setNative] = useState<NativeState | null>(null);

  const loadStats = useCallback(async () => {
    try {
      setStats(await api.stats({ from: startOfTodayIso(), deviceId: deviceId || undefined }));
    } catch { /* surfaced by the events load */ }
  }, [deviceId]);

  const loadAll = useCallback(async () => {
    try {
      const [ev, dev] = await Promise.all([
        api.events({ deviceId: deviceId || undefined, limit: 400 }),
        api.devices(),
      ]);
      setEvents(ev.filter((e) => !HIGH_FREQUENCY.has(e.type)));
      setDevices(dev);
      setError(null);
    } catch (e) {
      setError(`Can't reach the Activity Logger service${API_URL ? ` at ${API_URL}` : ""} (${e instanceof Error ? e.message : e})`);
    }
    void loadStats();
  }, [deviceId, loadStats]);

  const checkUpdates = useCallback(async (force = false) => {
    setChecking(true);
    try {
      setUpdates(await api.updates(force));
    } catch { /* the Updates page shows the last known state */ }
    finally { setChecking(false); }
  }, []);

  // Keep the latest callbacks reachable from the long-lived SignalR connection.
  const deviceRef = useRef(deviceId);
  const loadStatsRef = useRef(loadStats);
  const loadAllRef = useRef(loadAll);
  const statsTimer = useRef<ReturnType<typeof setTimeout> | null>(null);
  useEffect(() => {
    deviceRef.current = deviceId;
    loadStatsRef.current = loadStats;
    loadAllRef.current = loadAll;
  }, [deviceId, loadStats, loadAll]);

  useEffect(() => {
    // eslint-disable-next-line react-hooks/set-state-in-effect -- initial fetch on mount / device change
    void loadAll();
  }, [loadAll]);

  useEffect(() => {
    api.app().then(setApp).catch(() => {});
    api.account().then(setAccount).catch(() => {});
    // eslint-disable-next-line react-hooks/set-state-in-effect -- first update check on mount
    void checkUpdates();
    const tick = () => setNow(Date.now());
    tick();
    const t = setInterval(tick, 1000);
    const s = setInterval(() => void loadStatsRef.current(), 60_000);
    const u = setInterval(() => void checkUpdates(), 6 * 3600_000);
    const off = onNativeState(setNative);
    return () => { clearInterval(t); clearInterval(s); clearInterval(u); off(); };
  }, [checkUpdates]);

  useEffect(() => {
    let stopped = false;
    const connection = new HubConnectionBuilder()
      .withUrl(`${API_URL}/hubs/activity`)
      .withAutomaticReconnect({ nextRetryDelayInMilliseconds: () => 3000 })
      .configureLogging(LogLevel.None)
      .build();

    connection.on("events", (incoming: ActivityEvent[]) => {
      const dev = deviceRef.current;
      const mine = incoming.filter((e) => !HIGH_FREQUENCY.has(e.type) && (!dev || e.deviceId === dev));
      if (!mine.length) return;
      setEvents((prev) => merge(mine, prev));
      statsTimer.current ??= setTimeout(() => {
        statsTimer.current = null;
        void loadStatsRef.current();
      }, 2000);
    });
    connection.on("device", (d: Device) => setDevices((prev) => [d, ...prev.filter((x) => x.id !== d.id)]));
    connection.on("account", (a: Account) => setAccount(a));
    connection.onreconnecting(() => setConn("reconnecting"));
    connection.onreconnected(() => {
      setConn("live");
      void loadAllRef.current();
      api.account().then(setAccount).catch(() => {});
    });
    connection.onclose(() => { if (!stopped) setConn("offline"); });

    const start = async () => {
      try {
        await connection.start();
        if (!stopped) { setConn("live"); void loadAllRef.current(); }
      } catch {
        if (!stopped) { setConn("offline"); setTimeout(() => { if (!stopped) void start(); }, 5000); }
      }
    };
    void start();
    return () => { stopped = true; void connection.stop(); };
  }, []);

  const value = useMemo<Store>(() => ({
    events, stats, devices, deviceId, setDeviceId, conn, error, now, app, account, setAccount,
    updates, checkUpdates, checkingUpdates, native,
  }), [events, stats, devices, deviceId, conn, error, now, app, account, updates, checkUpdates, checkingUpdates, native]);

  return <Ctx.Provider value={value}>{children}</Ctx.Provider>;
}
