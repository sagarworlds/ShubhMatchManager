using Microsoft.Maui.Controls;

namespace ShubhMatchManager.Features.Payments;

public partial class AddPaymentPage : ContentPage
{
    private readonly ILogger<AddPaymentPage>? _logger;

    public AddPaymentPage(AddPaymentViewModel viewModel, ILogger<AddPaymentPage>? logger = null)
    {
        _logger = logger;
        InitializeComponent();
        BindingContext = viewModel;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        // Reloading now would overwrite what was typed before the app locked.
        if (AppLockNavigator.IsReturningFromLock(this)) return;
        try
        {
            if (BindingContext is AddPaymentViewModel vm)
                await vm.LoadProfileAndCategoriesCommand.ExecuteAsync(null);
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Loading the add payment page failed.");
        }
    }
}
