using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ShubhMatchManager.Models;
using ShubhMatchManager.Services;
using System.Collections.ObjectModel;

namespace ShubhMatchManager.Features.Matches;

[QueryProperty(nameof(MatchIdStr), "MatchIdStr")]
public partial class MatchDetailViewModel : ObservableObject
{
    private readonly IMatchService _matchService;

        [ObservableProperty] private string matchIdStr;
        [ObservableProperty] private MatchRecord? currentMatch;
        [ObservableProperty] private Profile? groomProfile;
        [ObservableProperty] private Profile? brideProfile;
        [ObservableProperty] private bool isLoading;
        [ObservableProperty] private string editableNotes;
        [ObservableProperty] private List<dynamic> compatibilityBreakdown;
        [ObservableProperty] private MatchStatus currentStatus;
    
    public ObservableCollection<Meeting> Meetings { get; } = new();

    public MatchDetailViewModel(IMatchService matchService)
    {
        MatchIdStr = string.Empty;
        EditableNotes = string.Empty;
        CompatibilityBreakdown = new();
        _matchService = matchService;
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        IsLoading = true;
        // Load match, profiles, meetings
        IsLoading = false;
    }

    [RelayCommand]
    private async Task UpdateStatusAsync()
    {
        var action = await Shell.Current.DisplayActionSheetAsync("Update Status", "Cancel", null, "Suggested", "FamilyContacted", "MeetingDone", "Accepted", "Rejected", "Married");
        if (action != "Cancel" && Enum.TryParse(action, out MatchStatus status))
        {
            CurrentStatus = status;
            // update in DB
        }
    }

    [RelayCommand]
    private async Task AddMeetingAsync()
    {
        var result = await Shell.Current.DisplayPromptAsync("Add Meeting", "Enter Location & Date:");
        if (!string.IsNullOrWhiteSpace(result))
        {
            Meetings.Add(new Meeting { Location = result, MeetingDate = DateTime.Now });
            // save to DB
        }
    }

    [RelayCommand]
    private async Task SaveNotesAsync()
    {
        // save CurrentMatch.BrokerNotes
        await Shell.Current.DisplayAlertAsync("Success", "Notes saved", "OK");
    }

    [RelayCommand]
    private async Task FinalizeMarriageAsync()
    {
        if (CurrentMatch != null)
        {
            await Shell.Current.GoToAsync($"marriage-detail?MatchRecordIdStr={CurrentMatch.Id}");
        }
    }

    [RelayCommand]
    private async Task DeleteMatchAsync()
    {
        bool confirm = await Shell.Current.DisplayAlertAsync("Confirm", "Delete match?", "Yes", "No");
        if (confirm)
        {
            // delete from DB
            await Shell.Current.GoToAsync("..");
        }
    }
}
