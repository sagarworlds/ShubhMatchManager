using Microsoft.Maui.Controls;

namespace ShubhMatchManager.Features.Dashboard;

public partial class DashboardPage : ContentPage
{
    private readonly ILogger<DashboardPage>? _logger;

    public DashboardPage(DashboardViewModel viewModel, ILogger<DashboardPage>? logger = null)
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
            if (BindingContext is DashboardViewModel vm)
            {
                await vm.LoadDataCommand.ExecuteAsync(null);
            }
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Loading the dashboard page failed.");
        }
    }
}
