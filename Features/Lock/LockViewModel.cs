using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.EntityFrameworkCore;
using ShubhMatchManager.Data;
using ShubhMatchManager.Services;

namespace ShubhMatchManager.Features.Lock;

public partial class LockViewModel : ObservableObject
{
    private readonly ISecurityService _securityService;
    private readonly IDbContextFactory<AppDbContext> _factory;
    private readonly IServiceProvider _serviceProvider;
    private readonly IAppLockNavigator _lockNavigator;

    [ObservableProperty] private string pinDots;
    [ObservableProperty] private bool isLoading;
    [ObservableProperty] private bool biometricVisible;

    private string _enteredPin = "";
    private bool _biometricPrompted;

    public LockViewModel(
        ISecurityService securityService,
        IDbContextFactory<AppDbContext> factory,
        IServiceProvider serviceProvider,
        IAppLockNavigator lockNavigator)
    {
        PinDots = "";
        _securityService = securityService;
        _factory = factory;
        _serviceProvider = serviceProvider;
        _lockNavigator = lockNavigator;
    }

    [RelayCommand]
    private async Task DigitPressedAsync(string digit)
    {
        // Ignore taps while a validation is running; otherwise digits typed during the
        // async check would be appended to the NEXT attempt.
        if (IsLoading) return;

        if (_enteredPin.Length < 6)
        {
            _enteredPin += digit;
            UpdatePinDots();

            if (_enteredPin.Length == 6)
            {
                await ValidatePinAsync();
            }
        }
    }

    [RelayCommand]
    private void DeleteLast()
    {
        if (IsLoading) return;

        if (_enteredPin.Length > 0)
        {
            _enteredPin = _enteredPin.Substring(0, _enteredPin.Length - 1);
            UpdatePinDots();
        }
    }

    private void UpdatePinDots()
    {
        PinDots = new string('●', _enteredPin.Length);
    }

    [RelayCommand]
    private async Task UseBiometricAsync()
    {
        if (IsLoading || !BiometricVisible) return;

        IsLoading = true;
        bool authenticated;
        try
        {
            authenticated = await _securityService.AuthenticateWithBiometricAsync(
                LocalizationResourceManager.Instance.GetString("Lock_BiometricReason", "Unlock Shubh Match Manager"));
        }
        finally
        {
            IsLoading = false;
        }

        if (authenticated)
        {
            await UnlockAsync();
        }
        else if (!string.IsNullOrWhiteSpace(_securityService.LastBiometricError))
        {
            await ShowAlertAsync(
                LocalizationResourceManager.Instance.GetString("Lock_BiometricAuthTitle", "Biometric Authentication"),
                _securityService.LastBiometricError);
        }
    }

    private async Task ValidatePinAsync()
    {
        IsLoading = true;
        bool isValid;
        try
        {
            isValid = await _securityService.ValidatePinAsync(_enteredPin);
        }
        finally
        {
            IsLoading = false;
        }

        if (isValid)
        {
            await UnlockAsync();
        }
        else
        {
            var lockout = _securityService.GetLockoutRemaining();
            var message = lockout > TimeSpan.Zero
                ? LocalizationResourceManager.Instance.Format(
                    "Security_LockoutMessageFormat",
                    "Too many incorrect attempts. Try again in {0} seconds.",
                    Math.Ceiling(lockout.TotalSeconds))
                : LocalizationResourceManager.Instance.GetString("Lock_WrongPin", "Invalid PIN");
            await ShowAlertAsync(
                LocalizationResourceManager.Instance.GetString("Common_ErrorTitle", "Error"),
                message);
            _enteredPin = "";
            UpdatePinDots();
        }
    }

    private async Task UnlockAsync()
    {
        _securityService.SetSessionAuthenticated(true);
        _enteredPin = "";
        UpdatePinDots();

        if (Shell.Current is not null)
        {
            await Shell.Current.GoToAsync("//dashboard");
        }
        else if (Application.Current?.Windows.Count > 0)
        {
            _lockNavigator.ShowApp(Application.Current.Windows[0], () => _serviceProvider.GetRequiredService<AppShell>());
        }
    }

    private static async Task ShowAlertAsync(string title, string message)
    {
        var ok = LocalizationResourceManager.Instance.GetString("Common_OK", "OK");
        if (Shell.Current is not null)
        {
            await Shell.Current.DisplayAlertAsync(title, message, ok);
            return;
        }

        var page = Application.Current?.Windows.FirstOrDefault()?.Page;
        if (page is not null)
        {
            await page.DisplayAlertAsync(title, message, ok);
        }
    }

    public async Task OnAppearingAsync()
    {
        _enteredPin = "";
        UpdatePinDots();

        await using var db = _factory.CreateDbContext();
        var settings = await db.AppSettings.FindAsync(1);
        bool biometricEnabled = settings?.IsPinEnabled == true && settings.IsBiometricEnabled;
        BiometricVisible = biometricEnabled && await _securityService.IsBiometricAvailableAsync();

        if (BiometricVisible && !_biometricPrompted)
        {
            _biometricPrompted = true;
            await UseBiometricAsync();
        }
    }
}
