using System.Reflection;
using System.Text.RegularExpressions;
using ShubhMatchManager.Features.Marriages;
using ShubhMatchManager.Features.Matches;
using ShubhMatchManager.Features.Onboarding;
using ShubhMatchManager.Features.Payments;
using ShubhMatchManager.Features.Profiles;
using ShubhMatchManager.Features.Settings;
using Xunit;

namespace ShubhMatchManager.Tests;

// ── Issue #72: native dialogs stay tappable over the lock screen ──
public class LockedDialogTests
{
    public enum Question { Confirm, Prompt, ActionSheet }

    [Theory]
    [InlineData(Question.Confirm)]
    [InlineData(Question.Prompt)]
    [InlineData(Question.ActionSheet)]
    public async Task AnswerGivenAfterTheAppLocked_IsDeclined(Question question)
    {
        using var app = new PinApp();
        app.Dialogs.WhileOpen = app.Lock;

        Assert.False(await IsAcceptedAsync(app.Guarded, question));
    }

    [Theory]
    [InlineData(Question.Confirm)]
    [InlineData(Question.Prompt)]
    [InlineData(Question.ActionSheet)]
    public async Task AnswerGivenWhileUnlocked_IsPassedOn(Question question)
    {
        using var app = new PinApp();

        Assert.True(await IsAcceptedAsync(app.Guarded, question));
    }

    [Fact]
    public async Task AnswerToAQuestionThatOutlivedALockAndUnlock_IsDeclined()
    {
        using var app = new PinApp();
        app.Dialogs.WhileOpen = () =>
        {
            app.Lock();
            app.Security.SetSessionAuthenticated(true);
        };

        Assert.False(await IsAcceptedAsync(app.Guarded, Question.Confirm));
    }

    [Fact]
    public async Task BackgroundingWithThePinLockOff_KeepsTheAnswer()
    {
        using var app = new PinApp(pinEnabled: false);
        app.Dialogs.WhileOpen = app.Lock; // App.OnSleep marks the session unauthenticated either way

        Assert.True(await IsAcceptedAsync(app.Guarded, Question.Confirm));
    }

