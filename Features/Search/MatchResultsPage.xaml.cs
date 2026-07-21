namespace ShubhMatchManager.Features.Search;

public partial class MatchResultsPage : ContentPage
{
    private readonly MatchResultsViewModel _viewModel;

    public MatchResultsPage(MatchResultsViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _viewModel.LoadResultsCommand.Execute(null);
    }
}
