namespace ShubhMatchManager.Features.Settings;

public partial class SettingsPage : ContentPage
{
    private readonly SettingsViewModel _viewModel;

    private readonly ILogger<SettingsPage>? _logger;

    public SettingsPage(SettingsViewModel viewModel, ILogger<SettingsPage>? logger = null)
    {
        _logger = logger;
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        // Reloading now would overwrite what was typed before the app locked.
        if (AppLockNavigator.IsReturningFromLock(this)) return;
        try
        {
            await _viewModel.LoadSettingsCommand.ExecuteAsync(null);
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Loading the settings page failed.");
        }
    }
}
