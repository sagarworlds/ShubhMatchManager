namespace ShubhMatchManager.Services;

public interface IFileStorageService
{
    Task<string?> SavePhotoAsync(string sourceFilePath, string profileId);
    /// <summary>
    /// Copies a picked photo into the app-owned photos folder of the profile and returns the
    /// new path (or the same path if it is already there). Unlike <see cref="SavePhotoAsync"/>
    /// it keeps the profile's other photos, so it is safe for multi-photo galleries.
    /// Returns null if the copy failed.
    /// </summary>
    Task<string?> ImportPhotoAsync(string sourceFilePath, string profileId);
    /// <summary>Deletes every file in the profile's photos folder that is not in <paramref name="keepPaths"/>.</summary>
    Task DeleteUnreferencedPhotosAsync(string profileId, IEnumerable<string> keepPaths);
    Task<string?> SaveDocumentAsync(string sourceFilePath, string profileId, string fileName);
    Task DeleteProfileFilesAsync(string profileId);
    Task<bool> FileExistsAsync(string filePath);
}

public class FileStorageService : IFileStorageService
{
    private static readonly StringComparison PathComparison = OperatingSystem.IsWindows()
        ? StringComparison.OrdinalIgnoreCase
        : StringComparison.Ordinal;

    private static readonly StringComparer PathComparer = OperatingSystem.IsWindows()
        ? StringComparer.OrdinalIgnoreCase
        : StringComparer.Ordinal;

    public async Task<string?> SavePhotoAsync(string sourceFilePath, string profileId)
    {
        try
        {
            var dir = Constants.GetPhotosDir(profileId);
            Directory.CreateDirectory(dir);

            var ext = Path.GetExtension(sourceFilePath);

            // A fresh name per save: image caches key on the path, so reusing
            // photo_{id}.jpg would keep showing the previous picture.
            var destPath = Path.Combine(dir, $"photo_{profileId}_{Guid.NewGuid():N}{ext}");

            await Task.Run(() =>
            {
                File.Copy(sourceFilePath, destPath, overwrite: false);

                // Remove earlier photos of this profile (any extension) only after the new
                // copy succeeded, so a failed save never leaves the profile without a photo.
                foreach (var old in Directory.GetFiles(dir, $"photo_{profileId}*"))
                {
                    if (!string.Equals(old, destPath, PathComparison))
                        File.Delete(old);
                }
            });
            return destPath;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            System.Diagnostics.Debug.WriteLine(
                $"SavePhotoAsync failed for profile '{profileId}' from '{sourceFilePath}': {ex}");
            return null;
        }
    }

    public async Task<string?> ImportPhotoAsync(string sourceFilePath, string profileId)
    {
        try
        {
            var dir = Path.GetFullPath(Constants.GetPhotosDir(profileId));
            var sourceFull = Path.GetFullPath(sourceFilePath);
            var prefix = dir.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;

            // Already app-owned (e.g. editing a profile whose photos were imported earlier).
            if (sourceFull.StartsWith(prefix, PathComparison)) return sourceFilePath;

            Directory.CreateDirectory(dir);
            var destPath = Path.Combine(dir,
                $"photo_{profileId}_{Guid.NewGuid():N}{Path.GetExtension(sourceFilePath)}");
            await Task.Run(() => File.Copy(sourceFilePath, destPath, overwrite: false));
            return destPath;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            System.Diagnostics.Debug.WriteLine(
                $"ImportPhotoAsync failed for profile '{profileId}' from '{sourceFilePath}': {ex}");
            return null;
        }
    }

    public Task DeleteUnreferencedPhotosAsync(string profileId, IEnumerable<string> keepPaths)
    {
        var keep = keepPaths.Select(p => Path.GetFullPath(p)).ToHashSet(PathComparer);
        return Task.Run(() =>
        {
            var dir = Constants.GetPhotosDir(profileId);
            if (!Directory.Exists(dir)) return;
            foreach (var file in Directory.GetFiles(dir))
            {
                if (keep.Contains(Path.GetFullPath(file))) continue;
                try { File.Delete(file); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    System.Diagnostics.Debug.WriteLine($"Could not delete removed photo '{file}': {ex}");
                }
            }
        });
    }

    public async Task<string?> SaveDocumentAsync(string sourceFilePath, string profileId, string fileName)
    {
        try
        {
            var dir = Constants.GetDocumentsDir(profileId);
            Directory.CreateDirectory(dir);

            if (string.IsNullOrWhiteSpace(fileName))
                throw new ArgumentException("Invalid document file name", nameof(fileName));

            // fileName is caller-supplied: keep only the leaf name so "../x" or an absolute
            // path (which Path.Combine would honour) cannot escape the documents folder.
            // Backslashes are normalised first because they are separators on Windows only.
            var safeName = Path.GetFileName(fileName.Replace('\\', '/'));
            if (string.IsNullOrWhiteSpace(safeName) || safeName is "." or "..")
                throw new ArgumentException("Invalid document file name", nameof(fileName));

            var dirFull = Path.GetFullPath(dir);
            var destPath = await Task.Run(() => CopyToUniquePath(sourceFilePath, dirFull, safeName));
            return destPath;
        }
        catch (ArgumentException ex)
        {
            System.Diagnostics.Debug.WriteLine(
                $"SaveDocumentAsync rejected file name '{fileName}' for profile '{profileId}': {ex.Message}");
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Debug.WriteLine(
                $"SaveDocumentAsync failed for profile '{profileId}' from '{sourceFilePath}': {ex}");
            return null;
        }
    }

    /// <summary>
    /// Copies the file into <paramref name="dirFull"/> without ever overwriting: if the name is
    /// taken, a numeric suffix is added ("a.pdf" -> "a (1).pdf"). Also verifies the resolved
    /// path is still inside the directory.
    /// </summary>
    private static string CopyToUniquePath(string sourceFilePath, string dirFull, string safeName)
    {
        var baseName = Path.GetFileNameWithoutExtension(safeName);
        var ext = Path.GetExtension(safeName);
        var prefix = dirFull.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;

        for (var i = 0; ; i++)
        {
            var candidate = Path.GetFullPath(Path.Combine(dirFull, i == 0 ? safeName : $"{baseName} ({i}){ext}"));
            if (!candidate.StartsWith(prefix, PathComparison))
                throw new ArgumentException("File name resolves outside the documents folder");

            try
            {
                // overwrite:false throws if another save grabbed the name since we checked.
                File.Copy(sourceFilePath, candidate, overwrite: false);
                return candidate;
            }
            catch (IOException) when (File.Exists(candidate))
            {
                // Name already taken: try the next suffix.
            }
        }
    }

    public Task DeleteProfileFilesAsync(string profileId)
    {
        return Task.Run(() =>
        {
            var photoDir = Constants.GetPhotosDir(profileId);
            if (Directory.Exists(photoDir))
                Directory.Delete(photoDir, recursive: true);

            var docDir = Constants.GetDocumentsDir(profileId);
            if (Directory.Exists(docDir))
                Directory.Delete(docDir, recursive: true);
        });
    }

    public Task<bool> FileExistsAsync(string filePath) =>
        Task.FromResult(File.Exists(filePath));
}
