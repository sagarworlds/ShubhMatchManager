using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ShubhMatchManager.Models;
using ShubhMatchManager.Services;

namespace ShubhMatchManager.Features.Marriages;

[QueryProperty(nameof(MatchRecordIdStr), "MatchRecordIdStr")]
public partial class MarriageDetailViewModel : ObservableObject
{
        [ObservableProperty] private string matchRecordIdStr;
        [ObservableProperty] private MatchRecord? currentMatch;
        [ObservableProperty] private Profile? groomProfile;
        [ObservableProperty] private Profile? brideProfile;
        [ObservableProperty] private DateTime marriageDate;
        [ObservableProperty] private decimal groomFinalPayment;
        [ObservableProperty] private decimal brideFinalPayment;
        [ObservableProperty] private string remarks;
        [ObservableProperty] private bool isCaseClosed;
        [ObservableProperty] private bool isLoading;

    public decimal TotalFinalPayment => GroomFinalPayment + BrideFinalPayment;

    public MarriageDetailViewModel()
    {
        MatchRecordIdStr = string.Empty;
        MarriageDate = DateTime.Now;
        Remarks = string.Empty;
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        IsLoading = true;
        IsLoading = false;
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        await Shell.Current.DisplayAlertAsync("Success", "Marriage record saved", "OK");
    }

    [RelayCommand]
    private async Task CloseCaseAsync()
    {
        bool confirm = await Shell.Current.DisplayAlertAsync("Confirm", "⚠️ Closing case is permanent. Marks this marriage as complete. Proceed?", "Yes", "No");
        if (confirm)
        {
            IsCaseClosed = true;
            await SaveAsync();
        }
    }

    [RelayCommand]
    private async Task ReopenCaseAsync()
    {
        IsCaseClosed = false;
        await SaveAsync();
    }
}
