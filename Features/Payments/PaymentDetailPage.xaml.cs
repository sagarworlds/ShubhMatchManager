namespace ShubhMatchManager.Features.Payments;

public partial class PaymentDetailPage : ContentPage
{
    private readonly PaymentDetailViewModel _viewModel;

    public PaymentDetailPage(PaymentDetailViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _viewModel.LoadCommand.Execute(null);
    }
}
