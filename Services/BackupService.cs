using Microsoft.Data.Sqlite;
using ShubhMatchManager.Data;
using ShubhMatchManager.Helpers;

namespace ShubhMatchManager.Services;

public record BackupItem(string FileName, string FilePath, long FileSizeBytes, DateTime CreatedAt);

public interface IBackupService
{
    Task<BackupItem?> CreateBackupAsync();
    Task<List<BackupItem>> GetBackupsAsync();
    Task<bool> RestoreBackupAsync(string backupFilePath);
    Task<bool> ImportAndRestoreBackupAsync(Stream sourceStream, string? sourceFileName = null);
    Task<bool> DeleteBackupAsync(string backupFilePath);
    /// <summary>
    /// Writes a file holding a backup's database together with the profiles' photo and document files,
    /// for keeping outside the phone. Only the latest such file is kept. The listed backups hold the
    /// database alone; restoring accepts either.
    /// </summary>
    /// <param name="backupFilePath">The listed backup whose database goes into the file.</param>
    /// <returns>The file's path, or null if it could not be written.</returns>
    Task<string?> CreateExportFileAsync(string backupFilePath);
}

public class BackupService : IBackupService
{
    private const int MaxBackupsToKeep = 7;
    private const string StagedSuffix = ".restore.tmp";
    private const string UnpackedSuffix = ".contents";

    // SQLite primary result codes meaning the file on disk cannot be read as a database.
    private const int SqliteCorrupt = 11;
    private const int SqliteNotADatabase = 26;

    // A database and its WAL/journal files belong together: they are moved or deleted as one.
    private static readonly string[] DatabaseFileSuffixes = ["", "-wal", "-shm", "-journal"];

    private readonly IDbContextFactory<AppDbContext> _factory;
    private readonly SemaphoreSlim _ioLock = new(1, 1);
    private readonly string? _dbPathOverride;
    private readonly string? _backupsFolderOverride;
    private readonly string? _appDataOverride;
    private readonly string? _exportsFolderOverride;
    private readonly ILogger<BackupService>? _logger;

    public BackupService(IDbContextFactory<AppDbContext> factory, ILogger<BackupService>? logger = null)
        : this(factory, dbPath: null, backupsFolder: null, logger) { }

    internal BackupService(IDbContextFactory<AppDbContext> factory, string? dbPath, string? backupsFolder,
        ILogger<BackupService>? logger = null, string? appDataDirectory = null, string? exportsFolder = null)
    {
        _logger = logger;
        _appDataOverride = appDataDirectory;
        _exportsFolderOverride = exportsFolder;
        _factory = factory;
        _dbPathOverride = dbPath;
        _backupsFolderOverride = backupsFolder;
    }

    private string GetDbPath() => _dbPathOverride ?? Constants.GetDbPath();
    private string GetBackupsFolder() => _backupsFolderOverride ?? Path.Combine(FileSystem.AppDataDirectory, "backups");
    private string GetAppDataDirectory() => _appDataOverride ?? FileSystem.AppDataDirectory;
    private string GetExportsFolder() => _exportsFolderOverride ?? Path.Combine(FileSystem.CacheDirectory, "exports");

    public async Task<BackupItem?> CreateBackupAsync()
    {
        await _ioLock.WaitAsync();
        try
        {
            var backupsFolder = GetBackupsFolder();
            Directory.CreateDirectory(backupsFolder);

            var dbPath = GetDbPath();
            if (!File.Exists(dbPath)) return null;

            var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss_fff");
            var destPath = Path.Combine(backupsFolder, $"shubhmatch_backup_{timestamp}.db3");
            var counter = 1;
            while (File.Exists(destPath))
            {
                destPath = Path.Combine(backupsFolder, $"shubhmatch_backup_{timestamp}_{counter++}.db3");
            }

            // VACUUM INTO produces a consistent, WAL-merged snapshot through SQLite itself.
            // A raw File.Copy of the live file can capture a torn file if a write lands
            // mid-copy. The path is passed as a parameter (VACUUM INTO accepts an expression).
            await using var db = _factory.CreateDbContext();
            await db.Database.ExecuteSqlAsync($"VACUUM INTO {destPath}");

            var fi = new FileInfo(destPath);

            // Update last backup date in AppSettings
            var settings = await db.AppSettings.FindAsync(1);
            if (settings != null)
            {
                settings.LastBackupDate = DateTime.UtcNow;
                await db.SaveChangesAsync();
            }

            PruneOldBackups(backupsFolder);

            return new BackupItem(fi.Name, fi.FullName, fi.Length, fi.CreationTime);
        }
        catch (Exception ex) when (ex is SqliteException or DbUpdateException or IOException or UnauthorizedAccessException)
        {
            _logger?.LogError(ex, "Creating a backup failed.");
            return null;
        }
        finally
        {
            _ioLock.Release();
        }
    }

