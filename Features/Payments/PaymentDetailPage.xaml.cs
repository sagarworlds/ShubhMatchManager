namespace ShubhMatchManager.Features.Payments;

public partial class PaymentDetailPage : ContentPage
{
    private readonly PaymentDetailViewModel _viewModel;

    private readonly ILogger<PaymentDetailPage>? _logger;

    public PaymentDetailPage(PaymentDetailViewModel viewModel, ILogger<PaymentDetailPage>? logger = null)
    {
        _logger = logger;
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
            _logger?.LogError(ex, "Loading the payment detail page failed.");
        }
    }
}
