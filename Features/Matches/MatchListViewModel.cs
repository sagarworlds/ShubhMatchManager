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
        if (IsLoading) return;
        IsLoading = true;
        try
        {
            var matches = await _matchService.GetAllAsync();
            AllMatches.Clear();
            foreach (var match in matches)
                AllMatches.Add(match);

            AutoMatchCount = matches.Count(m => m.IsAutoMatch && m.Status == MatchStatus.Suggested);
            FilterByStatus(SelectedStatusFilter);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"MatchList load failed: {ex}");
            if (Shell.Current is not null)
                await Shell.Current.DisplayAlertAsync("Error", "Could not load matches.", "OK");
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private void FilterByStatus(string status)
    {
        SelectedStatusFilter = string.IsNullOrWhiteSpace(status) ? "All" : status;
        FilteredMatches.Clear();
        var matches = SelectedStatusFilter == "All"
            ? AllMatches
            : AllMatches.Where(m => m.Status.ToString() == SelectedStatusFilter);
        foreach (var match in matches) FilteredMatches.Add(match);
    }

    [RelayCommand]
    private async Task NavigateToMatchDetailAsync(MatchRecord? match)
    {
        if (match is null) return;
        await Shell.Current.GoToAsync($"match-detail?MatchIdStr={match.Id}");
    }
}
