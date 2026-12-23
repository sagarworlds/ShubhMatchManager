using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ShubhMatchManager.Models;
using ShubhMatchManager.Services;

namespace ShubhMatchManager.Features.Profiles;

[QueryProperty(nameof(EditProfileId), "ProfileId")]
[QueryProperty(nameof(EditProfileId), "EditProfileId")]
[QueryProperty(nameof(GenderStr), "Gender")]
[QueryProperty(nameof(GenderStr), "gender")]
public partial class AddEditProfileViewModel : ObservableObject
{
    private readonly IProfileService _profileService;
    private readonly IMatchService _matchService;
    private readonly IDialogService _dialogs;

    private static readonly System.Text.RegularExpressions.Regex MobileNumberRegex = new(@"^[6-9][0-9]{9}$");
    private static readonly DateTime MinDateOfBirth = new(1900, 1, 1);

    public AddEditProfileViewModel(IProfileService profileService, IMatchService matchService, IDialogService dialogs)
    {
        EditProfileId = "";
        FullName = "";
        DateOfBirth = DateTime.Now.AddYears(-20);
        SelectedMaritalStatus = "";
        Religion = "";
        Caste = "";
        SubCaste = "";
        MotherTongue = "";
        Education = "";
        Occupation = "";
        BusinessDetails = "";
        City = "";
        State = "";
        Address = "";
        MobileNumber = "";
        ParentContact = "";
        Expectations = "";
        Notes = "";
        IsActive = true;
        PhotoPath = "";
        PageTitle = LocalizationResourceManager.Instance.GetString("AddEditProfile_AddTitle", "Add Profile");
        _profileService = profileService;
        _matchService = matchService;
        _dialogs = dialogs;
        PropertyChanged += async (_, e) =>
        {
            try
            {
                if (e.PropertyName == nameof(EditProfileId) && !string.IsNullOrEmpty(EditProfileId))
                    await LoadProfileAsync(EditProfileId);
                if (e.PropertyName == nameof(GenderStr) && !string.IsNullOrEmpty(GenderStr))
                    SelectedGenderIndex = GenderStr.Equals("Female", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"AddEditProfileViewModel PropertyChanged error: {ex}");
            }
        };
    }

        [ObservableProperty] private string genderStr = "";
        [ObservableProperty] private string editProfileId;

        [ObservableProperty] private string fullName;

        [ObservableProperty] private DateTime dateOfBirth;

        [ObservableProperty] private int selectedGenderIndex;

        partial void OnSelectedGenderIndexChanged(int value)
        {
            OnPropertyChanged(nameof(IsMale));
            OnPropertyChanged(nameof(IsFemale));
        }

        public bool IsMale
        {
            get => SelectedGenderIndex == 0;
            set
            {
                if (value && SelectedGenderIndex != 0) SelectedGenderIndex = 0;
            }
        }

        public bool IsFemale
        {
            get => SelectedGenderIndex == 1;
            set
            {
                if (value && SelectedGenderIndex != 1) SelectedGenderIndex = 1;
            }
        }

        [ObservableProperty] private int? heightCm;

        [ObservableProperty] private decimal? weightKg;

        [ObservableProperty] private string selectedMaritalStatus;

        [ObservableProperty] private string religion;

        [ObservableProperty] private string caste;

        [ObservableProperty] private string subCaste;

        [ObservableProperty] private string motherTongue;

        [ObservableProperty] private string education;

        [ObservableProperty] private string occupation;

        [ObservableProperty] private decimal? annualSalary;

        [ObservableProperty] private string businessDetails;

        [ObservableProperty] private string city;

        [ObservableProperty] private string state;

        [ObservableProperty] private string address;

        [ObservableProperty] private string mobileNumber;

        [ObservableProperty] private string parentContact;

        [ObservableProperty] private string expectations;

        [ObservableProperty] private string notes;

        [ObservableProperty] private bool isActive;

        [ObservableProperty] private bool isFavorite;

