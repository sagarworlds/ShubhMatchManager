using System.Security.Cryptography;
using System.Text.Json;
using ShubhMatchManager.Data;

namespace ShubhMatchManager.Services;

/// <summary>Brings the files of a backup archive into the app and points the restored records at them.</summary>
internal static class BackupMediaRestore
{
    /// <summary>
    /// Copies unpacked media files into the app data directory. Nothing is ever overwritten, so a
    /// restore that fails afterwards has destroyed nothing.
    /// </summary>
    /// <param name="unpackedDirectory">Where the archive was unpacked.</param>
    /// <param name="relativePaths">The files, as <see cref="BackupArchive.Extract"/> names them.</param>
    /// <param name="appDataDirectory">The app's data directory on this phone.</param>
    /// <returns>For each relative path, where the file now is.</returns>
    /// <exception cref="IOException">A file could not be copied.</exception>
    public static IReadOnlyDictionary<string, string> CopyIntoAppData(
        string unpackedDirectory, IEnumerable<string> relativePaths, string appDataDirectory)
        => relativePaths.ToDictionary(
            relative => relative,
            relative => CopyKeepingExisting(
                Path.Combine(unpackedDirectory, Path.Combine(relative.Split('/'))),
                Path.Combine(appDataDirectory, Path.Combine(relative.Split('/')))));

    /// <summary>
    /// Rewrites the file paths stored in a restored database. They are full paths on the phone that
    /// made the backup; left like that, editing a profile would take its restored photos for unused
    /// ones and delete them.
    /// </summary>
    /// <param name="db">The restored database, before it replaces the live one.</param>
    /// <param name="newPaths">The result of <see cref="CopyIntoAppData"/>.</param>
    /// <param name="logger">Records a photo list that cannot be read.</param>
    public static void RepointPaths(AppDbContext db, IReadOnlyDictionary<string, string> newPaths, ILogger? logger = null)
    {
        string Repoint(string stored)
        {
            var parts = stored.Split('/', '\\');
            // Only the folder, profile and file name mean the same on every phone.
            return parts.Length >= 3 && newPaths.TryGetValue(string.Join('/', parts[^3..]), out var current)
                ? current
                : stored;
        }

        foreach (var profile in db.Profiles.ToList())
        {
            if (profile.PhotoPath is { } photo) profile.PhotoPath = Repoint(photo);
            if (profile.HoroscopePath is { } horoscope) profile.HoroscopePath = Repoint(horoscope);
            profile.PhotoGalleryJson = RepointList(profile.PhotoGalleryJson, Repoint, logger);
        }

        foreach (var document in db.Documents.ToList())
        {
            document.FilePath = Repoint(document.FilePath);
        }

        db.SaveChanges();
    }

    private static string? RepointList(string? json, Func<string, string> repoint, ILogger? logger)
    {
        if (string.IsNullOrWhiteSpace(json)) return json;
        try
        {
            var paths = JsonSerializer.Deserialize<List<string>>(json);
            return paths is null ? json : JsonSerializer.Serialize(paths.Select(repoint).ToList());
        }
        catch (JsonException ex)
        {
            // Profile.AllPhotos skips an unreadable list too, so it is left as it was.
            logger?.LogWarning(ex, "A restored photo list could not be read.");
            return json;
        }
    }

    // A different file of the same name stays where it is; the restored one gets a number. An identical
    // one is used as it is, so restoring the same backup twice adds nothing.
    private static string CopyKeepingExisting(string source, string target)
    {
        var folder = Path.GetDirectoryName(target)!;
        Directory.CreateDirectory(folder);

        var candidate = target;
        for (var number = 1; File.Exists(candidate); number++)
        {
            if (HaveSameContent(source, candidate)) return candidate;
            candidate = Path.Combine(folder,
                $"{Path.GetFileNameWithoutExtension(target)} ({number}){Path.GetExtension(target)}");
        }

        File.Copy(source, candidate);
        return candidate;
    }

    private static bool HaveSameContent(string first, string second)
    {
        using var a = File.OpenRead(first);
        using var b = File.OpenRead(second);
        return a.Length == b.Length && SHA256.HashData(a).AsSpan().SequenceEqual(SHA256.HashData(b));
    }
}
