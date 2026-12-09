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

        [ObservableProperty] private string brokerName;
        [ObservableProperty] private string businessName;
        [ObservableProperty] private string mobileNumber;
        [ObservableProperty] private string selectedLanguage;
        [ObservableProperty] private int themeIndex;
        [ObservableProperty] private bool isPinEnabled;
        [ObservableProperty] private bool isBiometricEnabled;
        [ObservableProperty] private bool isBiometricAvailable;
        [ObservableProperty] private string newCategoryName;
        [ObservableProperty] private decimal newCategoryAmount;
        [ObservableProperty] private DateTime? lastBackupDate;
        [ObservableProperty] private bool isLoading;

    public ObservableCollection<FeeCategory> FeeCategories { get; } = new();
    public ObservableCollection<BackupItem> Backups { get; } = new();

    public SettingsViewModel(ISecurityService securityService, IPaymentService paymentService, ILocalizationService localizationService, IBackupService backupService, IDbContextFactory<AppDbContext> factory)
    {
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
                BrokerName = settings.BrokerName;
                BusinessName = settings.BusinessName;
                MobileNumber = settings.MobileNumber;
                SelectedLanguage = settings.PreferredLanguage;
                ThemeIndex = (int)settings.ThemePreference;
                IsPinEnabled = settings.IsPinEnabled;
                IsBiometricEnabled = settings.IsBiometricEnabled;
                LastBackupDate = settings.LastBackupDate;
            }

            IsBiometricAvailable = await _securityService.IsBiometricAvailableAsync();
            await ReloadFeeCategoriesAsync();
            await ReloadBackupsAsync();
        }
        catch (Exception ex)
        {
            await Shell.Current.DisplayAlertAsync("Error", $"Failed to load settings: {ex.Message}", "OK");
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
            await Shell.Current.DisplayAlertAsync("Success", "Broker profile updated successfully!", "OK");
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

        await Shell.Current.DisplayAlertAsync("Language Changed", "App language updated successfully.", "OK");
    }

    [RelayCommand]
    private async Task ChangeThemeAsync(int index)
    {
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
            await db.SaveChangesAsync();
        }
    }

    [RelayCommand]
    private async Task SetupPinAsync()
    {
        var pin = await Shell.Current.DisplayPromptAsync("Setup PIN", "Enter new 6-digit Security PIN", maxLength: 6, keyboard: Keyboard.Numeric);
        if (string.IsNullOrWhiteSpace(pin) || pin.Length != 6) return;

        var confirm = await Shell.Current.DisplayPromptAsync("Confirm PIN", "Re-enter 6-digit PIN", maxLength: 6, keyboard: Keyboard.Numeric);
        if (pin != confirm)
        {
            await Shell.Current.DisplayAlertAsync("Error", "PIN mismatch. Please try again.", "OK");
            return;
        }

        bool success = await _securityService.SetPinAsync(pin);
        if (success)
        {
            _securityService.SetSessionAuthenticated(true);
            IsPinEnabled = true;
            await Shell.Current.DisplayAlertAsync("Success", "App PIN lock enabled successfully!", "OK");
        }
    }

    [RelayCommand]
    private async Task DisablePinAsync()
    {
        var lockout = _securityService.GetLockoutRemaining();
        if (lockout > TimeSpan.Zero)
        {
            await Shell.Current.DisplayAlertAsync("Locked", $"Too many incorrect attempts. Try again in {Math.Ceiling(lockout.TotalSeconds)} seconds.", "OK");
            return;
        }

        var pin = await Shell.Current.DisplayPromptAsync("Disable PIN", "Enter current 6-digit PIN", maxLength: 6, keyboard: Keyboard.Numeric);
        if (string.IsNullOrWhiteSpace(pin)) return;

        bool valid = await _securityService.ValidatePinAsync(pin);
        if (!valid)
        {
            await Shell.Current.DisplayAlertAsync("Error", "Incorrect PIN.", "OK");
            return;
        }

        await using var db = _factory.CreateDbContext();
        var settings = await db.AppSettings.FindAsync(1);
        if (settings != null)
        {
            settings.IsPinEnabled = false;
            await db.SaveChangesAsync();
            IsPinEnabled = false;
            await Shell.Current.DisplayAlertAsync("Success", "PIN lock disabled.", "OK");
        }
    }

    [RelayCommand]
    private async Task ToggleBiometricAsync()
    {
        await using var db = _factory.CreateDbContext();
        var settings = await db.AppSettings.FindAsync(1);
        if (settings != null)
        {
            settings.IsBiometricEnabled = !settings.IsBiometricEnabled;
            await db.SaveChangesAsync();
            IsBiometricEnabled = settings.IsBiometricEnabled;
        }
    }

    [RelayCommand]
    private async Task AddFeeCategoryAsync()
    {
        if (string.IsNullOrWhiteSpace(NewCategoryName))
        {
            await Shell.Current.DisplayAlertAsync("Validation Error", "Please enter a fee category name.", "OK");
            return;
        }

        if (NewCategoryAmount <= 0)
        {
            await Shell.Current.DisplayAlertAsync("Validation Error", "Default amount must be greater than 0.", "OK");
            return;
        }

        await _paymentService.CreateFeeCategoryAsync(NewCategoryName.Trim(), NewCategoryAmount);
        NewCategoryName = string.Empty;
        NewCategoryAmount = 0;
        await ReloadFeeCategoriesAsync();
        await Shell.Current.DisplayAlertAsync("Success", "Custom fee category added successfully!", "OK");
    }

    [RelayCommand]
    private async Task DeleteFeeCategoryAsync(FeeCategory cat)
    {
        if (cat == null) return;
        if (cat.IsSystemCategory)
        {
            await Shell.Current.DisplayAlertAsync("Protected System Fee", "System default categories cannot be deleted. You can edit their default rate.", "OK");
            return;
        }

        bool confirm = await Shell.Current.DisplayAlertAsync("Confirm Delete", $"Delete custom fee category '{cat.Name}'?", "Yes", "No");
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
        var result = await Shell.Current.DisplayPromptAsync("Edit Default Rate", $"Enter new standard default unit rate for '{cat.Name}'", initialValue: cat.DefaultAmount.ToString("N0"), keyboard: Keyboard.Numeric);
        if (decimal.TryParse(result, out decimal amount) && amount >= 0)
        {
            await _paymentService.UpdateFeeCategoryDefaultAsync(cat.Id, amount);
            await ReloadFeeCategoriesAsync();
            await Shell.Current.DisplayAlertAsync("Success", "Default rate updated!", "OK");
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
                await Shell.Current.DisplayAlertAsync("Success", $"Backup created successfully!\nFile: {item.FileName}", "OK");
            }
            else
            {
                await Shell.Current.DisplayAlertAsync("Error", "Failed to create database backup.", "OK");
            }
        }
        finally
        {
            IsLoading = false;
        }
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
        bool confirm = await Shell.Current.DisplayAlertAsync("Confirm Restore", $"Restoring backup '{item.FileName}' will replace all current data with the backed up data. Proceed?", "Restore", "Cancel");
        if (!confirm) return;

        IsLoading = true;
        try
        {
            bool success = await _backupService.RestoreBackupAsync(item.FilePath);
            if (success)
            {
                await Shell.Current.DisplayAlertAsync("Success", "Database restored successfully! Please restart the app so all screens reload the restored data.", "OK");
            }
            else
            {
                await Shell.Current.DisplayAlertAsync("Error", "Failed to restore database backup.", "OK");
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
        bool confirm = await Shell.Current.DisplayAlertAsync("Delete Backup", $"Delete backup file '{item.FileName}'?", "Delete", "Cancel");
        if (confirm)
        {
            await _backupService.DeleteBackupAsync(item.FilePath);
            await ReloadBackupsAsync();
        }
    }
}
