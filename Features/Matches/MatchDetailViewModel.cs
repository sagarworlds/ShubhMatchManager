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
    private readonly IDialogService _dialogs;

        [ObservableProperty] private string matchIdStr;
        [ObservableProperty] private MatchRecord? currentMatch;
        [ObservableProperty] private Profile? groomProfile;
        [ObservableProperty] private Profile? brideProfile;
        [ObservableProperty] private bool isLoading;
        [ObservableProperty] private string editableNotes;
        [ObservableProperty] private List<dynamic> compatibilityBreakdown;
        [ObservableProperty] private MatchStatus currentStatus;
    
    public ObservableCollection<Meeting> Meetings { get; } = new();

    public MatchDetailViewModel(IMatchService matchService, IDialogService dialogs)
    {
        MatchIdStr = string.Empty;
        EditableNotes = string.Empty;
        CompatibilityBreakdown = new();
        _matchService = matchService;
        _dialogs = dialogs;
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
                    await Shell.Current.DisplayAlertAsync(
                        LocalizationResourceManager.Instance.GetString("MatchDetail_Title", "Match"),
                        LocalizationResourceManager.Instance.GetString("MatchDetail_NotFound", "This match no longer exists."),
                        LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
                    // The app may have locked while the message was open.
                    if (Shell.Current is not null) await Shell.Current.GoToAsync("..");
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
                await Shell.Current.DisplayAlertAsync(
                    LocalizationResourceManager.Instance.GetString("MatchDetail_Title", "Match"),
                    LocalizationResourceManager.Instance.GetString("MatchDetail_LoadError", "Could not load the match."),
                    LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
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
        if (CurrentMatch is null) return;

        if (CurrentMatch.Marriage is not null)
        {
            bool openMarriage = await _dialogs.ConfirmAsync(
                LocalizationResourceManager.Instance.GetString("MatchDetail_MarriageRecordedTitle", "Marriage Recorded"),
                LocalizationResourceManager.Instance.GetString("MatchDetail_MarriageRecordedMessage", "This match already has a marriage record. Open marriage details to view or update it?"),
                LocalizationResourceManager.Instance.GetString("Common_Open", "Open"),
                LocalizationResourceManager.Instance.GetString("Common_Cancel", "Cancel"));
            if (openMarriage)
                await FinalizeMarriageAsync();
            return;
        }

        var statusChoices = new (MatchStatus Status, string Label)[]
        {
            (MatchStatus.Suggested, LocalizationResourceManager.Instance.GetString("Status_Suggested", "Suggested")),
            (MatchStatus.FamilyContacted, LocalizationResourceManager.Instance.GetString("Status_FamilyContacted", "Family Contacted")),
            (MatchStatus.MeetingDone, LocalizationResourceManager.Instance.GetString("Status_MeetingDone", "Meeting Done")),
            (MatchStatus.Accepted, LocalizationResourceManager.Instance.GetString("Status_Accepted", "Accepted")),
            (MatchStatus.Rejected, LocalizationResourceManager.Instance.GetString("Status_Rejected", "Rejected")),
        };

        var cancel = LocalizationResourceManager.Instance.GetString("Common_Cancel", "Cancel");
        var action = await _dialogs.ActionSheetAsync(
            LocalizationResourceManager.Instance.GetString("MatchDetail_UpdateStatus", "Update Status"),
            cancel,
            statusChoices.Select(c => c.Label).ToArray());

        var selected = statusChoices.FirstOrDefault(c => c.Label == action);
        if (action != cancel && !string.IsNullOrEmpty(selected.Label))
        {
            try
            {
                // Persist first; only reflect the new status in the UI once it is saved.
                await _matchService.UpdateStatusAsync(CurrentMatch.Id, selected.Status);
                CurrentStatus = selected.Status;
                CurrentMatch.Status = selected.Status;
            }
            catch (Exception ex) when (ex is InvalidOperationException or DbUpdateException)
            {
                System.Diagnostics.Debug.WriteLine($"UpdateStatus failed for match {CurrentMatch.Id}: {ex}");
                var msg = ex is InvalidOperationException
                    ? ex.Message
                    : LocalizationResourceManager.Instance.GetString("MatchDetail_UpdateStatusFailed", "Could not update the status.");
                await _dialogs.AlertAsync(
                    LocalizationResourceManager.Instance.GetString("Common_ErrorTitle", "Error"),
                    msg,
                    LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
            }
        }
    }

    [RelayCommand]
    private async Task AddMeetingAsync()
    {
        if (CurrentMatch is null) return;

        var title = LocalizationResourceManager.Instance.GetString("MatchDetail_AddMeeting", "Add Meeting");
        var location = await _dialogs.PromptAsync(
            title,
            LocalizationResourceManager.Instance.GetString("MatchDetail_EnterLocation", "Enter location:"));
        if (string.IsNullOrWhiteSpace(location)) return;

        var dateText = await _dialogs.PromptAsync(
            title,
            LocalizationResourceManager.Instance.GetString("MatchDetail_EnterDatePrompt", "Enter date & time (e.g. 25-12-2026 17:30):"),
            initialValue: DateTime.Now.AddDays(1).ToString("g"));
        if (string.IsNullOrWhiteSpace(dateText)) return;

        // The old code ignored the entered date and always stored DateTime.Now.
        if (!DateTime.TryParse(dateText, out var meetingDate))
        {
            await _dialogs.AlertAsync(
                LocalizationResourceManager.Instance.GetString("Common_ValidationTitle", "Validation"),
                LocalizationResourceManager.Instance.GetString("MatchDetail_InvalidDate", "Could not understand that date. Please try again."),
                LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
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
            await _dialogs.AlertAsync(
                LocalizationResourceManager.Instance.GetString("Common_ErrorTitle", "Error"),
                LocalizationResourceManager.Instance.GetString("MatchDetail_SaveMeetingFailed", "Could not save the meeting."),
                LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
        }
    }

    [RelayCommand]
    private async Task SaveNotesAsync()
    {
        if (CurrentMatch is null) return;
        try
        {
            await _matchService.UpdateNotesAsync(CurrentMatch.Id, EditableNotes);
            if (Shell.Current is not null)
                await Shell.Current.DisplayAlertAsync(
                    LocalizationResourceManager.Instance.GetString("Common_Success", "Success"),
                    LocalizationResourceManager.Instance.GetString("MatchDetail_NotesSaved", "Notes saved"),
                    LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
        }
        catch (Exception ex) when (ex is InvalidOperationException or DbUpdateException)
        {
            System.Diagnostics.Debug.WriteLine($"SaveNotes failed for match {CurrentMatch.Id}: {ex}");
            if (Shell.Current is not null)
                await Shell.Current.DisplayAlertAsync(
                    LocalizationResourceManager.Instance.GetString("Common_ErrorTitle", "Error"),
                    LocalizationResourceManager.Instance.GetString("MatchDetail_SaveNotesFailed", "Could not save the notes."),
                    LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
        }
    }

    [RelayCommand]
    private async Task FinalizeMarriageAsync()
    {
        if (CurrentMatch != null && Shell.Current is not null)
        {
            await Shell.Current.GoToAsync($"marriage-detail?MatchRecordIdStr={CurrentMatch.Id}");
        }
    }

    [RelayCommand]
    private async Task DeleteMatchAsync()
    {
        bool confirm = await _dialogs.ConfirmAsync(
            LocalizationResourceManager.Instance.GetString("Common_Confirm", "Confirm"),
            LocalizationResourceManager.Instance.GetString("MatchDetail_DeleteConfirm", "Delete match?"),
            LocalizationResourceManager.Instance.GetString("Common_Yes", "Yes"),
            LocalizationResourceManager.Instance.GetString("Common_No", "No"));
        if (confirm && CurrentMatch is not null)
        {
            try
            {
                await _matchService.DeleteAsync(CurrentMatch.Id);
                if (Shell.Current is not null) await Shell.Current.GoToAsync("..");
            }
            catch (DbUpdateException ex)
            {
                System.Diagnostics.Debug.WriteLine($"DeleteMatch failed for match {CurrentMatch.Id}: {ex}");
                await _dialogs.AlertAsync(
                    LocalizationResourceManager.Instance.GetString("Common_ErrorTitle", "Error"),
                    LocalizationResourceManager.Instance.GetString("MatchDetail_DeleteFailed", "Could not delete the match (it may have related records)."),
                    LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
            }
        }
    }
}
