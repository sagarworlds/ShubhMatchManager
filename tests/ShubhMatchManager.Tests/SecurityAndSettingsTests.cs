using Plugin.Fingerprint;
using Plugin.Fingerprint.Abstractions;
using ShubhMatchManager.Features.Lock;
using ShubhMatchManager.Features.Settings;
using ShubhMatchManager.Models;
using ShubhMatchManager.Services;
using Xunit;

namespace ShubhMatchManager.Tests;

public class SecurityAndSettingsTests
{
    [Fact]
    public async Task Export_ThatCannotBeWritten_SaysSo()
    {
        using var dbEnv = new TestSqliteDb();
        var dialogs = new RecordingDialogs();
        var vm = new SettingsViewModel(new FakeSecurityService(), new PaymentService(dbEnv.Factory),
            new StubLocalizationService(), new StubBackupService { ExportPath = null }, dbEnv.Factory, dialogs);

        await vm.ExportBackupCommand.ExecuteAsync(new BackupItem("a.db3", "a.db3", 1, DateTime.Now));

        Assert.Single(dialogs.Alerts);
        Assert.False(vm.IsLoading);
    }

    [Fact]
    public async Task Export_OffersTheFileOnlyOnceTheAppIsUnlocked()
    {
        using var dbEnv = new TestSqliteDb();
        var unlock = new TaskCompletionSource();
        var dialogs = new RecordingDialogs();
        var vm = new SettingsViewModel(new FakeSecurityService { Unlock = unlock.Task }, new PaymentService(dbEnv.Factory),
            new StubLocalizationService(), new StubBackupService { ExportPath = "export.zip" }, dbEnv.Factory, dialogs);

        var export = vm.ExportBackupCommand.ExecuteAsync(new BackupItem("a.db3", "a.db3", 1, DateTime.Now));
        Assert.False(export.IsCompleted);
        Assert.Empty(dialogs.Alerts);

        unlock.SetResult();
        await export;

        // A test run has no share sheet, so reaching it shows up as the failure message.
        Assert.Single(dialogs.Alerts);
    }

    [Fact]
    public async Task BiometricCannotBeEnabledWithoutPin_AndLoadNormalizesOrphanedFlag()
    {
        using var dbEnv = new TestSqliteDb();
        await using (var db = dbEnv.Factory.CreateDbContext())
        {
            // Simulate legacy corrupted state where IsBiometricEnabled=true without PIN
            var settings = await db.AppSettings.FindAsync(1);
            settings!.IsPinEnabled = false;
            settings.IsBiometricEnabled = true;
            await db.SaveChangesAsync();
        }

        var vm = new SettingsViewModel(
            new FakeSecurityService(),
            new PaymentService(dbEnv.Factory),
            new StubLocalizationService(),
            new StubBackupService(),
            dbEnv.Factory,
            new RecordingDialogs());

        await vm.LoadSettingsCommand.ExecuteAsync(null);
        Assert.False(vm.IsPinEnabled);
        Assert.False(vm.IsBiometricEnabled);

        await using (var db = dbEnv.Factory.CreateDbContext())
        {
            var s = await db.AppSettings.FindAsync(1);
            Assert.False(s!.IsBiometricEnabled);
        }

        // ToggleBiometricCommand while PIN is disabled must keep IsBiometricEnabled = false
        await vm.ToggleBiometricCommand.ExecuteAsync(null);
        Assert.False(vm.IsBiometricEnabled);

        await using (var db = dbEnv.Factory.CreateDbContext())
        {
            var s = await db.AppSettings.FindAsync(1);
            Assert.False(s!.IsBiometricEnabled);
        }

        // Now reset DB row to orphaned true and verify LockViewModel ignores biometric when PIN is off
        await using (var db = dbEnv.Factory.CreateDbContext())
        {
            var s = await db.AppSettings.FindAsync(1);
            s!.IsPinEnabled = false;
            s.IsBiometricEnabled = true;
            await db.SaveChangesAsync();
        }

        var lockVm = new LockViewModel(new FakeSecurityService(), dbEnv.Factory, new EmptyServiceProvider(), new AppLockNavigator());
        await lockVm.OnAppearingAsync();
        Assert.False(lockVm.BiometricVisible);
    }

    [Fact]
    public async Task AuthenticateWithBiometricAsync_RecordsErrorWhenPluginThrowsOrDenies()
    {
        using var dbEnv = new TestSqliteDb();
        IFingerprint? original = null;
        try { original = CrossFingerprint.Current; } catch (NotImplementedException) { }
        try
        {
            CrossFingerprint.Current = new ThrowingFingerprint();
            var service = new SecurityService(dbEnv.Factory);

            bool ok = await service.AuthenticateWithBiometricAsync("Unlock");
            Assert.False(ok);
            Assert.Contains("Resolver for the current activity", service.LastBiometricError);

            CrossFingerprint.Current = new CanceledFingerprint();
            bool canceled = await service.AuthenticateWithBiometricAsync("Unlock");
            Assert.False(canceled);
            Assert.Null(service.LastBiometricError);
        }
        finally
        {
            if (original is not null)
                CrossFingerprint.Current = original;
        }
    }

