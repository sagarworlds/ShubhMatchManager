using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ShubhMatchManager.Services;

namespace ShubhMatchManager.Features.Onboarding;

public partial class FirstRunRestoreViewModel : ObservableObject
{
    private readonly ICloudBackupService _cloudBackupService;
    private readonly IBackupService _backupService;
    private readonly ILocalizationService _localizationService;

        [ObservableProperty] private bool isCheckingCloud;
        [ObservableProperty] private bool isBackupFound;
        [ObservableProperty] private bool isRestoring;
        [ObservableProperty] private string backupDateText;
        [ObservableProperty] private string backupSizeText;
        [ObservableProperty] private string providerNameText;
        [ObservableProperty] private string statusMessage;

    public FirstRunRestoreViewModel(
        ICloudBackupService cloudBackupService,
        IBackupService backupService,
        ILocalizationService localizationService)
    {
        IsCheckingCloud = true;
        BackupDateText = string.Empty;
        BackupSizeText = string.Empty;
        ProviderNameText = string.Empty;
        _cloudBackupService = cloudBackupService;
        _backupService = backupService;
        _localizationService = localizationService;
        StatusMessage = _localizationService.GetString("Onboarding_CheckingBackups");
    }

    [RelayCommand]
    private async Task CheckCloudBackupAsync()
    {
        IsCheckingCloud = true;
        StatusMessage = "Checking cloud backup availability...";

        try
        {
            if (!await _cloudBackupService.IsCloudAvailableAsync())
            {
                IsBackupFound = false;
                StatusMessage = _localizationService.GetString("Onboarding_CloudUnavailableMessage");
                return;
            }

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
                await ShowAlertAsync("Restore Complete! 🎉", "Your candidate profiles, payment histories, and settings have been restored successfully.", "Open App");

                // Navigate to main shell app
                if (Application.Current?.Windows.Count > 0)
                    Application.Current.Windows[0].Page = IPlatformApplication.Current?.Services.GetService<AppShell>();
            }
            else
            {
                await ShowAlertAsync("Restore Error", "Failed to restore backup. Please try again or start fresh.", "OK");
            }
        }
        catch (Exception ex)
        {
            await ShowAlertAsync("Error", $"Restore failed: {ex.Message}", "OK");
        }
        finally
        {
            IsRestoring = false;
        }
    }

    private static async Task ShowAlertAsync(string title, string message, string cancel)
    {
        if (Shell.Current is not null)
        {
            await Shell.Current.DisplayAlertAsync(title, message, cancel);
            return;
        }

        var page = Application.Current?.Windows.FirstOrDefault()?.Page;
        if (page is not null)
        {
            await page.DisplayAlertAsync(title, message, cancel);
        }
    }

    [RelayCommand]
    private async Task RestoreFromFileAsync()
    {
        try
        {
            var picked = await FilePicker.Default.PickAsync(new PickOptions
            {
                PickerTitle = _localizationService.GetString("Settings_SelectBackupFile")
            });
            if (picked is null) return;

            IsRestoring = true;
            StatusMessage = _localizationService.GetString("Onboarding_RestoringBackup");

            await using var stream = await picked.OpenReadAsync();
            bool success = await _backupService.ImportAndRestoreBackupAsync(stream, picked.FileName);
            if (success)
            {
                Preferences.Set("IsInitialSetupDone", true);
                await ShowAlertAsync(
                    _localizationService.GetString("Common_Success"),
                    _localizationService.GetString("Onboarding_RestoreSuccessMessage"),
                    _localizationService.GetString("Common_OK"));

                if (Application.Current?.Windows.Count > 0)
                    Application.Current.Windows[0].Page = IPlatformApplication.Current?.Services.GetService<AppShell>();
            }
            else
            {
                StatusMessage = _localizationService.GetString("Settings_InvalidBackupFile");
                await ShowAlertAsync(
                    _localizationService.GetString("Common_Error"),
                    _localizationService.GetString("Settings_InvalidBackupFile"),
                    _localizationService.GetString("Common_OK"));
            }
        }
        catch (Exception ex)
        {
            await ShowAlertAsync(
                _localizationService.GetString("Common_Error"),
                string.Format(_localizationService.GetString("Onboarding_RestoreFailedFormat"), ex.Message),
                _localizationService.GetString("Common_OK"));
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
