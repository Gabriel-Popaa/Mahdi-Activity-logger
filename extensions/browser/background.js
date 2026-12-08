// Activity Logger browser extension — records the active tab's URL + title to the LOCAL API only.
// No content, no form data, no history upload — just the page you are currently looking at.
// Everything is sent to http://localhost:5080 on your own machine.

const API = "http://localhost:5080/api/local/events";
let lastUrl = "";
let paused = false;

chrome.storage.local.get(["paused"], (v) => { paused = !!v.paused; });
chrome.storage.onChanged.addListener((c) => { if (c.paused) paused = !!c.paused.newValue; });

function shouldRecord(url) {
  return typeof url === "string" && (url.startsWith("http://") || url.startsWith("https://"));
}

async function report(tab) {
  if (paused || !tab || !shouldRecord(tab.url)) return;
  if (tab.url === lastUrl) return;         // same page, don't duplicate
  lastUrl = tab.url;

  let domain = "";
  try { domain = new URL(tab.url).hostname; } catch { /* ignore */ }

  const event = {
    id: crypto.randomUUID(),
    type: "browser_navigation",
    timestamp: new Date().toISOString(),
    app: browserName(),
    title: tab.title || "",
    path: tab.url,
    detail: { domain, incognito: !!tab.incognito },
  };

  try {
    await fetch(API, {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ events: [event], source: "browser" }),
    });
  } catch {
    // Activity Logger app isn't running — drop silently; we only capture live activity.
  }
}

function browserName() {
  const ua = navigator.userAgent;
  if (ua.includes("Edg/")) return "Microsoft Edge";
  if (ua.includes("Firefox/")) return "Firefox";
  if (ua.includes("OPR/")) return "Opera";
  if (ua.includes("Chrome/")) return "Chrome";
  return "Browser";
}

async function reportActive() {
  const [tab] = await chrome.tabs.query({ active: true, lastFocusedWindow: true });
  if (tab) report(tab);
}

chrome.tabs.onActivated.addListener(reportActive);
chrome.tabs.onUpdated.addListener((_id, info, tab) => {
  if ((info.status === "complete" || info.title) && tab.active) report(tab);
});
chrome.windows.onFocusChanged.addListener((id) => {
  if (id !== chrome.windows.WINDOW_ID_NONE) reportActive();
});
