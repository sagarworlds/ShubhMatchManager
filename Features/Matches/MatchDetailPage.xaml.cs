using Microsoft.Maui.Controls;

namespace ShubhMatchManager.Features.Matches;

public partial class MatchDetailPage : ContentPage
{
    public MatchDetailPage(MatchDetailViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        try
        {
            if (BindingContext is MatchDetailViewModel vm)
                await vm.LoadCommand.ExecuteAsync(null);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"MatchDetailPage OnAppearing error: {ex.Message}");
        }
    }
}
