using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ShubhMatchManager.Services;
using System.Collections.ObjectModel;

namespace ShubhMatchManager.Features.Reports;

public partial class ReportsViewModel : ObservableObject
{
    private readonly IReportService _reportService;
    private readonly ILogger<ReportsViewModel>? _logger;

        [ObservableProperty] private int totalProfiles;
        [ObservableProperty] private int maleCount;
        [ObservableProperty] private int femaleCount;
        [ObservableProperty] private int activeCount;
        [ObservableProperty] private int inactiveCount;
        [ObservableProperty] private int successfulMarriages;
        [ObservableProperty] private decimal pendingPaymentsAmount;
        [ObservableProperty] private decimal incomeThisMonth;
        [ObservableProperty] private decimal incomeThisYear;
        [ObservableProperty] private decimal totalConcessions;
        [ObservableProperty] private decimal totalSurcharges;
        [ObservableProperty] private decimal netVariance;
        [ObservableProperty] private int selectedYear;
        [ObservableProperty] private bool isLoading;

    public ObservableCollection<MonthlyIncome> MonthlyIncomeData { get; } = new();

    public ReportsViewModel(IReportService reportService, ILogger<ReportsViewModel>? logger = null)
    {
        _logger = logger;
        SelectedYear = DateTime.Now.Year;
        _reportService = reportService;
    }

    /// <summary>Loads the report figures for <see cref="SelectedYear"/> from <see cref="IReportService"/>.</summary>
    [RelayCommand]
    private async Task LoadAsync()
    {
        IsLoading = true;
        try
        {
            // Awaited one after another: the services may share a single DbContext, which
            // does not support concurrent operations.
            var year = SelectedYear;
            // Inclusive range covering the whole year without dropping the last second.
            var yearStart = new DateTime(year, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            var yearEnd = yearStart.AddYears(1).AddTicks(-1);

            var stats = await _reportService.GetDashboardStatsAsync();
            var active = await _reportService.GetActiveProfileCountAsync();
            var inactive = await _reportService.GetInactiveProfileCountAsync();
            var marriages = await _reportService.GetSuccessfulMarriagesCountAsync();
            var pending = await _reportService.GetPendingPaymentsAmountAsync();
            var incomeYear = await _reportService.GetIncomeAsync(yearStart, yearEnd);
            var concessions = await _reportService.GetTotalConcessionAsync(yearStart, yearEnd);
            var surcharges = await _reportService.GetTotalSurchargeAsync(yearStart, yearEnd);
            var monthly = await _reportService.GetMonthlyIncomeAsync(year);

            // A newer load (year changed meanwhile) must not be overwritten by this one.
            if (year != SelectedYear) return;

            ActiveCount = active;
            InactiveCount = inactive;
            TotalProfiles = active + inactive;
            MaleCount = stats.TotalMaleProfiles;
            FemaleCount = stats.TotalFemaleProfiles;
            SuccessfulMarriages = marriages;
            PendingPaymentsAmount = pending;
            IncomeThisMonth = stats.IncomeThisMonth;
            IncomeThisYear = incomeYear;
            TotalConcessions = concessions;
            TotalSurcharges = surcharges;
            NetVariance = surcharges - concessions;

            var max = monthly.Count > 0 ? monthly.Values.Max() : 0m;
            MonthlyIncomeData.Clear();
            foreach (var (month, amount) in monthly)
            {
                MonthlyIncomeData.Add(new MonthlyIncome(
                    month, amount, max > 0 ? (double)(amount / max) * 100.0 : 0.0));
            }
        }
        catch (Exception ex)
        {
            // Report the failure instead of silently showing stale or fabricated numbers.
            _logger?.LogError(ex, "Loading the reports for {Year} failed.", SelectedYear);
            if (Shell.Current is not null)
                await Shell.Current.DisplayAlertAsync(
                    LocalizationResourceManager.Instance.GetString("Nav_Reports", "Reports"),
                    LocalizationResourceManager.Instance.GetString("Reports_LoadError", "Could not load the report data."),
                    LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private void PreviousYear()
    {
        SelectedYear--;
        LoadCommand.Execute(null);
    }

    [RelayCommand]
    private void NextYear()
    {
        SelectedYear++;
        LoadCommand.Execute(null);
    }
}

public record MonthlyIncome(string Month, decimal Amount, double BarPercent);
