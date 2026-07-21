using Microsoft.Maui.Controls;

namespace ShubhMatchManager.Features.Matches;

public partial class MatchDetailPage : ContentPage
{
    public MatchDetailPage(MatchDetailViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }
}
