using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ShubhMatchManager.Services;

namespace ShubhMatchManager.Features.Onboarding;

public partial class FirstRunRestoreViewModel : ObservableObject
{
    private readonly ICloudBackupService _cloudBackupService;
    private readonly IBackupService _backupService;
    private readonly ILocalizationService _localizationService;
    private readonly IDialogService _dialogs;
    private readonly ILogger<FirstRunRestoreViewModel>? _logger;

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
        ILocalizationService localizationService,
        IDialogService dialogs,
        ILogger<FirstRunRestoreViewModel>? logger = null)
    {
        _logger = logger;
        IsCheckingCloud = true;
        BackupDateText = string.Empty;
        BackupSizeText = string.Empty;
        ProviderNameText = string.Empty;
        _cloudBackupService = cloudBackupService;
        _backupService = backupService;
        _localizationService = localizationService;
        _dialogs = dialogs;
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
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Checking for a cloud backup failed.");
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

        var (window, hostPage) = CurrentWindowAndPage();
        try
        {
            bool success = await _cloudBackupService.DownloadAndRestoreAsync();
            if (success)
            {
                Preferences.Set("IsInitialSetupDone", true);
                await _dialogs.AlertAsync("Restore Complete! 🎉", "Your candidate profiles, payment histories, and settings have been restored successfully.", "Open App");

                OpenApp(window, hostPage);
            }
            else
            {
                await _dialogs.AlertAsync("Restore Error", "Failed to restore backup. Please try again or start fresh.", "OK");
            }
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Restoring the cloud backup failed.");
            await _dialogs.AlertAsync("Error", $"Restore failed: {ex.Message}", "OK");
        }
        finally
        {
            IsRestoring = false;
        }
    }

    private static (Window? Window, Page? Page) CurrentWindowAndPage()
    {
        var window = Application.Current?.Windows.FirstOrDefault();
        return (window, window?.Page);
    }

    /// <summary>
    /// Replaces the first-run page with the app, unless something else has replaced it in the
    /// meantime. A restored database can have the PIN lock on, and the success message stays on top
    /// of the lock screen: closing it must not open the app without the PIN.
    /// </summary>
    private static void OpenApp(Window? window, Page? firstRunPage)
    {
        if (window is null || !ReferenceEquals(window.Page, firstRunPage)) return;

        window.Page = IPlatformApplication.Current?.Services.GetService<AppShell>();
    }

    [RelayCommand]
    private async Task RestoreFromFileAsync()
    {
        var (window, hostPage) = CurrentWindowAndPage();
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
                await _dialogs.AlertAsync(
                    _localizationService.GetString("Common_Success"),
                    _localizationService.GetString("Onboarding_RestoreSuccessMessage"),
                    _localizationService.GetString("Common_OK"));

                OpenApp(window, hostPage);
            }
            else
            {
                StatusMessage = _localizationService.GetString("Settings_InvalidBackupFile");
                await _dialogs.AlertAsync(
                    _localizationService.GetString("Common_Error"),
                    _localizationService.GetString("Settings_InvalidBackupFile"),
                    _localizationService.GetString("Common_OK"));
            }
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Restoring from a backup file failed.");
            await _dialogs.AlertAsync(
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
