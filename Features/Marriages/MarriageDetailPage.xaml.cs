using Microsoft.Maui.Controls;

namespace ShubhMatchManager.Features.Marriages;

public partial class MarriageDetailPage : ContentPage
{
    public MarriageDetailPage(MarriageDetailViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }
}
