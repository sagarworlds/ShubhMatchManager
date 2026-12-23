using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ShubhMatchManager.Helpers;
using ShubhMatchManager.Models;
using ShubhMatchManager.Services;
using System.Collections.ObjectModel;

namespace ShubhMatchManager.Features.Search;

public partial class SearchViewModel : ObservableObject
{
    private readonly IProfileService _profileService;
    private readonly ILogger<SearchViewModel>? _logger;

        [ObservableProperty] private string searchGender;
        [ObservableProperty] private int? minAge;
        [ObservableProperty] private int? maxAge;
        [ObservableProperty] private int? minHeightCm;
        [ObservableProperty] private int? maxHeightCm;
        [ObservableProperty] private string city;
        [ObservableProperty] private string religion;
        [ObservableProperty] private string caste;
        [ObservableProperty] private string selectedEducation;
        [ObservableProperty] private string occupation;
        [ObservableProperty] private decimal? minSalary;
        [ObservableProperty] private decimal? maxSalary;
        [ObservableProperty] private string selectedMaritalStatus;
        [ObservableProperty] private Profile? selectedBaseProfile;

    public ObservableCollection<Profile> BaseProfiles { get; } = new();
    public ObservableCollection<string> Religions { get; } = new(Constants.CommonReligions);
    public ObservableCollection<string> States { get; } = new(Constants.IndianStates);
    public ObservableCollection<string> EducationLevels { get; } = new(Constants.CommonEducationLevels);
    public ObservableCollection<string> MaritalStatuses { get; } = new(Enum.GetNames(typeof(MaritalStatus)));

    public SearchViewModel(IProfileService profileService, ILogger<SearchViewModel>? logger = null)
    {
        _logger = logger;
        SearchGender = "Female";
        City = string.Empty;
        Religion = string.Empty;
        Caste = string.Empty;
        SelectedEducation = string.Empty;
        Occupation = string.Empty;
        SelectedMaritalStatus = string.Empty;
        _profileService = profileService;
    }

    partial void OnSelectedBaseProfileChanged(Profile? value)
    {
        if (value is not null)
            SearchGender = value.Gender == Gender.Male ? "Female" : "Male";
    }

    [RelayCommand]
    private async Task LoadBaseProfilesAsync()
    {
        try
        {
            var profiles = await _profileService.GetAllAsync(activeOnly: true);
            var selectedId = SelectedBaseProfile?.Id;
            BaseProfiles.Clear();
            foreach (var p in profiles)
                BaseProfiles.Add(p);

            if (selectedId.HasValue)
                SelectedBaseProfile = BaseProfiles.FirstOrDefault(p => p.Id == selectedId.Value);
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Loading the profiles to match against failed.");
        }
    }

    [RelayCommand]
    private async Task SearchAsync()
    {
        try
        {
            Gender targetGender = SearchGender == "Male" ? Gender.Male : Gender.Female;
            MaritalStatus? mStatus = Enum.TryParse<MaritalStatus>(SelectedMaritalStatus, out var ms) ? ms : null;

            var filters = new ProfileSearchFilters(
                Gender: targetGender,
                MinAge: MinAge,
                MaxAge: MaxAge,
                MinHeightCm: MinHeightCm,
                MaxHeightCm: MaxHeightCm,
                City: string.IsNullOrWhiteSpace(City) ? null : City,
                Religion: string.IsNullOrWhiteSpace(Religion) ? null : Religion,
                Caste: string.IsNullOrWhiteSpace(Caste) ? null : Caste,
                Education: string.IsNullOrWhiteSpace(SelectedEducation) ? null : SelectedEducation,
                Occupation: string.IsNullOrWhiteSpace(Occupation) ? null : Occupation,
                MinSalary: MinSalary,
                MaxSalary: MaxSalary,
                MaritalStatus: mStatus
            );

            var results = await _profileService.SearchAsync(filters);

            MatchResultsViewModel.CachedBaseProfile = SelectedBaseProfile;
            MatchResultsViewModel.CachedResults = results.ToList();

            await Shell.Current.GoToAsync("match-results");
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Searching profiles failed.");
            if (Shell.Current is not null)
                await Shell.Current.DisplayAlertAsync(
                    LocalizationResourceManager.Instance.GetString("Common_ErrorTitle", "Error"),
                    LocalizationResourceManager.Instance.GetString("Search_FailedError", "Could not complete search."),
                    LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
        }
    }

    [RelayCommand]
    private void ClearFilters()
    {
        SelectedBaseProfile = null;
        SearchGender = "Female";
        MinAge = null;
        MaxAge = null;
        MinHeightCm = null;
        MaxHeightCm = null;
        City = string.Empty;
        Religion = string.Empty;
        Caste = string.Empty;
        SelectedEducation = string.Empty;
        Occupation = string.Empty;
        MinSalary = null;
        MaxSalary = null;
        SelectedMaritalStatus = string.Empty;
    }
}
