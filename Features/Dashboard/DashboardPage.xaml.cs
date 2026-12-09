using Microsoft.Maui.Controls;

namespace ShubhMatchManager.Features.Dashboard;

public partial class DashboardPage : ContentPage
{
    public DashboardPage(DashboardViewModel viewModel)
    {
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
            System.Diagnostics.Debug.WriteLine($"DashboardPage OnAppearing error: {ex.Message}");
        }
    }
}
