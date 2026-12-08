// Activity Logger VS Code extension — records which file/language/project you are editing,
// to the LOCAL Activity Logger API only. Never records the file contents or what you type.
const vscode = require("vscode");
const path = require("path");

let lastKey = "";
let timer;

function config() {
  return vscode.workspace.getConfiguration("activityLogger");
}

function report() {
  const cfg = config();
  if (!cfg.get("enabled", true)) return;

  const editor = vscode.window.activeTextEditor;
  if (!editor) return;
  const doc = editor.document;
  if (doc.uri.scheme !== "file") return; // skip output panels, git diffs, settings, etc.

  const includePath = cfg.get("recordFilePaths", true);
  const folder = vscode.workspace.getWorkspaceFolder(doc.uri);
  const project = folder ? folder.name : (vscode.workspace.name || "");
  const fileName = path.basename(doc.fileName);

  const key = doc.fileName;
  if (key === lastKey) return; // same file still focused
  lastKey = key;

  const event = {
    id: cryptoRandomUUID(),
    type: "editor_activity",
    timestamp: new Date().toISOString(),
    app: "VS Code",
    title: fileName,
    path: includePath ? doc.fileName : undefined,
    detail: {
      language: doc.languageId,
      project,
      lines: doc.lineCount,
    },
  };

  const url = cfg.get("apiUrl", "http://localhost:5080").replace(/\/$/, "") + "/api/local/events";
  fetch(url, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ events: [event], source: "vscode" }),
  }).catch(() => { /* app not running; only live activity is captured */ });
}

function schedule() {
  clearTimeout(timer);
  timer = setTimeout(report, 400); // debounce rapid editor switches
}

function cryptoRandomUUID() {
  try { return require("crypto").randomUUID(); }
  catch { return "xxxxxxxx-xxxx-4xxx-yxxx-xxxxxxxxxxxx".replace(/[xy]/g, (c) => {
    const r = (Math.random() * 16) | 0, v = c === "x" ? r : (r & 0x3) | 0x8; return v.toString(16);
  }); }
}

function activate(context) {
  context.subscriptions.push(
    vscode.window.onDidChangeActiveTextEditor(schedule),
    vscode.window.onDidChangeWindowState((s) => { if (s.focused) schedule(); }),
  );
  schedule();
}

function deactivate() { clearTimeout(timer); }

module.exports = { activate, deactivate };
