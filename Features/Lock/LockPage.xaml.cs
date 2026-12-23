using Microsoft.Maui.Controls;

namespace ShubhMatchManager.Features.Lock;

public partial class LockPage : ContentPage, ILockScreen
{
    public LockPage(LockViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        try
        {
            if (BindingContext is LockViewModel vm)
            {
                await vm.OnAppearingAsync();
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"LockPage OnAppearing error: {ex.Message}");
        }
    }
}
