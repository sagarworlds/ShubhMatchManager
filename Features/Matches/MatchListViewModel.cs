using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ShubhMatchManager.Models;
using ShubhMatchManager.Services;
using System.Collections.ObjectModel;

namespace ShubhMatchManager.Features.Matches;

[QueryProperty(nameof(SelectedStatusFilter), "filter")]
[QueryProperty(nameof(SelectedStatusFilter), "Filter")]
public partial class MatchListViewModel : ObservableObject
{
    private readonly IMatchService _matchService;
    private readonly ILogger<MatchListViewModel>? _logger;

    [ObservableProperty] private bool isLoading;
    [ObservableProperty] private string selectedStatusFilter;
    [ObservableProperty] private int autoMatchCount;

    public ObservableCollection<MatchRecord> AllMatches { get; } = new();
    public ObservableCollection<MatchRecord> FilteredMatches { get; } = new();
    public ObservableCollection<string> StatusFilters { get; } = new(new[] { "All", "AutoPending", "Suggested", "FamilyContacted", "MeetingDone", "Accepted", "Rejected", "Married" });

    public MatchListViewModel(IMatchService matchService, ILogger<MatchListViewModel>? logger = null)
    {
        _logger = logger;
        SelectedStatusFilter = "All";
        _matchService = matchService;
    }

    partial void OnSelectedStatusFilterChanged(string value)
    {
        ApplyFilter();
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        if (IsLoading) return;
        IsLoading = true;
        try
        {
            var matches = await _matchService.GetAllAsync();
            AllMatches.Clear();
            foreach (var match in matches)
                AllMatches.Add(match);

            AutoMatchCount = matches.Count(m => m.IsAutoMatch && m.Status == MatchStatus.Suggested);
            ApplyFilter();
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Loading the match list failed.");
            if (Shell.Current is not null)
                await Shell.Current.DisplayAlertAsync(
                    LocalizationResourceManager.Instance.GetString("Common_ErrorTitle", "Error"),
                    LocalizationResourceManager.Instance.GetString("MatchList_LoadError", "Could not load matches."),
                    LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private void FilterByStatus(string status)
    {
        var normalized = string.IsNullOrWhiteSpace(status) ? "All" : status;
        if (string.Equals(SelectedStatusFilter, normalized, StringComparison.Ordinal))
        {
            ApplyFilter();
            return;
        }
        SelectedStatusFilter = normalized;
    }

    private void ApplyFilter()
    {
        var filter = string.IsNullOrWhiteSpace(SelectedStatusFilter) ? "All" : SelectedStatusFilter;
        FilteredMatches.Clear();

        IEnumerable<MatchRecord> matches;
        if (string.Equals(filter, "All", StringComparison.OrdinalIgnoreCase))
        {
            matches = AllMatches;
        }
        else if (string.Equals(filter, "AutoPending", StringComparison.OrdinalIgnoreCase))
        {
            matches = AllMatches.Where(m => m.IsAutoMatch && m.Status == MatchStatus.Suggested);
        }
        else
        {
            matches = AllMatches.Where(m => string.Equals(m.Status.ToString(), filter, StringComparison.OrdinalIgnoreCase));
        }

        foreach (var match in matches) FilteredMatches.Add(match);
    }

    [RelayCommand]
    private async Task NavigateToMatchDetailAsync(MatchRecord? match)
    {
        if (match is null) return;
        await Shell.Current.GoToAsync($"match-detail?MatchIdStr={match.Id}");
    }
}
