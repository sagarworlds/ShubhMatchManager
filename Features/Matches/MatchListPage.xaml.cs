using Microsoft.Maui.Controls;

namespace ShubhMatchManager.Features.Matches;

public partial class MatchListPage : ContentPage
{
    public MatchListPage(MatchListViewModel viewModel)
    {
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
            System.Diagnostics.Debug.WriteLine($"MatchListPage OnAppearing error: {ex.Message}");
        }
    }
}
