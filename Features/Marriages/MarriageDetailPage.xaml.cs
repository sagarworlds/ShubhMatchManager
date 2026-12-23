using Microsoft.Maui.Controls;

namespace ShubhMatchManager.Features.Marriages;

public partial class MarriageDetailPage : ContentPage
{
    private readonly ILogger<MarriageDetailPage>? _logger;

    public MarriageDetailPage(MarriageDetailViewModel viewModel, ILogger<MarriageDetailPage>? logger = null)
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
            if (BindingContext is MarriageDetailViewModel vm)
                await vm.LoadCommand.ExecuteAsync(null);
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Loading the marriage detail page failed.");
        }
    }
}
