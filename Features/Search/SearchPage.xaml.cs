using Microsoft.Maui.Controls;

namespace ShubhMatchManager.Features.Search;

public partial class SearchPage : ContentPage
{
    public SearchPage(SearchViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        // Reloading now would overwrite what was typed before the app locked.
        if (AppLockNavigator.IsReturningFromLock(this)) return;
        try
        {
            if (BindingContext is SearchViewModel vm)
                await vm.LoadBaseProfilesCommand.ExecuteAsync(null);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"SearchPage OnAppearing error: {ex.Message}");
        }
    }
}
