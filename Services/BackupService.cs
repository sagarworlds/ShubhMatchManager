using Microsoft.Data.Sqlite;
using ShubhMatchManager.Data;
using ShubhMatchManager.Helpers;

namespace ShubhMatchManager.Services;

public record BackupItem(string FileName, string FilePath, long FileSizeBytes, DateTime CreatedAt);

public interface IBackupService
{
    Task<BackupItem?> CreateBackupAsync();
    Task<List<BackupItem>> GetBackupsAsync();
    Task<bool> RestoreBackupAsync(string backupFilePath);
    Task<bool> ImportAndRestoreBackupAsync(Stream sourceStream, string? sourceFileName = null);
    Task<bool> DeleteBackupAsync(string backupFilePath);
}

public class BackupService : IBackupService
{
    private const int MaxBackupsToKeep = 7;

    private readonly IDbContextFactory<AppDbContext> _factory;
    private readonly SemaphoreSlim _ioLock = new(1, 1);
    private readonly string? _dbPathOverride;
    private readonly string? _backupsFolderOverride;

    public BackupService(IDbContextFactory<AppDbContext> factory)
        : this(factory, dbPath: null, backupsFolder: null) { }

    internal BackupService(IDbContextFactory<AppDbContext> factory, string? dbPath, string? backupsFolder)
    {
        _factory = factory;
        _dbPathOverride = dbPath;
        _backupsFolderOverride = backupsFolder;
    }

    private string GetDbPath() => _dbPathOverride ?? Constants.GetDbPath();
    private string GetBackupsFolder() => _backupsFolderOverride ?? Path.Combine(FileSystem.AppDataDirectory, "backups");

    public async Task<BackupItem?> CreateBackupAsync()
    {
        await _ioLock.WaitAsync();
        try
        {
            var backupsFolder = GetBackupsFolder();
            Directory.CreateDirectory(backupsFolder);

            var dbPath = GetDbPath();
            if (!File.Exists(dbPath)) return null;

            var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss_fff");
            var destPath = Path.Combine(backupsFolder, $"shubhmatch_backup_{timestamp}.db3");
            var counter = 1;
            while (File.Exists(destPath))
            {
                destPath = Path.Combine(backupsFolder, $"shubhmatch_backup_{timestamp}_{counter++}.db3");
            }

            // VACUUM INTO produces a consistent, WAL-merged snapshot through SQLite itself.
            // A raw File.Copy of the live file can capture a torn file if a write lands
            // mid-copy. The path is passed as a parameter (VACUUM INTO accepts an expression).
            await using var db = _factory.CreateDbContext();
            await db.Database.ExecuteSqlAsync($"VACUUM INTO {destPath}");

            var fi = new FileInfo(destPath);

            // Update last backup date in AppSettings
            var settings = await db.AppSettings.FindAsync(1);
            if (settings != null)
            {
                settings.LastBackupDate = DateTime.UtcNow;
                await db.SaveChangesAsync();
            }

            PruneOldBackups(backupsFolder);

            return new BackupItem(fi.Name, fi.FullName, fi.Length, fi.CreationTime);
        }
        catch (Exception ex) when (ex is SqliteException or DbUpdateException or IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Debug.WriteLine($"CreateBackupAsync failed: {ex}");
            return null;
        }
        finally
        {
            _ioLock.Release();
        }
    }

