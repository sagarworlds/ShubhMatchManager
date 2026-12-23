using Microsoft.Maui.Controls;

namespace ShubhMatchManager.Features.Payments;

public partial class AddPaymentPage : ContentPage
{
    public AddPaymentPage(AddPaymentViewModel viewModel)
    {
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
            System.Diagnostics.Debug.WriteLine($"AddPaymentPage OnAppearing error: {ex.Message}");
        }
    }
}
