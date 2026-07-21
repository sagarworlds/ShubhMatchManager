using Microsoft.Maui.Controls;

namespace ShubhMatchManager.Features.Matches;

public partial class MatchListPage : ContentPage
{
    public MatchListPage(MatchListViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }
}
