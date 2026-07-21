using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ShubhMatchManager.Services;

namespace ShubhMatchManager.Features.Onboarding;

public partial class FirstRunRestoreViewModel : ObservableObject
{
    private readonly ICloudBackupService _cloudBackupService;

        [ObservableProperty] private bool isCheckingCloud;
        [ObservableProperty] private bool isBackupFound;
        [ObservableProperty] private bool isRestoring;
        [ObservableProperty] private string backupDateText;
        [ObservableProperty] private string backupSizeText;
        [ObservableProperty] private string providerNameText;
        [ObservableProperty] private string statusMessage;

    public FirstRunRestoreViewModel(ICloudBackupService cloudBackupService)
    {
        IsCheckingCloud = true;
        BackupDateText = string.Empty;
        BackupSizeText = string.Empty;
        ProviderNameText = string.Empty;
        StatusMessage = "Checking Google Drive & iCloud for existing backups...";
        _cloudBackupService = cloudBackupService;
    }

    [RelayCommand]
    private async Task CheckCloudBackupAsync()
    {
        IsCheckingCloud = true;
        StatusMessage = "Checking Google Drive & iCloud for existing backups...";

        try
        {
            var meta = await _cloudBackupService.GetLatestBackupMetadataAsync();
            if (meta != null)
            {
                IsBackupFound = true;
                BackupDateText = meta.BackupDate.ToString("dd MMMM yyyy, HH:mm");
                BackupSizeText = $"{meta.FileSizeBytes / 1024.0 / 1024.0:F2} MB";
                ProviderNameText = meta.ProviderName;
                StatusMessage = $"Existing backup found on {meta.ProviderName}!";
            }
            else
            {
                IsBackupFound = false;
                StatusMessage = "No cloud backups found. Ready to start fresh!";
            }
        }
        catch
        {
            IsBackupFound = false;
            StatusMessage = "Could not check cloud backups. You can start fresh.";
        }
        finally
        {
            IsCheckingCloud = false;
        }
    }

    [RelayCommand]
    private async Task RestoreCloudBackupAsync()
    {
        IsRestoring = true;
        StatusMessage = "Downloading and restoring your candidate profiles and financial records...";

        try
        {
            bool success = await _cloudBackupService.DownloadAndRestoreAsync();
            if (success)
            {
                Preferences.Set("IsInitialSetupDone", true);
                await Shell.Current.DisplayAlertAsync("Restore Complete! 🎉", "Your candidate profiles, payment histories, and settings have been restored successfully.", "Open App");
                
                // Navigate to main shell app
                if (Application.Current?.Windows.Count > 0)
                    Application.Current.Windows[0].Page = IPlatformApplication.Current?.Services.GetService<AppShell>();
            }
            else
            {
                await Shell.Current.DisplayAlertAsync("Restore Error", "Failed to restore backup. Please try again or start fresh.", "OK");
            }
        }
        catch (Exception ex)
        {
            await Shell.Current.DisplayAlertAsync("Error", $"Restore failed: {ex.Message}", "OK");
        }
        finally
        {
            IsRestoring = false;
        }
    }

    [RelayCommand]
    private void StartFresh()
    {
        Preferences.Set("IsInitialSetupDone", true);
        
        // Navigate to main shell app
        if (Application.Current?.Windows.Count > 0)
            Application.Current.Windows[0].Page = IPlatformApplication.Current?.Services.GetService<AppShell>();
    }
}
