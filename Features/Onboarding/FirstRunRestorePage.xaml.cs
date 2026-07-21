namespace ShubhMatchManager.Features.Onboarding;

public partial class FirstRunRestorePage : ContentPage
{
    private readonly FirstRunRestoreViewModel _viewModel;

    public FirstRunRestorePage(FirstRunRestoreViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _viewModel.CheckCloudBackupCommand.Execute(null);
    }
}
