using Microsoft.Maui.Controls;

namespace ShubhMatchManager.Features.Marriages;

public partial class MarriageDetailPage : ContentPage
{
    public MarriageDetailPage(MarriageDetailViewModel viewModel)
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
            if (BindingContext is MarriageDetailViewModel vm)
                await vm.LoadCommand.ExecuteAsync(null);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"MarriageDetailPage OnAppearing error: {ex.Message}");
        }
    }
}
