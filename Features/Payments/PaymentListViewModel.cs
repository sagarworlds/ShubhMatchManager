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
    private readonly ILogger<PaymentListViewModel>? _logger;

    [ObservableProperty] private bool isLoading;
    [ObservableProperty] private decimal totalPendingAmount;
    [ObservableProperty] private string searchText;

    public ObservableCollection<PaymentSummaryItem> PendingItems { get; } = new();
    private List<PaymentSummaryItem> _allPendingItems = new();

    public PaymentListViewModel(IPaymentService paymentService, ILogger<PaymentListViewModel>? logger = null)
    {
        _logger = logger;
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
            _logger?.LogError(ex, "Loading the payment list failed.");
            await MainThread.InvokeOnMainThreadAsync(async () =>
            {
                if (Shell.Current is not null)
                    await Shell.Current.DisplayAlertAsync(
                        LocalizationResourceManager.Instance.GetString("Common_ErrorTitle", "Error"),
                        LocalizationResourceManager.Instance.Format("PaymentList_LoadFailedFormat", "Failed to load payments: {0}", ex.Message),
                        LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
            });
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
