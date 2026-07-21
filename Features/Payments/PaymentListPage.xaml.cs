namespace ShubhMatchManager.Features.Payments;

public partial class PaymentListPage : ContentPage
{
    private readonly PaymentListViewModel _viewModel;

    public PaymentListPage(PaymentListViewModel viewModel)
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
