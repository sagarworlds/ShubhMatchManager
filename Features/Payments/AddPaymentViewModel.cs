using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ShubhMatchManager.Models;
using ShubhMatchManager.Services;
using System.Collections.ObjectModel;

namespace ShubhMatchManager.Features.Payments;

[QueryProperty(nameof(ProfileIdStr), "ProfileIdStr")]
[QueryProperty(nameof(SideStr), "SideStr")]
public partial class AddPaymentViewModel : ObservableObject
{
    private readonly IPaymentService _paymentService;
    private readonly IProfileService _profileService;

        [ObservableProperty] private string profileIdStr;
        [ObservableProperty] private string sideStr;
        [ObservableProperty] private Profile? currentProfile;
    
        [ObservableProperty] private decimal defaultAmount;
        [ObservableProperty] private decimal chargedAmount;
        [ObservableProperty] private int quantity;
        [ObservableProperty] private decimal totalCharged;
        [ObservableProperty] private decimal paidAmount;
        [ObservableProperty] private string customTitle;
    
        [ObservableProperty] private string varianceDisplay;
        [ObservableProperty] private Color varianceColor;
    
        [ObservableProperty] private PaymentMode selectedPaymentMode;
        [ObservableProperty] private string receiptNumber;
        [ObservableProperty] private string notes;
        [ObservableProperty] private DateTime paymentDate;
        [ObservableProperty] private bool isSaving;
        [ObservableProperty] private bool isCustomTitleVisible;

    public ObservableCollection<FeeCategory> FeeCategories { get; } = new();
    public ObservableCollection<PaymentMode> PaymentModes { get; } = new(Enum.GetValues<PaymentMode>());

    private FeeCategory? selectedFeeCategory;
    public FeeCategory? SelectedFeeCategory
    {
        get => selectedFeeCategory;
        set
        {
            if (SetProperty(ref selectedFeeCategory, value))
            {
                OnFeeCategoryChanged(value);
            }
        }
    }

    public AddPaymentViewModel(IPaymentService paymentService, IProfileService profileService)
    {
        ProfileIdStr = string.Empty;
        SideStr = string.Empty;
        Quantity = 1;
        CustomTitle = string.Empty;
        VarianceDisplay = string.Empty;
        VarianceColor = Colors.Gray;
        SelectedPaymentMode = PaymentMode.Cash;
        ReceiptNumber = string.Empty;
        Notes = string.Empty;
        PaymentDate = DateTime.Today;
        _paymentService = paymentService;
        _profileService = profileService;
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(ChargedAmount) or nameof(Quantity) or nameof(DefaultAmount))
                UpdateCalculations();
        };
    }

    [RelayCommand]
    private async Task LoadProfileAndCategoriesAsync()
    {
        try
        {
            if (int.TryParse(ProfileIdStr, out int pid))
            {
                CurrentProfile = await _profileService.GetByIdAsync(pid);
            }

            var categories = await _paymentService.GetActiveFeeCategoriesAsync();
            MainThread.BeginInvokeOnMainThread(() =>
            {
                FeeCategories.Clear();
                foreach (var cat in categories) FeeCategories.Add(cat);

                if (SelectedFeeCategory == null && FeeCategories.Count > 0)
                {
                    SelectedFeeCategory = FeeCategories[0];
                }
            });
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"AddPayment load failed: {ex}");
            if (Shell.Current is not null)
                await Shell.Current.DisplayAlertAsync("Error", "Could not load fee categories or profile.", "OK");
        }
    }

    private void OnFeeCategoryChanged(FeeCategory? category)
    {
        if (category == null) return;

        DefaultAmount = category.DefaultAmount;
        ChargedAmount = category.DefaultAmount;
        Quantity = 1;
        IsCustomTitleVisible = !category.IsSystemCategory || category.Name.Contains("Custom", StringComparison.OrdinalIgnoreCase);
        if (!IsCustomTitleVisible) CustomTitle = string.Empty;

        UpdateCalculations();
    }

    private void UpdateCalculations()
    {
        if (Quantity < 1) Quantity = 1;
        TotalCharged = ChargedAmount * Quantity;

        decimal unitDiff = ChargedAmount - DefaultAmount;
        decimal totalVariance = Math.Abs(unitDiff) * Quantity;

        if (unitDiff < 0)
        {
            decimal pct = DefaultAmount > 0 ? Math.Round(Math.Abs(unitDiff) / DefaultAmount * 100, 1) : 0;
            VarianceDisplay = $"🟢 Concession: ₹{totalVariance:N0} ({pct}% off)";
            VarianceColor = Color.FromArgb("#10B981");
        }
        else if (unitDiff > 0)
        {
            VarianceDisplay = $"🟡 Extra Charge: ₹{totalVariance:N0}";
            VarianceColor = Color.FromArgb("#F59E0B");
        }
        else
        {
            VarianceDisplay = "✓ Standard Rate";
            VarianceColor = Color.FromArgb("#64748B");
        }
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (IsSaving) return;

        if (SelectedFeeCategory == null)
        {
            await Shell.Current.DisplayAlertAsync("Validation Error", "Please select a fee category.", "OK");
            return;
        }

        if (!int.TryParse(ProfileIdStr, out int profileId))
        {
            await Shell.Current.DisplayAlertAsync("Error", "Invalid profile specified.", "OK");
            return;
        }

        if (!Enum.TryParse<PaymentSide>(SideStr, out var side))
        {
            side = PaymentSide.Groom;
        }

        // Validate up front so the broker gets a clear message (the service enforces the same rules).
        if (ChargedAmount < 0)
        {
            await Shell.Current.DisplayAlertAsync("Validation Error", "Charged amount cannot be negative.", "OK");
            return;
        }
        if (Quantity < 1)
        {
            await Shell.Current.DisplayAlertAsync("Validation Error", "Quantity must be at least 1.", "OK");
            return;
        }
        if (PaidAmount < 0)
        {
            await Shell.Current.DisplayAlertAsync("Validation Error", "Paid amount cannot be negative.", "OK");
            return;
        }
        if (PaidAmount > ChargedAmount * Quantity)
        {
            await Shell.Current.DisplayAlertAsync("Validation Error", "Paid amount cannot exceed the total charged.", "OK");
            return;
        }

        IsSaving = true;

        try
        {
            var payment = await _paymentService.GetOrCreatePaymentAsync(profileId, side);

            // Line item + payment history are written together in one transaction.
            await _paymentService.RecordPaymentAsync(
                payment.Id,
                SelectedFeeCategory.Id,
                ChargedAmount,
                Quantity,
                PaidAmount,
                Notes,
                string.IsNullOrWhiteSpace(CustomTitle) ? null : CustomTitle,
                SelectedPaymentMode,
                ReceiptNumber,
                PaymentDate
            );

            await MainThread.InvokeOnMainThreadAsync(async () =>
            {
                await Shell.Current.DisplayAlertAsync("Success", $"Payment of ₹{PaidAmount:N0} recorded successfully for {SelectedFeeCategory.Name}!", "OK");
                await Shell.Current.GoToAsync("..");
            });
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or DbUpdateException)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to save payment for profile {profileId}: {ex}");
            await MainThread.InvokeOnMainThreadAsync(async () =>
                await Shell.Current.DisplayAlertAsync("Error", $"Failed to save payment: {ex.Message}", "OK"));
        }
        finally
        {
            IsSaving = false;
        }
    }

    [RelayCommand]
    private async Task CancelAsync()
    {
        await Shell.Current.GoToAsync("..");
    }
}
