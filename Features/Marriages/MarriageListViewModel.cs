using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ShubhMatchManager.Models;
using ShubhMatchManager.Services;
using System.Collections.ObjectModel;

namespace ShubhMatchManager.Features.Marriages;

public partial class MarriageListViewModel : ObservableObject
{
    private readonly IMatchService _matchService;
    private readonly ILogger<MarriageListViewModel>? _logger;

    [ObservableProperty] private bool isLoading;
    [ObservableProperty] private int totalMarriages;

    public ObservableCollection<Marriage> Marriages { get; } = new();

    public MarriageListViewModel(IMatchService matchService, ILogger<MarriageListViewModel>? logger = null)
    {
        _logger = logger;
        _matchService = matchService;
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        if (IsLoading) return;
        IsLoading = true;
        try
        {
            var list = await _matchService.GetAllMarriagesAsync();
            Marriages.Clear();
            foreach (var marriage in list)
                Marriages.Add(marriage);

            TotalMarriages = Marriages.Count;
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Loading the marriage list failed.");
            if (Shell.Current is not null)
                await Shell.Current.DisplayAlertAsync(
                    LocalizationResourceManager.Instance.GetString("Common_ErrorTitle", "Error"),
                    LocalizationResourceManager.Instance.GetString("MarriageList_LoadError", "Could not load marriages."),
                    LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private async Task NavigateToDetailAsync(Marriage? m)
    {
        if (m is null) return;
        await Shell.Current.GoToAsync($"marriage-detail?MatchRecordIdStr={m.MatchRecordId}");
    }
}
