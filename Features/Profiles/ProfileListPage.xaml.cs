using Microsoft.Maui.Controls;

namespace ShubhMatchManager.Features.Profiles;

public partial class ProfileListPage : ContentPage
{
    private readonly ProfileListViewModel _viewModel;

    public ProfileListPage(ProfileListViewModel viewModel)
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
            await _viewModel.LoadProfilesCommand.ExecuteAsync(null);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"ProfileListPage OnAppearing error: {ex.Message}");
        }
    }
}
