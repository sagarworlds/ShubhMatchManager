using System.IO.Compression;

namespace ShubhMatchManager.Services;

/// <summary>
/// The file format of a backup that leaves the phone: a zip holding the database and the photo and
/// document files that belong to its profiles.
/// </summary>
internal static class BackupArchive
{
    // The app stores these files as {folder}/{profile id}/{file name}; entries are named the same.
    private static readonly string[] MediaFolders = [Constants.PhotosFolder, Constants.DocumentsFolder];
    private const int MediaPathDepth = 3;

    /// <summary>Writes an archive of the database and of the media files in the app data directory.</summary>
    /// <param name="archivePath">The file to create; it must not exist.</param>
    /// <param name="databasePath">The database to put in it.</param>
    /// <param name="appDataDirectory">The directory holding the photo and document folders.</param>
    /// <exception cref="IOException">A file could not be read, or the archive not written.</exception>
    public static void Create(string archivePath, string databasePath, string appDataDirectory)
    {
        using var archive = ZipFile.Open(archivePath, ZipArchiveMode.Create);
        archive.CreateEntryFromFile(databasePath, Constants.DbFileName, CompressionLevel.Optimal);

        foreach (var folder in MediaFolders)
        {
            var root = Path.Combine(appDataDirectory, folder);
            if (!Directory.Exists(root)) continue;

            foreach (var profile in Directory.GetDirectories(root))
            {
                foreach (var file in Directory.GetFiles(profile))
                {
                    // Pictures are compressed already: compressing them again only costs time.
                    var entryName = $"{folder}/{Path.GetFileName(profile)}/{Path.GetFileName(file)}";
                    archive.CreateEntryFromFile(file, entryName, CompressionLevel.NoCompression);
                }
            }
        }
    }

    /// <summary>Whether the file is a zip, as opposed to a bare database from an earlier version.</summary>
    public static bool IsArchive(string path)
    {
        var signature = "PK\u0003\u0004"u8;
        Span<byte> header = stackalloc byte[4];
        using var stream = File.OpenRead(path);
        return stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false) == header.Length
            && header.SequenceEqual(signature);
    }

    /// <summary>
    /// Unpacks an archive into an empty directory. Only the database and media files are accepted,
    /// so a crafted file cannot write anywhere else.
    /// </summary>
    /// <returns>The media files, as paths relative to <paramref name="directory"/> with '/' separators.</returns>
    /// <exception cref="InvalidDataException">The file is not a backup archive of this app.</exception>
    public static IReadOnlyList<string> Extract(string archivePath, string directory)
    {
        using var archive = ZipFile.OpenRead(archivePath);
        var database = archive.GetEntry(Constants.DbFileName)
            ?? throw new InvalidDataException("The archive holds no database.");

        Directory.CreateDirectory(directory);
        database.ExtractToFile(Path.Combine(directory, Constants.DbFileName));

        var media = new List<string>();
        foreach (var entry in archive.Entries)
        {
            // Folder entries appear if someone unpacked the file and zipped it again.
            if (entry.FullName == Constants.DbFileName || entry.FullName.EndsWith('/')) continue;

            var destination = Path.Combine(directory, Path.Combine(SplitMediaPath(entry.FullName)));
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            entry.ExtractToFile(destination);
            media.Add(entry.FullName);
        }
        return media;
    }

    private static string[] SplitMediaPath(string entryName)
    {
        var parts = entryName.Split('/');
        if (parts.Length != MediaPathDepth || !MediaFolders.Contains(parts[0]) || !parts.All(IsSafeName))
            throw new InvalidDataException($"The archive holds an unexpected file: {entryName}");
        return parts;
    }

    // "..", or another platform's separator, could lead out of the directory.
    private static bool IsSafeName(string name) =>
        name is not ("" or "." or "..") && !name.Contains('\\') && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
}