    // ── The flows that act on an answer ──

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DeleteMatch_RunsOnlyWhenAnsweredWhileUnlocked(bool locks)
    {
        using var app = new PinApp();
        var (_, matchId) = await app.SeedMatchAsync();
        var vm = new MatchDetailViewModel(new MatchService(app.Db.Factory), app.Guarded, new AppLockNavigator()) { MatchIdStr = matchId.ToString() };
        await vm.LoadCommand.ExecuteAsync(null);
        if (locks) app.Dialogs.WhileOpen = app.Lock;

        await vm.DeleteMatchCommand.ExecuteAsync(null);

        Assert.Single(app.Dialogs.Questions);
        await using var db = app.Db.Factory.CreateDbContext();
        Assert.Equal(locks ? 1 : 0, db.MatchRecords.Count());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ChangeMatchStatus_RunsOnlyWhenChosenWhileUnlocked(bool locks)
    {
        using var app = new PinApp();
        var (_, matchId) = await app.SeedMatchAsync();
        var vm = new MatchDetailViewModel(new MatchService(app.Db.Factory), app.Guarded, new AppLockNavigator()) { MatchIdStr = matchId.ToString() };
        await vm.LoadCommand.ExecuteAsync(null);
        if (locks) app.Dialogs.WhileOpen = app.Lock;

        await vm.UpdateStatusCommand.ExecuteAsync(null); // the last choice offered is "Rejected"

        Assert.Single(app.Dialogs.Questions);
        await using var db = app.Db.Factory.CreateDbContext();
        Assert.Equal(locks ? MatchStatus.Suggested : MatchStatus.Rejected, db.MatchRecords.Single().Status);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AddMeeting_RunsOnlyWhenBothPromptsAreAnsweredWhileUnlocked(bool locks)
    {
        using var app = new PinApp();
        var (_, matchId) = await app.SeedMatchAsync();
        var vm = new MatchDetailViewModel(new MatchService(app.Db.Factory), app.Guarded, new AppLockNavigator()) { MatchIdStr = matchId.ToString() };
        await vm.LoadCommand.ExecuteAsync(null);
        app.Dialogs.Typed.Enqueue("Pune");
        app.Dialogs.Typed.Enqueue("2026-12-25 17:30");
        if (locks) app.Dialogs.WhileOpen = () => { if (app.Dialogs.Questions.Count == 2) app.Lock(); };

        await vm.AddMeetingCommand.ExecuteAsync(null);

        Assert.Equal(2, app.Dialogs.Questions.Count);
        await using var db = app.Db.Factory.CreateDbContext();
        Assert.Equal(locks ? 0 : 1, db.Meetings.Count());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CloseCase_RunsOnlyWhenAnsweredWhileUnlocked(bool locks)
    {
        using var app = new PinApp();
        var (_, matchId) = await app.SeedMatchAsync();
        var vm = new MarriageDetailViewModel(new MatchService(app.Db.Factory), app.Guarded) { MatchRecordIdStr = matchId.ToString() };
        await vm.LoadCommand.ExecuteAsync(null);
        if (locks) app.Dialogs.WhileOpen = app.Lock;

        await vm.CloseCaseCommand.ExecuteAsync(null);

        Assert.Single(app.Dialogs.Questions);
        await using var db = app.Db.Factory.CreateDbContext();
        Assert.Equal(locks ? 0 : 1, db.Marriages.Count(m => m.IsCaseClosed));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DeleteProfile_RunsOnlyWhenAnsweredWhileUnlocked(bool locks)
    {
        using var app = new PinApp();
        var profileId = await app.SeedProfileAsync();
        var vm = new ProfileDetailViewModel(app.Profiles, new MatchService(app.Db.Factory), new PaymentService(app.Db.Factory), new PdfExportService(), app.Guarded, new AppLockNavigator())
        {
            ProfileId = profileId.ToString()
        };
        if (locks) app.Dialogs.WhileOpen = app.Lock;

        await vm.DeleteProfileCommand.ExecuteAsync(null);

        Assert.Single(app.Dialogs.Questions);
        await using var db = app.Db.Factory.CreateDbContext();
        Assert.Equal(locks ? 1 : 0, db.Profiles.Count());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SoftDeleteProfile_RunsOnlyWhenAnsweredWhileUnlocked(bool locks)
    {
        using var app = new PinApp();
        var profileId = await app.SeedProfileAsync();
        var vm = new ProfileListViewModel(app.Profiles, app.Guarded);
        if (locks) app.Dialogs.WhileOpen = app.Lock;

        await vm.SoftDeleteCommand.ExecuteAsync(await app.Profiles.GetByIdAsync(profileId));

        Assert.Single(app.Dialogs.Questions);
        await using var db = app.Db.Factory.CreateDbContext();
        Assert.Equal(!locks, db.Profiles.Single().IsDeleted);
    }

    [Fact]
    public async Task ReceiptAndFeeItemChanges_AreDroppedWhenTheAppLocked()
    {
        using var app = new PinApp();
        var profileId = await app.SeedProfileAsync();
        var payments = new PaymentService(app.Db.Factory);
        var category = await payments.CreateFeeCategoryAsync("Test fee", 1000m);
        var payment = await payments.GetOrCreatePaymentAsync(profileId, PaymentSide.Groom);
        await payments.RecordPaymentAsync(payment.Id, category.Id, 1000m, 1, 500m, null, null, PaymentMode.Cash, null, DateTime.Today);
        var saved = (await payments.GetOrCreatePaymentAsync(profileId, PaymentSide.Groom));
        var vm = new PaymentDetailViewModel(payments, app.Profiles, app.Guarded);
        app.Dialogs.WhileOpen = app.Lock;

        foreach (var change in new Func<Task>[]
        {
            () => vm.DeleteHistoryCommand.ExecuteAsync(saved.History.Single()),
            () => vm.EditHistoryCommand.ExecuteAsync(saved.History.Single()),
            () => vm.DeleteLineItemCommand.ExecuteAsync(saved.LineItems.Single()),
        })
        {
            app.Security.SetSessionAuthenticated(true);
            app.Dialogs.Typed.Enqueue("1");
            await change();
        }

        Assert.Equal(3, app.Dialogs.Questions.Count);
        await using var db = app.Db.Factory.CreateDbContext();
        Assert.Equal(500m, db.PaymentHistories.Single().Amount);
        Assert.Single(db.PaymentLineItems);
    }

    [Fact]
    public async Task FeeCategoryAndBackupChanges_AreDroppedWhenTheAppLocked()
    {
        using var app = new PinApp();
        var payments = new PaymentService(app.Db.Factory);
        var category = await payments.CreateFeeCategoryAsync("Test fee", 1000m);
        var backups = new SecurityAndSettingsTests.StubBackupService();
        var vm = new SettingsViewModel(app.Security, payments, new SecurityAndSettingsTests.StubLocalizationService(), backups, app.Db.Factory, app.Guarded);
        app.Dialogs.WhileOpen = app.Lock;

        foreach (var change in new Func<Task>[]
        {
            () => vm.DeleteFeeCategoryCommand.ExecuteAsync(category),
            () => vm.EditFeeCategoryDefaultCommand.ExecuteAsync(category),
            () => vm.RemoveBackupCommand.ExecuteAsync(new BackupItem("old.db3", "old.db3", 0, DateTime.UtcNow)),
        })
        {
            app.Security.SetSessionAuthenticated(true);
            app.Dialogs.Typed.Enqueue("1");
            await change();
        }

        Assert.Equal(3, app.Dialogs.Questions.Count);
        Assert.Empty(backups.Deleted);
        var kept = Assert.Single(await payments.GetActiveFeeCategoriesAsync(), c => c.Id == category.Id);
        Assert.Equal(1000m, kept.DefaultAmount);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DisablePin_RunsOnlyWhenThePinIsTypedWhileUnlocked(bool locks)
    {
        using var app = new PinApp();
        var vm = new SettingsViewModel(new RecordingPinSecurity(), new PaymentService(app.Db.Factory), new SecurityAndSettingsTests.StubLocalizationService(), new SecurityAndSettingsTests.StubBackupService(), app.Db.Factory, app.Guarded);
        app.Dialogs.Typed.Enqueue("123456");
        if (locks) app.Dialogs.WhileOpen = app.Lock;

        await vm.DisablePinCommand.ExecuteAsync(null);

        Assert.Single(app.Dialogs.Questions);
        await using var db = app.Db.Factory.CreateDbContext();
        Assert.Equal(locks, db.AppSettings.Single().IsPinEnabled);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ChangePin_RunsOnlyWhenBothPromptsAreAnsweredWhileUnlocked(bool locks)
    {
        using var app = new PinApp();
        var pins = new RecordingPinSecurity();
        var vm = new SettingsViewModel(pins, new PaymentService(app.Db.Factory), new SecurityAndSettingsTests.StubLocalizationService(), new SecurityAndSettingsTests.StubBackupService(), app.Db.Factory, app.Guarded);
        app.Dialogs.Typed.Enqueue("654321");
        app.Dialogs.Typed.Enqueue("654321");
        if (locks) app.Dialogs.WhileOpen = () => { if (app.Dialogs.Questions.Count == 2) app.Lock(); };

        await vm.SetupPinCommand.ExecuteAsync(null);

        Assert.Equal(2, app.Dialogs.Questions.Count);
        Assert.Equal(locks ? [] : ["654321"], pins.SetPins);
        // Cancelled by the lock, so no "PIN mismatch" message on top of the lock screen.
        Assert.Equal(locks ? 0 : 1, app.Dialogs.Alerts.Count);
    }

    // ── Nothing may ask a question around the guard ──

    [Fact]
    public void QuestionsAreOnlyAskedThroughTheDialogService()
    {
        var root = LocalizationAndManifestTests.FindRepoRoot();
        var separator = Path.DirectorySeparatorChar;
        var sources = Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
            .Where(f => !new[] { "bin", "obj", "tests" }.Any(d => f.Contains($"{separator}{d}{separator}")))
            .Where(f => Path.GetFileName(f) != "DialogService.cs");

        var offenders = new List<string>();
        foreach (var file in sources)
        {
            var text = File.ReadAllText(file);
            foreach (Match call in Regex.Matches(text, @"\bDisplay(Alert|Prompt|ActionSheet)(Async)?\s*\("))
            {
                // An alert with only a dismiss button asks nothing.
                if (call.Groups[1].Value == "Alert" && CountArguments(text, call.Index + call.Length) < 4) continue;
                offenders.Add($"{Path.GetRelativePath(root, file)}: {call.Value}");
            }
        }

        Assert.Empty(offenders);
        Assert.Contains("ContentPage, ILockScreen", File.ReadAllText(Path.Combine(root, "Features", "Lock", "LockPage.xaml.cs")));
    }

    /// <summary>Counts the top-level arguments of a call, given the position just after its opening parenthesis.</summary>
    private static int CountArguments(string source, int position)
    {
        int depth = 1, arguments = 1;
        var inString = false;
        for (; depth > 0 && position < source.Length; position++)
        {
            var c = source[position];
            if (inString)
            {
                if (c == '\\') position++;
                else if (c == '"') inString = false;
            }
            else if (c == '"') inString = true;
            else if (c is '(' or '[' or '{') depth++;
            else if (c is ')' or ']' or '}') depth--;
            else if (c == ',' && depth == 1) arguments++;
        }
        return arguments;
    }

    private static async Task<bool> IsAcceptedAsync(IDialogService dialogs, Question question) => question switch
    {
        Question.Confirm => await dialogs.ConfirmAsync("Title", "Message", "Yes", "No"),
        Question.Prompt => await dialogs.PromptAsync("Title", "Message") is not null,
        _ => await dialogs.ActionSheetAsync("Title", "Cancel", "Choice") is not null,
    };

    /// <summary>A dialog service whose user always accepts, after whatever <see cref="WhileOpen"/> does.</summary>
    internal sealed class ScriptedDialogs : IDialogService
    {
        public List<string> Questions { get; } = [];
        public List<string> Alerts { get; } = [];
        public Queue<string> Typed { get; } = new();
        public Action? WhileOpen { get; set; }

        public Task<bool> ConfirmAsync(string title, string message, string accept, string cancel) => Answer(message, true);

        public Task<string?> PromptAsync(string title, string message, string initialValue = "", int maxLength = -1, Keyboard? keyboard = null)
            => Answer<string?>(message, Typed.TryDequeue(out var text) ? text : "typed");

        public Task<string?> ActionSheetAsync(string title, string cancel, params string[] buttons)
            => Answer<string?>(title, buttons[^1]);

        public Task AlertAsync(string title, string message, string cancel)
        {
            Alerts.Add(message);
            WhileOpen?.Invoke();
            return Task.CompletedTask;
        }

        private Task<T> Answer<T>(string question, T answer)
        {
            Questions.Add(question);
            WhileOpen?.Invoke();
            return Task.FromResult(answer);
        }
    }

    /// <summary>An unlocked app, by default with the PIN lock on, and the real lock guard around the dialogs.</summary>
    private sealed class PinApp : IDisposable
    {
        public TestSqliteDb Db { get; } = new();
        public SecurityService Security { get; }
        public ProfileService Profiles { get; }
        public ScriptedDialogs Dialogs { get; } = new();
        public LockGuardedDialogService Guarded { get; }

        public PinApp(bool pinEnabled = true)
        {
            using (var db = Db.Factory.CreateDbContext())
            {
                db.AppSettings.Single().IsPinEnabled = pinEnabled;
                db.SaveChanges();
            }
            Security = new SecurityService(Db.Factory);
            Security.SetSessionAuthenticated(true);
            Profiles = new ProfileService(Db.Factory, new MatchAndSoftDeleteTests.NoFileStorage());
            Guarded = new LockGuardedDialogService(Dialogs, Security);
        }

        /// <summary>What App.OnSleep does.</summary>
        public void Lock() => Security.SetSessionAuthenticated(false);

        public async Task<int> SeedProfileAsync()
        {
            await using var db = Db.Factory.CreateDbContext();
            var profile = TestSqliteDb.MakeProfile("M0001", "Groom", Gender.Male);
            db.Profiles.Add(profile);
            await db.SaveChangesAsync();
            return profile.Id;
        }

        public async Task<(int GroomId, int MatchId)> SeedMatchAsync()
        {
            var groomId = await SeedProfileAsync();
            await using var db = Db.Factory.CreateDbContext();
            var bride = TestSqliteDb.MakeProfile("F0001", "Bride", Gender.Female);
            db.Profiles.Add(bride);
            await db.SaveChangesAsync();
            var match = new MatchRecord { GroomProfileId = groomId, BrideProfileId = bride.Id, Status = MatchStatus.Suggested };
            db.MatchRecords.Add(match);
            await db.SaveChangesAsync();
            return (groomId, match.Id);
        }

        public void Dispose() => Db.Dispose();
    }

    /// <summary>Accepts any PIN and records new ones, without the device preferences the real service needs.</summary>
    private sealed class RecordingPinSecurity : ISecurityService
    {
        public List<string> SetPins { get; } = [];
        public string? LastBiometricError => null;
        public bool IsSessionAuthenticated { get; private set; }
        public event EventHandler<bool>? AuthenticationChanged { add { } remove { } }
        public Task WaitForUnlockAsync() => Task.CompletedTask;
        public Task<bool> IsPinLockEnabledAsync() => Task.FromResult(true);
        public bool IsPinLockEnabled() => true;
        public Task<bool> SetPinAsync(string pin) { SetPins.Add(pin); return Task.FromResult(true); }
        public Task<bool> ValidatePinAsync(string pin) => Task.FromResult(true);
        public TimeSpan GetLockoutRemaining() => TimeSpan.Zero;
        public Task<bool> IsBiometricAvailableAsync() => Task.FromResult(false);
        public Task<bool> AuthenticateWithBiometricAsync(string reason) => Task.FromResult(false);
        public void SetSessionAuthenticated(bool value) => IsSessionAuthenticated = value;
    }
}

/// <summary>These tests set the process-wide current application, so they run on their own.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public class CurrentApplicationCollection
{
    public const string Name = "Current MAUI application";
}

[Collection(CurrentApplicationCollection.Name)]
public class LockScreenShowingTests
{
    [Fact]
    public async Task NoQuestionIsAskedOverTheLockScreen()
    {
        using var dbEnv = new TestSqliteDb();
        using var host = new HostedApp(new LockScreen());
        var dialogs = new LockedDialogTests.ScriptedDialogs();
        var guarded = new LockGuardedDialogService(dialogs, new SecurityService(dbEnv.Factory));

        Assert.False(await guarded.ConfirmAsync("Title", "Message", "Yes", "No"));
        Assert.Null(await guarded.PromptAsync("Title", "Message"));
        Assert.Null(await guarded.ActionSheetAsync("Title", "Cancel", "Choice"));
        Assert.Empty(dialogs.Questions);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ClosingTheRestoreMessage_OpensTheAppOnlyIfTheLockScreenHasNotTakenOver(bool locks)
    {
        using var preferences = InMemoryPreferences.Install();
        var lockScreen = new LockScreen();
        using var host = new HostedApp(new ContentPage());
        var dialogs = new LockedDialogTests.ScriptedDialogs();
        if (locks) dialogs.WhileOpen = () => host.Window.Page = lockScreen; // App.OnResume
        var vm = new FirstRunRestoreViewModel(new SucceedingCloudRestore(), new SecurityAndSettingsTests.StubBackupService(), new SecurityAndSettingsTests.StubLocalizationService(), dialogs);

        await vm.RestoreCloudBackupCommand.ExecuteAsync(null);

        Assert.Single(dialogs.Alerts);
        Assert.Equal(locks ? typeof(LockScreen) : typeof(AppShell), host.Window.Page!.GetType());
    }

    private sealed class LockScreen : ContentPage, ILockScreen { }

    /// <summary>A current application with one window, and services that can create the shell.</summary>
    private sealed class HostedApp : IDisposable
    {
        private sealed class HostApplication(Page root) : Application
        {
            protected override Window CreateWindow(IActivationState? activationState) => new(root);
        }

        private sealed class Platform(IApplication application) : IPlatformApplication, IServiceProvider
        {
            public IServiceProvider Services => this;
            public IApplication Application => application;
            public object? GetService(Type serviceType) => serviceType == typeof(AppShell) ? new AppShell() : null;
        }

        public Window Window { get; }

        public HostedApp(Page root)
        {
            IApplication application = new HostApplication(root);
            Window = (Window)application.CreateWindow(null);
            IPlatformApplication.Current = new Platform(application);
        }

        public void Dispose()
        {
            Application.Current = null;
            IPlatformApplication.Current = null;
        }
    }

    /// <summary>Replaces the device preferences, which are not available headless, for one test.</summary>
    internal sealed class InMemoryPreferences : IPreferences, IDisposable
    {
        private static readonly MethodInfo SetDefault =
            typeof(Preferences).GetMethod("SetDefault", BindingFlags.NonPublic | BindingFlags.Static)
            ?? throw new MissingMethodException("Preferences.SetDefault");

        private readonly Dictionary<string, object?> _values = [];

        public static InMemoryPreferences Install()
        {
            var preferences = new InMemoryPreferences();
            SetDefault.Invoke(null, [preferences]);
            return preferences;
        }

        public void Dispose() => SetDefault.Invoke(null, [null]);
        public bool ContainsKey(string key, string? sharedName = null) => _values.ContainsKey(key);
        public void Remove(string key, string? sharedName = null) => _values.Remove(key);
        public void Clear(string? sharedName = null) => _values.Clear();
        public void Set<T>(string key, T value, string? sharedName = null) => _values[key] = value;
        public T Get<T>(string key, T defaultValue, string? sharedName = null) =>
            _values.TryGetValue(key, out var value) ? (T)value! : defaultValue;
    }

    private sealed class SucceedingCloudRestore : ICloudBackupService
    {
        public Task<bool> IsCloudAvailableAsync() => Task.FromResult(true);
        public Task<CloudBackupMetadata?> GetLatestBackupMetadataAsync() => Task.FromResult<CloudBackupMetadata?>(null);
        public Task<bool> UploadBackupAsync() => Task.FromResult(true);
        public Task<bool> DownloadAndRestoreAsync() => Task.FromResult(true);
        public Task PerformDailyAutoBackupCheckAsync() => Task.CompletedTask;
    }
}
