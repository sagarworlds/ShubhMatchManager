using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ShubhMatchManager.Data;
using ShubhMatchManager.Models;
using ShubhMatchManager.Services;
using System.Collections.ObjectModel;

namespace ShubhMatchManager.Features.Settings;

public partial class SettingsViewModel : ObservableObject
{
    private readonly ISecurityService _securityService;
    private readonly IPaymentService _paymentService;
    private readonly ILocalizationService _localizationService;
    private readonly IDbContextFactory<AppDbContext> _factory;

    private readonly IBackupService _backupService;
    private readonly IDialogService _dialogs;
    private readonly ILogger<SettingsViewModel>? _logger;
    private bool _isApplyingLoadedSettings;
    private bool _isHandlingSecurityToggle;

        [ObservableProperty] private string brokerName;
        [ObservableProperty] private string businessName;
        [ObservableProperty] private string mobileNumber;
        [ObservableProperty] private string selectedLanguage;
        [ObservableProperty] private int themeIndex;
        [ObservableProperty] private bool isPinEnabled;
        [ObservableProperty] private bool isBiometricEnabled;
        [ObservableProperty] private bool isBiometricAvailable;
        [ObservableProperty] private string newCategoryName;
        [ObservableProperty] private decimal? newCategoryAmount;
        [ObservableProperty] private DateTime? lastBackupDate;
        [ObservableProperty] private bool isLoading;

    public ObservableCollection<FeeCategory> FeeCategories { get; } = new();
    public ObservableCollection<BackupItem> Backups { get; } = new();

    public SettingsViewModel(ISecurityService securityService, IPaymentService paymentService, ILocalizationService localizationService, IBackupService backupService, IDbContextFactory<AppDbContext> factory, IDialogService dialogs, ILogger<SettingsViewModel>? logger = null)
    {
        _logger = logger;
        BrokerName = string.Empty;
        BusinessName = string.Empty;
        MobileNumber = string.Empty;
        SelectedLanguage = "mr";
        IsBiometricAvailable = true;
        NewCategoryName = string.Empty;
        _securityService = securityService;
        _paymentService = paymentService;
        _localizationService = localizationService;
        _backupService = backupService;
        _factory = factory;
        _dialogs = dialogs;
    }

