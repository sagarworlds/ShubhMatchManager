using Microsoft.Maui.Controls;

namespace ShubhMatchManager.Features.Reports;

public partial class ReportsPage : ContentPage
{
    private readonly ILogger<ReportsPage>? _logger;

    public ReportsPage(ReportsViewModel viewModel, ILogger<ReportsPage>? logger = null)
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
            if (BindingContext is ReportsViewModel vm)
                await vm.LoadCommand.ExecuteAsync(null);
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Loading the reports page failed.");
        }
    }
}
