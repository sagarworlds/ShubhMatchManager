using Microsoft.Maui.Controls;

namespace ShubhMatchManager.Features.Profiles;

public partial class AddEditProfilePage : ContentPage
{
    public AddEditProfilePage(AddEditProfileViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }
}
