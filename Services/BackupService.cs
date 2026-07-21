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
    private readonly AppDbContext _db;
    private static readonly string BackupsFolder = Path.Combine(FileSystem.AppDataDirectory, "backups");

    public BackupService(AppDbContext db) => _db = db;

    public async Task<BackupItem?> CreateBackupAsync()
    {
        try
        {
            Directory.CreateDirectory(BackupsFolder);

            // Flush SQLite WAL / pending writes
            await _db.Database.ExecuteSqlRawAsync("PRAGMA wal_checkpoint(FULL);");

            var dbPath = Constants.GetDbPath();
            if (!File.Exists(dbPath)) return null;

            var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            var backupFileName = $"shubhmatch_backup_{timestamp}.db3";
            var destPath = Path.Combine(BackupsFolder, backupFileName);

            await Task.Run(() => File.Copy(dbPath, destPath, overwrite: true));

            var fi = new FileInfo(destPath);
            
            // Update last backup date in AppSettings
            var settings = await _db.AppSettings.FindAsync(1);
            if (settings != null)
            {
                settings.LastBackupDate = DateTime.UtcNow;
                await _db.SaveChangesAsync();
            }

            return new BackupItem(fi.Name, fi.FullName, fi.Length, fi.CreationTime);
        }
        catch
        {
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

            // Ensure DB connection is safely checkpointed
            await _db.Database.ExecuteSqlRawAsync("PRAGMA wal_checkpoint(FULL);");

            // Overwrite DB file
            await Task.Run(() => File.Copy(backupFilePath, dbPath, overwrite: true));
            return true;
        }
        catch
        {
            return false;
        }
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
