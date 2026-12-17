using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using ShubhMatchManager.Data;
using ShubhMatchManager.Models;
using ShubhMatchManager.Services;
using Xunit;

namespace ShubhMatchManager.Tests;

public class DatabaseAndBackupTests : IDisposable
{
    private readonly string _tempDir;

    public DatabaseAndBackupTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"smm_db_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }
        catch (IOException) { }
    }

    private sealed class FileDbFactory(string dbPath) : IDbContextFactory<AppDbContext>
    {
        private readonly DbContextOptions<AppDbContext> _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite($"Data Source={dbPath}")
            .Options;

        public AppDbContext CreateDbContext() => new(_options);
    }

    [Fact]
    public void DatabaseInitializer_FreshSqliteFile_AppliesInitialMigrationAndSeedsData()
    {
        var dbPath = Path.Combine(_tempDir, "fresh.db3");
        var factory = new FileDbFactory(dbPath);

        using var db = factory.CreateDbContext();
        DatabaseInitializer.Initialize(db);

        Assert.Empty(db.Database.GetPendingMigrations());
        Assert.Contains(DatabaseInitializer.BaselineMigrationId, db.Database.GetAppliedMigrations());
        Assert.Equal(12, db.FeeCategories.Count());
        Assert.NotNull(db.AppSettings.Find(1));
    }

    [Fact]
    public void DatabaseInitializer_LegacyEnsureCreatedDb_StampsBaselineWithoutDataLoss()
    {
        var dbPath = Path.Combine(_tempDir, "legacy.db3");
        var factory = new FileDbFactory(dbPath);

        // Simulate a legacy installation created before EF migrations existed
        using (var legacyDb = factory.CreateDbContext())
        {
            legacyDb.Database.EnsureCreated();
            legacyDb.Profiles.Add(TestSqliteDb.MakeProfile("SM-M-0001", "Legacy Groom", Gender.Male));
            legacyDb.SaveChanges();
        }

        using (var conn = new SqliteConnection($"Data Source={dbPath};Pooling=False"))
        {
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='__EFMigrationsHistory';";
            Assert.Equal(0L, Convert.ToInt64(cmd.ExecuteScalar()));
        }

        // Now initialize through DatabaseInitializer (which runs Migrate)
        using (var migratedDb = factory.CreateDbContext())
        {
            DatabaseInitializer.Initialize(migratedDb);

            Assert.Empty(migratedDb.Database.GetPendingMigrations());
            Assert.Contains(DatabaseInitializer.BaselineMigrationId, migratedDb.Database.GetAppliedMigrations());
            var restored = migratedDb.Profiles.Single();
            Assert.Equal("Legacy Groom", restored.FullName);
        }
    }

    [Fact]
    public async Task BackupService_CreatePruneImportAndRejectInvalidBackups()
    {
        var dbPath = Path.Combine(_tempDir, "live.db3");
        var backupsDir = Path.Combine(_tempDir, "backups");
        var factory = new FileDbFactory(dbPath);

        await using (var db = factory.CreateDbContext())
        {
            DatabaseInitializer.Initialize(db);
            db.Profiles.Add(TestSqliteDb.MakeProfile("SM-M-0001", "Initial Groom", Gender.Male));
            await db.SaveChangesAsync();
        }

        var backupService = new BackupService(factory, dbPath, backupsDir);

        // Create 9 backups -> MaxBackupsToKeep = 7 prunes older files
        BackupItem? firstValidBackup = null;
        for (int i = 0; i < 9; i++)
        {
            var created = await backupService.CreateBackupAsync();
            Assert.NotNull(created);
            firstValidBackup ??= created;
        }

        var backups = await backupService.GetBackupsAsync();
        Assert.Equal(7, backups.Count);
        var snapshotBytes = await File.ReadAllBytesAsync(backups[0].FilePath);

        // Mutate live DB after backup
        await using (var db = factory.CreateDbContext())
        {
            db.Profiles.Add(TestSqliteDb.MakeProfile("SM-F-0001", "Later Bride", Gender.Female));
            await db.SaveChangesAsync();
            Assert.Equal(2, await db.Profiles.CountAsync());
        }

        // Reject invalid non-SQLite payload without overwriting live DB
        await using (var garbage = new MemoryStream(Encoding.UTF8.GetBytes("not a sqlite file")))
        {
            Assert.False(await backupService.ImportAndRestoreBackupAsync(garbage, "bad.db3"));
        }

        // Reject valid SQLite file from an unrelated schema (missing Profiles/AppSettings)
        var foreignDbPath = Path.Combine(_tempDir, "foreign.db3");
        await using (var conn = new SqliteConnection($"Data Source={foreignDbPath};Pooling=False"))
        {
            await conn.OpenAsync();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "CREATE TABLE Notes (Id INTEGER PRIMARY KEY, Body TEXT);";
            await cmd.ExecuteNonQueryAsync();
        }
        await using (var foreignStream = File.OpenRead(foreignDbPath))
        {
            Assert.False(await backupService.ImportAndRestoreBackupAsync(foreignStream, "foreign.db3"));
        }

        await using (var db = factory.CreateDbContext())
        {
            Assert.Equal(2, await db.Profiles.CountAsync());
        }

        // Import valid backup stream -> live DB rolls back to 1 profile
        await using (var validStream = new MemoryStream(snapshotBytes))
        {
            Assert.True(await backupService.ImportAndRestoreBackupAsync(validStream, "exported.db3"));
        }

        await using (var db = factory.CreateDbContext())
        {
            var profiles = await db.Profiles.ToListAsync();
            Assert.Single(profiles);
            Assert.Equal("Initial Groom", profiles[0].FullName);
        }
    }
}
