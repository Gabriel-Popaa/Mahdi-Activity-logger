using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace ActivityLogger.Api.Services;

/// <summary>Result of an update check, as the dashboard and the native apps see it.</summary>
public record UpdateStatus(
    string CurrentVersion,
    string? LatestVersion,
    bool UpdateAvailable,
    DateTime? PublishedAt,
    string? ReleaseName,
    string? Notes,
    string? ReleaseUrl,
    string? DownloadUrl,
    string? DownloadName,
    long? DownloadSize,
    DateTime CheckedAt,
    string? Error);

/// <summary>
/// Checks GitHub Releases (Updates:Repository, default Gabriel-Popaa/Mahdi-Activity-logger) for a
/// newer version than the one running, and picks the installer that fits this OS and CPU.
/// Results are cached for 30 minutes so the UI can ask as often as it likes.
/// </summary>
public sealed class UpdateService(IHttpClientFactory httpFactory, IConfiguration config, ILogger<UpdateService> log)
{
    private static readonly TimeSpan CacheFor = TimeSpan.FromMinutes(30);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private UpdateStatus? _cached;

    public static string CurrentVersion { get; } = ReadVersion();

    public string Repository => config["Updates:Repository"] is { Length: > 0 } r ? r : "Gabriel-Popaa/Mahdi-Activity-logger";

    public async Task<UpdateStatus> CheckAsync(bool force, CancellationToken ct)
    {
        if (!force && _cached is { } c && DateTime.UtcNow - c.CheckedAt < CacheFor) return c;
        await _gate.WaitAsync(ct);
        try
        {
            if (!force && _cached is { } c2 && DateTime.UtcNow - c2.CheckedAt < CacheFor) return c2;
            _cached = await FetchAsync(ct);
            return _cached;
        }
        finally { _gate.Release(); }
    }

    private async Task<UpdateStatus> FetchAsync(CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        try
        {
            var http = httpFactory.CreateClient("github");
            using var res = await http.GetAsync($"repos/{Repository}/releases/latest", ct);
            if (res.StatusCode == System.Net.HttpStatusCode.NotFound)
                return Empty(now, "No releases have been published yet.");
            if (!res.IsSuccessStatusCode)
                return Empty(now, $"GitHub answered {(int)res.StatusCode} {res.ReasonPhrase}.");

            using var doc = await JsonDocument.ParseAsync(await res.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            var r = doc.RootElement;
            var tag = r.Str("tag_name") ?? "";
            var latest = tag.TrimStart('v', 'V');
            var (url, name, size) = PickAsset(r);
            var notes = r.Str("body");
            if (notes is { Length: > 4000 }) notes = notes[..4000] + "…";

            return new UpdateStatus(
                CurrentVersion, latest,
                SemVer.Compare(latest, CurrentVersion) > 0,
                r.TryGetProperty("published_at", out var p) && p.TryGetDateTime(out var pub) ? pub : null,
                r.Str("name") is { Length: > 0 } n ? n : tag,
                notes, r.Str("html_url"), url, name, size, now, null);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            log.LogInformation("Update check failed: {Message}", ex.Message);
            return Empty(now, "Couldn't reach GitHub. Check your internet connection.");
        }
    }

    private static UpdateStatus Empty(DateTime now, string error) =>
        new(CurrentVersion, null, false, null, null, null, null, null, null, null, now, error);

    /// <summary>The installer for this machine: Setup-x64/arm64 .exe on Windows, AppleSilicon/Intel .dmg on macOS.</summary>
    private static (string? Url, string? Name, long? Size) PickAsset(JsonElement release)
    {
        if (!release.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array) return default;
        var arm = RuntimeInformation.OSArchitecture == Architecture.Arm64;
        Func<string, bool> wanted = OperatingSystem.IsWindows()
            ? n => n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && n.Contains(arm ? "arm64" : "x64", StringComparison.OrdinalIgnoreCase)
            : OperatingSystem.IsMacOS()
                ? n => n.EndsWith(".dmg", StringComparison.OrdinalIgnoreCase) && n.Contains(arm ? "AppleSilicon" : "Intel", StringComparison.OrdinalIgnoreCase)
                : _ => false;
        foreach (var a in assets.EnumerateArray())
        {
            var name = a.Str("name") ?? "";
            if (wanted(name))
                return (a.Str("browser_download_url"), name, a.TryGetProperty("size", out var s) ? s.GetInt64() : null);
        }
        return default;
    }

    private static string ReadVersion()
    {
        var v = typeof(UpdateService).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? typeof(UpdateService).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";
        var plus = v.IndexOf('+'); // drop the "+<commit>" build metadata the SDK appends
        return plus >= 0 ? v[..plus] : v;
    }
}

/// <summary>Just enough SemVer to order "1.2.3", "1.2.3-beta.2" and "v1.3".</summary>
public static class SemVer
{
    public static int Compare(string? a, string? b)
    {
        var (ca, pa) = Split(a);
        var (cb, pb) = Split(b);
        for (var i = 0; i < 3; i++)
        {
            var d = ca[i].CompareTo(cb[i]);
            if (d != 0) return d;
        }
        if (pa is null) return pb is null ? 0 : 1;   // a release beats its own pre-release
        if (pb is null) return -1;
        var xa = pa.Split('.');
        var xb = pb.Split('.');
        for (var i = 0; i < Math.Min(xa.Length, xb.Length); i++)
        {
            var na = int.TryParse(xa[i], out var ia);
            var nb = int.TryParse(xb[i], out var ib);
            var d = na && nb ? ia.CompareTo(ib) : na ? -1 : nb ? 1 : string.CompareOrdinal(xa[i], xb[i]);
            if (d != 0) return d;
        }
        return xa.Length.CompareTo(xb.Length);
    }

    private static (int[] Core, string? Pre) Split(string? v)
    {
        v = (v ?? "").Trim().TrimStart('v', 'V');
        var plus = v.IndexOf('+');
        if (plus >= 0) v = v[..plus];
        var dash = v.IndexOf('-');
        var pre = dash >= 0 ? v[(dash + 1)..] : null;
        var core = (dash >= 0 ? v[..dash] : v).Split('.');
        var nums = new int[3];
        for (var i = 0; i < 3 && i < core.Length; i++) int.TryParse(core[i], out nums[i]);
        return (nums, pre);
    }
}

internal static class JsonExt
{
    public static string? Str(this JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