    // ── Issue #63: the file picker re-locks the app; the import must neither crash nor skip the PIN ──

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ImportAfterFilePicker_RestoresOnlyOnceTheAppIsUnlocked(bool pinEnabled)
    {
        using var dbEnv = new TestSqliteDb();
        await SetPinEnabledAsync(dbEnv, pinEnabled);
        var security = new SecurityService(dbEnv.Factory); // not authenticated, as App.OnSleep leaves it
        var backups = new StubBackupService();
        var dialogs = new RecordingDialogs();
        var vm = new SettingsViewModel(security, new PaymentService(dbEnv.Factory), new StubLocalizationService(), backups, dbEnv.Factory, dialogs);

        var import = vm.RestorePickedBackupAsync("picked.db3", OpenEmptyBackup);

        if (pinEnabled)
        {
            Assert.False(import.IsCompleted);
            Assert.Empty(dialogs.Confirmations);
            Assert.Empty(backups.Imported);
            security.SetSessionAuthenticated(true);
        }

        await import.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Single(dialogs.Confirmations);
        Assert.Equal(["picked.db3"], backups.Imported);
    }

    [Fact]
    public async Task ImportAfterFilePicker_AppLocksWhileTheConfirmationIsOpen_DoesNotRestore()
    {
        using var dbEnv = new TestSqliteDb();
        await SetPinEnabledAsync(dbEnv, true);
        var security = new SecurityService(dbEnv.Factory);
        security.SetSessionAuthenticated(true);
        var backups = new StubBackupService();
        var dialogs = new RecordingDialogs { WhileConfirming = () => security.SetSessionAuthenticated(false) };
        var vm = new SettingsViewModel(security, new PaymentService(dbEnv.Factory), new StubLocalizationService(), backups, dbEnv.Factory, new LockGuardedDialogService(dialogs, security));

        await vm.RestorePickedBackupAsync("picked.db3", OpenEmptyBackup).WaitAsync(TimeSpan.FromSeconds(5));
        security.SetSessionAuthenticated(true);

        Assert.Single(dialogs.Confirmations);
        Assert.Empty(backups.Imported);
    }

    [Fact]
    public async Task RestoreFromList_AppLocksWhileTheConfirmationIsOpen_DoesNotRestore()
    {
        using var dbEnv = new TestSqliteDb();
        await SetPinEnabledAsync(dbEnv, true);
        var security = new SecurityService(dbEnv.Factory);
        security.SetSessionAuthenticated(true);
        var backups = new StubBackupService();
        var dialogs = new RecordingDialogs { WhileConfirming = () => security.SetSessionAuthenticated(false) };
        var vm = new SettingsViewModel(security, new PaymentService(dbEnv.Factory), new StubLocalizationService(), backups, dbEnv.Factory, new LockGuardedDialogService(dialogs, security));

        await vm.RestoreBackupCommand.ExecuteAsync(new BackupItem("old.db3", "old.db3", 0, DateTime.UtcNow)).WaitAsync(TimeSpan.FromSeconds(5));
        security.SetSessionAuthenticated(true);

        Assert.Single(dialogs.Confirmations);
        Assert.Empty(backups.Restored);
    }

    [Fact]
    public async Task ImportBackup_WhenItFailsWithoutAShell_ReportsTheErrorInsteadOfThrowing()
    {
        using var dbEnv = new TestSqliteDb();
        var dialogs = new RecordingDialogs();
        var vm = new SettingsViewModel(new FakeSecurityService(), new PaymentService(dbEnv.Factory), new StubLocalizationService(), new StubBackupService(), dbEnv.Factory, dialogs);

        // The headless file picker throws, and there is no Shell, as after a re-lock.
        await vm.ImportBackupCommand.ExecuteAsync(null);

        Assert.Single(dialogs.Alerts);
    }

    private static async Task SetPinEnabledAsync(TestSqliteDb dbEnv, bool enabled)
    {
        await using var db = dbEnv.Factory.CreateDbContext();
        var settings = await db.AppSettings.FindAsync(1);
        settings!.IsPinEnabled = enabled;
        await db.SaveChangesAsync();
    }

    private static Task<Stream> OpenEmptyBackup() => Task.FromResult<Stream>(new MemoryStream());

    private sealed class RecordingDialogs : IDialogService
    {
        public List<string> Confirmations { get; } = [];
        public List<string> Alerts { get; } = [];
        public Action? WhileConfirming { get; init; }

