using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ShubhMatchManager.Models;
using ShubhMatchManager.Services;
using System.Collections.ObjectModel;

namespace ShubhMatchManager.Features.Matches;

public partial class MatchListViewModel : ObservableObject
{
    private readonly IMatchService _matchService;

        [ObservableProperty] private bool isLoading;
        [ObservableProperty] private string selectedStatusFilter;
        [ObservableProperty] private int autoMatchCount;

    public ObservableCollection<MatchRecord> AllMatches { get; } = new();
    public ObservableCollection<MatchRecord> FilteredMatches { get; } = new();
    public ObservableCollection<string> StatusFilters { get; } = new(new[] { "All", "Suggested", "FamilyContacted", "MeetingDone", "Accepted", "Rejected", "Married" });

    public MatchListViewModel(IMatchService matchService)
    {
        SelectedStatusFilter = "All";
        _matchService = matchService;
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        IsLoading = true;
        AllMatches.Clear();
        FilteredMatches.Clear();
        // Load matches
        IsLoading = false;
    }

    [RelayCommand]
    private void FilterByStatus(string status)
    {
        SelectedStatusFilter = status;
        FilteredMatches.Clear();
        var matches = status == "All" ? AllMatches : AllMatches.Where(m => m.Status.ToString() == status);
        foreach (var match in matches) FilteredMatches.Add(match);
    }

    [RelayCommand]
    private async Task NavigateToMatchDetailAsync(MatchRecord match)
    {
        await Shell.Current.GoToAsync($"match-detail?MatchIdStr={match.Id}");
    }
}
