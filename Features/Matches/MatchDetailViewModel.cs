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

    /// <summary>Loads the match, both profiles, notes, status and meetings for <see cref="MatchIdStr"/>.</summary>
    [RelayCommand]
    private async Task LoadAsync()
    {
        if (!int.TryParse(MatchIdStr, out var id)) return;

        IsLoading = true;
        try
        {
            var match = await _matchService.GetByIdAsync(id);
            if (match is null)
            {
                if (Shell.Current is not null)
                {
                    await Shell.Current.DisplayAlertAsync("Match", "This match no longer exists.", "OK");
                    await Shell.Current.GoToAsync("..");
                }
                return;
            }

            CurrentMatch = match;
            GroomProfile = match.GroomProfile;
            BrideProfile = match.BrideProfile;
            CurrentStatus = match.Status;
            EditableNotes = match.BrokerNotes;

            Meetings.Clear();
            foreach (var m in match.Meetings.OrderBy(m => m.MeetingDate))
                Meetings.Add(m);

            CompatibilityBreakdown = ParseBreakdown(match.CompatibilityBreakdown);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"MatchDetail load failed for match {MatchIdStr}: {ex}");
            if (Shell.Current is not null)
                await Shell.Current.DisplayAlertAsync("Match", "Could not load the match.", "OK");
        }
        finally
        {
            IsLoading = false;
        }
    }

    private static List<dynamic> ParseBreakdown(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new();
        try
        {
            var items = System.Text.Json.JsonSerializer.Deserialize<List<Helpers.MatchCompatibilityCalculator.CriterionScore>>(json);
            return items?.Cast<dynamic>().ToList() ?? new();
        }
        catch (System.Text.Json.JsonException ex)
        {
            System.Diagnostics.Debug.WriteLine($"Invalid compatibility breakdown JSON: {ex.Message}");
            return new();
        }
    }

    [RelayCommand]
    private async Task UpdateStatusAsync()
    {
        if (CurrentMatch is null || Shell.Current is null) return;

        if (CurrentMatch.Marriage is not null)
        {
            bool openMarriage = await Shell.Current.DisplayAlertAsync(
                "Marriage Recorded",
                "This match already has a marriage record. Open marriage details to view or update it?",
                "Open",
                "Cancel");
            if (openMarriage)
                await FinalizeMarriageAsync();
            return;
        }

        var action = await Shell.Current.DisplayActionSheetAsync(
            "Update Status",
            "Cancel",
            null,
            "Suggested", "FamilyContacted", "MeetingDone", "Accepted", "Rejected");
        if (action != "Cancel" && Enum.TryParse(action, out MatchStatus status))
        {
            try
            {
                // Persist first; only reflect the new status in the UI once it is saved.
                await _matchService.UpdateStatusAsync(CurrentMatch.Id, status);
                CurrentStatus = status;
                CurrentMatch.Status = status;
            }
            catch (Exception ex) when (ex is InvalidOperationException or DbUpdateException)
            {
                System.Diagnostics.Debug.WriteLine($"UpdateStatus failed for match {CurrentMatch.Id}: {ex}");
                var msg = ex is InvalidOperationException ? ex.Message : "Could not update the status.";
                await Shell.Current.DisplayAlertAsync("Error", msg, "OK");
            }
        }
    }

    [RelayCommand]
    private async Task AddMeetingAsync()
    {
        if (CurrentMatch is null) return;

        var location = await Shell.Current.DisplayPromptAsync("Add Meeting", "Enter location:");
        if (string.IsNullOrWhiteSpace(location)) return;

        var dateText = await Shell.Current.DisplayPromptAsync(
            "Add Meeting", "Enter date & time (e.g. 25-12-2026 17:30):",
            initialValue: DateTime.Now.AddDays(1).ToString("g"));
        if (string.IsNullOrWhiteSpace(dateText)) return;

        // The old code ignored the entered date and always stored DateTime.Now.
        if (!DateTime.TryParse(dateText, out var meetingDate))
        {
            await Shell.Current.DisplayAlertAsync("Validation", "Could not understand that date. Please try again.", "OK");
            return;
        }

        try
        {
            var meeting = await _matchService.AddMeetingAsync(CurrentMatch.Id, meetingDate, location);
            Meetings.Add(meeting);
        }
        catch (Exception ex) when (ex is InvalidOperationException or DbUpdateException)
        {
            System.Diagnostics.Debug.WriteLine($"AddMeeting failed for match {CurrentMatch.Id}: {ex}");
            await Shell.Current.DisplayAlertAsync("Error", "Could not save the meeting.", "OK");
        }
    }

    [RelayCommand]
    private async Task SaveNotesAsync()
    {
        if (CurrentMatch is null) return;
        try
        {
            await _matchService.UpdateNotesAsync(CurrentMatch.Id, EditableNotes);
            await Shell.Current.DisplayAlertAsync("Success", "Notes saved", "OK");
        }
        catch (Exception ex) when (ex is InvalidOperationException or DbUpdateException)
        {
            System.Diagnostics.Debug.WriteLine($"SaveNotes failed for match {CurrentMatch.Id}: {ex}");
            await Shell.Current.DisplayAlertAsync("Error", "Could not save the notes.", "OK");
        }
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
        if (confirm && CurrentMatch is not null)
        {
            try
            {
                await _matchService.DeleteAsync(CurrentMatch.Id);
                await Shell.Current.GoToAsync("..");
            }
            catch (DbUpdateException ex)
            {
                System.Diagnostics.Debug.WriteLine($"DeleteMatch failed for match {CurrentMatch.Id}: {ex}");
                await Shell.Current.DisplayAlertAsync("Error", "Could not delete the match (it may have related records).", "OK");
            }
        }
    }
}
