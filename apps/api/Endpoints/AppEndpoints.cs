using System.Net;
using System.Runtime.InteropServices;
using ActivityLogger.Api.Hubs;
using ActivityLogger.Api.Services;
using Microsoft.AspNetCore.SignalR;

namespace ActivityLogger.Api.Endpoints;

/// <summary>App-level endpoints for the dashboard and the native windows: version, updates, Google account.</summary>
public static class AppEndpoints
{
    /// <summary>
    /// State-changing calls must carry this header. Browsers can't add it cross-site without a CORS
    /// preflight (which other origins fail), so random web pages can't sign you out.
    /// </summary>
    private const string CsrfHeader = "X-Activity-Logger";

    public static void MapAppEndpoints(this WebApplication app)
    {
        var api = app.MapGroup("/api");

        api.MapGet("/app", (AppPaths paths) => Results.Ok(new
        {
            version = UpdateService.CurrentVersion,
            os = OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsMacOS() ? "macos" : "other",
            arch = RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant(),
            dataDirectory = paths.DataDirectory,
        }));

        api.MapGet("/updates", async (UpdateService updates, bool? force, CancellationToken ct) =>
            Results.Ok(await updates.CheckAsync(force == true, ct)));

        api.MapGet("/account", (AccountService accounts) => Results.Ok(accounts.Describe()));

        api.MapGet("/account/avatar", (AccountService accounts) =>
            accounts.Avatar() is { } a ? Results.File(a.Bytes, a.ContentType) : Results.NotFound());

        api.MapPost("/account/signout", async (HttpRequest req, AccountService accounts, IHubContext<ActivityHub> hub) =>
        {
            if (!req.Headers.ContainsKey(CsrfHeader)) return Results.BadRequest(new { error = $"{CsrfHeader} header required" });
            accounts.SignOut();
            await hub.Clients.All.SendAsync("account", accounts.Describe());
            return Results.Ok(accounts.Describe());
        });

        // Opened in the system browser (Google refuses sign-in inside embedded web views).
        app.MapGet("/auth/google/start", (HttpRequest req, AccountService accounts) =>
        {
            var url = accounts.BeginLogin(req.Host.Port ?? 5080);
            return url is null
                ? Page("Google sign-in isn't set up",
                    "Add a Google OAuth client to this device first. The Account page in Activity Logger explains how.", ok: false)
                : Results.Redirect(url);
        });

        app.MapGet("/auth/google/callback", async (
            string? code, string? state, string? error,
            AccountService accounts, IHubContext<ActivityHub> hub, CancellationToken ct) =>
        {
            var (profile, problem) = await accounts.CompleteLoginAsync(code, state, error, ct);
            if (profile is null) return Page("Sign-in didn't finish", problem ?? "Something went wrong.", ok: false);
            await hub.Clients.All.SendAsync("account", accounts.Describe(), ct);
            var who = profile.GivenName ?? profile.Name ?? profile.Email ?? "there";
            return Page($"Welcome, {who}!", "You're signed in. You can close this tab and go back to Activity Logger.", ok: true);
        });
    }

    /// <summary>A small branded page for the browser tab that finishes sign-in.</summary>
    private static IResult Page(string title, string message, bool ok)
    {
        var t = WebUtility.HtmlEncode(title);
        var m = WebUtility.HtmlEncode(message);
        var accent = ok ? "#ffc94d" : "#ff8a65";
        var mark = ok ? "✓" : "!";
        var html = $$"""
            <!doctype html><html lang="en"><head><meta charset="utf-8">
            <meta name="viewport" content="width=device-width,initial-scale=1"><title>{{t}} · Activity Logger</title>
            <style>
              :root{color-scheme:dark}
              body{margin:0;min-height:100vh;display:grid;place-items:center;background:radial-gradient(1200px 600px at 50% -10%,#3a2f1f 0,#17130f 55%,#0f0c0a 100%);
                color:#f4ede4;font:16px/1.5 ui-sans-serif,system-ui,-apple-system,"Segoe UI",sans-serif}
              .card{max-width:420px;margin:24px;padding:36px 32px;border-radius:24px;text-align:center;
                background:rgba(255,255,255,.04);border:1px solid rgba(255,255,255,.08);box-shadow:0 30px 80px rgba(0,0,0,.45)}
              .mark{width:64px;height:64px;margin:0 auto 18px;border-radius:50%;display:grid;place-items:center;
                font-size:30px;font-weight:700;color:#17130f;background:{{accent}};box-shadow:0 0 40px {{accent}}55}
              h1{margin:0 0 8px;font-size:22px} p{margin:0;color:#b9aea3}
              small{display:block;margin-top:22px;color:#7d7268;font-size:12px;letter-spacing:.08em;text-transform:uppercase}
            </style></head><body><div class="card"><div class="mark">{{mark}}</div><h1>{{t}}</h1><p>{{m}}</p>
            <small>⚡ mahdi-code · Activity Logger</small></div>
            <script>{{(ok ? "setTimeout(function(){window.close()},2500)" : "")}}</script></body></html>
            """;
        return Results.Content(html, "text/html; charset=utf-8", statusCode: ok ? 200 : 400);
    }
}
