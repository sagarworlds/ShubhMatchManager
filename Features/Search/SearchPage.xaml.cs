using Microsoft.Maui.Controls;

namespace ShubhMatchManager.Features.Search;

public partial class SearchPage : ContentPage
{
    private readonly ILogger<SearchPage>? _logger;

    public SearchPage(SearchViewModel viewModel, ILogger<SearchPage>? logger = null)
    {
        _logger = logger;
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
            _logger?.LogError(ex, "Loading the search page failed.");
        }
    }
}
