using ShubhMatchManager.Data;
using ShubhMatchManager.Helpers;
using ShubhMatchManager.Models;

namespace ShubhMatchManager.Services;

public record ProfileSearchFilters(
    Gender? Gender = null,
    int? MinAge = null,
    int? MaxAge = null,
    int? MinHeightCm = null,
    int? MaxHeightCm = null,
    string? City = null,
    string? State = null,
    string? Religion = null,
    string? Caste = null,
    string? Education = null,
    string? Occupation = null,
    decimal? MinSalary = null,
    decimal? MaxSalary = null,
    MaritalStatus? MaritalStatus = null,
    bool? IsActive = true,
    bool? IsFavorite = null,
    string? SearchText = null
);

public interface IProfileService
{
    Task<List<Profile>> GetAllAsync(Gender? gender = null, bool activeOnly = true);
    Task<Profile?> GetByIdAsync(int id);
    Task<Profile?> GetByProfileIdAsync(string profileId);
    Task<List<Profile>> SearchAsync(ProfileSearchFilters filters);
    Task<Profile> CreateAsync(Profile profile, string? photoSourcePath = null);
    Task<Profile> UpdateAsync(Profile profile, string? photoSourcePath = null);
    Task DeleteAsync(int id);
    Task SoftDeleteAsync(int id);
    Task ToggleFavoriteAsync(int id);
    Task ToggleActiveAsync(int id);
    Task<List<Profile>> GetRecentAsync(int count = 5);
    Task<int> GetCountAsync(Gender? gender = null, bool activeOnly = true);
}

