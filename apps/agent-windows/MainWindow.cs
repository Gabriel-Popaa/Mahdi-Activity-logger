using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace ActivityLogger.Agent;

/// <summary>
/// The Activity Logger window: the shared dashboard UI (served by the bundled API) in WebView2,
/// with a dark Windows 11 title bar and a bridge so the page can drive the app
/// (see apps/web/src/lib/native.ts). Closing the window hides it; recording continues in the tray.
/// </summary>
public sealed class MainWindow : Form
{
    private static readonly Color Ink = Color.FromArgb(18, 14, 11);
    private readonly WebView2 _web = new() { Dock = DockStyle.Fill, DefaultBackgroundColor = Ink };
    private readonly Uri _dashboard;
    private readonly Func<object> _state;
    private readonly Action<string, JsonElement> _onAction;
    private readonly System.Windows.Forms.Timer _retry = new() { Interval = 1500 };
    private bool _ready;
    private bool _placeholder;
    private string? _pendingPage;

    /// <param name="onAction">Called on the UI thread with the action name and the whole message.</param>
    public MainWindow(string dashboardUrl, Func<object> state, Action<string, JsonElement> onAction)
    {
        _dashboard = new Uri(dashboardUrl);
        _state = state;
        _onAction = onAction;

        Text = "Activity Logger";
        Icon = Environment.ProcessPath is { } exe ? Icon.ExtractAssociatedIcon(exe) : null;
        BackColor = Ink;
        StartPosition = FormStartPosition.CenterScreen;
        Size = new Size(1280, 840);
        MinimumSize = new Size(940, 620);
        Controls.Add(_web);

        _retry.Tick += (_, _) => { _retry.Stop(); Navigate(null); };
        Load += async (_, _) => await InitAsync();
    }

    /// <summary>Shows and focuses the window, optionally on a page such as "updates" or "account".</summary>
    public void ShowPage(string? page)
    {
        Navigate(page);
        if (!Visible) Show();
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Activate();
    }

    /// <summary>Sends the latest app state to the page (it listens for "native-state").</summary>
    public void PushState()
    {
        if (!_ready || _placeholder || !Visible) return;
        var json = JsonSerializer.Serialize(_state(), new JsonSerializerOptions(JsonSerializerDefaults.Web));
        _ = _web.CoreWebView2.ExecuteScriptAsync($"window.dispatchEvent(new CustomEvent('native-state',{{detail:{json}}}))");
    }

    private async Task InitAsync()
    {
        try
        {
            var env = await CoreWebView2Environment.CreateAsync(null, Path.Combine(AgentConfig.DataDirectory, "webview"));
            await _web.EnsureCoreWebView2Async(env);
        }
        catch (Exception ex) when (ex is WebView2RuntimeNotFoundException or COMException)
        {
            // Very old Windows 10 without the Edge WebView2 runtime: fall back to the browser.
            Log.Write($"WebView2 unavailable: {ex.Message}");
            OpenExternal(_dashboard.ToString());
            Hide();
            return;
        }

        var core = _web.CoreWebView2;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.AreBrowserAcceleratorKeysEnabled = false;
        core.Settings.IsGeneralAutofillEnabled = false;
        core.Settings.IsPasswordAutosaveEnabled = false;
#if !DEBUG
        core.Settings.AreDevToolsEnabled = false;
#endif
        // Stay on the dashboard; links, Google sign-in and downloads open in the default browser.
        core.NewWindowRequested += (_, e) => { e.Handled = true; OpenExternal(e.Uri); };
        core.NavigationStarting += (_, e) =>
        {
            if (Uri.TryCreate(e.Uri, UriKind.Absolute, out var u) && (u.Scheme == "http" || u.Scheme == "https") && !IsDashboard(u))
            {
                e.Cancel = true;
                OpenExternal(e.Uri);
            }
        };
        core.NavigationCompleted += (_, e) =>
        {
            if (_placeholder) return;
            if (!e.IsSuccess) ShowStarting(); else PushState();
        };
        core.WebMessageReceived += OnWebMessage;

        _ready = true;
        Navigate(_pendingPage);
    }

    private bool IsDashboard(Uri u) =>
        u.Host == _dashboard.Host && u.Port == _dashboard.Port && !u.AbsolutePath.StartsWith("/auth/", StringComparison.Ordinal);

    private void Navigate(string? page)
    {
        if (!_ready) { _pendingPage = page ?? _pendingPage; return; }
        var core = _web.CoreWebView2;
        if (page is not null && !_placeholder && Uri.TryCreate(core.Source, UriKind.Absolute, out var cur) && IsDashboard(cur))
        {
            _ = core.ExecuteScriptAsync($"window.location.hash = {JsonSerializer.Serialize(page)}");
            return;
        }
        _placeholder = false;
        core.Navigate(new UriBuilder(_dashboard) { Fragment = page ?? "" }.Uri.ToString());
    }

    /// <summary>While the bundled API is still starting, show a placeholder and try again.</summary>
    private void ShowStarting()
    {
        _placeholder = true;
        _web.CoreWebView2.NavigateToString("""
            <html><body style="margin:0;height:100vh;display:grid;place-items:center;background:#120e0b;color:#b3a79a;
            font:15px 'Segoe UI Variable','Segoe UI',sans-serif;text-align:center"><div>
            <div style="width:28px;height:28px;margin:0 auto 14px;border-radius:50%;border:3px solid #ffc94d;
            border-right-color:transparent;animation:s .8s linear infinite"></div>Starting Activity Logger…
            <style>@keyframes s{to{transform:rotate(360deg)}}</style></div></body></html>
            """);
        _retry.Start();
    }

    private void OnWebMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        // Only the dashboard itself may drive the app.
        if (!Uri.TryCreate(e.Source, UriKind.Absolute, out var src) || !IsDashboard(src)) return;
        try
        {
            using var doc = JsonDocument.Parse(e.WebMessageAsJson);
            var msg = doc.RootElement;
            if (msg.ValueKind != JsonValueKind.Object || !msg.TryGetProperty("action", out var a) || a.GetString() is not { } action) return;
            if (action == "openExternal")
            {
                if (msg.TryGetProperty("url", out var url) && url.GetString() is { } link) OpenExternal(link);
            }
            else if (action != "getState")
            {
                _onAction(action, msg.Clone());
            }
            PushState();
        }
        catch (JsonException) { /* ignore malformed messages */ }
    }

    internal static void OpenExternal(string url)
    {
        if (Uri.TryCreate(url, UriKind.Absolute, out var u) && (u.Scheme == "http" || u.Scheme == "https"))
            Process.Start(new ProcessStartInfo(u.ToString()) { UseShellExecute = true });
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // The close button hides the window; the agent keeps recording in the tray.
        if (e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        base.OnFormClosing(e);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        // Windows 11: dark title bar in the app's ink colour and rounded corners. Ignored on Windows 10.
        var dark = 1;
        _ = DwmSetWindowAttribute(Handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
        var caption = Ink.R | (Ink.G << 8) | (Ink.B << 16);
        _ = DwmSetWindowAttribute(Handle, DWMWA_CAPTION_COLOR, ref caption, sizeof(int));
        var round = DWMWCP_ROUND;
        _ = DwmSetWindowAttribute(Handle, DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _retry.Dispose(); _web.Dispose(); }
        base.Dispose(disposing);
    }

    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWA_CAPTION_COLOR = 35;
    private const int DWMWCP_ROUND = 2;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
