using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ShubhMatchManager.Services;
using System.Collections.ObjectModel;

namespace ShubhMatchManager.Features.Reports;

public partial class ReportsViewModel : ObservableObject
{
    private readonly IReportService _reportService;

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

    public ReportsViewModel(IReportService reportService)
    {
        SelectedYear = DateTime.Now.Year;
        _reportService = reportService;
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        IsLoading = true;
        // mock load
        TotalProfiles = 150;
        MaleCount = 80;
        FemaleCount = 70;
        IncomeThisMonth = 50000;
        IsLoading = false;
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