    [RelayCommand]
    private async Task LoadSettingsAsync()
    {
        IsLoading = true;
        try
        {
            await using var db = _factory.CreateDbContext();
            var settings = await db.AppSettings.FindAsync(1);
            if (settings != null)
            {
                if (!settings.IsPinEnabled && settings.IsBiometricEnabled)
                {
                    settings.IsBiometricEnabled = false;
                    settings.UpdatedAt = DateTime.UtcNow;
                    await db.SaveChangesAsync();
                }

                _isApplyingLoadedSettings = true;
                try
                {
                    BrokerName = settings.BrokerName;
                    BusinessName = settings.BusinessName;
                    MobileNumber = settings.MobileNumber;
                    SelectedLanguage = settings.PreferredLanguage;
                    ThemeIndex = (int)settings.ThemePreference;
                    IsPinEnabled = settings.IsPinEnabled;
                    IsBiometricEnabled = settings.IsPinEnabled && settings.IsBiometricEnabled;
                    LastBackupDate = settings.LastBackupDate;
                }
                finally
                {
                    _isApplyingLoadedSettings = false;
                }
            }

            IsBiometricAvailable = await _securityService.IsBiometricAvailableAsync();
            await ReloadFeeCategoriesAsync();
            await ReloadBackupsAsync();
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Loading the settings failed.");
            if (Shell.Current is not null)
                await Shell.Current.DisplayAlertAsync(
                    LocalizationResourceManager.Instance.GetString("Common_ErrorTitle", "Error"),
                    LocalizationResourceManager.Instance.Format("Settings_LoadFailedFormat", "Failed to load settings: {0}", ex.Message),
                    LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
        }
        finally
        {
            IsLoading = false;
        }
    }

    private async Task ReloadFeeCategoriesAsync()
    {
        var categories = await _paymentService.GetActiveFeeCategoriesAsync();
        MainThread.BeginInvokeOnMainThread(() =>
        {
            FeeCategories.Clear();
            foreach (var cat in categories) FeeCategories.Add(cat);
        });
    }

    [RelayCommand]
    private async Task SaveBrokerProfileAsync()
    {
        await using var db = _factory.CreateDbContext();
        var settings = await db.AppSettings.FindAsync(1);
        if (settings != null)
        {
            settings.BrokerName = BrokerName;
            settings.BusinessName = BusinessName;
            settings.MobileNumber = MobileNumber;
            settings.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            if (Shell.Current is not null)
                await Shell.Current.DisplayAlertAsync(
                    LocalizationResourceManager.Instance.GetString("Common_Success", "Success"),
                    LocalizationResourceManager.Instance.GetString("Settings_BrokerSaved", "Broker profile updated successfully!"),
                    LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
        }
    }

    [RelayCommand]
    private async Task ChangeLanguageAsync(string lang)
    {
        SelectedLanguage = lang;
        _localizationService.SetLanguage(lang);
        
        await using var db = _factory.CreateDbContext();
        var settings = await db.AppSettings.FindAsync(1);
        if (settings != null)
        {
            settings.PreferredLanguage = lang;
            await db.SaveChangesAsync();
        }

        if (Shell.Current is not null)
            await Shell.Current.DisplayAlertAsync(
                LocalizationResourceManager.Instance.GetString("Settings_LanguageChangedTitle", "Language Changed"),
                LocalizationResourceManager.Instance.GetString("Settings_LanguageChangedMessage", "App language updated successfully."),
                LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
    }

    [RelayCommand]
    private async Task ChangeThemeAsync(string indexStr)
    {
        if (!int.TryParse(indexStr, out int index)) return;

        ThemeIndex = index;
        Application.Current!.UserAppTheme = index switch
        {
            1 => AppTheme.Light,
            2 => AppTheme.Dark,
            _ => AppTheme.Unspecified
        };

        await using var db = _factory.CreateDbContext();
        var settings = await db.AppSettings.FindAsync(1);
        if (settings != null)
        {
            settings.ThemePreference = (ThemePreference)index;
            settings.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
        }
    }

    partial void OnIsPinEnabledChanged(bool value)
    {
        if (_isApplyingLoadedSettings || _isHandlingSecurityToggle) return;
        _ = HandlePinToggleAsync(value);
    }

    private async Task HandlePinToggleAsync(bool enable)
    {
        _isHandlingSecurityToggle = true;
        try
        {
            bool succeeded = enable ? await SetupPinInternalAsync() : await DisablePinInternalAsync();
            if (!succeeded)
            {
                IsPinEnabled = !enable;
            }
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Turning the PIN lock on or off failed.");
            IsPinEnabled = !enable;
            if (Shell.Current is not null)
                await Shell.Current.DisplayAlertAsync(
                    LocalizationResourceManager.Instance.GetString("Common_ErrorTitle", "Error"),
                    LocalizationResourceManager.Instance.Format("Settings_PinUpdateFailedFormat", "Failed to update PIN lock: {0}", ex.Message),
                    LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
        }
        finally
        {
            _isHandlingSecurityToggle = false;
        }
    }

    partial void OnIsBiometricEnabledChanged(bool value)
    {
        if (_isApplyingLoadedSettings || _isHandlingSecurityToggle) return;
        _ = PersistBiometricAsync(value);
    }

    private async Task PersistBiometricAsync(bool enable)
    {
        _isHandlingSecurityToggle = true;
        try
        {
            await using var db = _factory.CreateDbContext();
            var settings = await db.AppSettings.FindAsync(1);
            if (enable && (!IsPinEnabled || settings?.IsPinEnabled != true))
            {
                IsBiometricEnabled = false;
                if (settings is not null && settings.IsBiometricEnabled)
                {
                    settings.IsBiometricEnabled = false;
                    settings.UpdatedAt = DateTime.UtcNow;
                    await db.SaveChangesAsync();
                }
                if (Shell.Current is not null)
                    await Shell.Current.DisplayAlertAsync(
                        LocalizationResourceManager.Instance.GetString("Settings_PinRequiredTitle", "PIN Required"),
                        LocalizationResourceManager.Instance.GetString("Settings_PinRequiredForBiometric", "Please enable 6-digit PIN Lock before turning on Biometric Lock."),
                        LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
                return;
            }

            if (settings != null)
            {
                settings.IsBiometricEnabled = enable;
                settings.UpdatedAt = DateTime.UtcNow;
                await db.SaveChangesAsync();
            }
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Saving the biometric unlock setting failed.");
            IsBiometricEnabled = !enable;
            if (Shell.Current is not null)
                await Shell.Current.DisplayAlertAsync(
                    LocalizationResourceManager.Instance.GetString("Common_ErrorTitle", "Error"),
                    LocalizationResourceManager.Instance.Format("Settings_BiometricUpdateFailedFormat", "Failed to update biometric setting: {0}", ex.Message),
                    LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
        }
        finally
        {
            _isHandlingSecurityToggle = false;
        }
    }

    [RelayCommand]
    private async Task SetupPinAsync()
    {
        _isHandlingSecurityToggle = true;
        try
        {
            if (await SetupPinInternalAsync())
                IsPinEnabled = true;
        }
        finally
        {
            _isHandlingSecurityToggle = false;
        }
    }

    private async Task<bool> SetupPinInternalAsync()
    {
        var ok = LocalizationResourceManager.Instance.GetString("Common_OK", "OK");
        var err = LocalizationResourceManager.Instance.GetString("Common_ErrorTitle", "Error");

        var pin = await _dialogs.PromptAsync(
            LocalizationResourceManager.Instance.GetString("Lock_SetupPin", "Setup PIN"),
            LocalizationResourceManager.Instance.GetString("Lock_EnterNewPin", "Enter new 6-digit Security PIN"),
            maxLength: 6,
            keyboard: Keyboard.Numeric);
        if (string.IsNullOrWhiteSpace(pin) || pin.Length != 6 || !pin.All(char.IsDigit))
        {
            if (!string.IsNullOrWhiteSpace(pin))
                await _dialogs.AlertAsync(
                    err,
                    LocalizationResourceManager.Instance.GetString("Settings_PinLengthError", "PIN must be 6 digits."),
                    ok);
            return false;
        }

        var confirm = await _dialogs.PromptAsync(
            LocalizationResourceManager.Instance.GetString("Lock_ConfirmPin", "Confirm PIN"),
            LocalizationResourceManager.Instance.GetString("Settings_ReenterPinPrompt", "Re-enter 6-digit PIN"),
            maxLength: 6,
            keyboard: Keyboard.Numeric);
        // Cancelled, or the app locked: not a mismatch.
        if (confirm is null) return false;
        if (pin != confirm)
        {
            await _dialogs.AlertAsync(
                err,
                LocalizationResourceManager.Instance.GetString("Lock_PinMismatch", "PIN mismatch. Please try again."),
                ok);
            return false;
        }

        bool success = await _securityService.SetPinAsync(pin);
        if (success)
        {
            _securityService.SetSessionAuthenticated(true);
            await _dialogs.AlertAsync(
                LocalizationResourceManager.Instance.GetString("Common_Success", "Success"),
                LocalizationResourceManager.Instance.GetString("Settings_PinEnabledSuccess", "App PIN lock enabled successfully!"),
                ok);
        }
        return success;
    }

    [RelayCommand]
    private async Task DisablePinAsync()
    {
        _isHandlingSecurityToggle = true;
        try
        {
            if (await DisablePinInternalAsync())
                IsPinEnabled = false;
        }
        finally
        {
            _isHandlingSecurityToggle = false;
        }
    }

    private async Task<bool> DisablePinInternalAsync()
    {
        var ok = LocalizationResourceManager.Instance.GetString("Common_OK", "OK");
        var lockout = _securityService.GetLockoutRemaining();
        if (lockout > TimeSpan.Zero)
        {
            await _dialogs.AlertAsync(
                LocalizationResourceManager.Instance.GetString("Settings_LockedTitle", "Locked"),
                LocalizationResourceManager.Instance.Format("Security_LockoutMessageFormat", "Too many incorrect attempts. Try again in {0} seconds.", Math.Ceiling(lockout.TotalSeconds)),
                ok);
            return false;
        }

        var pin = await _dialogs.PromptAsync(
            LocalizationResourceManager.Instance.GetString("Settings_DisablePinTitle", "Disable PIN"),
            LocalizationResourceManager.Instance.GetString("Settings_EnterCurrentPinPrompt", "Enter current 6-digit PIN"),
            maxLength: 6,
            keyboard: Keyboard.Numeric);
        if (string.IsNullOrWhiteSpace(pin)) return false;

        bool valid = await _securityService.ValidatePinAsync(pin);
        if (!valid)
        {
            await _dialogs.AlertAsync(
                LocalizationResourceManager.Instance.GetString("Common_ErrorTitle", "Error"),
                LocalizationResourceManager.Instance.GetString("Lock_WrongPin", "Incorrect PIN."),
                ok);
            return false;
        }

        await using var db = _factory.CreateDbContext();
        var settings = await db.AppSettings.FindAsync(1);
        if (settings != null)
        {
            settings.IsPinEnabled = false;
            settings.IsBiometricEnabled = false;
            settings.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            IsBiometricEnabled = false;
            await _dialogs.AlertAsync(
                LocalizationResourceManager.Instance.GetString("Common_Success", "Success"),
                LocalizationResourceManager.Instance.GetString("Settings_PinDisabledSuccess", "PIN lock disabled."),
                ok);
            return true;
        }
        return false;
    }

    [RelayCommand]
    private async Task ToggleBiometricAsync()
    {
        await PersistBiometricAsync(!IsBiometricEnabled);
        _isHandlingSecurityToggle = true;
        try
        {
            await using var db = _factory.CreateDbContext();
            var settings = await db.AppSettings.FindAsync(1);
            if (settings != null)
                IsBiometricEnabled = settings.IsBiometricEnabled;
        }
        finally
        {
            _isHandlingSecurityToggle = false;
        }
    }

    [RelayCommand]
    private async Task AddFeeCategoryAsync()
    {
        if (string.IsNullOrWhiteSpace(NewCategoryName))
        {
            if (Shell.Current is not null)
                await Shell.Current.DisplayAlertAsync(
                    LocalizationResourceManager.Instance.GetString("Common_ValidationTitle", "Validation Error"),
                    LocalizationResourceManager.Instance.GetString("Settings_CategoryNameRequired", "Please enter a fee category name."),
                    LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
            return;
        }

        var amount = NewCategoryAmount ?? 0m;
        if (amount <= 0)
        {
            if (Shell.Current is not null)
                await Shell.Current.DisplayAlertAsync(
                    LocalizationResourceManager.Instance.GetString("Common_ValidationTitle", "Validation Error"),
                    LocalizationResourceManager.Instance.GetString("Settings_CategoryAmountPositive", "Default amount must be greater than 0."),
                    LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
            return;
        }

        await _paymentService.CreateFeeCategoryAsync(NewCategoryName.Trim(), amount);
        NewCategoryName = string.Empty;
        NewCategoryAmount = null;
        await ReloadFeeCategoriesAsync();
        if (Shell.Current is not null)
            await Shell.Current.DisplayAlertAsync(
                LocalizationResourceManager.Instance.GetString("Common_Success", "Success"),
                LocalizationResourceManager.Instance.GetString("Settings_CategoryAddedSuccess", "Custom fee category added successfully!"),
                LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
    }

    [RelayCommand]
    private async Task DeleteFeeCategoryAsync(FeeCategory cat)
    {
        if (cat == null) return;
        if (cat.IsSystemCategory)
        {
            await _dialogs.AlertAsync(
                LocalizationResourceManager.Instance.GetString("Settings_SystemCategoryProtectedTitle", "Protected System Fee"),
                LocalizationResourceManager.Instance.GetString("Settings_SystemCategoryProtectedMessage", "System default categories cannot be deleted. You can edit their default rate."),
                LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
            return;
        }

        bool confirm = await _dialogs.ConfirmAsync(
            LocalizationResourceManager.Instance.GetString("Common_ConfirmDeleteTitle", "Confirm Delete"),
            LocalizationResourceManager.Instance.Format("Settings_DeleteCategoryConfirmFormat", "Delete custom fee category '{0}'?", cat.Name),
            LocalizationResourceManager.Instance.GetString("Common_Yes", "Yes"),
            LocalizationResourceManager.Instance.GetString("Common_No", "No"));
        if (confirm)
        {
            await _paymentService.DeleteFeeCategoryAsync(cat.Id);
            await ReloadFeeCategoriesAsync();
        }
    }

    [RelayCommand]
    private async Task EditFeeCategoryDefaultAsync(FeeCategory cat)
    {
        if (cat == null) return;
        var result = await _dialogs.PromptAsync(
            LocalizationResourceManager.Instance.GetString("Settings_EditDefaultRateTitle", "Edit Default Rate"),
            LocalizationResourceManager.Instance.Format("Settings_EditDefaultRatePromptFormat", "Enter new standard default unit rate for '{0}'", cat.Name),
            initialValue: cat.DefaultAmount.ToString("N0"),
            keyboard: Keyboard.Numeric);
        if (decimal.TryParse(result, out decimal amount) && amount >= 0)
        {
            await _paymentService.UpdateFeeCategoryDefaultAsync(cat.Id, amount);
            await ReloadFeeCategoriesAsync();
            await _dialogs.AlertAsync(
                LocalizationResourceManager.Instance.GetString("Common_Success", "Success"),
                LocalizationResourceManager.Instance.GetString("Settings_DefaultRateUpdated", "Default rate updated!"),
                LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
        }
    }

    [RelayCommand]
    private async Task CreateBackupAsync()
    {
        IsLoading = true;
        try
        {
            var item = await _backupService.CreateBackupAsync();
            if (item != null)
            {
                LastBackupDate = item.CreatedAt;
                await ReloadBackupsAsync();
                if (Shell.Current is not null)
                    await Shell.Current.DisplayAlertAsync(
                        LocalizationResourceManager.Instance.GetString("Common_Success", "Success"),
                        LocalizationResourceManager.Instance.Format("Settings_BackupCreatedFormat", "Backup created successfully!\nFile: {0}", item.FileName),
                        LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
            }
            else if (Shell.Current is not null)
            {
                await Shell.Current.DisplayAlertAsync(
                    LocalizationResourceManager.Instance.GetString("Common_ErrorTitle", "Error"),
                    LocalizationResourceManager.Instance.GetString("Settings_BackupCreateFailed", "Failed to create database backup."),
                    LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
            }
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private async Task ExportBackupAsync(BackupItem item)
    {
        if (item == null) return;
        IsLoading = true;
        try
        {
            var exportPath = await _backupService.CreateExportFileAsync(item.FilePath);
            if (exportPath is null)
            {
                await _dialogs.AlertAsync(
                    LocalizationResourceManager.Instance.GetString("Common_ErrorTitle", "Error"),
                    LocalizationResourceManager.Instance.GetString("Settings_ExportCreateFailed", "Could not create the export file. Check that the phone has enough free space."),
                    LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
                return;
            }

            // Packing the photos takes a while. If the app locked meanwhile, the share sheet must not
            // open over the lock screen, where anyone holding the phone could send the file away.
            await _securityService.WaitForUnlockAsync();

            await Share.Default.RequestAsync(new ShareFileRequest
            {
                Title = LocalizationResourceManager.Instance.GetString("Settings_ExportBackupTitle", "Export Backup with Photos"),
                File = new ShareFile(exportPath)
            });
        }
        catch (Exception ex)
        {
            // Last resort for a UI command: anything escaping it would crash the app.
            _logger?.LogError(ex, "Sharing a backup file failed.");
            await _dialogs.AlertAsync(
                LocalizationResourceManager.Instance.GetString("Common_ErrorTitle", "Error"),
                LocalizationResourceManager.Instance.Format("Settings_ExportFailedFormat", "Failed to export backup: {0}", ex.Message),
                LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
        }
        finally
        {
            IsLoading = false;
        }
    }

    // Nothing here may rely on Shell.Current: the picker stops the activity, and with PIN lock on
    // the app replaces the Shell with the lock screen before the pick result arrives.
    [RelayCommand]
    private async Task ImportBackupAsync()
    {
        try
        {
            var picked = await FilePicker.Default.PickAsync(new PickOptions
            {
                PickerTitle = LocalizationResourceManager.Instance.GetString("Settings_SelectBackupFile", "Select Backup File (.zip or .db3)")
            });
            if (picked is null) return;

            await RestorePickedBackupAsync(picked.FileName, picked.OpenReadAsync);
        }
        catch (Exception ex)
        {
            // Last resort for a UI command: anything escaping it would crash the app.
            _logger?.LogError(ex, "Importing a backup failed.");
            await _dialogs.AlertAsync(
                LocalizationResourceManager.Instance.GetString("Common_ErrorTitle", "Error"),
                LocalizationResourceManager.Instance.Format("Settings_RestoreFailed", "Failed to restore database backup: {0}", ex.Message),
                LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
        }
    }

    /// <summary>Confirms and restores a backup chosen in the file picker.</summary>
    internal async Task RestorePickedBackupAsync(string fileName, Func<Task<Stream>> openBackupAsync)
    {
        if (!await ConfirmRestoreAsync(
                LocalizationResourceManager.Instance.Format("Settings_ImportConfirmFormat", "Restoring from '{0}' will replace all current data. Proceed?", fileName)))
            return;

        IsLoading = true;
        try
        {
            await using var stream = await openBackupAsync();
            bool success = await _backupService.ImportAndRestoreBackupAsync(stream, fileName);
            if (success)
            {
                await _dialogs.AlertAsync(
                    LocalizationResourceManager.Instance.GetString("Common_Success", "Success"),
                    LocalizationResourceManager.Instance.GetString("Settings_RestoreSuccessRestart", "Database restored successfully! Please restart the app so all screens reload the restored data."),
                    LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
            }
            else
            {
                await _dialogs.AlertAsync(
                    LocalizationResourceManager.Instance.GetString("Common_ErrorTitle", "Error"),
                    LocalizationResourceManager.Instance.GetString("Settings_InvalidBackupFile", "The selected file is not a valid Shubh Match Manager backup."),
                    LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
            }
        }
        finally
        {
            IsLoading = false;
        }
    }

    /// <summary>
    /// Asks before a restore replaces all data. Waits for the unlock first, because the file picker
    /// re-locks the app and a restore also overwrites the PIN settings. If the app locks while the
    /// question is open, <see cref="IDialogService"/> reports it as declined.
    /// </summary>
    private async Task<bool> ConfirmRestoreAsync(string message)
    {
        await _securityService.WaitForUnlockAsync();

        return await _dialogs.ConfirmAsync(
            LocalizationResourceManager.Instance.GetString("Settings_RestoreConfirmTitle", "Confirm Restore"),
            message,
            LocalizationResourceManager.Instance.GetString("Settings_Restore", "Restore"),
            LocalizationResourceManager.Instance.GetString("Common_Cancel", "Cancel"));
    }

    private async Task ReloadBackupsAsync()
    {
        var list = await _backupService.GetBackupsAsync();
        MainThread.BeginInvokeOnMainThread(() =>
        {
            Backups.Clear();
            foreach (var b in list) Backups.Add(b);
        });
    }

    [RelayCommand]
    private async Task RestoreBackupAsync(BackupItem item)
    {
        if (item == null) return;
        if (!await ConfirmRestoreAsync(
                LocalizationResourceManager.Instance.Format("Settings_RestoreConfirmFormat", "Restoring backup '{0}' will replace all current data with the backed up data. Proceed?", item.FileName)))
            return;

        IsLoading = true;
        try
        {
            bool success = await _backupService.RestoreBackupAsync(item.FilePath);
            if (success)
            {
                await _dialogs.AlertAsync(
                    LocalizationResourceManager.Instance.GetString("Common_Success", "Success"),
                    LocalizationResourceManager.Instance.GetString("Settings_RestoreSuccessRestart", "Database restored successfully! Please restart the app so all screens reload the restored data."),
                    LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
            }
            else
            {
                await _dialogs.AlertAsync(
                    LocalizationResourceManager.Instance.GetString("Common_ErrorTitle", "Error"),
                    LocalizationResourceManager.Instance.GetString("Settings_RestoreFailed", "Failed to restore database backup."),
                    LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
            }
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private async Task RemoveBackupAsync(BackupItem item)
    {
        if (item == null) return;
        bool confirm = await _dialogs.ConfirmAsync(
            LocalizationResourceManager.Instance.GetString("Settings_DeleteBackupTitle", "Delete Backup"),
            LocalizationResourceManager.Instance.Format("Settings_DeleteBackupConfirmFormat", "Delete backup file '{0}'?", item.FileName),
            LocalizationResourceManager.Instance.GetString("Common_Delete", "Delete"),
            LocalizationResourceManager.Instance.GetString("Common_Cancel", "Cancel"));
        if (confirm)
        {
            await _backupService.DeleteBackupAsync(item.FilePath);
            await ReloadBackupsAsync();
        }
    }
}
