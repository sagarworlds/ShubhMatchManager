using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ShubhMatchManager.Models;
using ShubhMatchManager.Services;
using System.Collections.ObjectModel;

namespace ShubhMatchManager.Features.Payments;

[QueryProperty(nameof(ProfileIdStr), "ProfileIdStr")]
[QueryProperty(nameof(SideStr), "SideStr")]
public partial class PaymentDetailViewModel : ObservableObject
{
    private readonly IPaymentService _paymentService;
    private readonly IProfileService _profileService;
    private readonly IDialogService _dialogs;
    private readonly ILogger<PaymentDetailViewModel>? _logger;

    [ObservableProperty] private string profileIdStr = string.Empty;
    [ObservableProperty] private string sideStr = string.Empty;
    [ObservableProperty] private Profile? currentProfile;
    [ObservableProperty] private Payment? currentPayment;
    [ObservableProperty] private bool isLoading;
    [ObservableProperty] private decimal totalDefault;
    [ObservableProperty] private decimal totalCharged;
    [ObservableProperty] private decimal totalPaid;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPendingBalance))]
    private decimal balance;
    [ObservableProperty] private decimal totalConcession;
    [ObservableProperty] private decimal totalSurcharge;
    [ObservableProperty] private bool hasVariance;

    public bool HasPendingBalance => Balance > 0;

    public ObservableCollection<PaymentLineItem> LineItems { get; } = new();
    public ObservableCollection<PaymentHistory> PaymentHistoryItems { get; } = new();

    public PaymentDetailViewModel(IPaymentService paymentService, IProfileService profileService, IDialogService dialogs, ILogger<PaymentDetailViewModel>? logger = null)
    {
        _logger = logger;
        _paymentService = paymentService;
        _profileService = profileService;
        _dialogs = dialogs;
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        if (IsLoading || !int.TryParse(ProfileIdStr, out int pid)) return;

        IsLoading = true;
        try
        {
            CurrentProfile = await _profileService.GetByIdAsync(pid);

            if (!Enum.TryParse<PaymentSide>(SideStr, out var side))
                side = PaymentSide.Groom;

            var payment = await _paymentService.GetOrCreatePaymentAsync(pid, side);
            CurrentPayment = payment;

            MainThread.BeginInvokeOnMainThread(() =>
            {
                LineItems.Clear();
                foreach (var item in payment.LineItems) LineItems.Add(item);

                PaymentHistoryItems.Clear();
                foreach (var h in payment.History.OrderByDescending(x => x.Date))
                    PaymentHistoryItems.Add(h);

                TotalDefault = payment.TotalDefault;
                TotalCharged = payment.TotalCharged;
                TotalPaid = payment.TotalPaid;
                Balance = payment.Balance;
                TotalConcession = payment.TotalConcession;
                TotalSurcharge = payment.TotalSurcharge;
                HasVariance = TotalConcession > 0 || TotalSurcharge > 0;
            });
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Loading the payment details failed.");
            await MainThread.InvokeOnMainThreadAsync(async () =>
            {
                if (Shell.Current is not null)
                    await Shell.Current.DisplayAlertAsync(
                        LocalizationResourceManager.Instance.GetString("Common_ErrorTitle", "Error"),
                        LocalizationResourceManager.Instance.Format("PaymentDetail_LoadFailedFormat", "Failed to load payment details: {0}", ex.Message),
                        LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
            });
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private async Task NavigateToAddPaymentAsync()
    {
        var side = CurrentPayment?.Side.ToString() ?? SideStr;
        await Shell.Current.GoToAsync($"add-payment?ProfileIdStr={ProfileIdStr}&SideStr={side}&Mode=charge");
    }

    [RelayCommand]
    private async Task NavigateToCollectPaymentAsync()
    {
        var side = CurrentPayment?.Side.ToString() ?? SideStr;
        await Shell.Current.GoToAsync($"add-payment?ProfileIdStr={ProfileIdStr}&SideStr={side}&Mode=collect");
    }

    [RelayCommand]
    private async Task DeleteHistoryAsync(PaymentHistory history)
    {
        if (history == null) return;

        bool confirm = await _dialogs.ConfirmAsync(
            LocalizationResourceManager.Instance.GetString("Common_ConfirmDeleteTitle", "Confirm Delete"),
            LocalizationResourceManager.Instance.Format("PaymentDetail_DeleteReceiptConfirmFormat", "Are you sure you want to delete this payment transaction of ₹{0:N0}?", history.Amount),
            LocalizationResourceManager.Instance.GetString("Common_Delete", "Delete"),
            LocalizationResourceManager.Instance.GetString("Common_Cancel", "Cancel"));

        if (confirm)
        {
            try
            {
                await _paymentService.DeletePaymentHistoryAsync(history.Id);
                await LoadAsync();
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Deleting a payment entry failed.");
                await MainThread.InvokeOnMainThreadAsync(async () =>
                {
                    if (Shell.Current is not null)
                        await Shell.Current.DisplayAlertAsync(
                            LocalizationResourceManager.Instance.GetString("Common_ErrorTitle", "Error"),
                            LocalizationResourceManager.Instance.Format("PaymentDetail_DeleteReceiptFailedFormat", "Failed to delete receipt: {0}", ex.Message),
                            LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
                });
            }
        }
    }

    [RelayCommand]
    private async Task EditHistoryAsync(PaymentHistory history)
    {
        if (history == null) return;

        string? result = await _dialogs.PromptAsync(
            LocalizationResourceManager.Instance.GetString("PaymentDetail_EditReceiptTitle", "Edit Transaction Amount"),
            LocalizationResourceManager.Instance.Format("PaymentDetail_EditReceiptPromptFormat", "Enter new amount for payment on {0:dd MMM yyyy}:", history.Date),
            initialValue: history.Amount.ToString("F0"),
            keyboard: Keyboard.Numeric);

        if (!string.IsNullOrWhiteSpace(result) && decimal.TryParse(result, out decimal newAmount) && newAmount > 0)
        {
            try
            {
                await _paymentService.UpdatePaymentHistoryAsync(
                    history.Id,
                    newAmount,
                    history.PaymentMode,
                    history.ReceiptNumber,
                    history.Notes,
                    history.Date);

                await LoadAsync();
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Changing a payment entry failed.");
                await MainThread.InvokeOnMainThreadAsync(async () =>
                {
                    if (Shell.Current is not null)
                        await Shell.Current.DisplayAlertAsync(
                            LocalizationResourceManager.Instance.GetString("Common_ErrorTitle", "Error"),
                            LocalizationResourceManager.Instance.Format("PaymentDetail_UpdateReceiptFailedFormat", "Failed to update receipt: {0}", ex.Message),
                            LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
                });
            }
        }
    }

    [RelayCommand]
    private async Task DeleteLineItemAsync(PaymentLineItem item)
    {
        if (item == null) return;

        bool confirm = await _dialogs.ConfirmAsync(
            LocalizationResourceManager.Instance.GetString("Common_ConfirmDeleteTitle", "Confirm Delete"),
            LocalizationResourceManager.Instance.Format("PaymentDetail_DeleteLineItemConfirmFormat", "Delete fee item '{0}'?", item.DisplayName),
            LocalizationResourceManager.Instance.GetString("Common_Delete", "Delete"),
            LocalizationResourceManager.Instance.GetString("Common_Cancel", "Cancel"));

        if (confirm)
        {
            try
            {
                await _paymentService.DeleteLineItemAsync(item.Id);
                await LoadAsync();
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Deleting a fee line failed.");
                await MainThread.InvokeOnMainThreadAsync(async () =>
                {
                    if (Shell.Current is not null)
                        await Shell.Current.DisplayAlertAsync(
                            LocalizationResourceManager.Instance.GetString("PaymentDetail_CannotDeleteItemTitle", "Cannot Delete Item"),
                            ex.Message,
                            LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
                });
            }
        }
    }
}
