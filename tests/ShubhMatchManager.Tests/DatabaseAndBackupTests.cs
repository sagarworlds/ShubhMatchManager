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

    internal sealed class FileDbFactory(string dbPath) : IDbContextFactory<AppDbContext>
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
    // ── Issue #64: a failed restore must leave the live database exactly as it was ──

    [Fact]
    public async Task ImportBackup_FromOlderSchema_RestoresAndAddsTheMissingColumns()
    {
        var (service, dbPath) = await CreateLiveDbAsync("Current Groom", "Current Bride");
        var oldBackup = await CreateLegacyDbAsync("old.db3", stampedByEarlierBuild: false, "Old Groom");

        await using (var stream = new MemoryStream(ReadDatabaseBytes(oldBackup)))
        {
            Assert.True(await service.ImportAndRestoreBackupAsync(stream, "old.db3"));
        }

        Assert.Equal(["Old Groom"], await ProfileNamesAsync(dbPath));
        await using var db = new FileDbFactory(dbPath).CreateDbContext();
        Assert.False((await db.Profiles.SingleAsync()).IsDeleted);
        Assert.Contains(DatabaseInitializer.BaselineMigrationId, db.Database.GetAppliedMigrations());
        AssertNoStagedFiles();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Restore_WhenBackupCannotBeUpgraded_LeavesLiveDatabaseUntouched(bool fromBackupList)
    {
        var (service, dbPath) = await CreateLiveDbAsync("Current Groom", "Current Bride");

        // Passes the header and table-name checks, but is not a schema this app can use.
        var lookalike = Path.Combine(_tempDir, "lookalike.db3");
        ExecuteSql(lookalike, "CREATE TABLE Profiles (Id INTEGER PRIMARY KEY); CREATE TABLE AppSettings (Id INTEGER PRIMARY KEY);");

        Assert.False(await RestoreAsync(service, lookalike, fromBackupList));

        Assert.Equal(["Current Bride", "Current Groom"], await ProfileNamesAsync(dbPath));
        AssertNoStagedFiles();
    }

    [Fact]
    public async Task ImportBackup_WithCorruptPages_IsRejectedAndLeavesLiveDatabaseUntouched()
    {
        var (service, dbPath) = await CreateLiveDbAsync("Current Groom", "Current Bride");

        var corrupt = Path.Combine(_tempDir, "corrupt.db3");
        await CreateDbAsync(corrupt, Enumerable.Range(1, 300).Select(i => $"Corrupt {i}").ToArray());
        var bytes = ReadDatabaseBytes(corrupt);
        // Damage the pages written last (profile rows), leaving the header and schema readable.
        new Random(64).NextBytes(bytes.AsSpan(bytes.Length - 3 * 4096));
        File.WriteAllBytes(corrupt, bytes);
        Assert.Equal(2L, ScalarSql(corrupt, "SELECT COUNT(*) FROM sqlite_master WHERE name IN ('Profiles', 'AppSettings');"));

        await using (var stream = File.OpenRead(corrupt))
        {
            Assert.False(await service.ImportAndRestoreBackupAsync(stream, "corrupt.db3"));
        }

        Assert.Equal(["Current Bride", "Current Groom"], await ProfileNamesAsync(dbPath));
        AssertNoStagedFiles();
    }

    [Fact]
    public async Task ImportBackup_WithDifferentPageSize_IntoWalDatabase_Restores()
    {
        // Installations created with EnsureCreated are in WAL mode, where SQLite cannot change the page size.
        var (service, dbPath) = await CreateLiveDbAsync("Current Groom");
        SqliteConnection.ClearAllPools();
        ExecuteSql(dbPath, "PRAGMA journal_mode = WAL;");
        var backup = Path.Combine(_tempDir, "small-pages.db3");
        await CreateDbAsync(backup, "Small Page Bride");
        SqliteConnection.ClearAllPools();
        ExecuteSql(backup, "PRAGMA journal_mode = DELETE; PRAGMA page_size = 1024; VACUUM;");
        Assert.Equal(1024L, ScalarSql(backup, "PRAGMA page_size;"));
        Assert.Equal("wal", TextSql(dbPath, "PRAGMA journal_mode;"));

        await using (var stream = File.OpenRead(backup))
        {
            Assert.True(await service.ImportAndRestoreBackupAsync(stream, "small-pages.db3"));
        }

        Assert.Equal(["Small Page Bride"], await ProfileNamesAsync(dbPath));
    }

    [Fact]
    public async Task ImportBackup_WhenLiveDatabaseIsDamaged_RestoresAndKeepsTheDamagedFile()
    {
        var (service, dbPath) = await CreateLiveDbAsync("Current Groom");
        var backup = Path.Combine(_tempDir, "good.db3");
        await CreateDbAsync(backup, "Backed Up Bride");
        var bytes = ReadDatabaseBytes(backup);

        File.Delete(dbPath + "-wal");
        File.Delete(dbPath + "-shm");
        File.WriteAllText(dbPath, "this is no longer a database");

        await using (var stream = new MemoryStream(bytes))
        {
            Assert.True(await service.ImportAndRestoreBackupAsync(stream, "good.db3"));
        }

        Assert.Equal(["Backed Up Bride"], await ProfileNamesAsync(dbPath));
        var aside = Assert.Single(Directory.GetFiles(_tempDir, "live.db3.damaged-*"));
        Assert.Equal("this is no longer a database", File.ReadAllText(aside));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DatabaseInitializer_LegacyDbWithoutLaterColumns_AddsThemAndKeepsData(bool stampedByEarlierBuild)
    {
        var path = await CreateLegacyDbAsync("upgrade.db3", stampedByEarlierBuild, "Legacy Groom");

        await using var db = new FileDbFactory(path).CreateDbContext();
        DatabaseInitializer.Initialize(db);

        DatabaseInitializer.VerifySchema(db);
        var profile = await db.Profiles.SingleAsync();
        Assert.Equal("Legacy Groom", profile.FullName);
        Assert.False(profile.IsDeleted);
    }

    [Fact]
    public async Task DatabaseInitializer_UnrecognisedSchema_ThrowsWithoutStampingOrAlteringIt()
    {
        var path = await CreateLegacyDbAsync("unknown.db3", stampedByEarlierBuild: false, "Legacy Groom");
        ExecuteSql(path, "ALTER TABLE Profiles DROP COLUMN Caste;");

        await using var db = new FileDbFactory(path).CreateDbContext();
        var error = Assert.Throws<InvalidDataException>(() => DatabaseInitializer.Initialize(db));

        Assert.Contains("Profiles.Caste", error.Message);
        Assert.Equal(0L, ScalarSql(path, "SELECT COUNT(*) FROM sqlite_master WHERE name = '__EFMigrationsHistory';"));
        Assert.Equal(0L, ScalarSql(path, "SELECT COUNT(*) FROM pragma_table_info('Profiles') WHERE name = 'IsDeleted';"));
    }

    private async Task<(BackupService Service, string DbPath)> CreateLiveDbAsync(params string[] profileNames)
    {
        var dbPath = Path.Combine(_tempDir, "live.db3");
        await CreateDbAsync(dbPath, profileNames);
        var service = new BackupService(new FileDbFactory(dbPath), dbPath, Path.Combine(_tempDir, "backups"));
        return (service, dbPath);
    }

    private static async Task CreateDbAsync(string path, params string[] profileNames)
    {
        await using var db = new FileDbFactory(path).CreateDbContext();
        DatabaseInitializer.Initialize(db);
        db.Profiles.AddRange(profileNames.Select((name, i) => TestSqliteDb.MakeProfile($"SM-M-{i + 1:D4}", name, Gender.Male)));
        await db.SaveChangesAsync();
    }

    // A database as the first builds made it: EnsureCreated, before PhotoGalleryJson and IsDeleted.
    // Some were later stamped with the baseline migration although the columns were still missing.
    private async Task<string> CreateLegacyDbAsync(string fileName, bool stampedByEarlierBuild, string profileName)
    {
        var path = Path.Combine(_tempDir, fileName);
        await using (var db = new FileDbFactory(path).CreateDbContext())
        {
            db.Database.EnsureCreated();
            db.Profiles.Add(TestSqliteDb.MakeProfile("SM-M-0001", profileName, Gender.Male));
            await db.SaveChangesAsync();
        }

        SqliteConnection.ClearAllPools();
        ExecuteSql(path, "ALTER TABLE Profiles DROP COLUMN IsDeleted; ALTER TABLE Profiles DROP COLUMN PhotoGalleryJson;");
        if (stampedByEarlierBuild)
        {
            ExecuteSql(path, $"""
                CREATE TABLE "__EFMigrationsHistory" ("MigrationId" TEXT NOT NULL PRIMARY KEY, "ProductVersion" TEXT NOT NULL);
                INSERT INTO "__EFMigrationsHistory" VALUES ('{DatabaseInitializer.BaselineMigrationId}', '9.0.7');
                """);
        }

        return path;
    }

    private static async Task<bool> RestoreAsync(BackupService service, string backupPath, bool fromBackupList)
    {
        if (fromBackupList) return await service.RestoreBackupAsync(backupPath);

        await using var stream = File.OpenRead(backupPath);
        return await service.ImportAndRestoreBackupAsync(stream, Path.GetFileName(backupPath));
    }

    // Pooled connections would otherwise keep recent writes in the -wal file.
    private static byte[] ReadDatabaseBytes(string path)
    {
        SqliteConnection.ClearAllPools();
        return File.ReadAllBytes(path);
    }

    private static async Task<List<string>> ProfileNamesAsync(string path)
    {
        await using var db = new FileDbFactory(path).CreateDbContext();
        return await db.Profiles.Select(p => p.FullName).OrderBy(n => n).ToListAsync();
    }

    private static void ExecuteSql(string path, string sql)
    {
        using var conn = new SqliteConnection($"Data Source={path};Pooling=False");
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    private static long ScalarSql(string path, string sql)
    {
        using var conn = new SqliteConnection($"Data Source={path};Pooling=False");
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        return Convert.ToInt64(cmd.ExecuteScalar());
    }

    private static string TextSql(string path, string sql)
    {
        using var conn = new SqliteConnection($"Data Source={path};Pooling=False");
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        return Convert.ToString(cmd.ExecuteScalar()) ?? string.Empty;
    }

    private void AssertNoStagedFiles() => Assert.Empty(Directory.GetFiles(_tempDir, "*.restore.tmp*"));

}
