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
    Task<bool> DeleteBackupAsync(string backupFilePath);
}

public class BackupService : IBackupService
{
    private readonly IDbContextFactory<AppDbContext> _factory;
    private static readonly string BackupsFolder = Path.Combine(FileSystem.AppDataDirectory, "backups");

    public BackupService(IDbContextFactory<AppDbContext> factory) => _factory = factory;

    public async Task<BackupItem?> CreateBackupAsync()
    {
        try
        {
            Directory.CreateDirectory(BackupsFolder);

            var dbPath = Constants.GetDbPath();
            if (!File.Exists(dbPath)) return null;

            var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            var backupFileName = $"shubhmatch_backup_{timestamp}.db3";
            var destPath = Path.Combine(BackupsFolder, backupFileName);

            // VACUUM INTO produces a consistent, WAL-merged snapshot through SQLite itself.
            // A raw File.Copy of the live file can capture a torn file if a write lands
            // mid-copy. The path is passed as a parameter (VACUUM INTO accepts an expression).
            if (File.Exists(destPath)) File.Delete(destPath); // VACUUM INTO refuses to overwrite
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

            return new BackupItem(fi.Name, fi.FullName, fi.Length, fi.CreationTime);
        }
        catch (Exception ex) when (ex is SqliteException or DbUpdateException or IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Debug.WriteLine($"CreateBackupAsync failed: {ex}");
            return null;
        }
    }

    public Task<List<BackupItem>> GetBackupsAsync()
    {
        return Task.Run(() =>
        {
            var list = new List<BackupItem>();
            if (!Directory.Exists(BackupsFolder)) return list;

            var files = Directory.GetFiles(BackupsFolder, "*.db3");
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
        try
        {
            if (!File.Exists(backupFilePath)) return false;

            var dbPath = Constants.GetDbPath();
            var tempPath = dbPath + ".restore.tmp";

            // Stage the backup next to the live DB first so a failed/partial copy never
            // touches the live file, and the final swap is a same-volume move.
            await Task.Run(() => File.Copy(backupFilePath, tempPath, overwrite: true));
            if (!await Task.Run(() => IsSqliteFile(tempPath)))
            {
                File.Delete(tempPath);
                System.Diagnostics.Debug.WriteLine($"RestoreBackupAsync: '{backupFilePath}' is not a SQLite database");
                return false;
            }

            // Release every handle on the live DB. Contexts are created per operation and
            // disposed, so no tracked state remains; clearing the pool drops idle connections.
            SqliteConnection.ClearAllPools();

            // The old -wal/-shm belong to the OLD database. Leaving them would let SQLite
            // replay them against the restored file and mix data.
            foreach (var suffix in new[] { "-wal", "-shm" })
            {
                var sidecar = dbPath + suffix;
                if (File.Exists(sidecar)) File.Delete(sidecar);
            }

            await Task.Run(() => File.Move(tempPath, dbPath, overwrite: true));
            return true;
        }
        catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Debug.WriteLine($"RestoreBackupAsync failed for '{backupFilePath}': {ex}");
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

    public Task<bool> DeleteBackupAsync(string backupFilePath)
    {
        return Task.Run(() =>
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
}
