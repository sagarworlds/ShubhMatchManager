using Microsoft.Maui.Controls;

namespace ShubhMatchManager.Features.Payments;

public partial class AddPaymentPage : ContentPage
{
    public AddPaymentPage(AddPaymentViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }
}
