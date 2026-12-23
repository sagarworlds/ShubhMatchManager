using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ShubhMatchManager.Models;
using ShubhMatchManager.Services;

namespace ShubhMatchManager.Features.Profiles;

[QueryProperty(nameof(GenderFilter), "gender")]
[QueryProperty(nameof(GenderFilter), "Gender")]
public partial class ProfileListViewModel : ObservableObject
{
    private readonly IProfileService _profileService;
    private readonly IDialogService _dialogs;
    private readonly ILogger<ProfileListViewModel>? _logger;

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

    public ProfileListViewModel(IProfileService profileService, IDialogService dialogs, ILogger<ProfileListViewModel>? logger = null)
    {
        _logger = logger;
        SearchText = string.Empty;
        GenderFilter = "All";
        _profileService = profileService;
        _dialogs = dialogs;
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
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Loading the profile list failed.");
            if (Shell.Current is not null)
                await Shell.Current.DisplayAlertAsync(
                    LocalizationResourceManager.Instance.GetString("Common_ErrorTitle", "Error"),
                    LocalizationResourceManager.Instance.GetString("ProfileList_LoadError", "Could not load profiles."),
                    LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private void FilterByGender(string gender)
    {
        if (!string.IsNullOrWhiteSpace(gender))
        {
            GenderFilter = gender;
        }
    }

    [RelayCommand]
    private void ApplyFilter()
    {
        var filtered = AllProfiles.AsEnumerable();

        if (!string.IsNullOrWhiteSpace(GenderFilter) &&
            !string.Equals(GenderFilter, "All", StringComparison.OrdinalIgnoreCase))
        {
            var gender = string.Equals(GenderFilter, "Male", StringComparison.OrdinalIgnoreCase) ? Gender.Male : Gender.Female;
            filtered = filtered.Where(p => p.Gender == gender);
        }

        if (!string.IsNullOrWhiteSpace(SearchText))
        {
            var search = SearchText.ToLowerInvariant();
            filtered = filtered.Where(p =>
                p.FullName?.ToLowerInvariant().Contains(search) == true ||
                p.ProfileId?.ToLowerInvariant().Contains(search) == true);
        }

        FilteredProfiles.Clear();
        foreach (var p in filtered)
        {
            FilteredProfiles.Add(p);
        }
    }

    [RelayCommand]
    private async Task NavigateToDetailAsync(Profile profile)
    {
        if (profile == null) return;
        await Shell.Current.GoToAsync($"profile-detail?ProfileId={profile.Id}");
    }

    [RelayCommand]
    private async Task NavigateToAddProfileAsync(string gender)
    {
        await Shell.Current.GoToAsync($"add-edit-profile?Gender={gender}");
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

    [RelayCommand]
    private async Task SoftDeleteAsync(Profile profile)
    {
        if (profile == null) return;
        
        bool confirm = await _dialogs.ConfirmAsync(
            LocalizationResourceManager.Instance.GetString("Common_Confirm", "Confirm"),
            LocalizationResourceManager.Instance.GetString("Profile_SoftDeleteConfirm", "Are you sure you want to delete this profile? Associated records like payments will be preserved."),
            LocalizationResourceManager.Instance.GetString("Common_Yes", "Yes"),
            LocalizationResourceManager.Instance.GetString("Common_No", "No"));

        if (confirm)
        {
            await _profileService.SoftDeleteAsync(profile.Id);
            AllProfiles.Remove(profile);
            ApplyFilter();
        }
    }
}