    private void PruneOldBackups(string backupsFolder)
    {
        try
        {
            if (!Directory.Exists(backupsFolder)) return;

            var backups = new DirectoryInfo(backupsFolder)
                .GetFiles("*.db3")
                .OrderByDescending(f => f.CreationTimeUtc)
                .ThenByDescending(f => f.Name, StringComparer.Ordinal)
                .Skip(MaxBackupsToKeep);

            foreach (var old in backups)
            {
                try
                {
                    old.Delete();
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    _logger?.LogWarning(ex, "Deleting an old backup failed.");
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger?.LogWarning(ex, "Looking for old backups to delete failed.");
        }
    }

    public Task<List<BackupItem>> GetBackupsAsync()
    {
        var backupsFolder = GetBackupsFolder();
        return Task.Run(() =>
        {
            var list = new List<BackupItem>();
            if (!Directory.Exists(backupsFolder)) return list;

            var files = Directory.GetFiles(backupsFolder, "*.db3");
            foreach (var f in files)
            {
                var fi = new FileInfo(f);
                list.Add(new BackupItem(fi.Name, fi.FullName, fi.Length, fi.CreationTime));
            }

            return list.OrderByDescending(x => x.CreatedAt).ToList();
        });
    }

    public async Task<string?> CreateExportFileAsync(string backupFilePath)
    {
        await _ioLock.WaitAsync();
        string? exportPath = null;
        try
        {
            if (!File.Exists(backupFilePath)) return null;

            var folder = GetExportsFolder();
            var appData = GetAppDataDirectory();
            exportPath = Path.Combine(folder, Path.GetFileNameWithoutExtension(backupFilePath) + ".zip");
            await Task.Run(() =>
            {
                // An export holds every profile and photo, so earlier ones are not left lying around.
                if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
                Directory.CreateDirectory(folder);
                BackupArchive.Create(exportPath, backupFilePath, appData);
            });
            return exportPath;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger?.LogError(ex, "Writing the export file failed.");
            if (exportPath is not null) TryDeleteFile(exportPath);
            return null;
        }
        finally
        {
            _ioLock.Release();
        }
    }

    /// <summary>
    /// Replaces the live database with a backup. The backup is checked and upgraded on a staged
    /// copy first, so a failure leaves the live database exactly as it was.
    /// </summary>
    public async Task<bool> RestoreBackupAsync(string backupFilePath)
    {
        await _ioLock.WaitAsync();
        var dbPath = GetDbPath();
        var stagedPath = dbPath + StagedSuffix;
        try
        {
            if (!File.Exists(backupFilePath)) return false;

            // Stale sidecars from an interrupted restore would be replayed into the new copy.
            DeleteDatabaseFiles(stagedPath);
            await Task.Run(() => File.Copy(backupFilePath, stagedPath, overwrite: true));
            return await RestoreFromStagedFileAsync(stagedPath, dbPath);
        }
        catch (Exception ex) when (IsRestoreFailure(ex))
        {
            _logger?.LogError(ex, "Restoring a backup failed.");
            return false;
        }
        finally
        {
            DeleteDatabaseFiles(stagedPath);
            _ioLock.Release();
        }
    }

    /// <summary>
    /// Like <see cref="RestoreBackupAsync"/>, for a backup picked from outside the app.
    /// </summary>
    public async Task<bool> ImportAndRestoreBackupAsync(Stream sourceStream, string? sourceFileName = null)
    {
        if (sourceStream is null) return false;

        await _ioLock.WaitAsync();
        var dbPath = GetDbPath();
        var stagedPath = dbPath + StagedSuffix;
        try
        {
            var dbDir = Path.GetDirectoryName(dbPath);
            if (!string.IsNullOrWhiteSpace(dbDir))
                Directory.CreateDirectory(dbDir);

            DeleteDatabaseFiles(stagedPath);
            await using (var fs = File.Create(stagedPath))
            {
                await sourceStream.CopyToAsync(fs);
            }

            return await RestoreFromStagedFileAsync(stagedPath, dbPath);
        }
        catch (Exception ex) when (IsRestoreFailure(ex))
        {
            _logger?.LogError(ex, "Importing a backup failed.");
            return false;
        }
        finally
        {
            DeleteDatabaseFiles(stagedPath);
            _ioLock.Release();
        }
    }

    // Everything a bad or unreadable file can raise. Each leaves the live database as it was:
    // the checks run on the staged copy, and the replacement itself is transactional.
    private static bool IsRestoreFailure(Exception ex) => ex is SqliteException or DbUpdateException
        or InvalidOperationException or InvalidCastException or FormatException or OverflowException
        or InvalidDataException or IOException or UnauthorizedAccessException;

    private async Task<bool> RestoreFromStagedFileAsync(string stagedPath, string dbPath)
    {
        if (!BackupArchive.IsArchive(stagedPath))
            return await RestoreDatabaseAsync(stagedPath, dbPath, restoreFiles: null);

        var unpacked = stagedPath + UnpackedSuffix;
        try
        {
            TryDeleteDirectory(unpacked);
            var media = await Task.Run(() => BackupArchive.Extract(stagedPath, unpacked));
            var database = Path.Combine(unpacked, Constants.DbFileName);
            return await RestoreDatabaseAsync(database, dbPath, () => RestoreMedia(database, unpacked, media));
        }
        finally
        {
            TryDeleteDirectory(unpacked);
        }
    }

    // The files are copied only once the database has passed its checks, and before it replaces the
    // live one, so the restored records never point at files that are not there.
    private async Task<bool> RestoreDatabaseAsync(string stagedDbPath, string dbPath, Action? restoreFiles)
    {
        if (!await Task.Run(() => IsValidBackupDatabase(stagedDbPath)))
        {
            _logger?.LogWarning("The chosen file is not a backup of this app; nothing was restored.");
            return false;
        }

        await Task.Run(() =>
        {
            PrepareStagedDatabase(stagedDbPath);
            restoreFiles?.Invoke();
            ReplaceLiveDatabase(stagedDbPath, dbPath);
        });
        return true;
    }

    private void RestoreMedia(string stagedDbPath, string unpackedDirectory, IReadOnlyList<string> media)
    {
        var newPaths = BackupMediaRestore.CopyIntoAppData(unpackedDirectory, media, GetAppDataDirectory());
        using var staged = OpenStaged(stagedDbPath);
        BackupMediaRestore.RepointPaths(staged, newPaths, _logger);
    }

    /// <summary>
    /// Checks the staged copy and upgrades it to the current schema. Every problem with the file
    /// surfaces here, while the live database is still untouched.
    /// </summary>
    private static void PrepareStagedDatabase(string stagedPath)
    {
        // Integrity first: a damaged file is never migrated, and the queries below would only read
        // some of its pages, so damage elsewhere would otherwise reach the live database.
        using (var connection = OpenUnpooled(stagedPath))
        {
            var result = Scalar(connection, "PRAGMA quick_check;") as string;
            if (!string.Equals(result, "ok", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Integrity check failed: {result}");
        }

        using var staged = OpenStaged(stagedPath);
        DatabaseInitializer.Initialize(staged);
        DatabaseInitializer.VerifySchema(staged);
    }

    private static AppDbContext OpenStaged(string path) =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(ConnectionString(path)).Options);

    private void ReplaceLiveDatabase(string stagedPath, string dbPath)
    {
        // Drop idle pooled connections so none of them keeps pages of the old data.
        SqliteConnection.ClearAllPools();
        try
        {
            CopyDatabase(stagedPath, dbPath);
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode is SqliteCorrupt or SqliteNotADatabase)
        {
            // The staged copy passed its checks, so the damage is in the current file: the very
            // situation a restore is for. Set it aside (never delete it) and move the copy in.
            _logger?.LogError(ex, "The live database is damaged (SQLite error {Code}); setting it aside.", ex.SqliteErrorCode);
            SwapOutDamagedDatabase(stagedPath, dbPath);
        }
    }

    // SQLite's online backup API writes the destination in one transaction, so an error or a
    // process kill part-way keeps the old content. No file is moved or deleted.
    private static void CopyDatabase(string sourcePath, string destinationPath)
    {
        using var source = OpenUnpooled(sourcePath);
        using var destination = OpenUnpooled(destinationPath);
        Execute(destination, "PRAGMA busy_timeout = 5000;");

        // The backup API cannot change the page size of a WAL database, so make the copy match.
        var pageSize = Convert.ToInt64(Scalar(destination, "PRAGMA page_size;"));
        if (Convert.ToInt64(Scalar(source, "PRAGMA page_size;")) != pageSize)
        {
            Execute(source, "PRAGMA journal_mode = DELETE;");
            Execute(source, $"PRAGMA page_size = {pageSize};");
            Execute(source, "VACUUM;");
        }

        source.BackupDatabase(destination);
    }

    private static void SwapOutDamagedDatabase(string stagedPath, string dbPath)
    {
        SqliteConnection.ClearAllPools();
        var asidePath = $"{dbPath}.damaged-{DateTime.Now:yyyyMMdd_HHmmss_fff}";
        try
        {
            MoveDatabaseFiles(dbPath, asidePath);
            MoveDatabaseFiles(stagedPath, dbPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Put the original files back before reporting the failure.
            MoveDatabaseFiles(asidePath, dbPath);
            throw;
        }
    }

    private static void MoveDatabaseFiles(string fromPath, string toPath)
    {
        foreach (var suffix in DatabaseFileSuffixes)
        {
            if (File.Exists(fromPath + suffix)) File.Move(fromPath + suffix, toPath + suffix, overwrite: true);
        }
    }

    private void DeleteDatabaseFiles(string path)
    {
        foreach (var suffix in DatabaseFileSuffixes) TryDeleteFile(path + suffix);
    }

    private void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger?.LogWarning(ex, "Deleting a temporary database file failed.");
        }
    }

    private void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger?.LogWarning(ex, "Deleting a temporary restore folder failed.");
        }
    }

