using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ShubhMatchManager.Models;
using ShubhMatchManager.Services;

namespace ShubhMatchManager.Features.Marriages;

[QueryProperty(nameof(MatchRecordIdStr), "MatchRecordIdStr")]
public partial class MarriageDetailViewModel : ObservableObject
{
    private readonly IMatchService _matchService;
    private readonly IDialogService _dialogs;
    private readonly ILogger<MarriageDetailViewModel>? _logger;

    [ObservableProperty] private string matchRecordIdStr;
    [ObservableProperty] private MatchRecord? currentMatch;
    [ObservableProperty] private Profile? groomProfile;
    [ObservableProperty] private Profile? brideProfile;
    [ObservableProperty] private DateTime marriageDate;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TotalFinalPayment))]
    private decimal? groomFinalPayment;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TotalFinalPayment))]
    private decimal? brideFinalPayment;

    [ObservableProperty] private string remarks;
    [ObservableProperty] private bool isCaseClosed;
    [ObservableProperty] private bool isLoading;

    public decimal TotalFinalPayment => (GroomFinalPayment ?? 0m) + (BrideFinalPayment ?? 0m);

    public MarriageDetailViewModel(IMatchService matchService, IDialogService dialogs, ILogger<MarriageDetailViewModel>? logger = null)
    {
        _logger = logger;
        _matchService = matchService;
        _dialogs = dialogs;
        MatchRecordIdStr = string.Empty;
        MarriageDate = DateTime.Today;
        Remarks = string.Empty;
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        if (IsLoading || !int.TryParse(MatchRecordIdStr, out int matchId)) return;

        IsLoading = true;
        try
        {
            var match = await _matchService.GetByIdAsync(matchId);
            if (match is null)
            {
                if (Shell.Current is not null)
                {
                    await Shell.Current.DisplayAlertAsync(
                        LocalizationResourceManager.Instance.GetString("MarriageDetail_Title", "Marriage"),
                        LocalizationResourceManager.Instance.GetString("MarriageDetail_MatchNotFound", "Match record not found."),
                        LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
                    // The app may have locked while the message was open.
                    if (Shell.Current is not null) await Shell.Current.GoToAsync("..");
                }
                return;
            }

            CurrentMatch = match;
            GroomProfile = match.GroomProfile;
            BrideProfile = match.BrideProfile;

            if (match.Marriage is not null)
            {
                MarriageDate = match.Marriage.MarriageDate;
                GroomFinalPayment = match.Marriage.FinalPaymentGroomSide;
                BrideFinalPayment = match.Marriage.FinalPaymentBrideSide;
                Remarks = match.Marriage.Remarks;
                IsCaseClosed = match.Marriage.IsCaseClosed;
            }
            else
            {
                MarriageDate = DateTime.Today;
                GroomFinalPayment = 0;
                BrideFinalPayment = 0;
                Remarks = string.Empty;
                IsCaseClosed = false;
            }
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Loading the marriage details failed.");
            if (Shell.Current is not null)
                await Shell.Current.DisplayAlertAsync(
                    LocalizationResourceManager.Instance.GetString("Common_ErrorTitle", "Error"),
                    LocalizationResourceManager.Instance.GetString("MarriageDetail_LoadError", "Could not load marriage details."),
                    LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        await SaveInternalAsync();
    }

    private async Task<bool> SaveInternalAsync()
    {
        if (!int.TryParse(MatchRecordIdStr, out int matchId))
        {
            if (Shell.Current is not null)
                await Shell.Current.DisplayAlertAsync(
                    LocalizationResourceManager.Instance.GetString("Common_ErrorTitle", "Error"),
                    LocalizationResourceManager.Instance.GetString("MarriageDetail_InvalidMatch", "Invalid match reference."),
                    LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
            return false;
        }

        var groomPayment = GroomFinalPayment ?? 0m;
        var bridePayment = BrideFinalPayment ?? 0m;

        if (groomPayment < 0 || bridePayment < 0)
        {
            if (Shell.Current is not null)
                await Shell.Current.DisplayAlertAsync(
                    LocalizationResourceManager.Instance.GetString("Common_ValidationTitle", "Validation Error"),
                    LocalizationResourceManager.Instance.GetString("MarriageDetail_NegativePaymentError", "Final payment amounts cannot be negative."),
                    LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
            return false;
        }

        IsLoading = true;
        try
        {
            await _matchService.SaveMarriageAsync(
                matchId,
                MarriageDate,
                groomPayment,
                bridePayment,
                Remarks,
                IsCaseClosed);

            if (Shell.Current is not null)
                await Shell.Current.DisplayAlertAsync(
                    LocalizationResourceManager.Instance.GetString("Common_Success", "Success"),
                    LocalizationResourceManager.Instance.GetString("MarriageDetail_SavedSuccess", "Marriage record saved"),
                    LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
            return true;
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Saving the marriage record failed.");
            if (Shell.Current is not null)
                await Shell.Current.DisplayAlertAsync(
                    LocalizationResourceManager.Instance.GetString("Common_ErrorTitle", "Error"),
                    LocalizationResourceManager.Instance.Format("MarriageDetail_SaveFailedFormat", "Could not save marriage record: {0}", ex.Message),
                    LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
            return false;
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private async Task CloseCaseAsync()
    {
        bool confirm = await _dialogs.ConfirmAsync(
            LocalizationResourceManager.Instance.GetString("Common_Confirm", "Confirm"),
            LocalizationResourceManager.Instance.GetString("MarriageDetail_CloseCaseConfirm", "Close this case? The marriage is marked complete, and the match cannot be deleted while the case is closed. You can reopen it later."),
            LocalizationResourceManager.Instance.GetString("Common_Yes", "Yes"),
            LocalizationResourceManager.Instance.GetString("Common_No", "No"));
        if (!confirm) return;

        IsCaseClosed = true;
        if (!await SaveInternalAsync())
            IsCaseClosed = false;
    }

    [RelayCommand]
    private async Task ReopenCaseAsync()
    {
        IsCaseClosed = false;
        if (!await SaveInternalAsync())
            IsCaseClosed = true;
    }
}
