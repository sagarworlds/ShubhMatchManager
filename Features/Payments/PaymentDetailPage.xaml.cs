namespace ShubhMatchManager.Features.Payments;

public partial class PaymentDetailPage : ContentPage
{
    private readonly PaymentDetailViewModel _viewModel;

    public PaymentDetailPage(PaymentDetailViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        try
        {
            await _viewModel.LoadCommand.ExecuteAsync(null);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"PaymentDetailPage OnAppearing error: {ex.Message}");
        }
    }
}
