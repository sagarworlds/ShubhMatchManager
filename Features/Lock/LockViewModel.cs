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

    [ObservableProperty] private string pinDots;
    [ObservableProperty] private bool isLoading;
    [ObservableProperty] private bool biometricVisible;

    private string _enteredPin = "";

    /// <summary>
    /// Raised after a correct PIN. The host (App) swaps the window root back to the AppShell;
    /// LockPage is not hosted in a Shell so Shell.Current cannot be used for navigation.
    /// </summary>
    public event Action? Unlocked;
    private bool _biometricPrompted;

    public LockViewModel(
        ISecurityService securityService,
        IDbContextFactory<AppDbContext> factory,
        IServiceProvider serviceProvider)
    {
        PinDots = "";
        _securityService = securityService;
        _factory = factory;
        _serviceProvider = serviceProvider;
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
            authenticated = await _securityService.AuthenticateWithBiometricAsync("Unlock Shubh Match Manager");
        }
        finally
        {
            IsLoading = false;
        }

        if (authenticated)
        {
            await UnlockAsync();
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
                ? $"Too many incorrect attempts. Try again in {Math.Ceiling(lockout.TotalSeconds)} seconds."
                : "Invalid PIN";
            await ShowAlertAsync("Error", message);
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
            Application.Current.Windows[0].Page = _serviceProvider.GetRequiredService<AppShell>();
        }
    }

    private static async Task ShowAlertAsync(string title, string message)
    {
        if (Shell.Current is not null)
        {
            await Shell.Current.DisplayAlertAsync(title, message, "OK");
            return;
        }

        var page = Application.Current?.Windows.FirstOrDefault()?.Page;
        if (page is not null)
        {
            await page.DisplayAlertAsync(title, message, "OK");
        }
    }

    public async Task OnAppearingAsync()
    {
        _enteredPin = "";
        UpdatePinDots();

        await using var db = _factory.CreateDbContext();
        var settings = await db.AppSettings.FindAsync(1);
        bool biometricEnabled = settings?.IsBiometricEnabled == true;
        BiometricVisible = biometricEnabled && await _securityService.IsBiometricAvailableAsync();

        if (BiometricVisible && !_biometricPrompted)
        {
            _biometricPrompted = true;
            await UseBiometricAsync();
        }
    }
}
