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
        // Nothing triggered the load before, so the detail page was always empty.
        if (BindingContext is MatchDetailViewModel vm)
            await vm.LoadCommand.ExecuteAsync(null);
    }
}
