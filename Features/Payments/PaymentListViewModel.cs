using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ShubhMatchManager.Models;
using ShubhMatchManager.Services;
using System.Collections.ObjectModel;

namespace ShubhMatchManager.Features.Payments;

public record PaymentSummaryItem(Profile Profile, decimal Balance, PaymentSide Side, string ProfileId);

public partial class PaymentListViewModel : ObservableObject
{
    private readonly IPaymentService _paymentService;

    [ObservableProperty] private bool isLoading;
    [ObservableProperty] private decimal totalPendingAmount;
    [ObservableProperty] private string searchText;

    public ObservableCollection<PaymentSummaryItem> PendingItems { get; } = new();
    private List<PaymentSummaryItem> _allPendingItems = new();

    public PaymentListViewModel(IPaymentService paymentService)
    {
        SearchText = string.Empty;
        _paymentService = paymentService;
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SearchText))
                ApplyFilter();
        };
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        IsLoading = true;
        try
        {
            var items = await _paymentService.GetPendingPaymentsAsync();
            _allPendingItems = items
                .Select(x => new PaymentSummaryItem(x.Profile, x.Balance, x.Side, x.Profile.Id.ToString()))
                .ToList();

            ApplyFilter();
            TotalPendingAmount = _allPendingItems.Sum(x => x.Balance);
        }
        catch (Exception ex)
        {
            await MainThread.InvokeOnMainThreadAsync(async () =>
                await Shell.Current.DisplayAlertAsync("Error", $"Failed to load payments: {ex.Message}", "OK"));
        }
        finally
        {
            IsLoading = false;
        }
    }

    private void ApplyFilter()
    {
        PendingItems.Clear();
        var query = _allPendingItems.AsEnumerable();

        if (!string.IsNullOrWhiteSpace(SearchText))
        {
            var txt = SearchText.ToLower();
            query = query.Where(x =>
                x.Profile.FullName.ToLower().Contains(txt) ||
                x.Profile.ProfileId.ToLower().Contains(txt));
        }

        foreach (var item in query)
        {
            PendingItems.Add(item);
        }
    }

    [RelayCommand]
    private async Task NavigateToDetailAsync(PaymentSummaryItem item)
    {
        if (item == null) return;
        await Shell.Current.GoToAsync($"payment-detail?ProfileIdStr={item.ProfileId}&SideStr={item.Side}");
    }

    [RelayCommand]
    private void Search() => ApplyFilter();
}
