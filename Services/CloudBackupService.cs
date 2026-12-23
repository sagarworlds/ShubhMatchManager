using ShubhMatchManager.Data;
using ShubhMatchManager.Helpers;

namespace ShubhMatchManager.Services;

public record CloudBackupMetadata(DateTime BackupDate, long FileSizeBytes, string ProviderName);

public interface ICloudBackupService
{
    Task<bool> IsCloudAvailableAsync();
    Task<CloudBackupMetadata?> GetLatestBackupMetadataAsync();
    Task<bool> UploadBackupAsync();
    Task<bool> DownloadAndRestoreAsync();
    Task PerformDailyAutoBackupCheckAsync();
}

public class CloudBackupService : ICloudBackupService
{
    private const string LastAutoBackupTimestampKey = "LastLocalAutoBackupTimestamp";

    private readonly IBackupService _localBackupService;
    private readonly ILogger<CloudBackupService>? _logger;
    private readonly SemaphoreSlim _autoBackupLock = new(1, 1);

    public CloudBackupService(IBackupService localBackupService, ILogger<CloudBackupService>? logger = null)
    {
        _localBackupService = localBackupService;
        _logger = logger;
    }

    public Task<bool> IsCloudAvailableAsync()
    {
        // Cloud providers (Google Drive / iCloud) are not yet integrated; do not report
        // local-only backups as cloud backups.
        return Task.FromResult(false);
    }

    public async Task<CloudBackupMetadata?> GetLatestBackupMetadataAsync()
    {
        if (!await IsCloudAvailableAsync()) return null;
        return null;
    }

    public async Task<bool> UploadBackupAsync()
    {
        if (!await IsCloudAvailableAsync()) return false;
        return false;
    }

    public async Task<bool> DownloadAndRestoreAsync()
    {
        if (!await IsCloudAvailableAsync()) return false;
        return false;
    }

    public async Task PerformDailyAutoBackupCheckAsync()
    {
        if (!await _autoBackupLock.WaitAsync(0)) return;
        try
        {
            long lastBackupTicks = Preferences.Get(LastAutoBackupTimestampKey, 0L);
            var lastBackup = new DateTime(lastBackupTicks, DateTimeKind.Utc);

            // Create a pruned local backup if more than 24 hours have passed
            if ((DateTime.UtcNow - lastBackup).TotalHours >= 24)
            {
                var created = await _localBackupService.CreateBackupAsync();
                if (created != null)
                {
                    Preferences.Set(LastAutoBackupTimestampKey, DateTime.UtcNow.Ticks);
                }
            }
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "The daily automatic backup failed.");
        }
        finally
        {
            _autoBackupLock.Release();
        }
    }
}
