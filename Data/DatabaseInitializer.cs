using System.Data;
using System.Data.Common;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using ShubhMatchManager.Models;

namespace ShubhMatchManager.Data;

/// <summary>
/// Initializes and migrates the SQLite schema, transparently stamping the baseline
/// migration on legacy databases created earlier via <c>EnsureCreated</c>.
/// </summary>
public static class DatabaseInitializer
{
    public const string BaselineMigrationId = "20261217113556_InitialCreate";

    // Columns that joined the model while the schema was still built with EnsureCreated, so
    // databases and backups from those builds lack them. Nothing else missing is ours to guess.
    private static readonly (string Table, string Column, string Definition)[] LegacyColumns =
    [
        ("Profiles", "PhotoGalleryJson", "TEXT NULL"),
        ("Profiles", "IsDeleted", "INTEGER NOT NULL DEFAULT 0"),
    ];

    /// <summary>Brings the database up to the current schema and ensures the default settings row.</summary>
    /// <exception cref="InvalidDataException">
    /// A database without migration history does not match any schema this app can upgrade.
    /// </exception>
    public static void Initialize(AppDbContext db)
    {
        EnsureBaselineHistoryForLegacyDb(db);
        db.Database.Migrate();
        _ = db.Profiles.FirstOrDefault();
        EnsureDefaultSettings(db);
    }

    /// <summary>Verifies that every table and column mapped by the current model exists.</summary>
    /// <exception cref="InvalidDataException">The database lacks part of the schema.</exception>
    public static void VerifySchema(AppDbContext db)
    {
        var conn = db.Database.GetDbConnection();
        var shouldClose = conn.State != ConnectionState.Open;
        if (shouldClose) conn.Open();
        try
        {
            var missing = new List<string>();
            foreach (var table in db.Model.GetRelationalModel().Tables)
            {
                var present = ReadColumnNames(conn, table.Name);
                missing.AddRange(table.Columns
                    .Where(c => !present.Contains(c.Name))
                    .Select(c => $"{table.Name}.{c.Name}"));
            }

            if (missing.Count > 0)
                throw new InvalidDataException($"Database is missing: {string.Join(", ", missing)}.");
        }
        finally
        {
            if (shouldClose) conn.Close();
        }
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

            var baselineId = db.Database.GetMigrations().FirstOrDefault() ?? BaselineMigrationId;
            var applied = ReadAppliedMigrations(conn);
            // Once a later migration has run, EF owns the schema and the legacy gap cannot exist.
            if (applied.Any(id => id != baselineId)) return;

            var isUnstamped = applied.Count == 0;
            if (isUnstamped)
            {
                // Check before changing anything: stamping the baseline on a schema that does not
                // match it would leave the app running against columns that are not there.
                var unexplained = FindColumnsMissingFromBaseline(conn, baselineId)
                    .Where(m => !LegacyColumns.Any(l => l.Table == m.Table && l.Column == m.Column))
                    .Select(m => $"{m.Table}.{m.Column}")
                    .ToList();
                if (unexplained.Count > 0)
                    throw new InvalidDataException(
                        $"Database does not match the baseline schema (missing {string.Join(", ", unexplained)}).");
            }

            // Also repairs databases that earlier versions of this method stamped without looking.
            AddMissingLegacyColumns(conn);

            if (isUnstamped) StampBaseline(conn, baselineId);
        }
        finally
        {
            if (shouldClose) conn.Close();
        }
    }

    private static void AddMissingLegacyColumns(DbConnection conn)
    {
        foreach (var (table, column, definition) in LegacyColumns)
        {
            if (ReadColumnNames(conn, table).Contains(column)) continue;

            using var cmd = conn.CreateCommand();
            // Identifiers come from the constant list above, never from input.
            cmd.CommandText = $"""ALTER TABLE "{table}" ADD COLUMN "{column}" {definition};""";
            cmd.ExecuteNonQuery();
        }
    }

    private static List<(string Table, string Column)> FindColumnsMissingFromBaseline(DbConnection legacy, string baselineId)
    {
        // Build the baseline schema in memory instead of listing it by hand, so the comparison
        // stays correct when later migrations change the model.
        using var reference = new SqliteConnection("Data Source=:memory:");
        reference.Open();
        using var referenceDb = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseSqlite(reference).Options);
        referenceDb.GetService<IMigrator>().Migrate(baselineId);

        var missing = new List<(string Table, string Column)>();
        foreach (var table in ReadAppTableNames(reference))
        {
            var present = ReadColumnNames(legacy, table);
            missing.AddRange(ReadColumnNames(reference, table)
                .Where(column => !present.Contains(column))
                .Select(column => (table, column)));
        }

        return missing;
    }

    private static void StampBaseline(DbConnection conn, string baselineId)
    {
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

    private static List<string> ReadAppliedMigrations(DbConnection conn)
    {
        var applied = new List<string>();
        if (!TableExists(conn, "__EFMigrationsHistory")) return applied;

        using var cmd = conn.CreateCommand();
        cmd.CommandText = """SELECT "MigrationId" FROM "__EFMigrationsHistory";""";
        using var reader = cmd.ExecuteReader();
        while (reader.Read()) applied.Add(reader.GetString(0));
        return applied;
    }

    private static List<string> ReadAppTableNames(DbConnection conn)
    {
        var tables = new List<string>();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table';";
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            var name = reader.GetString(0);
            // SQLite's and EF's own bookkeeping tables are not part of the app schema.
            if (name.StartsWith("sqlite_", StringComparison.Ordinal) || name.StartsWith("__EF", StringComparison.Ordinal)) continue;
            tables.Add(name);
        }

        return tables;
    }

    private static HashSet<string> ReadColumnNames(DbConnection conn, string tableName)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT name FROM pragma_table_info(@table);";
        var p = cmd.CreateParameter();
        p.ParameterName = "@table";
        p.Value = tableName;
        cmd.Parameters.Add(p);

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var reader = cmd.ExecuteReader();
        while (reader.Read()) names.Add(reader.GetString(0));
        return names;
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
