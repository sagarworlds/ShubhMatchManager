using Microsoft.Maui.Controls;

namespace ShubhMatchManager.Features.Profiles;

public partial class ProfileDetailPage : ContentPage
{
    private readonly ProfileDetailViewModel _viewModel;

    private readonly ILogger<ProfileDetailPage>? _logger;

    public ProfileDetailPage(ProfileDetailViewModel viewModel, ILogger<ProfileDetailPage>? logger = null)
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
            await _viewModel.LoadProfileCommand.ExecuteAsync(null);
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Loading the profile detail page failed.");
        }
    }
}
