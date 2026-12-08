using System.Text.Json;
using ActivityLogger.Api.Data;
using ActivityLogger.Api.Hubs;
using ActivityLogger.Contracts;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace ActivityLogger.Api.Endpoints;

/// <summary>
/// Endpoints for local, same-machine sources that cannot use the agent's batch queue:
/// the browser and VS Code extensions. Localhost-only, attributed to this machine's device.
/// Also serves the parsed system-metrics series for the dashboard's System tab.
/// </summary>
public static class LocalEndpoints
{
    public static void MapLocalEndpoints(this WebApplication app)
    {
        var local = app.MapGroup("/api/local").RequireCors("localsources");

        // The agent tells us which device is "this machine".
        local.MapPost("/device", (DeviceRef body, LocalDeviceRegistry reg, HttpContext ctx) =>
        {
            if (!IsLoopback(ctx)) return Results.NotFound();
            if (!string.IsNullOrWhiteSpace(body.DeviceId)) reg.Set(body.DeviceId);
            return Results.Ok();
        });

        // Browser / VS Code extensions post their events here.
        local.MapPost("/events", async (LocalBatch body, HttpContext ctx,
            LocalDeviceRegistry reg, AppDbContext db, IHubContext<ActivityHub> hub) =>
        {
            if (!IsLoopback(ctx)) return Results.NotFound();
            if (body.Events is not { Count: > 0 }) return Results.Ok(new { accepted = 0 });
            if (body.Events.Count > 500) return Results.BadRequest(new { error = "max 500 events" });

            var deviceId = await reg.ResolveAsync(db);
            if (deviceId is null)
                return Results.Ok(new { accepted = 0, note = "no local device yet; start the Activity Logger app" });

            var (accepted, duplicates) = await EventIngestion.InsertAsync(db, hub, deviceId, body.Events);
            return Results.Ok(new { accepted, duplicates });
        });

        // Parsed system-metrics series for charts.
        app.MapGet("/api/metrics", async (AppDbContext db, string? deviceId, int minutes) =>
        {
            var span = Math.Clamp(minutes <= 0 ? 60 : minutes, 1, 1440);
            var since = DateTime.UtcNow.AddMinutes(-span);
            var q = db.Events.AsNoTracking()
                .Where(e => e.Type == EventTypes.SystemMetrics && e.Timestamp >= since && e.Detail != null);
            if (!string.IsNullOrEmpty(deviceId)) q = q.Where(e => e.DeviceId == deviceId);

            var rows = await q.OrderBy(e => e.Timestamp)
                .Select(e => new { e.Timestamp, e.Detail })
                .ToListAsync();

            var samples = new List<Dictionary<string, object?>>(rows.Count);
            foreach (var r in rows)
            {
                try
                {
                    var d = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(r.Detail!);
                    if (d is null) continue;
                    var m = new Dictionary<string, object?> { ["t"] = DateTime.SpecifyKind(r.Timestamp, DateTimeKind.Utc) };
                    foreach (var (k, v) in d) m[k] = JsonValue(v);
                    samples.Add(m);
                }
                catch { /* skip a malformed sample */ }
            }
            return Results.Ok(new { latest = samples.Count > 0 ? samples[^1] : null, samples });
        });
    }

    private static object? JsonValue(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.Number => v.TryGetInt64(out var l) ? l : v.GetDouble(),
        JsonValueKind.String => v.GetString(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Array or JsonValueKind.Object => JsonSerializer.Deserialize<object>(v.GetRawText()),
        _ => null,
    };

    private static bool IsLoopback(HttpContext ctx)
    {
        var ip = ctx.Connection.RemoteIpAddress;
        return ip is null || System.Net.IPAddress.IsLoopback(ip);
    }

    public record DeviceRef(string DeviceId);
    public record LocalBatch(List<IngestEvent> Events, string? Source);
}
