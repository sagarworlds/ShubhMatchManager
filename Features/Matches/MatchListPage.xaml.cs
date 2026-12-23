using Microsoft.Maui.Controls;

namespace ShubhMatchManager.Features.Matches;

public partial class MatchListPage : ContentPage
{
    private readonly ILogger<MatchListPage>? _logger;

    public MatchListPage(MatchListViewModel viewModel, ILogger<MatchListPage>? logger = null)
    {
        _logger = logger;
        InitializeComponent();
        BindingContext = viewModel;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        try
        {
            if (BindingContext is MatchListViewModel vm)
                await vm.LoadCommand.ExecuteAsync(null);
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Loading the match list page failed.");
        }
    }
}
