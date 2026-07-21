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
    [ObservableProperty] private decimal balance;
    [ObservableProperty] private decimal totalConcession;
    [ObservableProperty] private decimal totalSurcharge;
    [ObservableProperty] private bool hasVariance;

    public ObservableCollection<PaymentLineItem> LineItems { get; } = new();
    public ObservableCollection<PaymentHistory> PaymentHistoryItems { get; } = new();

    public PaymentDetailViewModel(IPaymentService paymentService, IProfileService profileService)
    {
        _paymentService = paymentService;
        _profileService = profileService;
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(ProfileIdStr) or nameof(SideStr))
                Task.Run(LoadAsync);
        };
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        if (!int.TryParse(ProfileIdStr, out int pid)) return;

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
            await Shell.Current.DisplayAlertAsync("Error", $"Failed to load payment details: {ex.Message}", "OK");
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private async Task NavigateToAddPaymentAsync()
    {
        await Shell.Current.GoToAsync($"add-payment?ProfileIdStr={ProfileIdStr}&SideStr={SideStr}");
    }
}
