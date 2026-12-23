using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ShubhMatchManager.Helpers;
using ShubhMatchManager.Models;
using ShubhMatchManager.Services;
using System.Collections.ObjectModel;

namespace ShubhMatchManager.Features.Search;

public partial class MatchResultsViewModel : ObservableObject
{
    private readonly IMatchService _matchService;
    private readonly IProfileService _profileService;
    private readonly ILogger<MatchResultsViewModel>? _logger;

    public static List<Profile>? CachedResults { get; set; }
    public static Profile? CachedBaseProfile { get; set; }

        [ObservableProperty] private Profile? baseProfile;
        [ObservableProperty] private bool isLoading;

    public ObservableCollection<MatchResultItem> MatchResults { get; } = new();

    public MatchResultsViewModel(IMatchService matchService, IProfileService profileService, ILogger<MatchResultsViewModel>? logger = null)
    {
        _logger = logger;
        _matchService = matchService;
        _profileService = profileService;
    }

    /// <summary>
    /// Builds a result row, scoring the candidate against the base profile with
    /// <see cref="MatchCompatibilityCalculator"/>. The calculator is directional
    /// (groom, bride), so the groom/bride roles are chosen from each profile's gender.
    /// Candidates of the same gender as the base profile cannot be matched and score 0.
    /// </summary>
    private static MatchResultItem BuildResultItem(Profile? baseProfile, Profile candidate)
    {
        var item = new MatchResultItem { Profile = candidate };
        if (baseProfile == null || baseProfile.Gender == candidate.Gender)
            return item;

        var groom = baseProfile.Gender == Gender.Male ? baseProfile : candidate;
        var bride = baseProfile.Gender == Gender.Male ? candidate : baseProfile;
        var result = MatchCompatibilityCalculator.Calculate(groom, bride);

        item.CompatibilityScore = result.TotalScore;
        item.Breakdown = result.Breakdown
            .Select(c => $"{c.Criterion}: {c.Score}/{c.MaxScore} - {c.Reason}")
            .ToList();
        return item;
    }

    [RelayCommand]
    private async Task LoadResultsAsync()
    {
        IsLoading = true;
        BaseProfile = CachedBaseProfile;
        MatchResults.Clear();

        if (CachedResults != null)
        {
            var items = CachedResults.Select(p => BuildResultItem(BaseProfile, p));

            // Without a base profile there is nothing to score against, so keep the
            // original search order; otherwise show the best matches first.
            if (BaseProfile != null)
                items = items.OrderByDescending(i => i.CompatibilityScore);

            foreach (var item in items)
                MatchResults.Add(item);
        }

        IsLoading = false;
        await Task.CompletedTask;
    }

    [RelayCommand]
    private async Task CreateMatchAsync(Profile? candidate)
    {
        if (candidate is null) return;
        if (BaseProfile is null)
        {
            if (Shell.Current is not null)
                await Shell.Current.DisplayAlertAsync(
                    LocalizationResourceManager.Instance.GetString("MatchResults_SelectBaseTitle", "Select Base Profile"),
                    LocalizationResourceManager.Instance.GetString("MatchResults_SelectBaseMessage", "Please select a base profile on the Search page first to create a match."),
                    LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
            return;
        }

        // The base profile may be either gender; pick groom/bride from Profile.Gender.
        var (groom, bride) = BaseProfile.Gender == Gender.Male
            ? (BaseProfile, candidate)
            : (candidate, BaseProfile);

        try
        {
            await _matchService.CreateManualMatchAsync(groom.Id, bride.Id);
            if (Shell.Current is not null)
                await Shell.Current.DisplayAlertAsync(
                    LocalizationResourceManager.Instance.GetString("Common_Success", "Success"),
                    LocalizationResourceManager.Instance.GetString("MatchResults_MatchCreated", "Match created!"),
                    LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
        }
        catch (InvalidOperationException ex)
        {
            // Thrown for missing profiles or an invalid groom/bride gender pairing.
            _logger?.LogWarning(ex, "Creating a match between profiles {ProfileRowId} and {CandidateRowId} was refused.", BaseProfile.Id, candidate.Id);
            if (Shell.Current is not null)
                await Shell.Current.DisplayAlertAsync(
                    LocalizationResourceManager.Instance.GetString("MatchResults_CannotCreateTitle", "Cannot create match"),
                    ex.Message,
                    LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
        }
    }

    [RelayCommand]
    private async Task NavigateToProfileAsync(Profile? p)
    {
        if (p is null) return;
        await Shell.Current.GoToAsync($"profile-detail?ProfileId={p.Id}");
    }
}

public class MatchResultItem
{
    public Profile Profile { get; set; } = null!;
    public int CompatibilityScore { get; set; }
    public List<string> Breakdown { get; set; } = new();
}
