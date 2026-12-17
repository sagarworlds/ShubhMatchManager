using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using ShubhMatchManager.Models;

namespace ShubhMatchManager.Data;

/// <summary>
/// Initializes and migrates the SQLite schema, transparently stamping the baseline
/// migration on legacy databases created earlier via <c>EnsureCreated</c>.
/// </summary>
public static class DatabaseInitializer
{
    public const string BaselineMigrationId = "20261217113556_InitialCreate";

    public static void Initialize(AppDbContext db)
    {
        EnsureBaselineHistoryForLegacyDb(db);
        db.Database.Migrate();
        _ = db.Profiles.FirstOrDefault();
        EnsureDefaultSettings(db);
    }

    private static void EnsureBaselineHistoryForLegacyDb(AppDbContext db)
    {
        if (!db.Database.IsSqlite()) return;

        var conn = db.Database.GetDbConnection();
        var shouldClose = conn.State != ConnectionState.Open;
        if (shouldClose) conn.Open();
        try
        {
            if (!TableExists(conn, "Profiles")) return;
            if (TableExists(conn, "__EFMigrationsHistory") && HasAppliedMigrations(conn)) return;

            var baselineId = db.Database.GetMigrations().FirstOrDefault() ?? BaselineMigrationId;
            var productVersion = typeof(DbContext).Assembly.GetName().Version?.ToString(3) ?? "9.0.7";

            using var createCmd = conn.CreateCommand();
            createCmd.CommandText = """
                CREATE TABLE IF NOT EXISTS "__EFMigrationsHistory" (
                    "MigrationId" TEXT NOT NULL CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY,
                    "ProductVersion" TEXT NOT NULL
                );
                """;
            createCmd.ExecuteNonQuery();

            using var insertCmd = conn.CreateCommand();
            insertCmd.CommandText = """
                INSERT OR IGNORE INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
                VALUES (@migrationId, @productVersion);
                """;

            var migrationParam = insertCmd.CreateParameter();
            migrationParam.ParameterName = "@migrationId";
            migrationParam.Value = baselineId;
            insertCmd.Parameters.Add(migrationParam);

            var versionParam = insertCmd.CreateParameter();
            versionParam.ParameterName = "@productVersion";
            versionParam.Value = productVersion;
            insertCmd.Parameters.Add(versionParam);

            insertCmd.ExecuteNonQuery();
        }
        finally
        {
            if (shouldClose) conn.Close();
        }
    }

    private static bool TableExists(DbConnection conn, string tableName)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = @name;";
        var p = cmd.CreateParameter();
        p.ParameterName = "@name";
        p.Value = tableName;
        cmd.Parameters.Add(p);
        return Convert.ToInt64(cmd.ExecuteScalar()) > 0;
    }

    private static bool HasAppliedMigrations(DbConnection conn)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """SELECT COUNT(*) FROM "__EFMigrationsHistory";""";
        return Convert.ToInt64(cmd.ExecuteScalar()) > 0;
    }

    public static void EnsureDefaultSettings(AppDbContext db)
    {
        if (db.AppSettings.Find(1) is not null) return;

        db.AppSettings.Add(new AppSettings
        {
            Id = 1,
            BrokerName = string.Empty,
            BusinessName = "Shubh Match Manager",
            PreferredLanguage = "mr",
            ThemePreference = ThemePreference.System,
            IsPinEnabled = false,
            IsBiometricEnabled = false,
            CreatedAt = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            UpdatedAt = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc)
        });
        db.SaveChanges();
    }
}