    private static string ConnectionString(string path) =>
        new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString();

    private static SqliteConnection OpenUnpooled(string path)
    {
        var connection = new SqliteConnection(ConnectionString(path));
        connection.Open();
        return connection;
    }

    private static object? Scalar(SqliteConnection connection, string sql)
    {
        using var cmd = connection.CreateCommand();
        cmd.CommandText = sql;
        return cmd.ExecuteScalar();
    }

    private static void Execute(SqliteConnection connection, string sql)
    {
        using var cmd = connection.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    /// <summary>Cheap first check of the SQLite header and required application tables.</summary>
    private bool IsValidBackupDatabase(string path)
    {
        if (!IsSqliteFile(path)) return false;

        try
        {
            using var conn = new SqliteConnection($"Data Source={path};Mode=ReadOnly;Pooling=False");
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name IN ('Profiles', 'AppSettings');";
            var count = Convert.ToInt64(cmd.ExecuteScalar());
            return count == 2;
        }
        catch (SqliteException ex)
        {
            _logger?.LogWarning(ex, "Reading a backup file failed.");
            return false;
        }
    }

    /// <summary>Checks the 16-byte SQLite magic header so a random file is never swapped in as the DB.</summary>
    private static bool IsSqliteFile(string path)
    {
        var magic = "SQLite format 3\0"u8;
        Span<byte> header = stackalloc byte[16];
        using var fs = File.OpenRead(path);
        return fs.Read(header) == 16 && header.SequenceEqual(magic);
    }

    public async Task<bool> DeleteBackupAsync(string backupFilePath)
    {
        await _ioLock.WaitAsync();
        try
        {
            return await Task.Run(() =>
            {
                try
                {
                    if (File.Exists(backupFilePath))
                    {
                        File.Delete(backupFilePath);
                        return true;
                    }
                    return false;
                }
                catch (Exception ex)
                {
                    _logger?.LogError(ex, "Deleting a backup failed.");
                    return false;
                }
            });
        }
        finally
        {
            _ioLock.Release();
        }
    }
}
