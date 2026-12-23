using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ShubhMatchManager.Models;
using ShubhMatchManager.Services;
using System.Collections.ObjectModel;

namespace ShubhMatchManager.Features.Payments;

[QueryProperty(nameof(ProfileIdStr), "ProfileIdStr")]
[QueryProperty(nameof(SideStr), "SideStr")]
[QueryProperty(nameof(ModeStr), "Mode")]
[QueryProperty(nameof(ModeStr), "mode")]
public partial class AddPaymentViewModel : ObservableObject
{
    private readonly IPaymentService _paymentService;
    private readonly IProfileService _profileService;
    private readonly IDialogService _dialogs;
    private readonly IAppLockNavigator _lockNavigator;
    private readonly ILogger<AddPaymentViewModel>? _logger;
    private bool _modeInitialized;

        [ObservableProperty] private string profileIdStr;
        [ObservableProperty] private string sideStr;
        [ObservableProperty] private string modeStr = string.Empty;
        [ObservableProperty] private Profile? currentProfile;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsChargeMode))]
        [NotifyPropertyChangedFor(nameof(ActiveMode))]
        private bool isPaymentOnly;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasExistingBalance))]
        private decimal existingBalance;

        public bool IsChargeMode => !IsPaymentOnly;
        public bool HasExistingBalance => ExistingBalance > 0;
        public string ActiveMode => IsPaymentOnly ? "collect" : "charge";

        [ObservableProperty] private decimal defaultAmount;
        [ObservableProperty] private decimal? chargedAmount;
        [ObservableProperty] private int? quantity;
        [ObservableProperty] private decimal totalCharged;
        [ObservableProperty] private decimal? paidAmount;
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

    public AddPaymentViewModel(IPaymentService paymentService, IProfileService profileService, IDialogService dialogs, IAppLockNavigator lockNavigator, ILogger<AddPaymentViewModel>? logger = null)
    {
        _logger = logger;
        ProfileIdStr = string.Empty;
        SideStr = string.Empty;
        Quantity = 1;
        PaidAmount = null;
        CustomTitle = string.Empty;
        VarianceDisplay = string.Empty;
        VarianceColor = Colors.Gray;
        SelectedPaymentMode = PaymentMode.Cash;
        ReceiptNumber = string.Empty;
        Notes = string.Empty;
        PaymentDate = DateTime.Today;
        _paymentService = paymentService;
        _profileService = profileService;
        _dialogs = dialogs;
        _lockNavigator = lockNavigator;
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
            decimal balance = 0m;
            if (int.TryParse(ProfileIdStr, out int pid))
            {
                CurrentProfile = await _profileService.GetByIdAsync(pid);
                if (!Enum.TryParse<PaymentSide>(SideStr, out var side))
                    side = PaymentSide.Groom;
                var existingPayment = await _paymentService.GetPaymentAsync(pid, side);
                balance = existingPayment?.Balance ?? 0m;
            }

            ExistingBalance = balance;
            if (!_modeInitialized)
            {
                _modeInitialized = true;
                if (string.Equals(ModeStr, "collect", StringComparison.OrdinalIgnoreCase) && balance > 0)
                {
                    IsPaymentOnly = true;
                    PaidAmount = balance;
                }
                else
                {
                    IsPaymentOnly = false;
                }
            }
            else if (IsPaymentOnly && balance <= 0)
            {
                IsPaymentOnly = false;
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
            _logger?.LogError(ex, "Loading the payment form failed.");
            await ShowAlertAsync(
                LocalizationResourceManager.Instance.GetString("Common_ErrorTitle", "Error"),
                LocalizationResourceManager.Instance.GetString("Payment_LoadError", "Could not load fee categories or profile."));
        }
    }

    [RelayCommand]
    private void SetMode(string mode)
    {
        if (string.Equals(mode, "collect", StringComparison.OrdinalIgnoreCase) && HasExistingBalance)
        {
            IsPaymentOnly = true;
            if ((PaidAmount ?? 0m) <= 0 || PaidAmount > ExistingBalance)
                PaidAmount = ExistingBalance;
        }
        else
        {
            IsPaymentOnly = false;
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
        var rate = ChargedAmount ?? 0m;
        var qty = Quantity ?? 0;
        TotalCharged = rate * qty;

        decimal unitDiff = rate - DefaultAmount;
        decimal totalVariance = Math.Abs(unitDiff) * qty;

        if (unitDiff < 0)
        {
            decimal pct = DefaultAmount > 0 ? Math.Round(Math.Abs(unitDiff) / DefaultAmount * 100, 1) : 0;
            VarianceDisplay = LocalizationResourceManager.Instance.Format(
                "Payment_ConcessionFormat",
                "🟢 Concession: ₹{0:N0} ({1}% off)",
                totalVariance, pct);
            VarianceColor = Color.FromArgb("#10B981");
        }
        else if (unitDiff > 0)
        {
            VarianceDisplay = LocalizationResourceManager.Instance.Format(
                "Payment_ExtraChargeFormat",
                "🟡 Extra Charge: ₹{0:N0}",
                totalVariance);
            VarianceColor = Color.FromArgb("#F59E0B");
        }
        else
        {
            VarianceDisplay = "✓ " + LocalizationResourceManager.Instance.GetString("Payment_StandardRate", "Standard Rate");
            VarianceColor = Color.FromArgb("#64748B");
        }
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (IsSaving) return;

        if (!int.TryParse(ProfileIdStr, out int profileId))
        {
            await ShowAlertAsync(
                LocalizationResourceManager.Instance.GetString("Common_ErrorTitle", "Error"),
                LocalizationResourceManager.Instance.GetString("Payment_InvalidProfileError", "Invalid profile specified."));
            return;
        }

        if (!Enum.TryParse<PaymentSide>(SideStr, out var side))
        {
            side = PaymentSide.Groom;
        }

        var paid = PaidAmount ?? 0m;
        if (paid < 0)
        {
            await ShowAlertAsync(
                LocalizationResourceManager.Instance.GetString("Common_ValidationTitle", "Validation Error"),
                LocalizationResourceManager.Instance.GetString("Payment_NegativePaidError", "Paid amount cannot be negative."));
            return;
        }

        if (IsPaymentOnly)
        {
            if (paid <= 0)
            {
                await ShowAlertAsync(
                    LocalizationResourceManager.Instance.GetString("Common_ValidationTitle", "Validation Error"),
                    LocalizationResourceManager.Instance.GetString("Payment_PositivePaidError", "Payment amount must be greater than zero."));
                return;
            }

            IsSaving = true;
            try
            {
                var payment = await _paymentService.GetOrCreatePaymentAsync(profileId, side);
                if (paid > payment.Balance)
                {
                    await ShowAlertAsync(
                        LocalizationResourceManager.Instance.GetString("Common_ValidationTitle", "Validation Error"),
                        LocalizationResourceManager.Instance.Format("Payment_ExceedsBalanceFormat", "Paid amount (₹{0:N0}) cannot exceed the pending balance (₹{1:N0}).", paid, payment.Balance));
                    return;
                }

                await _paymentService.AddPaymentHistoryAsync(
                    payment.Id,
                    paid,
                    SelectedPaymentMode,
                    ReceiptNumber,
                    Notes,
                    PaymentDate);

                await NavigateAfterSaveAsync(
                    LocalizationResourceManager.Instance.Format("Payment_CollectSuccessFormat", "Payment of ₹{0:N0} collected successfully!", paid));
            }
            catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or DbUpdateException)
            {
                _logger?.LogError(ex, "Collecting a payment failed for profile {ProfileRowId}.", profileId);
                await ShowAlertAsync(
                    LocalizationResourceManager.Instance.GetString("Common_ErrorTitle", "Error"),
                    LocalizationResourceManager.Instance.Format("Payment_SaveFailedFormat", "Failed to save payment: {0}", ex.Message));
            }
            finally
            {
                IsSaving = false;
            }
            return;
        }

        if (SelectedFeeCategory == null)
        {
            await ShowAlertAsync(
                LocalizationResourceManager.Instance.GetString("Common_ValidationTitle", "Validation Error"),
                LocalizationResourceManager.Instance.GetString("Payment_SelectCategoryError", "Please select a fee category."));
            return;
        }

        var charged = ChargedAmount ?? 0m;
        var qty = Quantity ?? 0;

        // Validate up front so the broker gets a clear message (the service enforces the same rules).
        if (charged < 0)
        {
            await ShowAlertAsync(
                LocalizationResourceManager.Instance.GetString("Common_ValidationTitle", "Validation Error"),
                LocalizationResourceManager.Instance.GetString("Payment_NegativeChargedError", "Charged amount cannot be negative."));
            return;
        }
        if (qty < 1)
        {
            await ShowAlertAsync(
                LocalizationResourceManager.Instance.GetString("Common_ValidationTitle", "Validation Error"),
                LocalizationResourceManager.Instance.GetString("Payment_MinQuantityError", "Quantity must be at least 1."));
            return;
        }
        if (paid > charged * qty)
        {
            await ShowAlertAsync(
                LocalizationResourceManager.Instance.GetString("Common_ValidationTitle", "Validation Error"),
                LocalizationResourceManager.Instance.GetString("Payment_ExceedsChargedError", "Paid amount cannot exceed the total charged."));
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
                charged,
                qty,
                paid,
                Notes,
                string.IsNullOrWhiteSpace(CustomTitle) ? null : CustomTitle,
                SelectedPaymentMode,
                ReceiptNumber,
                PaymentDate
            );

            await NavigateAfterSaveAsync(
                LocalizationResourceManager.Instance.Format("Payment_RecordSuccessFormat", "Payment of ₹{0:N0} recorded successfully for {1}!", paid, SelectedFeeCategory.Name));
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or DbUpdateException)
        {
            _logger?.LogError(ex, "Saving a payment failed for profile {ProfileRowId}.", profileId);
            await ShowAlertAsync(
                LocalizationResourceManager.Instance.GetString("Common_ErrorTitle", "Error"),
                LocalizationResourceManager.Instance.Format("Payment_SaveFailedFormat", "Failed to save payment: {0}", ex.Message));
        }
        finally
        {
            IsSaving = false;
        }
    }

    // A save can finish while the app is locked: report it once the app is back.
    private async Task ShowAlertAsync(string title, string message)
    {
        if (!await _lockNavigator.WaitForAppAsync()) return;
        await _dialogs.AlertAsync(title, message, LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
    }

    private async Task NavigateAfterSaveAsync(string message)
    {
        await ShowAlertAsync(LocalizationResourceManager.Instance.GetString("Common_Success", "Success"), message);
        // Leaving the form keeps the same payment from being saved a second time.
        await _lockNavigator.GoBackAsync();
    }

    [RelayCommand]
    private async Task CancelAsync()
    {
        if (Shell.Current is not null)
            await Shell.Current.GoToAsync("..");
    }
}
