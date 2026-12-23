using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ShubhMatchManager.Data;
using ShubhMatchManager.Features.Marriages;
using ShubhMatchManager.Models;
using ShubhMatchManager.Services;
using Xunit;

namespace ShubhMatchManager.Tests;

/// <summary>Errors must be recorded in Release builds, and the record must hold no profile data.</summary>
[Collection(CurrentApplicationCollection.Name)] // a failing view model looks for a current Shell
public sealed class LoggingTests : IDisposable
{
    private const string Name = "Priya Sharma";
    private const string Phone = "9876543210";

    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"shubhmatch-logs-{Guid.NewGuid():N}");
    private readonly ListSink _sink = new();

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    private sealed class ListSink : ILogSink
    {
        public List<string> Entries { get; } = [];
        public string All => string.Join('\n', Entries);
        public void Write(LogLevel level, string entry) => Entries.Add(entry);
    }

    private sealed class BrokenSink : ILogSink
    {
        public void Write(LogLevel level, string entry) => throw new IOException($"Disk full writing {Name}.log");
    }

    // As on Android, where a Java exception's StackTrace ends with Java's printout, message included.
    private sealed class JavaLikeException() : IOException("boom")
    {
        public override string StackTrace => $"java.io.FileNotFoundException: /photos/{Name}.jpg";
    }

    private static ILoggerFactory Logging(params ILogSink[] sinks)
        => LoggerFactory.Create(builder => builder.AddProvider(new AppLoggerProvider(sinks)));

    private static async Task FailWithPersonalDataAsync()
    {
        await Task.Yield();
        throw new InvalidOperationException($"Could not save {Name}",
            new FormatException($"'{Phone}' is not a number"));
    }

    // ── What is recorded, and what is left out ──

    [Fact]
    public async Task AnError_IsRecordedByTypeAndStack_NeverByItsMessage()
    {
        using var logging = Logging(_sink);
        var failure = await Record.ExceptionAsync(FailWithPersonalDataAsync);

        logging.CreateLogger("ShubhMatchManager.Services.Anything").LogError(failure, "Saving a profile failed.");

        var entry = Assert.Single(_sink.Entries);
        Assert.Contains("Saving a profile failed.", entry);
        Assert.Contains(typeof(InvalidOperationException).FullName!, entry);
        Assert.Contains($"caused by {typeof(FormatException).FullName}", entry);
        Assert.Contains(nameof(FailWithPersonalDataAsync), entry);
        Assert.DoesNotContain(Name, entry);
        Assert.DoesNotContain(Phone, entry);
    }

    private static void ThrowJavaLike() => throw new JavaLikeException();

    [Fact]
    public void AStackTraceThatCarriesTheMessage_IsNotCopied()
    {
        using var logging = Logging(_sink);
        var failure = Record.Exception(ThrowJavaLike);

        logging.CreateLogger("ShubhMatchManager.Services.Anything").LogError(failure, "Failed.");

        var entry = Assert.Single(_sink.Entries);
        Assert.Contains(nameof(ThrowJavaLike), entry); // the frames are still there
        Assert.DoesNotContain(Name, entry);
    }

    [Fact]
    public void EveryCauseOfAnAggregate_IsRecorded()
    {
        using var logging = Logging(_sink);
        var failure = new AggregateException(new IOException(Name), new FormatException(Phone));

        logging.CreateLogger("ShubhMatchManager.Services.Anything").LogError(failure, "Failed.");

        Assert.Contains(typeof(IOException).FullName!, _sink.All);
        Assert.Contains(typeof(FormatException).FullName!, _sink.All);
        Assert.DoesNotContain(Name, _sink.All);
        Assert.DoesNotContain(Phone, _sink.All);
    }

    [Fact]
    public void ALibraryMessage_IsLeftOut()
    {
        using var logging = Logging(_sink);

        logging.CreateLogger("Some.Library.Category")
            .LogError(new EventId(7, "SaveFailed"), new InvalidOperationException(), "Could not save {Who}", Name);

        var entry = Assert.Single(_sink.Entries);
        Assert.Contains("Some.Library.Category[7 SaveFailed]", entry);
        Assert.DoesNotContain("Could not save", entry);
        Assert.DoesNotContain(Name, entry);
    }

    [Fact]
    public void OnlyWarningsAndErrors_AreRecorded()
    {
        using var logging = Logging(_sink);
        var logger = logging.CreateLogger("ShubhMatchManager.Services.Anything");

        logger.LogDebug("debug");
        logger.LogInformation("information");
        Assert.Empty(_sink.Entries);

        logger.LogWarning("warning");
        logger.LogCritical("critical");
        Assert.Equal(2, _sink.Entries.Count);
    }

    // ── The sinks ──

    [Fact]
    public void TheLogFile_StaysWithinItsCap()
    {
        var file = new FileLogSink(_folder, maxBytes: 200);

        for (var i = 0; i < 40; i++) file.Write(LogLevel.Error, $"entry {i:D2} " + new string('x', 40));
        file.Write(LogLevel.Error, new string('y', 1000)); // larger than a whole file

        Assert.Equal(200, new FileInfo(file.CurrentPath).Length);
        Assert.True(new FileInfo(file.PreviousPath).Length <= 200);
        Assert.Contains("entry 39", File.ReadAllText(file.PreviousPath));
        Assert.Equal(2, Directory.GetFiles(_folder).Length);
    }

    [Fact]
    public void ASinkThatCannotWrite_NeitherBreaksTheCallerNorGoesUnreported()
    {
        using var logging = Logging(new BrokenSink(), _sink);

        logging.CreateLogger("ShubhMatchManager.Services.Anything").LogError("Something failed.");

        Assert.Equal(2, _sink.Entries.Count);
        Assert.Contains("Something failed.", _sink.All);
        Assert.Contains($"could not be stored by {nameof(BrokenSink)}", _sink.All);
        Assert.Contains(typeof(IOException).FullName!, _sink.All);
        Assert.DoesNotContain(Name, _sink.All);
    }

    // ── Real failures, with loggers supplied by dependency injection as in the app ──

    private ServiceProvider AppServices(SqliteConnection connection)
    {
        var services = new ServiceCollection()
            .AddLogging(builder => builder.AddProvider(new AppLoggerProvider(new FileLogSink(_folder))))
            .AddSingleton<IFileStorageService, MatchAndSoftDeleteTests.NoFileStorage>()
            .AddSingleton<IProfileService, ProfileService>()
            .AddSingleton<IMatchService, MatchService>()
            .AddTransient<MarriageListViewModel>();
        services.AddDbContextFactory<AppDbContext>(options => options.UseSqlite(connection));

        var provider = services.BuildServiceProvider();
        using var db = provider.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContext();
        DatabaseInitializer.Initialize(db);
        return provider;
    }

    private string LogFile => File.ReadAllText(new FileLogSink(_folder).CurrentPath);

    [Fact]
    public async Task ARefusedDelete_IsRecordedByRowId_WithoutProfileData()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        await using var services = AppServices(connection);
        var profiles = services.GetRequiredService<IProfileService>();

        var groom = TestSqliteDb.MakeProfile("SM-M-0001", "Rahul Patil", Gender.Male);
        var bride = TestSqliteDb.MakeProfile("SM-F-0001", Name, Gender.Female);
        await using (var db = services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContext())
        {
            db.Profiles.AddRange(groom, bride);
            await db.SaveChangesAsync();
        }
        await services.GetRequiredService<IMatchService>().CreateManualMatchAsync(groom.Id, bride.Id);

        await Assert.ThrowsAsync<InvalidOperationException>(() => profiles.DeleteAsync(bride.Id));

        var log = LogFile;
        Assert.Contains($"Deleting profile {bride.Id} failed because records still refer to it.", log);
        Assert.Contains("SQLite error 19", log); // a constraint: the code, not the message
        Assert.DoesNotContain("constraint failed", log);
        Assert.DoesNotContain(Name, log);
        Assert.DoesNotContain(Phone, log);
        Assert.DoesNotContain("SM-F-0001", log);
    }

    [Fact]
    public async Task AViewModelLoadFailure_IsRecorded()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        await using var services = AppServices(connection);
        await using (var db = services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContext())
            await db.Database.ExecuteSqlRawAsync("DROP TABLE Marriages");

        await services.GetRequiredService<MarriageListViewModel>().LoadCommand.ExecuteAsync(null);

        Assert.Contains("MarriageListViewModel: Loading the marriage list failed.", LogFile);
        Assert.DoesNotContain("no such table", LogFile);
    }

    // ── The app's sources ──

    private static IEnumerable<(string Path, string Text)> AppSources()
    {
        var root = LocalizationAndManifestTests.FindRepoRoot();
        var separator = Path.DirectorySeparatorChar;
        return Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
            .Where(f => !new[] { "bin", "obj", "tests" }.Any(d => f.Contains($"{separator}{d}{separator}")))
            .Select(f => (Path.GetRelativePath(root, f), File.ReadAllText(f)));
    }

    [Fact]
    public void NothingWritesToOutputThatReleaseBuildsDrop()
    {
        var offenders = AppSources()
            .Where(s => Regex.IsMatch(s.Text, @"\b(Debug|Console|Trace)\.Write"))
            .Select(s => s.Path);

        Assert.Empty(offenders);
    }

    [Fact]
    public void LogMessages_CarryOnlyValuesThatAreNotProfileData()
    {
        // Row ids, a year, and SQLite and biometric status. Adding a name, number, date or file path
        // (a picked file is often named after the person) must not slip through.
        string[] allowed = ["MatchId", "ProfileRowId", "CandidateRowId", "Year", "Code", "Status", "Error"];
        var offenders = new List<string>();
        var calls = 0;

        foreach (var (path, text) in AppSources())
        {
            // The message must be one plain literal: no interpolation, variable or concatenation.
            foreach (Match call in Regex.Matches(text,
                @"\.Log(Trace|Debug|Information|Warning|Error|Critical)\(\s*(?:\w+\s*,\s*)?(?<message>""(?:[^""\\]|\\.)*""(?=\s*[,)]))?"))
            {
                calls++;
                var message = call.Groups["message"];
                if (!message.Success) offenders.Add($"{path}: a message that is not a plain literal");
                else offenders.AddRange(Regex.Matches(message.Value, @"\{[@$]?(\w+)")
                    .Select(hole => hole.Groups[1].Value)
                    .Where(value => !allowed.Contains(value))
                    .Select(value => $"{path}: {{{value}}}"));
            }
        }

        Assert.True(calls > 60, $"Only {calls} log calls were found; is the pattern still right?");
        Assert.Empty(offenders);
    }

    [Fact]
    public void TheProvider_IsRegisteredInEveryBuildConfiguration()
    {
        var program = File.ReadAllText(Path.Combine(LocalizationAndManifestTests.FindRepoRoot(), "MauiProgram.cs"));
        var releaseOnly = Regex.Replace(program, @"#if DEBUG.*?#endif", "", RegexOptions.Singleline);

        Assert.Contains("builder.Logging.AddProvider(new AppLoggerProvider(", releaseOnly);
        Assert.Contains("new FileLogSink(", releaseOnly);
        Assert.Contains("new LogcatLogSink()", releaseOnly);
    }
}
