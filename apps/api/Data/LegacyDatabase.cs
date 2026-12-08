using Microsoft.EntityFrameworkCore;

namespace ActivityLogger.Api.Data;

/// <summary>
/// v0.1 created the database with EnsureCreated(), which leaves no migrations history.
/// Bring such a database up to the InitialCreate schema and mark that migration as applied,
/// so Migrate() can take over without trying to recreate existing tables.
/// </summary>
public static class LegacyDatabase
{
    private const string InitialMigration = "20261208113947_InitialCreate";

    public static void Baseline(AppDbContext db, ILogger logger)
    {
        var conn = db.Database.GetDbConnection();
        conn.Open();
        try
        {
            if (!Exists(conn, "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='Events'") ||
                Exists(conn, "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='__EFMigrationsHistory'"))
                return;

            logger.LogInformation("Upgrading a v0.1 database to migrations ({Migration})", InitialMigration);
            using var tx = conn.BeginTransaction();
            if (!Exists(conn, "SELECT COUNT(*) FROM pragma_table_info('Devices') WHERE name='Platform'"))
                Exec(conn, "ALTER TABLE \"Devices\" ADD COLUMN \"Platform\" TEXT NULL");
            Exec(conn, """
                CREATE TABLE "__EFMigrationsHistory" (
                    "MigrationId" TEXT NOT NULL CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY,
                    "ProductVersion" TEXT NOT NULL)
                """);
            Exec(conn, $"INSERT INTO \"__EFMigrationsHistory\" VALUES ('{InitialMigration}', '10.0.15')");
            tx.Commit();
        }
        finally
        {
            conn.Close();
        }
    }

    private static bool Exists(System.Data.Common.DbConnection conn, string sql)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        return Convert.ToInt64(cmd.ExecuteScalar()) > 0;
    }

    private static void Exec(System.Data.Common.DbConnection conn, string sql)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }
}