public class ProfileService(IDbContextFactory<AppDbContext> factory, IFileStorageService fileStorage,
    ILogger<ProfileService>? logger = null) : IProfileService
{
    private readonly IDbContextFactory<AppDbContext> _factory = factory;
    private readonly IFileStorageService _fileStorage = fileStorage;
    private static readonly SemaphoreSlim _createLock = new(1, 1);

    public async Task<List<Profile>> GetAllAsync(Gender? gender = null, bool activeOnly = true)
    {
        await using var db = _factory.CreateDbContext();
        var query = db.Profiles.AsNoTracking().Where(p => !p.IsDeleted);
        if (gender.HasValue) query = query.Where(p => p.Gender == gender);
        if (activeOnly) query = query.Where(p => p.IsActive);
        return await query.OrderByDescending(p => p.CreatedAt).ToListAsync();
    }

    public async Task<Profile?> GetByIdAsync(int id)
    {
        await using var db = _factory.CreateDbContext();
        return await db.Profiles
           .AsNoTracking()
           .Include(p => p.Payments).ThenInclude(pay => pay.LineItems).ThenInclude(li => li.FeeCategory)
           .Include(p => p.Payments).ThenInclude(pay => pay.History)
           .Include(p => p.Documents)
           .FirstOrDefaultAsync(p => p.Id == id);
    }

    public async Task<Profile?> GetByProfileIdAsync(string profileId)
    {
        await using var db = _factory.CreateDbContext();
        return await db.Profiles.AsNoTracking().FirstOrDefaultAsync(p => p.ProfileId == profileId);
    }

    public async Task<List<Profile>> SearchAsync(ProfileSearchFilters f)
    {
        await using var db = _factory.CreateDbContext();
        var today = DateTime.Today;
        var query = db.Profiles.AsNoTracking().Where(p => !p.IsDeleted);

        if (f.Gender.HasValue) query = query.Where(p => p.Gender == f.Gender);
        if (f.IsActive.HasValue) query = query.Where(p => p.IsActive == f.IsActive);
        if (f.IsFavorite.HasValue) query = query.Where(p => p.IsFavorite == f.IsFavorite);
        if (!string.IsNullOrWhiteSpace(f.Religion))
            query = query.Where(p => p.Religion.ToLower() == f.Religion.ToLower());
        if (!string.IsNullOrWhiteSpace(f.Caste))
            query = query.Where(p => p.Caste.ToLower() == f.Caste.ToLower());
        if (!string.IsNullOrWhiteSpace(f.City))
            query = query.Where(p => p.City.ToLower().Contains(f.City.ToLower()));
        if (!string.IsNullOrWhiteSpace(f.State))
            query = query.Where(p => p.State.ToLower() == f.State.ToLower());
        if (!string.IsNullOrWhiteSpace(f.Education))
            query = query.Where(p => p.Education.ToLower() == f.Education.ToLower());
        if (!string.IsNullOrWhiteSpace(f.Occupation))
            query = query.Where(p => p.Occupation.ToLower().Contains(f.Occupation.ToLower()));
        if (f.MaritalStatus.HasValue)
            query = query.Where(p => p.MaritalStatus == f.MaritalStatus);
        if (f.MinSalary.HasValue)
            query = query.Where(p => p.AnnualSalary >= f.MinSalary);
        if (f.MaxSalary.HasValue)
            query = query.Where(p => p.AnnualSalary <= f.MaxSalary);
        if (f.MinHeightCm.HasValue)
            query = query.Where(p => p.HeightCm >= f.MinHeightCm);
        if (f.MaxHeightCm.HasValue)
            query = query.Where(p => p.HeightCm <= f.MaxHeightCm);
        if (!string.IsNullOrWhiteSpace(f.SearchText))
        {
            var txt = f.SearchText.ToLower();
            query = query.Where(p =>
                p.FullName.ToLower().Contains(txt) ||
                p.ProfileId.ToLower().Contains(txt) ||
                p.MobileNumber.Contains(txt) ||
                p.City.ToLower().Contains(txt));
        }

        // Age filtering: compute DOB range from today (inclusive of boundary birthdays regardless of time-of-day)
        if (f.MinAge.HasValue)
        {
            var maxDob = today.Date.AddYears(-f.MinAge.Value).AddDays(1).AddTicks(-1);
            query = query.Where(p => p.DateOfBirth <= maxDob);
        }
        if (f.MaxAge.HasValue)
        {
            var minDob = today.Date.AddYears(-(f.MaxAge.Value + 1)).AddDays(1);
            query = query.Where(p => p.DateOfBirth >= minDob);
        }

        return await query.OrderBy(p => p.FullName).ToListAsync();
    }

    public async Task<Profile> CreateAsync(Profile profile, string? photoSourcePath = null)
    {
        await _createLock.WaitAsync();
        try
        {
            await using var db = _factory.CreateDbContext();
            profile.ProfileId = await ProfileIdGenerator.GenerateAsync(db, profile.Gender);
            profile.CreatedAt = DateTime.UtcNow;
            profile.UpdatedAt = DateTime.UtcNow;

            db.Profiles.Add(profile);
            await db.SaveChangesAsync();

            if (!string.IsNullOrWhiteSpace(photoSourcePath))
            {
                var savedPath = await _fileStorage.SavePhotoAsync(photoSourcePath, profile.ProfileId);
                if (savedPath != null)
                {
                    profile.PhotoPath = savedPath;
                    await db.SaveChangesAsync();
                }
            }
            else if (await PersistPhotosAsync(profile, profile.ProfileId, deleteRemoved: true))
            {
                // ProfileId is only known after the first save, so photos are copied afterwards.
                await db.SaveChangesAsync();
            }

            return profile;
        }
        finally
        {
            _createLock.Release();
        }
    }

    public async Task<Profile> UpdateAsync(Profile profile, string? photoSourcePath = null)
    {
        await using var db = _factory.CreateDbContext();

        // Load tracked instance first so we have the authoritative ProfileId and confirm the row exists
        // before mutating or deleting any files on disk.
        var existing = await db.Profiles.FindAsync(profile.Id)
            ?? throw new InvalidOperationException($"Profile {profile.Id} no longer exists.");

        var createdAt = existing.CreatedAt;
        var profileId = existing.ProfileId;
        profile.ProfileId = profileId;
        profile.UpdatedAt = DateTime.UtcNow;

        IReadOnlyCollection<string>? keepPaths = null;
        if (!string.IsNullOrWhiteSpace(photoSourcePath))
        {
            var savedPath = await _fileStorage.SavePhotoAsync(photoSourcePath, profileId);
            if (savedPath != null) profile.PhotoPath = savedPath;
        }
        else
        {
            (_, keepPaths) = await PersistPhotosWithKeepListAsync(profile, profileId);
        }

        db.Entry(existing).CurrentValues.SetValues(profile);
        // Immutable once created; never let a stale detached copy change them.
        existing.CreatedAt = createdAt;
        existing.ProfileId = profileId;

        await db.SaveChangesAsync();

        if (keepPaths is not null)
        {
            await _fileStorage.DeleteUnreferencedPhotosAsync(profileId, keepPaths);
        }

        return existing;
    }

    /// <summary>
    /// Copies every photo of the profile (default photo + gallery) that lives outside the
    /// app's storage into the profile's photos folder, rewrites PhotoPath/PhotoGalleryJson to
    /// the app-owned paths and optionally deletes stored photos that were removed from the gallery.
    /// </summary>
    private async Task<bool> PersistPhotosAsync(Profile profile, string profileId, bool deleteRemoved)
    {
        var (changed, keepPaths) = await PersistPhotosWithKeepListAsync(profile, profileId);
        if (deleteRemoved && keepPaths is not null)
        {
            await _fileStorage.DeleteUnreferencedPhotosAsync(profileId, keepPaths);
        }
        return changed;
    }

    private async Task<(bool Changed, IReadOnlyCollection<string>? KeepPaths)> PersistPhotosWithKeepListAsync(Profile profile, string profileId)
    {
        var originals = profile.AllPhotos;
        if (originals.Count == 0 && string.IsNullOrWhiteSpace(profile.PhotoGalleryJson))
            return (false, null);

        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var path in originals)
        {
            // A path that no longer exists (e.g. a stale picker path) cannot be imported.
            var stored = File.Exists(path) ? await _fileStorage.ImportPhotoAsync(path, profileId) : null;
            map[path] = stored ?? path;
        }

        var newPhotoPath = profile.PhotoPath is { Length: > 0 } pp && map.TryGetValue(pp, out var m) ? m : profile.PhotoPath;
        var newGallery = System.Text.Json.JsonSerializer.Serialize(originals.Select(p => map[p]).ToList());
        var changed = newPhotoPath != profile.PhotoPath || newGallery != profile.PhotoGalleryJson;

        profile.PhotoPath = newPhotoPath;
        profile.PhotoGalleryJson = newGallery;

        return (changed, map.Values.ToList());
    }

    public async Task DeleteAsync(int id)
    {
        await using var db = _factory.CreateDbContext();
        var profile = await db.Profiles.FindAsync(id);
        if (profile is null) return;

        // Remove the DB row FIRST. MatchRecord -> Groom/Bride FKs are Restrict, so this
        // throws for profiles that have matches; deleting files beforehand would leave the
        // surviving profile with broken photo/document paths.
        db.Profiles.Remove(profile);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex)
        {
            db.Entry(profile).State = EntityState.Unchanged; // keep the context usable
            logger?.LogError(ex, "Deleting profile {ProfileRowId} failed because records still refer to it.", id);
            throw new InvalidOperationException(
                "This profile cannot be deleted because it has related matches. Delete the matches first, or archive the profile instead.", ex);
        }

        // Files go last and only after the DB delete succeeded. A failure here must not
        // surface as a failed delete (the row is already gone); orphaned files are logged.
        try
        {
            await _fileStorage.DeleteProfileFilesAsync(profile.ProfileId);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger?.LogWarning(ex, "Profile {ProfileRowId} was deleted but its files could not be removed.", id);
        }
    }

    public async Task SoftDeleteAsync(int id)
    {
        await using var db = _factory.CreateDbContext();
        var profile = await db.Profiles.FindAsync(id);
        if (profile is null) return;
        profile.IsDeleted = true;
        profile.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
    }

    public async Task ToggleFavoriteAsync(int id)
    {
        await using var db = _factory.CreateDbContext();
        var profile = await db.Profiles.FindAsync(id);
        if (profile is null) return;
        profile.IsFavorite = !profile.IsFavorite;
        profile.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
    }

    public async Task ToggleActiveAsync(int id)
    {
        await using var db = _factory.CreateDbContext();
        var profile = await db.Profiles.FindAsync(id);
        if (profile is null) return;
        profile.IsActive = !profile.IsActive;
        profile.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
    }

    public async Task<List<Profile>> GetRecentAsync(int count = 5)
    {
        await using var db = _factory.CreateDbContext();
        return await db.Profiles
           .AsNoTracking()
           .Where(p => !p.IsDeleted && p.IsActive)
           .OrderByDescending(p => p.CreatedAt)
           .Take(count)
           .ToListAsync();
    }

    public async Task<int> GetCountAsync(Gender? gender = null, bool activeOnly = true)
    {
        await using var db = _factory.CreateDbContext();
        var query = db.Profiles.Where(p => !p.IsDeleted);
        if (gender.HasValue) query = query.Where(p => p.Gender == gender);
        if (activeOnly) query = query.Where(p => p.IsActive);
        return await query.CountAsync();
    }
}
