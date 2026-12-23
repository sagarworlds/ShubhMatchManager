using Microsoft.Maui.Controls;

namespace ShubhMatchManager.Features.Lock;

public partial class LockPage : ContentPage, ILockScreen
{
    private readonly ILogger<LockPage>? _logger;

    public LockPage(LockViewModel viewModel, ILogger<LockPage>? logger = null)
    {
        _logger = logger;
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
            _logger?.LogError(ex, "Unlocking from the lock screen failed.");
        }
    }
}
