using Microsoft.Maui.Controls;

namespace ShubhMatchManager.Features.Lock;

public partial class LockPage : ContentPage
{
    public LockPage(LockViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (BindingContext is LockViewModel vm)
        {
            await vm.OnAppearingAsync();
        }
    }
}