        [ObservableProperty] private string photoPath;

        [ObservableProperty] private bool isEditMode;

        [ObservableProperty] private string pageTitle;

        [ObservableProperty] private bool isSaving;

    public ObservableCollection<PhotoItem> Photos { get; } = new();

    public List<string> Religions => Constants.CommonReligions.ToList();
    public List<string> States => Constants.IndianStates.ToList();
    public List<string> EducationLevels => Constants.CommonEducationLevels.ToList();
    public List<string> MaritalStatuses => Enum.GetNames(typeof(MaritalStatus)).ToList();



    private async Task LoadProfileAsync(string id)
    {
        if (!int.TryParse(id, out int profileId)) return;
        var profile = await _profileService.GetByIdAsync(profileId);
        if (profile != null)
        {
            IsEditMode = true;
            PageTitle = LocalizationResourceManager.Instance.GetString("Profile_Edit", "Edit Profile");
            
            FullName = profile.FullName;
            DateOfBirth = profile.DateOfBirth;
            SelectedGenderIndex = (int)profile.Gender;
            HeightCm = profile.HeightCm;
            WeightKg = profile.WeightKg;
            SelectedMaritalStatus = profile.MaritalStatus.ToString();
            Religion = profile.Religion;
            Caste = profile.Caste;
            SubCaste = profile.SubCaste;
            MotherTongue = profile.MotherTongue;
            Education = profile.Education;
            Occupation = profile.Occupation;
            AnnualSalary = profile.AnnualSalary;
            BusinessDetails = profile.BusinessDetails;
            City = profile.City;
            State = profile.State;
            Address = profile.Address;
            MobileNumber = profile.MobileNumber;
            ParentContact = profile.ParentContact;
            Expectations = profile.Expectations;
            Notes = profile.Notes;
            IsActive = profile.IsActive;
            IsFavorite = profile.IsFavorite;
            PhotoPath = profile.PhotoPath;

            Photos.Clear();
            var all = profile.AllPhotos;
            foreach (var path in all)
            {
                Photos.Add(new PhotoItem
                {
                    FilePath = path,
                    IsDefault = string.Equals(path, profile.PhotoPath, StringComparison.OrdinalIgnoreCase)
                });
            }
            if (Photos.Count > 0 && !Photos.Any(p => p.IsDefault))
            {
                Photos[0].IsDefault = true;
                PhotoPath = Photos[0].FilePath;
            }
        }
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (IsSaving) return;

        if (string.IsNullOrWhiteSpace(FullName))
        {
            await Shell.Current.DisplayAlertAsync(
                LocalizationResourceManager.Instance.GetString("Common_ValidationTitle", "Validation"),
                LocalizationResourceManager.Instance.GetString("AddEditProfile_FullNameRequired", "Full Name is required."),
                LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
            return;
        }
        // Indian mobile numbers: exactly 10 digits starting with 6-9 (rejects letters/spaces).
        var mobile = MobileNumber?.Trim() ?? "";
        if (!MobileNumberRegex.IsMatch(mobile))
        {
            await Shell.Current.DisplayAlertAsync(
                LocalizationResourceManager.Instance.GetString("Common_ValidationTitle", "Validation"),
                LocalizationResourceManager.Instance.GetString("AddEditProfile_MobileRequired", "Valid 10-digit Mobile Number (starting with 6-9) is required."),
                LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
            return;
        }
        if (DateOfBirth > DateTime.Now)
        {
            await Shell.Current.DisplayAlertAsync(
                LocalizationResourceManager.Instance.GetString("Common_ValidationTitle", "Validation"),
                LocalizationResourceManager.Instance.GetString("AddEditProfile_DobFutureError", "Date of Birth cannot be in the future."),
                LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
            return;
        }
        // Without a lower bound a year-0001 date produces an absurd Age and breaks age filters.
        if (DateOfBirth < MinDateOfBirth)
        {
            await Shell.Current.DisplayAlertAsync(
                LocalizationResourceManager.Instance.GetString("Common_ValidationTitle", "Validation"),
                LocalizationResourceManager.Instance.Format("AddEditProfile_DobMinErrorFormat", "Date of Birth cannot be before {0:yyyy}.", MinDateOfBirth),
                LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
            return;
        }

        IsSaving = true;

        try
        {
            Profile profile;
            if (IsEditMode && int.TryParse(EditProfileId, out int editId))
            {
                var existing = await _profileService.GetByIdAsync(editId);
                if (existing is null)
                {
                    // Deleted (e.g. from another screen) while the edit form was open.
                    await Shell.Current.DisplayAlertAsync(
                        LocalizationResourceManager.Instance.GetString("Common_ErrorTitle", "Error"),
                        LocalizationResourceManager.Instance.GetString("AddEditProfile_NotFoundError", "This profile no longer exists."),
                        LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
                    // The app may have locked while the message was open.
                    if (Shell.Current is not null) await Shell.Current.GoToAsync("..");
                    return;
                }
                profile = existing;

                // Roles/ProfileId (SM-M-/SM-F-) are derived from gender; changing it once matches
                // exist would leave those records inconsistent.
                if (profile.Gender != (Gender)SelectedGenderIndex)
                {
                    // Matches hidden by soft deletion still hold this profile as groom or bride.
                    if (await _matchService.HasAnyMatchesAsync(editId))
                    {
                        SelectedGenderIndex = (int)profile.Gender;
                        if (Shell.Current is not null)
                            await Shell.Current.DisplayAlertAsync(
                                LocalizationResourceManager.Instance.GetString("Common_ValidationTitle", "Validation"),
                                LocalizationResourceManager.Instance.GetString("AddEditProfile_GenderLockedError", "Gender cannot be changed because this profile already has matches."),
                                LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
                        return;
                    }
                }
            }
            else
            {
                profile = new Profile();
            }

            profile.FullName = FullName.Trim();
            profile.DateOfBirth = DateOfBirth;
            profile.Gender = (Gender)SelectedGenderIndex;
            // Not provided stays null (shown as "-"/"Undisclosed"); 0 would be treated as a real
            // value by salary filters and search.
            profile.HeightCm = HeightCm;
            profile.WeightKg = WeightKg;
            if (Enum.TryParse<MaritalStatus>(SelectedMaritalStatus, out var mStatus))
                profile.MaritalStatus = mStatus;
            profile.Religion = Trim(Religion);
            profile.Caste = Trim(Caste);
            profile.SubCaste = Trim(SubCaste);
            profile.MotherTongue = Trim(MotherTongue);
            profile.Education = Trim(Education);
            profile.Occupation = Trim(Occupation);
            profile.AnnualSalary = AnnualSalary;
            profile.BusinessDetails = Trim(BusinessDetails);
            profile.City = Trim(City);
            profile.State = Trim(State);
            profile.Address = Trim(Address);
            profile.MobileNumber = mobile;
            profile.ParentContact = Trim(ParentContact);
            profile.Expectations = Trim(Expectations);
            profile.Notes = Trim(Notes);
            profile.IsActive = IsActive;
            profile.IsFavorite = IsFavorite;
            
            var defaultPhoto = Photos.FirstOrDefault(p => p.IsDefault)?.FilePath ?? Photos.FirstOrDefault()?.FilePath ?? PhotoPath ?? "";
            profile.PhotoPath = defaultPhoto;
            profile.PhotoGalleryJson = System.Text.Json.JsonSerializer.Serialize(Photos.Select(p => p.FilePath).ToList());

            if (IsEditMode)
            {
                await _profileService.UpdateAsync(profile);
            }
            else
            {
                await _profileService.CreateAsync(profile);
            }

            // The profile is already saved at this point; a matching failure must not make the
            // save look failed. Inactive profiles are not matched.
            if (profile.IsActive)
            {
                try
                {
                    await _matchService.RunAutoMatchForProfileAsync(profile.Id);
                }
                catch (Exception ex) when (ex is InvalidOperationException or DbUpdateException)
                {
                    System.Diagnostics.Debug.WriteLine($"Auto-match failed for profile {profile.Id}: {ex}");
                }
            }

            await Shell.Current.DisplayAlertAsync(
                LocalizationResourceManager.Instance.GetString("Common_Success", "Success"),
                LocalizationResourceManager.Instance.GetString("Profile_Saved", "Profile saved successfully!"),
                LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
            if (Shell.Current is not null) await Shell.Current.GoToAsync("..");
        }
        catch (Exception ex) when (ex is InvalidOperationException or DbUpdateException)
        {
            // e.g. unique ProfileId race or a locked database: report instead of crashing the command.
            System.Diagnostics.Debug.WriteLine($"SaveAsync failed for profile '{EditProfileId}': {ex}");
            await Shell.Current.DisplayAlertAsync(
                LocalizationResourceManager.Instance.GetString("Common_ErrorTitle", "Error"),
                LocalizationResourceManager.Instance.Format("AddEditProfile_SaveFailedFormat", "Could not save the profile: {0}", ex.Message),
                LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
        }
        finally
        {
            IsSaving = false;
        }
    }

    private static string Trim(string? value) => value?.Trim() ?? string.Empty;

    [RelayCommand]
    private async Task CancelAsync()
    {
        bool confirm = await _dialogs.ConfirmAsync(
            LocalizationResourceManager.Instance.GetString("Common_Cancel", "Cancel"),
            LocalizationResourceManager.Instance.GetString("AddEditProfile_DiscardChangesConfirm", "Discard changes?"),
            LocalizationResourceManager.Instance.GetString("Common_Yes", "Yes"),
            LocalizationResourceManager.Instance.GetString("Common_No", "No"));
        if (confirm && Shell.Current is not null)
        {
            await Shell.Current.GoToAsync("..");
        }
    }

    [RelayCommand]
    private async Task PickPhotosAsync()
    {
        try
        {
            var results = await MediaPicker.PickPhotosAsync();
            if (results != null)
            {
                foreach (var file in results)
                {
                    if (!string.IsNullOrWhiteSpace(file?.FullPath))
                    {
                        if (!Photos.Any(p => p.FilePath == file.FullPath))
                        {
                            bool isFirst = Photos.Count == 0;
                            var item = new PhotoItem { FilePath = file.FullPath, IsDefault = isFirst };
                            Photos.Add(item);
                            if (isFirst)
                            {
                                PhotoPath = file.FullPath;
                            }
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"PickPhotosAsync failed: {ex.Message}");
            if (Shell.Current is not null)
                await Shell.Current.DisplayAlertAsync(
                    LocalizationResourceManager.Instance.GetString("AddEditProfile_PhotosTitle", "Photos"),
                    LocalizationResourceManager.Instance.Format("AddEditProfile_PickPhotosFailedFormat", "Unable to pick photos: {0}", ex.Message),
                    LocalizationResourceManager.Instance.GetString("Common_OK", "OK"));
        }
    }

    [RelayCommand]
    private void SetDefaultPhoto(PhotoItem item)
    {
        if (item == null) return;
        foreach (var p in Photos)
        {
            p.IsDefault = (p == item);
        }
        PhotoPath = item.FilePath;
    }

    [RelayCommand]
    private void RemovePhoto(PhotoItem item)
    {
        if (item == null) return;
        bool wasDefault = item.IsDefault;
        Photos.Remove(item);

        if (wasDefault && Photos.Count > 0)
        {
            Photos[0].IsDefault = true;
            PhotoPath = Photos[0].FilePath;
        }
        else if (Photos.Count == 0)
        {
            PhotoPath = "";
        }
    }
}

public partial class PhotoItem : ObservableObject
{
    [ObservableProperty] private string filePath = "";
    [ObservableProperty] private bool isDefault;
}
