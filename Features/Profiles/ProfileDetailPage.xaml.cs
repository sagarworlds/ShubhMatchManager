using Microsoft.Maui.Controls;

namespace ShubhMatchManager.Features.Profiles;

public partial class ProfileDetailPage : ContentPage
{
    private readonly ProfileDetailViewModel _viewModel;

    public ProfileDetailPage(ProfileDetailViewModel viewModel)
    {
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
            System.Diagnostics.Debug.WriteLine($"ProfileDetailPage OnAppearing error: {ex.Message}");
        }
    }
}
