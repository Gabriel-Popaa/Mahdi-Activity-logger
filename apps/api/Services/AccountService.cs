using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ActivityLogger.Api.Services;

/// <summary>Where the API keeps its files (the folder that holds activity.db).</summary>
public sealed record AppPaths(string DataDirectory);

/// <summary>The Google profile of the person signed in on this device. Stored in account.json.</summary>
public sealed record AccountProfile(
    string Sub,
    string? Name,
    string? GivenName,
    string? Email,
    bool EmailVerified,
    string? Picture,
    string? Locale,
    DateTime SignedInAt);

/// <summary>What the dashboard gets from GET /api/account.</summary>
public sealed record AccountDto(
    bool Configured,
    bool SignedIn,
    string? Name,
    string? GivenName,
    string? Email,
    bool EmailVerified,
    string? AvatarUrl,
    DateTime? SignedInAt);

/// <summary>
/// "Sign in with Google" for this device, as a desktop OAuth client: the system browser opens Google,
/// Google redirects back to http://127.0.0.1:&lt;port&gt;/auth/google/callback, and we exchange the code
/// (with PKCE) for the user's OpenID profile. Only the profile is kept, on this computer; Google
/// tokens are used once and thrown away. No server outside this machine is involved.
///
/// Client credentials, first match wins:
///   Google:ClientId / Google:ClientSecret in appsettings.json or env (Google__ClientId, Google__ClientSecret),
///   or the client JSON downloaded from Google Cloud saved as &lt;data dir&gt;/google-oauth.json.
/// </summary>
public sealed class AccountService(
    IHttpClientFactory httpFactory, IConfiguration config, AppPaths paths, ILogger<AccountService> log)
{
    private const string AuthEndpoint = "https://accounts.google.com/o/oauth2/v2/auth";
    private const string TokenEndpoint = "https://oauth2.googleapis.com/token";
    private const string UserInfoEndpoint = "https://openidconnect.googleapis.com/v1/userinfo";
    private static readonly TimeSpan LoginTimeout = TimeSpan.FromMinutes(10);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private sealed record PendingLogin(string Verifier, string RedirectUri, DateTime Started);
    private readonly ConcurrentDictionary<string, PendingLogin> _pending = new();
    private readonly object _fileGate = new();
    private AccountProfile? _profile;
    private bool _loaded;

    private string ProfileFile => Path.Combine(paths.DataDirectory, "account.json");
    private string AvatarFile => Path.Combine(paths.DataDirectory, "account-avatar");

    public bool Configured => Credentials() is not null;

    public AccountDto Describe()
    {
        var p = Load();
        return p is null
            ? new AccountDto(Configured, false, null, null, null, false, null, null)
            : new AccountDto(Configured, true, p.Name, p.GivenName, p.Email, p.EmailVerified,
                File.Exists(AvatarFile) ? $"/api/account/avatar?v={p.SignedInAt.Ticks}" : p.Picture, p.SignedInAt);
    }

    /// <summary>The Google sign-in URL to send the browser to, or null when no OAuth client is configured.</summary>
    public string? BeginLogin(int port)
    {
        if (Credentials() is not { } creds) return null;
        foreach (var (k, v) in _pending)
            if (DateTime.UtcNow - v.Started > LoginTimeout) _pending.TryRemove(k, out _);

        var verifier = RandomToken(48);
        var state = RandomToken(24);
        var redirect = $"http://127.0.0.1:{port}/auth/google/callback";
        _pending[state] = new PendingLogin(verifier, redirect, DateTime.UtcNow);

        var challenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        var query = new Dictionary<string, string>
        {
            ["client_id"] = creds.ClientId,
            ["redirect_uri"] = redirect,
            ["response_type"] = "code",
            ["scope"] = "openid email profile",
            ["code_challenge"] = challenge,
            ["code_challenge_method"] = "S256",
            ["state"] = state,
            ["prompt"] = "select_account",
        };
        return AuthEndpoint + "?" + string.Join("&", query.Select(kv => $"{kv.Key}={Uri.EscapeDataString(kv.Value)}"));
    }

    /// <summary>Finishes a sign-in started by <see cref="BeginLogin"/>. Returns the profile, or an error for the user.</summary>
    public async Task<(AccountProfile? Profile, string? Error)> CompleteLoginAsync(
        string? code, string? state, string? error, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(state) || !_pending.TryRemove(state, out var pending) ||
            DateTime.UtcNow - pending.Started > LoginTimeout)
            return (null, "This sign-in link has expired. Start again from Activity Logger.");
        if (!string.IsNullOrEmpty(error))
            return (null, error == "access_denied" ? "Sign-in was cancelled." : $"Google returned an error: {error}.");
        if (string.IsNullOrEmpty(code) || Credentials() is not { } creds)
            return (null, "Google sign-in is not set up on this device.");

        try
        {
            var http = httpFactory.CreateClient("google");
            using var tokenRes = await http.PostAsync(TokenEndpoint, new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["code"] = code,
                ["client_id"] = creds.ClientId,
                ["client_secret"] = creds.ClientSecret ?? "",
                ["redirect_uri"] = pending.RedirectUri,
                ["grant_type"] = "authorization_code",
                ["code_verifier"] = pending.Verifier,
            }), ct);
            var tokenBody = await tokenRes.Content.ReadAsStringAsync(ct);
            if (!tokenRes.IsSuccessStatusCode)
            {
                log.LogWarning("Google token exchange failed: {Status} {Body}", (int)tokenRes.StatusCode, tokenBody);
                return (null, "Google didn't accept the sign-in. Check the OAuth client ID and secret.");
            }
            var accessToken = JsonDocument.Parse(tokenBody).RootElement.Str("access_token");
            if (accessToken is null) return (null, "Google didn't send an access token.");

            using var infoReq = new HttpRequestMessage(HttpMethod.Get, UserInfoEndpoint);
            infoReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            using var infoRes = await http.SendAsync(infoReq, ct);
            if (!infoRes.IsSuccessStatusCode) return (null, "Couldn't read your Google profile.");
            var info = JsonDocument.Parse(await infoRes.Content.ReadAsStringAsync(ct)).RootElement;

            var profile = new AccountProfile(
                info.Str("sub") ?? "",
                info.Str("name"),
                info.Str("given_name"),
                info.Str("email"),
                info.TryGetProperty("email_verified", out var ev) && ev.ValueKind == JsonValueKind.True,
                info.Str("picture"),
                info.Str("locale"),
                DateTime.UtcNow);
            if (profile.Sub.Length == 0) return (null, "Google sent an empty profile.");

            await SaveAvatarAsync(http, profile.Picture, ct);
            Save(profile);
            return (profile, null);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            log.LogWarning("Google sign-in failed: {Message}", ex.Message);
            return (null, "Couldn't reach Google. Check your internet connection and try again.");
        }
    }

    public void SignOut()
    {
        lock (_fileGate)
        {
            _profile = null;
            _loaded = true;
            File.Delete(ProfileFile);
            File.Delete(AvatarFile);
        }
    }

    /// <summary>The cached profile photo, so it also shows offline.</summary>
    public (byte[] Bytes, string ContentType)? Avatar()
    {
        lock (_fileGate)
        {
            if (!File.Exists(AvatarFile)) return null;
            var bytes = File.ReadAllBytes(AvatarFile);
            var type = bytes is [0x89, 0x50, ..] ? "image/png" : bytes is [0x52, 0x49, 0x46, 0x46, ..] ? "image/webp" : "image/jpeg";
            return (bytes, type);
        }
    }

    private AccountProfile? Load()
    {
        lock (_fileGate)
        {
            if (_loaded) return _profile;
            _loaded = true;
            try
            {
                if (File.Exists(ProfileFile))
                    _profile = JsonSerializer.Deserialize<AccountProfile>(File.ReadAllText(ProfileFile), Json);
            }
            catch (Exception ex) when (ex is JsonException or IOException)
            {
                log.LogWarning("Ignoring unreadable {File}: {Message}", ProfileFile, ex.Message);
            }
            return _profile;
        }
    }

    private void Save(AccountProfile profile)
    {
        lock (_fileGate)
        {
            WritePrivate(ProfileFile, Encoding.UTF8.GetBytes(JsonSerializer.Serialize(profile, Json)));
            _profile = profile;
            _loaded = true;
        }
    }

    private async Task SaveAvatarAsync(HttpClient http, string? url, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(url) || !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return;
        try
        {
            // Google photo URLs end in "=s96-c"; ask for a sharper one.
            var sharp = System.Text.RegularExpressions.Regex.Replace(url, @"=s\d+-c$", "=s256-c");
            var bytes = await http.GetByteArrayAsync(sharp, ct);
            if (bytes.Length is > 0 and < 2_000_000) lock (_fileGate) WritePrivate(AvatarFile, bytes);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            log.LogInformation("Couldn't download the profile photo: {Message}", ex.Message);
        }
    }

    private static void WritePrivate(string path, byte[] bytes)
    {
        File.WriteAllBytes(path, bytes);
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

    private sealed record ClientCredentials(string ClientId, string? ClientSecret);

    private sealed class GoogleClientFile
    {
        [JsonPropertyName("installed")] public GoogleClient? Installed { get; set; }
        [JsonPropertyName("web")] public GoogleClient? Web { get; set; }
    }

    private sealed class GoogleClient
    {
        [JsonPropertyName("client_id")] public string? ClientId { get; set; }
        [JsonPropertyName("client_secret")] public string? ClientSecret { get; set; }
    }

    private ClientCredentials? Credentials()
    {
        if (config["Google:ClientId"] is { Length: > 0 } id) return new(id, config["Google:ClientSecret"]);
        var file = Path.Combine(paths.DataDirectory, "google-oauth.json");
        if (!File.Exists(file)) return null;
        try
        {
            var parsed = JsonSerializer.Deserialize<GoogleClientFile>(File.ReadAllText(file));
            var c = parsed?.Installed ?? parsed?.Web;
            return c?.ClientId is { Length: > 0 } cid ? new(cid, c.ClientSecret) : null;
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            log.LogWarning("Ignoring unreadable {File}: {Message}", file, ex.Message);
            return null;
        }
    }

    private static string RandomToken(int bytes) => Base64Url(RandomNumberGenerator.GetBytes(bytes));

    private static string Base64Url(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
