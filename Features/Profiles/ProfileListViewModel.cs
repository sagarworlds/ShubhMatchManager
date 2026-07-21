using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ShubhMatchManager.Models;
using ShubhMatchManager.Services;

namespace ShubhMatchManager.Features.Profiles;

public partial class ProfileListViewModel : ObservableObject
{
    private readonly IProfileService _profileService;

    // Collections are regular auto-properties - [ObservableProperty] doesn't support ObservableCollection<T> as partial
    private ObservableCollection<Profile> _allProfiles = new();
    public ObservableCollection<Profile> AllProfiles
    {
        get => _allProfiles;
        private set => SetProperty(ref _allProfiles, value);
    }

    private ObservableCollection<Profile> _filteredProfiles = new();
    public ObservableCollection<Profile> FilteredProfiles
    {
        get => _filteredProfiles;
        private set => SetProperty(ref _filteredProfiles, value);
    }

    [ObservableProperty] private string searchText;
    [ObservableProperty] private string genderFilter;
    [ObservableProperty] private bool isLoading;

    public ProfileListViewModel(IProfileService profileService)
    {
        SearchText = string.Empty;
        GenderFilter = "All";
        _profileService = profileService;
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(SearchText) or nameof(GenderFilter))
                ApplyFilter();
        };
    }

    [RelayCommand]
    private async Task LoadProfilesAsync()
    {
        IsLoading = true;
        try
        {
            var profiles = await _profileService.GetAllAsync();
            AllProfiles = new ObservableCollection<Profile>(profiles);
            ApplyFilter();
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private void ApplyFilter()
    {
        var filtered = AllProfiles.AsEnumerable();

        if (GenderFilter != "All")
        {
            var gender = GenderFilter == "Male" ? Gender.Male : Gender.Female;
            filtered = filtered.Where(p => p.Gender == gender);
        }

        if (!string.IsNullOrWhiteSpace(SearchText))
        {
            var search = SearchText.ToLowerInvariant();
            filtered = filtered.Where(p =>
                p.FullName?.ToLowerInvariant().Contains(search) == true ||
                p.ProfileId?.ToLowerInvariant().Contains(search) == true);
        }

        FilteredProfiles = new ObservableCollection<Profile>(filtered);
    }

    [RelayCommand]
    private async Task NavigateToDetailAsync(Profile profile)
    {
        if (profile == null) return;
        await Shell.Current.GoToAsync($"ProfileDetailPage?ProfileId={profile.Id}");
    }

    [RelayCommand]
    private async Task NavigateToAddProfileAsync(string gender)
    {
        await Shell.Current.GoToAsync($"AddEditProfilePage?Gender={gender}");
    }

    [RelayCommand]
    private async Task ToggleFavoriteAsync(Profile profile)
    {
        if (profile == null) return;
        await _profileService.ToggleFavoriteAsync(profile.Id);
        profile.IsFavorite = !profile.IsFavorite;
    }

    [RelayCommand]
    private async Task ToggleActiveAsync(Profile profile)
    {
        if (profile == null) return;
        await _profileService.ToggleActiveAsync(profile.Id);
        profile.IsActive = !profile.IsActive;
    }
}