        public Task<bool> ConfirmAsync(string title, string message, string accept, string cancel)
        {
            Confirmations.Add(message);
            WhileConfirming?.Invoke();
            return Task.FromResult(true);
        }

        public Task<string?> PromptAsync(string title, string message, string initialValue = "", int maxLength = -1, Keyboard? keyboard = null)
            => Task.FromResult<string?>(null);

        public Task<string?> ActionSheetAsync(string title, string cancel, params string[] buttons)
            => Task.FromResult<string?>(null);

        public Task AlertAsync(string title, string message, string cancel)
        {
            Alerts.Add(message);
            return Task.CompletedTask;
        }
    }

    internal sealed class FakeSecurityService : ISecurityService
    {
        /// <summary>Completes when the app is unlocked; already done unless a test says otherwise.</summary>
        public Task Unlock { get; init; } = Task.CompletedTask;
        public Task WaitForUnlockAsync() => Unlock;
        public Task<bool> IsPinLockEnabledAsync() => Task.FromResult(false);
        public bool IsPinLockEnabled() => false;
        public bool IsSessionAuthenticated { get; private set; }
        public event EventHandler<bool>? AuthenticationChanged { add { } remove { } }
        public Task<bool> SetPinAsync(string pin) => Task.FromResult(true);
        public Task<bool> ValidatePinAsync(string pin) => Task.FromResult(true);
        public TimeSpan GetLockoutRemaining() => TimeSpan.Zero;
        public Task<bool> IsBiometricAvailableAsync() => Task.FromResult(true);
        public Task<bool> AuthenticateWithBiometricAsync(string reason) => Task.FromResult(false);
        public void SetSessionAuthenticated(bool value) => IsSessionAuthenticated = value;
    }

    internal sealed class StubLocalizationService : ILocalizationService
    {
        public string CurrentLanguage => "en";
        public event EventHandler? LanguageChanged { add { } remove { } }
        public string GetString(string key) => key;
        public void SetLanguage(string languageCode) { }
    }

    internal sealed class EmptyServiceProvider : IServiceProvider
    {
        public object? GetService(Type serviceType) => null;
    }

    internal sealed class StubBackupService : IBackupService
    {
        public List<string> Imported { get; } = [];
        public List<string> Restored { get; } = [];
        public List<string> Deleted { get; } = [];
        /// <summary>What the next export answers with: null stands for a failure.</summary>
        public string? ExportPath { get; set; }
        public Task<string?> CreateExportFileAsync(string backupFilePath) => Task.FromResult(ExportPath);
        public Task<BackupItem?> CreateBackupAsync() => Task.FromResult<BackupItem?>(null);
        public Task<List<BackupItem>> GetBackupsAsync() => Task.FromResult(new List<BackupItem>());
        public Task<bool> RestoreBackupAsync(string backupFilePath)
        {
            Restored.Add(backupFilePath);
            return Task.FromResult(false);
        }
        public Task<bool> ImportAndRestoreBackupAsync(Stream sourceStream, string? sourceFileName = null)
        {
            Imported.Add(sourceFileName ?? string.Empty);
            return Task.FromResult(false);
        }
        public Task<bool> DeleteBackupAsync(string backupFilePath)
        {
            Deleted.Add(backupFilePath);
            return Task.FromResult(false);
        }
    }

    private sealed class ThrowingFingerprint : IFingerprint
    {
        public Task<FingerprintAuthenticationResult> AuthenticateAsync(AuthenticationRequestConfiguration authRequestConfig, CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("Resolver for the current activity is not set.");
        public Task<AuthenticationType> GetAuthenticationTypeAsync() => Task.FromResult(AuthenticationType.Fingerprint);
        public Task<FingerprintAvailability> GetAvailabilityAsync(bool allowAlternativeAuthentication = false) => Task.FromResult(FingerprintAvailability.Available);
        public Task<bool> IsAvailableAsync(bool allowAlternativeAuthentication = false) => Task.FromResult(true);
    }

    private sealed class CanceledFingerprint : IFingerprint
    {
        public Task<FingerprintAuthenticationResult> AuthenticateAsync(AuthenticationRequestConfiguration authRequestConfig, CancellationToken cancellationToken = default)
            => Task.FromResult(new FingerprintAuthenticationResult { Status = FingerprintAuthenticationResultStatus.Canceled });
        public Task<AuthenticationType> GetAuthenticationTypeAsync() => Task.FromResult(AuthenticationType.Fingerprint);
        public Task<FingerprintAvailability> GetAvailabilityAsync(bool allowAlternativeAuthentication = false) => Task.FromResult(FingerprintAvailability.Available);
        public Task<bool> IsAvailableAsync(bool allowAlternativeAuthentication = false) => Task.FromResult(true);
    }
}
