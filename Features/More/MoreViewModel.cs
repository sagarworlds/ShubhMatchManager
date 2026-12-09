using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ShubhMatchManager.Features.More;

public partial class MoreViewModel : ObservableObject
{
    [RelayCommand]
    private async Task NavigateToMatchesAsync() => await Shell.Current.GoToAsync("matches");

    [RelayCommand]
    private async Task NavigateToMarriagesAsync() => await Shell.Current.GoToAsync("marriage-list");

    [RelayCommand]
    private async Task NavigateToReportsAsync() => await Shell.Current.GoToAsync("reports");

    [RelayCommand]
    private async Task NavigateToSettingsAsync() => await Shell.Current.GoToAsync("settings");
}
