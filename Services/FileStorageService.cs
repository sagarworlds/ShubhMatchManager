namespace ShubhMatchManager.Services;

public interface IFileStorageService
{
    Task<string?> SavePhotoAsync(string sourceFilePath, string profileId);
    Task<string?> SaveDocumentAsync(string sourceFilePath, string profileId, string fileName);
    Task DeleteProfileFilesAsync(string profileId);
    Task<bool> FileExistsAsync(string filePath);
}

public class FileStorageService : IFileStorageService
{
    public async Task<string?> SavePhotoAsync(string sourceFilePath, string profileId)
    {
        try
        {
            var dir = Constants.GetPhotosDir(profileId);
            Directory.CreateDirectory(dir);

            var ext = Path.GetExtension(sourceFilePath);
            var destPath = Path.Combine(dir, $"photo_{profileId}{ext}");

            await Task.Run(() => File.Copy(sourceFilePath, destPath, overwrite: true));
            return destPath;
        }
        catch
        {
            return null;
        }
    }

    public async Task<string?> SaveDocumentAsync(string sourceFilePath, string profileId, string fileName)
    {
        try
        {
            var dir = Constants.GetDocumentsDir(profileId);
            Directory.CreateDirectory(dir);

            var destPath = Path.Combine(dir, fileName);
            await Task.Run(() => File.Copy(sourceFilePath, destPath, overwrite: true));
            return destPath;
        }
        catch
        {
            return null;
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
