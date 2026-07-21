using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ShubhMatchManager.Models;
using ShubhMatchManager.Services;
using System.Collections.ObjectModel;

namespace ShubhMatchManager.Features.Marriages;

public partial class MarriageListViewModel : ObservableObject
{
        [ObservableProperty] private bool isLoading;
        [ObservableProperty] private int totalMarriages;

    public ObservableCollection<Marriage> Marriages { get; } = new();

    public MarriageListViewModel() { }

    [RelayCommand]
    private async Task LoadAsync()
    {
        IsLoading = true;
        Marriages.Clear();
        IsLoading = false;
    }

    [RelayCommand]
    private async Task NavigateToDetailAsync(Marriage m)
    {
        await Shell.Current.GoToAsync($"marriage-detail?MatchRecordIdStr={m.MatchRecordId}");
    }
}
