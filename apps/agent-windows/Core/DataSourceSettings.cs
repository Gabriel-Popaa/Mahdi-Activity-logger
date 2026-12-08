using System.Text.Json;
using System.Text.Json.Nodes;

namespace ActivityLogger.Agent;

/// <summary>
/// The data-source switches from the Settings page, stored in agent-settings.json next to the other
/// agent settings (camelCase keys, other keys left untouched). Saving raises <see cref="AgentConfig.SettingsChanged"/>.
/// </summary>
public static class DataSourceSettings
{
    /// <summary>Key → default. Keep in sync with apps/web/src/components/views/Settings.tsx and the macOS agent.</summary>
    public static readonly IReadOnlyDictionary<string, object> Defaults = new Dictionary<string, object>
    {
        ["collectSystemMetrics"] = true,
        ["collectTerminal"] = false,
        ["collectNetwork"] = false,
        ["collectExtensions"] = true,
        ["redactTerminal"] = true,
        ["metricsIntervalSeconds"] = 10,
        ["networkIntervalSeconds"] = 30,
    };

    private static readonly object Gate = new();
    private static string FilePath => Path.Combine(AgentConfig.DataDirectory, "agent-settings.json");

    /// <summary>Current values, defaults filled in.</summary>
    public static Dictionary<string, object> Current()
    {
        var file = Read();
        var result = new Dictionary<string, object>();
        foreach (var (key, fallback) in Defaults)
        {
            var node = file[key];
            result[key] = fallback switch
            {
                bool b => node is JsonValue v && v.TryGetValue<bool>(out var x) ? x : b,
                int i => node is JsonValue v && v.TryGetValue<int>(out var x) ? x : i,
                _ => fallback,
            };
        }
        return result;
    }

    /// <summary>Saves one value from the page. Unknown keys and wrong types are ignored.</summary>
    public static bool Set(string key, JsonElement value)
    {
        if (!Defaults.TryGetValue(key, out var fallback)) return false;
        JsonNode? node = (fallback, value.ValueKind) switch
        {
            (bool, JsonValueKind.True or JsonValueKind.False) => JsonValue.Create(value.GetBoolean()),
            (int, JsonValueKind.Number) when value.TryGetInt32(out var n) => JsonValue.Create(Math.Max(1, n)),
            _ => null,
        };
        if (node is null) return false;

        lock (Gate)
        {
            var file = Read();
            file[key] = node;
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, file.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            File.Move(tmp, FilePath, overwrite: true);
        }
        AgentConfig.NotifySettingsChanged();
        return true;
    }

    private static JsonObject Read()
    {
        lock (Gate)
        {
            try
            {
                if (File.Exists(FilePath) &&
                    JsonNode.Parse(File.ReadAllText(FilePath), documentOptions: new JsonDocumentOptions
                        { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }) is JsonObject o)
                    return o;
            }
            catch (Exception ex) when (ex is JsonException or IOException)
            {
                Log.Write($"agent-settings.json: {ex.Message}");
            }
            return new JsonObject();
        }
    }
}