    private static void PruneOldBackups(string backupsFolder)
    {
        try
        {
            if (!Directory.Exists(backupsFolder)) return;

            var backups = new DirectoryInfo(backupsFolder)
                .GetFiles("*.db3")
                .OrderByDescending(f => f.CreationTimeUtc)
                .ThenByDescending(f => f.Name, StringComparer.Ordinal)
                .Skip(MaxBackupsToKeep);

            foreach (var old in backups)
            {
                try
                {
                    old.Delete();
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    System.Diagnostics.Debug.WriteLine($"PruneOldBackups failed for '{old.Name}': {ex.Message}");
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Debug.WriteLine($"PruneOldBackups scan failed: {ex.Message}");
        }
    }

    public Task<List<BackupItem>> GetBackupsAsync()
    {
        var backupsFolder = GetBackupsFolder();
        return Task.Run(() =>
        {
            var list = new List<BackupItem>();
            if (!Directory.Exists(backupsFolder)) return list;

            var files = Directory.GetFiles(backupsFolder, "*.db3");
            foreach (var f in files)
            {
                var fi = new FileInfo(f);
                list.Add(new BackupItem(fi.Name, fi.FullName, fi.Length, fi.CreationTime));
            }

            return list.OrderByDescending(x => x.CreatedAt).ToList();
        });
    }

    public async Task<bool> RestoreBackupAsync(string backupFilePath)
    {
        await _ioLock.WaitAsync();
        try
        {
            if (!File.Exists(backupFilePath)) return false;

            var dbPath = GetDbPath();
            var tempPath = dbPath + ".restore.tmp";

            // Stage the backup next to the live DB first so a failed/partial copy never
            // touches the live file, and the final swap is a same-volume move.
            await Task.Run(() => File.Copy(backupFilePath, tempPath, overwrite: true));
            return await RestoreFromStagedFileAsync(tempPath, dbPath, backupFilePath);
        }
        catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Debug.WriteLine($"RestoreBackupAsync failed for '{backupFilePath}': {ex}");
            return false;
        }
        finally
        {
            _ioLock.Release();
        }
    }

    public async Task<bool> ImportAndRestoreBackupAsync(Stream sourceStream, string? sourceFileName = null)
    {
        if (sourceStream is null) return false;

        await _ioLock.WaitAsync();
        var dbPath = GetDbPath();
        var tempPath = dbPath + ".restore.tmp";
        try
        {
            var dbDir = Path.GetDirectoryName(dbPath);
            if (!string.IsNullOrWhiteSpace(dbDir))
                Directory.CreateDirectory(dbDir);

            await using (var fs = File.Create(tempPath))
            {
                await sourceStream.CopyToAsync(fs);
            }

            return await RestoreFromStagedFileAsync(tempPath, dbPath, sourceFileName ?? "imported backup");
        }
        catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Debug.WriteLine($"ImportAndRestoreBackupAsync failed for '{sourceFileName}': {ex}");
            TryDeleteFile(tempPath);
            return false;
        }
        finally
        {
            _ioLock.Release();
        }
    }

    private async Task<bool> RestoreFromStagedFileAsync(string tempPath, string dbPath, string sourceLabel)
    {
        if (!await Task.Run(() => IsValidBackupDatabase(tempPath)))
        {
            TryDeleteFile(tempPath);
            System.Diagnostics.Debug.WriteLine($"RestoreBackup: '{sourceLabel}' is not a valid Shubh Match Manager SQLite database.");
            return false;
        }

        // Release every handle on the live DB. Contexts are created per operation and
        // disposed, so no tracked state remains; clearing the pool drops idle connections.
        SqliteConnection.ClearAllPools();

        // The old -wal/-shm belong to the OLD database. Leaving them would let SQLite
        // replay them against the restored file and mix data.
        foreach (var suffix in new[] { "-wal", "-shm" })
        {
            TryDeleteFile(dbPath + suffix);
        }

        await Task.Run(() => File.Move(tempPath, dbPath, overwrite: true));

        // Upgrade pre-migration backups transparently so the active DB matches current migrations.
        await using var db = _factory.CreateDbContext();
        DatabaseInitializer.Initialize(db);
        return true;
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (IOException) { }
    }

    /// <summary>Verifies the SQLite header and required application tables before swapping the live DB.</summary>
    private static bool IsValidBackupDatabase(string path)
    {
        if (!IsSqliteFile(path)) return false;

        try
        {
            using var conn = new SqliteConnection($"Data Source={path};Mode=ReadOnly;Pooling=False");
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name IN ('Profiles', 'AppSettings');";
            var count = Convert.ToInt64(cmd.ExecuteScalar());
            return count == 2;
        }
        catch (SqliteException)
        {
            return false;
        }
    }

    /// <summary>Checks the 16-byte SQLite magic header so a random file is never swapped in as the DB.</summary>
    private static bool IsSqliteFile(string path)
    {
        var magic = "SQLite format 3\0"u8;
        Span<byte> header = stackalloc byte[16];
        using var fs = File.OpenRead(path);
        return fs.Read(header) == 16 && header.SequenceEqual(magic);
    }

    public async Task<bool> DeleteBackupAsync(string backupFilePath)
    {
        await _ioLock.WaitAsync();
        try
        {
            return await Task.Run(() =>
            {
                try
                {
                    if (File.Exists(backupFilePath))
                    {
                        File.Delete(backupFilePath);
                        return true;
                    }
                    return false;
                }
                catch
                {
                    return false;
                }
            });
        }
        finally
        {
            _ioLock.Release();
        }
    }
}
