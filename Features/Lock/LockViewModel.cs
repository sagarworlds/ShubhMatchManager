using ShubhMatchManager.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ShubhMatchManager.Services;
using System.Threading.Tasks;

namespace ShubhMatchManager.Features.Lock;

public partial class LockViewModel : ObservableObject
{
    private readonly ISecurityService _securityService;
    private readonly AppDbContext _db; // Placeholder for AppDbContext

        [ObservableProperty] private string pinDots;

        [ObservableProperty] private bool isLoading;

        [ObservableProperty] private bool biometricVisible;

    private string _enteredPin = "";

    public LockViewModel(ISecurityService securityService, AppDbContext db)
    {
        PinDots = "";
        _securityService = securityService;
        _db = db;
    }

    [RelayCommand]
    private async Task DigitPressedAsync(string digit)
    {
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
        // Biometric logic here
    }

    private async Task ValidatePinAsync()
    {
        IsLoading = true;
        bool isValid = await _securityService.ValidatePinAsync(_enteredPin);
        IsLoading = false;

        if (isValid)
        {
            _securityService.SetSessionAuthenticated(true);
            await Microsoft.Maui.Controls.Shell.Current.GoToAsync("//dashboard");
        }
        else
        {
            await Microsoft.Maui.Controls.Shell.Current.DisplayAlertAsync("Error", "Invalid PIN", "OK");
            _enteredPin = "";
            UpdatePinDots();
        }
    }

    public async Task OnAppearingAsync()
    {
        // Load settings and check if biometric should be triggered automatically
        BiometricVisible = true; // Assuming available
    }
}
