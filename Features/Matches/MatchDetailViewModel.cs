using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ShubhMatchManager.Models;
using ShubhMatchManager.Services;
using System.Collections.ObjectModel;
using System.Data.Common;

namespace ShubhMatchManager.Features.Matches;

[QueryProperty(nameof(MatchIdStr), "MatchIdStr")]
public partial class MatchDetailViewModel : ObservableObject
{
    private readonly IMatchService _matchService;
    private readonly IDialogService _dialogs;
    private readonly IAppLockNavigator _lockNavigator;
    private readonly ILogger<MatchDetailViewModel>? _logger;

        [ObservableProperty] private string matchIdStr;
        [ObservableProperty] private MatchRecord? currentMatch;
        [ObservableProperty] private Profile? groomProfile;
        [ObservableProperty] private Profile? brideProfile;
        [ObservableProperty] private bool isLoading;
        [ObservableProperty] private string editableNotes;
        [ObservableProperty] private List<dynamic> compatibilityBreakdown;
        [ObservableProperty] private MatchStatus currentStatus;
    
    public ObservableCollection<Meeting> Meetings { get; } = new();

    public MatchDetailViewModel(IMatchService matchService, IDialogService dialogs, IAppLockNavigator lockNavigator, ILogger<MatchDetailViewModel>? logger = null)
    {
        _logger = logger;
        MatchIdStr = string.Empty;
        EditableNotes = string.Empty;
        CompatibilityBreakdown = new();
        _matchService = matchService;
        _dialogs = dialogs;
        _lockNavigator = lockNavigator;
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
            _logger?.LogError(ex, "Loading match {MatchId} failed.", MatchIdStr);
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

    private List<dynamic> ParseBreakdown(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new();
        try
        {
            var items = System.Text.Json.JsonSerializer.Deserialize<List<Helpers.MatchCompatibilityCalculator.CriterionScore>>(json);
            return items?.Cast<dynamic>().ToList() ?? new();
        }
        catch (System.Text.Json.JsonException ex)
        {
            _logger?.LogWarning(ex, "A match's compatibility breakdown could not be read.");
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
                _logger?.LogError(ex, "Updating the status of match {MatchId} failed.", CurrentMatch.Id);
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
            _logger?.LogError(ex, "Adding a meeting to match {MatchId} failed.", CurrentMatch.Id);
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
            _logger?.LogError(ex, "Saving the notes of match {MatchId} failed.", CurrentMatch.Id);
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
        if (CurrentMatch is null) return;

        MatchDeleteImpact impact;
        try
        {
            impact = await _matchService.GetDeleteImpactAsync(CurrentMatch.Id);
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException)
        {
            // The user cannot agree to a delete whose extent is unknown, so do not offer it.
            _logger?.LogError(ex, "Counting what deleting match {MatchId} removes failed.", CurrentMatch.Id);
            await _dialogs.AlertAsync(
                LocalizationResourceManager.Instance.GetString("Common_ErrorTitle", "Error"),
                LocalizationResourceManager.Instance.GetString("MatchDetail_DeleteFailed", "Could not delete the match (it may have related records)."),
                LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
            return;
        }

        if (impact.IsCaseClosed)
        {
            await AlertCaseClosedAsync();
            return;
        }

        bool confirm = await _dialogs.ConfirmAsync(
            LocalizationResourceManager.Instance.GetString("Common_Confirm", "Confirm"),
            DescribeDelete(impact),
            LocalizationResourceManager.Instance.GetString("Common_Yes", "Yes"),
            LocalizationResourceManager.Instance.GetString("Common_No", "No"));
        if (confirm)
        {
            try
            {
                await _matchService.DeleteAsync(CurrentMatch.Id);
                // Deleting can finish while the app is locked; leave the deleted match's page once it is back.
                await _lockNavigator.GoBackAsync();
            }
            catch (ClosedCaseException ex)
            {
                // The case was closed after the question was asked.
                _logger?.LogWarning(ex, "Deleting match {MatchId} was refused.", CurrentMatch.Id);
                await AlertCaseClosedAsync();
            }
            catch (DbUpdateException ex)
            {
                _logger?.LogError(ex, "Deleting match {MatchId} failed.", CurrentMatch.Id);
                await _dialogs.AlertAsync(
                    LocalizationResourceManager.Instance.GetString("Common_ErrorTitle", "Error"),
                    LocalizationResourceManager.Instance.GetString("MatchDetail_DeleteFailed", "Could not delete the match (it may have related records)."),
                    LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
            }
        }
    }

    /// <summary>Says why a match with a closed case is kept, and how to reopen the case.</summary>
    private Task AlertCaseClosedAsync() => _dialogs.AlertAsync(
        LocalizationResourceManager.Instance.GetString("Marriage_CaseClosed", "Case Closed"),
        LocalizationResourceManager.Instance.GetString("MatchDetail_DeleteCaseClosed", "The marriage case is closed, so this match cannot be deleted. To delete it, tap Finalize Marriage, then Reopen Case."),
        LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));

    /// <summary>The delete question, followed by whatever else the delete would remove or unlink.</summary>
    private static string DescribeDelete(MatchDeleteImpact impact)
    {
        var text = LocalizationResourceManager.Instance.GetString("MatchDetail_DeleteConfirm", "Delete match?");

        var alsoDeleted = new List<string>();
        if (impact.Meetings > 0)
            alsoDeleted.Add(LocalizationResourceManager.Instance.Format("MatchDetail_DeleteMeetingsFormat", "• Meetings: {0}", impact.Meetings));
        if (impact.HasMarriageRecord)
            alsoDeleted.Add(LocalizationResourceManager.Instance.GetString("MatchDetail_DeleteMarriageRecord", "• The marriage record, with its date, final payments and remarks"));

        if (alsoDeleted.Count > 0)
            text += "\n\n" + LocalizationResourceManager.Instance.GetString("MatchDetail_DeleteAlsoDeletes", "This also permanently deletes:") + "\n" + string.Join("\n", alsoDeleted);

        if (impact.LinkedPayments > 0)
            text += "\n\n" + LocalizationResourceManager.Instance.Format("MatchDetail_DeleteKeepsPaymentsFormat", "Linked payments are kept with their receipts, but no longer linked to a match: {0}", impact.LinkedPayments);

        return text;
    }
}
