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
    private readonly IPdfExportService _pdfExportService;
    private readonly IDialogService _dialogs;
    private readonly IAppLockNavigator _lockNavigator;
    private readonly ILogger<ProfileDetailViewModel>? _logger;

        [ObservableProperty] private string profileId;

        [ObservableProperty] private Profile? currentProfile;

        [ObservableProperty] private bool isLoading;

        [ObservableProperty] private bool isFavorite;

        [ObservableProperty] private bool isActive;

        [ObservableProperty] private bool isExportModalVisible;
        [ObservableProperty] private bool exportIncludePhoto = true;
        [ObservableProperty] private bool exportIncludePersonalDetails = true;
        [ObservableProperty] private bool exportIncludeProfessional = true;
        [ObservableProperty] private bool exportIncludeLocation = true;
        [ObservableProperty] private bool exportIncludeContact = true;
        [ObservableProperty] private bool exportIncludeExpectations = true;
        [ObservableProperty] private int activeTabIndex = 0;

    public ObservableCollection<MatchRecord> GroomMatches { get; } = new();
    public ObservableCollection<MatchRecord> BrideMatches { get; } = new();
    public ObservableCollection<MatchRecord> ProfileMatches { get; } = new();
    public ObservableCollection<Payment> ProfilePayments { get; } = new();
    public ObservableCollection<PhotoItem> GalleryPhotos { get; } = new();

    public ProfileDetailViewModel(
        IProfileService profileService,
        IMatchService matchService,
        IPaymentService paymentService,
        IPdfExportService pdfExportService,
        IDialogService dialogs,
        IAppLockNavigator lockNavigator,
        ILogger<ProfileDetailViewModel>? logger = null)
    {
        _logger = logger;
        ProfileId = string.Empty;
        _profileService = profileService;
        _matchService = matchService;
        _paymentService = paymentService;
        _pdfExportService = pdfExportService;
        _dialogs = dialogs;
        _lockNavigator = lockNavigator;
    }

    [RelayCommand]
    private void SwitchTab(string tabIndex)
    {
        if (int.TryParse(tabIndex, out int idx))
            ActiveTabIndex = idx;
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

                // Includes matches with deleted profiles: they still block deleting this one.
                var matches = await _matchService.GetByProfileIdAsync(pid, includeDeletedPartners: true);
                GroomMatches.Clear();
                BrideMatches.Clear();
                ProfileMatches.Clear();
                foreach (var m in matches)
                {
                    ProfileMatches.Add(m);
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
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Loading the profile details failed.");
            if (Shell.Current is not null)
                await Shell.Current.DisplayAlertAsync(
                    LocalizationResourceManager.Instance.GetString("Common_ErrorTitle", "Error"),
                    LocalizationResourceManager.Instance.GetString("ProfileDetail_LoadError", "Could not load profile details."),
                    LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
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
    private async Task Call()
    {
        try
        {
            if (string.IsNullOrWhiteSpace(CurrentProfile?.MobileNumber))
            {
                if (Shell.Current is not null)
                    await Shell.Current.DisplayAlertAsync(
                        LocalizationResourceManager.Instance.GetString("ProfileDetail_CallTitle", "Call"),
                        LocalizationResourceManager.Instance.GetString("ProfileDetail_NoMobileNumber", "No mobile number is saved for this profile."),
                        LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
                return;
            }

            if (!PhoneDialer.Default.IsSupported)
            {
                if (Shell.Current is not null)
                    await Shell.Current.DisplayAlertAsync(
                        LocalizationResourceManager.Instance.GetString("ProfileDetail_CallTitle", "Call"),
                        LocalizationResourceManager.Instance.GetString("ProfileDetail_DialerUnsupported", "Phone dialer is not supported on this device."),
                        LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
                return;
            }

            PhoneDialer.Default.Open(CurrentProfile.MobileNumber.Trim());
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Opening the phone dialer failed.");
            if (Shell.Current is not null)
                await Shell.Current.DisplayAlertAsync(
                    LocalizationResourceManager.Instance.GetString("ProfileDetail_CallErrorTitle", "Call Error"),
                    LocalizationResourceManager.Instance.Format("ProfileDetail_DialerFailedFormat", "Unable to open dialer: {0}", ex.Message),
                    LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
        }
    }

    [RelayCommand]
    private async Task OpenWhatsAppAsync()
    {
        if (CurrentProfile == null) return;

        string text = $"""
        *Shubh Match Manager - Matrimonial Profile*
        -------------------------------------------
        👤 *Name:* {CurrentProfile.FullName} ({CurrentProfile.ProfileId})
        🎂 *Age:* {CurrentProfile.Age} yrs | 📍 *City:* {CurrentProfile.City}
        🎓 *Education:* {CurrentProfile.Education}
        💼 *Occupation:* {CurrentProfile.Occupation}
        🕉️ *Religion/Caste:* {CurrentProfile.Religion} - {CurrentProfile.Caste}
        📞 *Contact:* {CurrentProfile.MobileNumber}
        -------------------------------------------
        """;

        try
        {
            string url = $"https://wa.me/?text={Uri.EscapeDataString(text)}";
            await Launcher.Default.OpenAsync(url);
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Opening WhatsApp failed.");
            await MainThread.InvokeOnMainThreadAsync(async () =>
                await Shell.Current.DisplayAlertAsync(
                    LocalizationResourceManager.Instance.GetString("ProfileDetail_WhatsAppErrorTitle", "WhatsApp Error"),
                    LocalizationResourceManager.Instance.Format("ProfileDetail_WhatsAppFailedFormat", "Unable to open WhatsApp: {0}", ex.Message),
                    LocalizationResourceManager.Instance.GetString("Common_OK", "OK")));
        }
    }

    [RelayCommand]
    private void OpenExportModal()
    {
        IsExportModalVisible = true;
    }

    [RelayCommand]
    private void CloseExportModal()
    {
        IsExportModalVisible = false;
    }

    [RelayCommand]
    private async Task ConfirmExportPdfAsync()
    {
        if (CurrentProfile == null) return;

        try
        {
            var options = new PdfExportOptions(
                IncludePhoto: ExportIncludePhoto,
                IncludePersonalDetails: ExportIncludePersonalDetails,
                IncludeProfessional: ExportIncludeProfessional,
                IncludeLocation: ExportIncludeLocation,
                IncludeContact: ExportIncludeContact,
                IncludeExpectations: ExportIncludeExpectations
            );

            var filePath = await _pdfExportService.GenerateProfilePdfAsync(CurrentProfile, options);
            IsExportModalVisible = false;

            await MainThread.InvokeOnMainThreadAsync(async () =>
            {
                await Share.Default.RequestAsync(new ShareFileRequest
                {
                    Title = $"Share Bio-Data - {CurrentProfile.FullName}",
                    File = new ShareFile(filePath)
                });
            });
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Exporting the bio-data PDF failed.");
            await MainThread.InvokeOnMainThreadAsync(async () =>
                await Shell.Current.DisplayAlertAsync(
                    LocalizationResourceManager.Instance.GetString("ProfileDetail_ExportErrorTitle", "Export Error"),
                    LocalizationResourceManager.Instance.Format("ProfileDetail_ExportFailedFormat", "Failed to share profile: {0}", ex.Message),
                    LocalizationResourceManager.Instance.GetString("Common_OK", "OK")));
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

        bool confirm = await _dialogs.ConfirmAsync(
            LocalizationResourceManager.Instance.GetString("Profile_Delete", "Delete Profile"),
            LocalizationResourceManager.Instance.GetString("ProfileDetail_DeleteConfirm", "Are you sure you want to delete this profile? All related records will also be removed."),
            LocalizationResourceManager.Instance.GetString("Common_Yes", "Yes"),
            LocalizationResourceManager.Instance.GetString("Common_No", "No"));
        if (confirm)
        {
            try
            {
                await _profileService.DeleteAsync(pid);
            }
            catch (InvalidOperationException ex)
            {
                // Raised by the service when related records (matches) block the delete.
                _logger?.LogWarning(ex, "Deleting profile {ProfileRowId} was refused.", pid);
                await _dialogs.AlertAsync(
                    LocalizationResourceManager.Instance.GetString("ProfileDetail_CannotDelete", "Cannot delete profile"),
                    ex.Message,
                    LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
                return;
            }
            // Deleting can finish while the app is locked; leave the deleted profile's page once it is back.
            await _lockNavigator.GoBackAsync();
        }
    }

    [RelayCommand]
    private async Task NavigateToAddPaymentAsync()
    {
        if (CurrentProfile == null) return;
        var side = CurrentProfile.Gender == Gender.Male ? "Groom" : "Bride";
        await Shell.Current.GoToAsync($"add-payment?ProfileIdStr={CurrentProfile.Id}&SideStr={side}");
    }

    [RelayCommand]
    private async Task NavigateToPaymentDetailAsync(Payment? payment)
    {
        if (payment == null || CurrentProfile == null) return;
        await Shell.Current.GoToAsync($"payment-detail?ProfileIdStr={CurrentProfile.Id}&SideStr={payment.Side}");
    }

    [RelayCommand]
    private async Task NavigateToMatchDetailAsync(MatchRecord? match)
    {
        if (match == null) return;
        await Shell.Current.GoToAsync($"match-detail?MatchIdStr={match.Id}");
    }
}
