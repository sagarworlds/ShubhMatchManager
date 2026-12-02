using Microsoft.Maui.Controls;

namespace ShubhMatchManager.Features.Reports;

public partial class ReportsPage : ContentPage
{
    public ReportsPage(ReportsViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        // Nothing triggered the load before, so the page only ever showed defaults/mock data.
        if (BindingContext is ReportsViewModel vm)
            await vm.LoadCommand.ExecuteAsync(null);
    }
}
