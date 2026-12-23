using Microsoft.Maui.Controls;

namespace ShubhMatchManager.Features.Marriages;

public partial class MarriageListPage : ContentPage
{
    private readonly ILogger<MarriageListPage>? _logger;

    public MarriageListPage(MarriageListViewModel viewModel, ILogger<MarriageListPage>? logger = null)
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
            if (BindingContext is MarriageListViewModel vm)
                await vm.LoadCommand.ExecuteAsync(null);
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Loading the marriage list page failed.");
        }
    }
}
