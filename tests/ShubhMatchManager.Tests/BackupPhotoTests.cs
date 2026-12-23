using System.IO.Compression;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using ShubhMatchManager.Data;
using ShubhMatchManager.Models;
using ShubhMatchManager.Services;
using Xunit;

namespace ShubhMatchManager.Tests;

/// <summary>A backup taken off one phone must bring the profiles' photos and documents to another.</summary>
public class BackupPhotoTests : IDisposable
{
    private const string ProfileId = "SM-M-0001";
    private const string MainPhoto = $"photos/{ProfileId}/main.jpg";
    private const string SecondPhoto = $"photos/{ProfileId}/second.jpg";

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"smm_photo_test_{Guid.NewGuid():N}");

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try
        {
            if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
        }
        catch (IOException) { }
    }

    [Fact]
    public async Task ExportedBackup_RestoredOnAnotherPhone_BringsTheFilesWithIt()
    {
        var exported = await (await OldPhoneAsync()).ExportAsync();
        var fresh = NewPhone("new");

        Assert.True(await fresh.ImportAsync(exported));

        var profile = await fresh.SingleProfileAsync();
        Assert.Equal(fresh.FileAt(MainPhoto), profile.PhotoPath);
        Assert.Equal([fresh.FileAt(MainPhoto), fresh.FileAt(SecondPhoto)], profile.AllPhotos);
        Assert.Equal("second photo", await File.ReadAllTextAsync(profile.AllPhotos[1]));
        Assert.Equal(fresh.FileAt($"documents/{ProfileId}/horoscope.pdf"), profile.HoroscopePath);
        Assert.Equal("horoscope", await File.ReadAllTextAsync(profile.HoroscopePath!));
        Assert.Equal("biodata", await File.ReadAllTextAsync(profile.Documents.Single().FilePath));
    }

    [Fact]
    public async Task RestoringTheSameBackupTwice_AddsNoSecondCopy()
    {
        var exported = await (await OldPhoneAsync()).ExportAsync();
        var fresh = NewPhone("new");

        Assert.True(await fresh.ImportAsync(exported));
        Assert.True(await fresh.ImportAsync(exported));

        Assert.Equal(2, Directory.GetFiles(fresh.FileAt($"photos/{ProfileId}")).Length);
    }

    [Fact]
    public async Task AFileOfTheSameNameWithOtherContent_IsNotOverwritten()
    {
        var exported = await (await OldPhoneAsync()).ExportAsync();
        var fresh = NewPhone("new");
        var mine = fresh.Write(MainPhoto, "a different picture");

        Assert.True(await fresh.ImportAsync(exported));

        var profile = await fresh.SingleProfileAsync();
        Assert.Equal("a different picture", await File.ReadAllTextAsync(mine));
        Assert.NotEqual(mine, profile.PhotoPath);
        Assert.Equal("main photo", await File.ReadAllTextAsync(profile.PhotoPath!));
    }

    [Theory]
    [InlineData("../escape.jpg")]
    [InlineData("photos/../../escape.jpg")]
    [InlineData("photos/SM-M-0001/..")]
    [InlineData("photos/SM-M-0001/..\\escape.jpg")]
    [InlineData("photos/escape.jpg")]
    [InlineData("elsewhere/SM-M-0001/escape.jpg")]
    public async Task ArchiveWithAnUnexpectedFile_IsRejectedAndChangesNothing(string entryName)
    {
        var exported = await (await OldPhoneAsync()).ExportAsync();
        using (var archive = ZipFile.Open(exported, ZipArchiveMode.Update))
        {
            using var writer = new StreamWriter(archive.CreateEntry(entryName).Open());
            writer.Write("unwanted");
        }
        var fresh = NewPhone("new");

        Assert.False(await fresh.ImportAsync(exported));

        await AssertUntouchedAsync(fresh);
        Assert.Empty(Directory.GetFiles(_root, "*escape*", SearchOption.AllDirectories));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not a database")]
    public async Task ArchiveWithoutAUsableDatabase_IsRejectedAndCopiesNoFiles(string? database)
    {
        var path = Path.Combine(NewPhone("old").Root, "broken.zip");
        using (var archive = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            using (var photo = new StreamWriter(archive.CreateEntry(MainPhoto).Open())) photo.Write("main photo");
            if (database is not null)
            {
                using var writer = new StreamWriter(archive.CreateEntry("shubhmatch.db3").Open());
                writer.Write(database);
            }
        }
        var fresh = NewPhone("new");

        Assert.False(await fresh.ImportAsync(path));

        await AssertUntouchedAsync(fresh);
    }

    [Fact]
    public async Task OnlyTheLatestExportIsKept_AndTheListedBackupsHoldTheDatabaseAlone()
    {
        var phone = await OldPhoneAsync();

        var first = await phone.ExportAsync();
        var second = await phone.ExportAsync();

        Assert.NotEqual(first, second);
        Assert.Equal([second], Directory.GetFiles(Path.GetDirectoryName(second)!));
        Assert.All(await phone.Backups.GetBackupsAsync(), backup => Assert.EndsWith(".db3", backup.FileName));
    }

    private static async Task AssertUntouchedAsync(Phone phone)
    {
        await using var db = phone.Factory.CreateDbContext();
        Assert.Empty(await db.Profiles.ToListAsync());
        Assert.False(Directory.Exists(phone.FileAt("photos")));
        Assert.False(Directory.Exists(phone.FileAt("documents")));
    }

    private Phone NewPhone(string name) => new(Path.Combine(_root, name));

    // A profile with a main photo, a second one in its gallery, a horoscope and a document.
    private async Task<Phone> OldPhoneAsync()
    {
        var phone = NewPhone("old");
        var main = phone.Write(MainPhoto, "main photo");
        var second = phone.Write(SecondPhoto, "second photo");

        var profile = TestSqliteDb.MakeProfile(ProfileId, "Photo Groom", Gender.Male);
        profile.PhotoPath = main;
        profile.PhotoGalleryJson = JsonSerializer.Serialize(new[] { main, second });
        profile.HoroscopePath = phone.Write($"documents/{ProfileId}/horoscope.pdf", "horoscope");
        profile.Documents.Add(new Document
        {
            FilePath = phone.Write($"documents/{ProfileId}/biodata.pdf", "biodata"),
            FileName = "biodata.pdf"
        });

        await using var db = phone.Factory.CreateDbContext();
        db.Profiles.Add(profile);
        await db.SaveChangesAsync();
        return phone;
    }

    /// <summary>One installation of the app: its database, its files and its backup folders.</summary>
    private sealed class Phone
    {
        public Phone(string root)
        {
            Root = root;
            Directory.CreateDirectory(root);
            var database = Path.Combine(root, "live.db3");
            Factory = new DatabaseAndBackupTests.FileDbFactory(database);
            using (var db = Factory.CreateDbContext()) DatabaseInitializer.Initialize(db);
            Backups = new BackupService(Factory, database, Path.Combine(root, "backups"),
                appDataDirectory: root, exportsFolder: Path.Combine(root, "exports"));
        }

        public string Root { get; }
        public IDbContextFactory<AppDbContext> Factory { get; }
        public BackupService Backups { get; }

        public string FileAt(string relative) => Path.Combine(Root, Path.Combine(relative.Split('/')));

        public string Write(string relative, string content)
        {
            var path = FileAt(relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, content);
            return path;
        }

        public async Task<string> ExportAsync()
        {
            var listed = await Backups.CreateBackupAsync();
            Assert.NotNull(listed);
            var exported = await Backups.CreateExportFileAsync(listed.FilePath);
            Assert.NotNull(exported);
            return exported;
        }

        public async Task<bool> ImportAsync(string file)
        {
            await using var stream = File.OpenRead(file);
            return await Backups.ImportAndRestoreBackupAsync(stream, Path.GetFileName(file));
        }

        public async Task<Profile> SingleProfileAsync()
        {
            await using var db = Factory.CreateDbContext();
            return await db.Profiles.Include(p => p.Documents).SingleAsync();
        }
    }
}
