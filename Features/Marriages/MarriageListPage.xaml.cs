using Microsoft.Maui.Controls;

namespace ShubhMatchManager.Features.Marriages;

public partial class MarriageListPage : ContentPage
{
    public MarriageListPage(MarriageListViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }
}
