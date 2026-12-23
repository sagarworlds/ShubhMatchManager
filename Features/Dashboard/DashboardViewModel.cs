using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ShubhMatchManager.Services;
using ShubhMatchManager.Data;
using ShubhMatchManager.Models;
using System.Collections.ObjectModel;

namespace ShubhMatchManager.Features.Dashboard;

public partial class DashboardViewModel : ObservableObject
{
    private readonly IReportService _reportService;
    private readonly IProfileService _profileService;
    private readonly IDbContextFactory<AppDbContext> _factory;
    private readonly ILogger<DashboardViewModel>? _logger;

        [ObservableProperty] private int totalMale;
        [ObservableProperty] private int totalFemale;
        [ObservableProperty] private int newThisMonth;
        [ObservableProperty] private int autoMatchPending;
        [ObservableProperty] private int activeMatches;
        [ObservableProperty] private int upcomingMeetings;
        [ObservableProperty] private int pendingPaymentsCount;
        [ObservableProperty] private int successfulMarriages;

        [ObservableProperty] private decimal pendingPaymentsAmount;
        [ObservableProperty] private decimal incomeThisMonth;

        [ObservableProperty] private ObservableCollection<Profile> recentProfiles;

        [ObservableProperty] private string greetingText;
        [ObservableProperty] private string brokerName;

        [ObservableProperty] private bool isLoading;
        [ObservableProperty] private bool isRefreshing;
        private bool _isLoadingData;

    public DashboardViewModel(IReportService reportService, IProfileService profileService, IDbContextFactory<AppDbContext> factory, ILogger<DashboardViewModel>? logger = null)
    {
        _logger = logger;
        RecentProfiles = new();
        GreetingText = string.Empty;
        _reportService = reportService;
        _profileService = profileService;
        _factory = factory;
        BrokerName = LocalizationResourceManager.Instance.GetString("Dashboard_BrokerDefault", "Broker");

        SetGreetingText();
        LocalizationResourceManager.Instance.PropertyChanged += (_, _) => SetGreetingText();
    }

    private void SetGreetingText()
    {
        int hour = DateTime.Now.Hour;
        string key = hour < 12 ? "Dashboard_Greeting_Morning" : hour < 17 ? "Dashboard_Greeting_Afternoon" : "Dashboard_Greeting_Evening";
        string fallback = hour < 12 ? "Good Morning" : hour < 17 ? "Good Afternoon" : "Good Evening";
        string greeting = LocalizationResourceManager.Instance.GetString(key, fallback);
        GreetingText = $"{greeting}, {BrokerName}";
    }

    [RelayCommand]
    private async Task LoadDataAsync()
    {
        if (_isLoadingData) return;
        _isLoadingData = true;
        IsLoading = true;

        try
        {
            // Load broker name from settings
            await using var db = _factory.CreateDbContext();
            var settings = await db.AppSettings.FindAsync(1);
            BrokerName = !string.IsNullOrWhiteSpace(settings?.BrokerName)
                ? settings.BrokerName
                : LocalizationResourceManager.Instance.GetString("Dashboard_BrokerDefault", "Broker");
            SetGreetingText();

            // Load dashboard stats from ReportService
            var stats = await _reportService.GetDashboardStatsAsync();
            TotalMale = stats.TotalMaleProfiles;
            TotalFemale = stats.TotalFemaleProfiles;
            NewThisMonth = stats.NewProfilesThisMonth;
            AutoMatchPending = stats.AutoMatchesPending;
            ActiveMatches = stats.ActiveMatches;
            UpcomingMeetings = stats.UpcomingMeetings;
            PendingPaymentsCount = stats.PendingPaymentsCount;
            SuccessfulMarriages = stats.SuccessfulMarriages;
            PendingPaymentsAmount = stats.PendingPaymentsAmount;
            IncomeThisMonth = stats.IncomeThisMonth;

            // Load recent profiles
            var recent = await _profileService.GetRecentAsync(8);
            RecentProfiles.Clear();
            foreach (var p in recent)
                RecentProfiles.Add(p);
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Loading the dashboard failed.");
            if (Shell.Current is not null)
                await Shell.Current.DisplayAlertAsync(
                    LocalizationResourceManager.Instance.GetString("Common_ErrorTitle", "Error"),
                    LocalizationResourceManager.Instance.Format("Dashboard_LoadFailedFormat", "Failed to load dashboard: {0}", ex.Message),
                    LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
        }
        finally
        {
            _isLoadingData = false;
            IsLoading = false;
            IsRefreshing = false;
        }
    }

    [RelayCommand]
    private async Task NavigateToProfileAsync(Profile? profile)
    {
        if (profile is null) return;
        await Shell.Current.GoToAsync($"profile-detail?ProfileId={profile.Id}");
    }

    [RelayCommand]
    private async Task NavigateToMaleProfiles() => await Shell.Current.GoToAsync("//profiles?gender=Male");

    [RelayCommand]
    private async Task NavigateToFemaleProfiles() => await Shell.Current.GoToAsync("//profiles?gender=Female");

    [RelayCommand]
    private async Task NavigateToAutoMatches() => await Shell.Current.GoToAsync("matches?filter=AutoPending");

    [RelayCommand]
    private async Task NavigateToMatches() => await Shell.Current.GoToAsync("matches");

    [RelayCommand]
    private async Task NavigateToMarriages() => await Shell.Current.GoToAsync("marriage-list");

    [RelayCommand]
    private async Task NavigateToReports() => await Shell.Current.GoToAsync("reports");

    [RelayCommand]
    private async Task NavigateToSettings() => await Shell.Current.GoToAsync("settings");

    [RelayCommand]
    private async Task NavigateToAddMaleProfile() => await Shell.Current.GoToAsync("add-edit-profile?gender=Male");

    [RelayCommand]
    private async Task NavigateToAddFemaleProfile() => await Shell.Current.GoToAsync("add-edit-profile?gender=Female");

    [RelayCommand]
    private async Task NavigateToPayments() => await Shell.Current.GoToAsync("//payments");
}
