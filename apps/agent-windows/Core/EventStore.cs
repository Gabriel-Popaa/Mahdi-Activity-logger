using System.Text.Json;
using ActivityLogger.Contracts;
using Microsoft.Data.Sqlite;

namespace ActivityLogger.Agent;

/// <summary>Local, offline-first SQLite store (agent.db). <c>synced</c> marks what the API already has.</summary>
public sealed class EventStore : IDisposable
{
    private readonly SqliteConnection _db;
    private readonly object _gate = new();

    public string FilePath { get; }

    public EventStore(string path)
    {
        FilePath = path;
        _db = new SqliteConnection($"Data Source={path}");
        _db.Open();
        Exec("PRAGMA journal_mode=WAL;");
        Exec("""
            CREATE TABLE IF NOT EXISTS events (
                id TEXT PRIMARY KEY,
                type TEXT NOT NULL,
                ts TEXT NOT NULL,
                app TEXT, bundle_id TEXT, title TEXT, path TEXT,
                duration_ms INTEGER,
                detail TEXT,
                synced INTEGER NOT NULL DEFAULT 0
            );
            CREATE INDEX IF NOT EXISTS idx_events_sync ON events(synced, ts);
            CREATE INDEX IF NOT EXISTS idx_events_ts ON events(ts);
            """);
    }

    public void Insert(AgentEvent e)
    {
        lock (_gate)
        {
            using var cmd = _db.CreateCommand();
            cmd.CommandText = """
                INSERT OR IGNORE INTO events (id, type, ts, app, bundle_id, title, path, duration_ms, detail)
                VALUES ($id, $type, $ts, $app, $bundle, $title, $path, $dur, $detail)
                """;
            cmd.Parameters.AddWithValue("$id", e.Id.ToString());
            cmd.Parameters.AddWithValue("$type", e.Type);
            cmd.Parameters.AddWithValue("$ts", e.Timestamp.ToUniversalTime().ToString("O"));
            cmd.Parameters.AddWithValue("$app", (object?)e.App ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$bundle", (object?)e.BundleId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$title", (object?)e.Title ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$path", (object?)e.Path ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$dur", (object?)e.DurationMs ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$detail", (object?)e.DetailJson ?? DBNull.Value);
            cmd.ExecuteNonQuery();
        }
    }

    public List<IngestEvent> Unsynced(int limit)
    {
        lock (_gate)
        {
            using var cmd = _db.CreateCommand();
            cmd.CommandText = """
                SELECT id, type, ts, app, bundle_id, title, path, duration_ms, detail
                FROM events WHERE synced = 0 ORDER BY ts LIMIT $limit
                """;
            cmd.Parameters.AddWithValue("$limit", limit);
            using var r = cmd.ExecuteReader();
            var list = new List<IngestEvent>();
            while (r.Read())
            {
                JsonElement? detail = null;
                if (!r.IsDBNull(8))
                {
                    using var doc = JsonDocument.Parse(r.GetString(8));
                    detail = doc.RootElement.Clone();
                }
                list.Add(new IngestEvent(
                    Guid.Parse(r.GetString(0)), r.GetString(1),
                    DateTime.Parse(r.GetString(2), null, System.Globalization.DateTimeStyles.RoundtripKind),
                    Str(r, 3), Str(r, 4), Str(r, 5), Str(r, 6),
                    r.IsDBNull(7) ? null : r.GetInt64(7), detail));
            }
            return list;
        }
    }

    public void MarkSynced(IEnumerable<Guid> ids)
    {
        lock (_gate)
        {
            using var tx = _db.BeginTransaction();
            using var cmd = _db.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = "UPDATE events SET synced = 1 WHERE id = $id";
            var p = cmd.Parameters.Add("$id", SqliteType.Text);
            foreach (var id in ids)
            {
                p.Value = id.ToString();
                cmd.ExecuteNonQuery();
            }
            tx.Commit();
        }
    }

    public long CountSince(DateTime utc) =>
        Scalar("SELECT COUNT(*) FROM events WHERE ts >= $since", ("$since", utc.ToString("O")));

    public long PendingCount() => Scalar("SELECT COUNT(*) FROM events WHERE synced = 0");

    private long Scalar(string sql, params (string Name, object Value)[] args)
    {
        lock (_gate)
        {
            using var cmd = _db.CreateCommand();
            cmd.CommandText = sql;
            foreach (var (n, v) in args) cmd.Parameters.AddWithValue(n, v);
            return Convert.ToInt64(cmd.ExecuteScalar());
        }
    }

    private void Exec(string sql)
    {
        using var cmd = _db.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    private static string? Str(SqliteDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);

    public void Dispose() => _db.Dispose();
}
