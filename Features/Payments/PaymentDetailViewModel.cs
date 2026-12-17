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

    public PaymentDetailViewModel(IPaymentService paymentService, IProfileService profileService)
    {
        _paymentService = paymentService;
        _profileService = profileService;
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
            await MainThread.InvokeOnMainThreadAsync(async () =>
                await Shell.Current.DisplayAlertAsync("Error", $"Failed to load payment details: {ex.Message}", "OK"));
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

        bool confirm = await MainThread.InvokeOnMainThreadAsync(async () =>
            await Shell.Current.DisplayAlertAsync("Confirm Delete", $"Are you sure you want to delete this payment transaction of ₹{history.Amount:N0}?", "Delete", "Cancel"));

        if (confirm)
        {
            try
            {
                await _paymentService.DeletePaymentHistoryAsync(history.Id);
                await LoadAsync();
            }
            catch (Exception ex)
            {
                await MainThread.InvokeOnMainThreadAsync(async () =>
                    await Shell.Current.DisplayAlertAsync("Error", $"Failed to delete receipt: {ex.Message}", "OK"));
            }
        }
    }

    [RelayCommand]
    private async Task EditHistoryAsync(PaymentHistory history)
    {
        if (history == null) return;

        string? result = await MainThread.InvokeOnMainThreadAsync(async () =>
            await Shell.Current.DisplayPromptAsync(
                "Edit Transaction Amount",
                $"Enter new amount for payment on {history.Date:dd MMM yyyy}:",
                initialValue: history.Amount.ToString("F0"),
                keyboard: Keyboard.Numeric));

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
                await MainThread.InvokeOnMainThreadAsync(async () =>
                    await Shell.Current.DisplayAlertAsync("Error", $"Failed to update receipt: {ex.Message}", "OK"));
            }
        }
    }

    [RelayCommand]
    private async Task DeleteLineItemAsync(PaymentLineItem item)
    {
        if (item == null) return;

        bool confirm = await MainThread.InvokeOnMainThreadAsync(async () =>
            await Shell.Current.DisplayAlertAsync("Confirm Delete", $"Delete fee item '{item.DisplayName}'?", "Delete", "Cancel"));

        if (confirm)
        {
            try
            {
                await _paymentService.DeleteLineItemAsync(item.Id);
                await LoadAsync();
            }
            catch (Exception ex)
            {
                await MainThread.InvokeOnMainThreadAsync(async () =>
                    await Shell.Current.DisplayAlertAsync("Cannot Delete Item", ex.Message, "OK"));
            }
        }
    }
}
