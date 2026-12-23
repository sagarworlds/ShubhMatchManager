using Microsoft.Maui.Controls;

namespace ShubhMatchManager.Features.Profiles;

public partial class ProfileListPage : ContentPage
{
    private readonly ProfileListViewModel _viewModel;

    private readonly ILogger<ProfileListPage>? _logger;

    public ProfileListPage(ProfileListViewModel viewModel, ILogger<ProfileListPage>? logger = null)
    {
        _logger = logger;
        InitializeComponent();
        _viewModel = viewModel;
        BindingContext = _viewModel;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        try
        {
            await _viewModel.LoadProfilesCommand.ExecuteAsync(null);
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Loading the profile list page failed.");
        }
    }
}
