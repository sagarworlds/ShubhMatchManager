using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ShubhMatchManager.Models;
using ShubhMatchManager.Services;
using System.Collections.ObjectModel;

namespace ShubhMatchManager.Features.Profiles;

[QueryProperty(nameof(ProfileId), "ProfileId")]
[QueryProperty(nameof(ProfileId), "id")]
public partial class ProfileDetailViewModel : ObservableObject
{
    private readonly IProfileService _profileService;
    private readonly IMatchService _matchService;
    private readonly IPaymentService _paymentService;

        [ObservableProperty] private string profileId;

        [ObservableProperty] private Profile? currentProfile;

        [ObservableProperty] private bool isLoading;

        [ObservableProperty] private bool isFavorite;

        [ObservableProperty] private bool isActive;

    public ObservableCollection<MatchRecord> GroomMatches { get; } = new();
    public ObservableCollection<MatchRecord> BrideMatches { get; } = new();
    public ObservableCollection<Payment> ProfilePayments { get; } = new();
    public ObservableCollection<PhotoItem> GalleryPhotos { get; } = new();

    public ProfileDetailViewModel(
        IProfileService profileService,
        IMatchService matchService,
        IPaymentService paymentService)
    {
        ProfileId = string.Empty;
        _profileService = profileService;
        _matchService = matchService;
        _paymentService = paymentService;
        PropertyChanged += async (_, e) =>
        {
            if (e.PropertyName == nameof(ProfileId) && !string.IsNullOrEmpty(ProfileId))
                await LoadProfileAsync();
        };
    }

    [RelayCommand]
    private async Task LoadProfileAsync()
    {
        if (!int.TryParse(ProfileId, out int pid)) return;

        IsLoading = true;
        try
        {
            CurrentProfile = await _profileService.GetByIdAsync(pid);
            if (CurrentProfile != null)
            {
                IsActive = CurrentProfile.IsActive;
                IsFavorite = CurrentProfile.IsFavorite;

                var payments = await _paymentService.GetAllForProfileAsync(pid);
                ProfilePayments.Clear();
                foreach (var p in payments) ProfilePayments.Add(p);

                var matches = await _matchService.GetByProfileIdAsync(pid);
                GroomMatches.Clear();
                BrideMatches.Clear();
                foreach (var m in matches)
                {
                    if (m.GroomProfileId == pid) GroomMatches.Add(m);
                    else BrideMatches.Add(m);
                }

                GalleryPhotos.Clear();
                var allPhotos = CurrentProfile.AllPhotos;
                foreach (var path in allPhotos)
                {
                    GalleryPhotos.Add(new PhotoItem
                    {
                        FilePath = path,
                        IsDefault = string.Equals(path, CurrentProfile.PhotoPath, StringComparison.OrdinalIgnoreCase)
                    });
                }
            }
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private async Task EditProfileAsync()
    {
        await Shell.Current.GoToAsync($"add-edit-profile?EditProfileId={ProfileId}");
    }

    [RelayCommand]
    private void Call()
    {
        if (PhoneDialer.Default.IsSupported && !string.IsNullOrEmpty(CurrentProfile?.MobileNumber))
        {
            PhoneDialer.Default.Open(CurrentProfile.MobileNumber);
        }
    }

    [RelayCommand]
    private async Task OpenWhatsAppAsync()
    {
        if (!string.IsNullOrEmpty(CurrentProfile?.MobileNumber))
        {
            var phone = CurrentProfile.MobileNumber.Replace("+", "").Replace(" ", "").Trim();
            if (!phone.StartsWith("91") && phone.Length == 10) phone = "91" + phone;
            await Launcher.OpenAsync($"https://wa.me/{phone}");
        }
    }

    [RelayCommand]
    private async Task ToggleFavoriteAsync()
    {
        if (int.TryParse(ProfileId, out int pid))
        {
            await _profileService.ToggleFavoriteAsync(pid);
            IsFavorite = !IsFavorite;
        }
    }

    [RelayCommand]
    private async Task ToggleActiveAsync()
    {
        if (int.TryParse(ProfileId, out int pid))
        {
            await _profileService.ToggleActiveAsync(pid);
            IsActive = !IsActive;
        }
    }

    [RelayCommand]
    private async Task DeleteProfileAsync()
    {
        if (!int.TryParse(ProfileId, out int pid)) return;

        bool confirm = await Shell.Current.DisplayAlertAsync("Delete Profile", "Are you sure you want to delete this profile? All related records will also be removed.", "Yes", "No");
        if (confirm)
        {
            await _profileService.DeleteAsync(pid);
            await Shell.Current.GoToAsync("..");
        }
    }

    [RelayCommand]
    private async Task NavigateToAddPaymentAsync()
    {
        if (CurrentProfile == null) return;
        var side = CurrentProfile.Gender == Gender.Male ? "Groom" : "Bride";
        await Shell.Current.GoToAsync($"add-payment?ProfileIdStr={CurrentProfile.Id}&SideStr={side}");
    }
}
