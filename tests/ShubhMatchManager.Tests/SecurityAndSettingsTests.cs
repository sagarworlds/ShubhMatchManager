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
            dbEnv.Factory);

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

        var lockVm = new LockViewModel(new FakeSecurityService(), dbEnv.Factory, new EmptyServiceProvider());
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

    private sealed class FakeSecurityService : ISecurityService
    {
        public bool IsSessionAuthenticated { get; private set; }
        public event EventHandler<bool>? AuthenticationChanged { add { } remove { } }
        public Task<bool> SetPinAsync(string pin) => Task.FromResult(true);
        public Task<bool> ValidatePinAsync(string pin) => Task.FromResult(true);
        public TimeSpan GetLockoutRemaining() => TimeSpan.Zero;
        public Task<bool> IsBiometricAvailableAsync() => Task.FromResult(true);
        public Task<bool> AuthenticateWithBiometricAsync(string reason) => Task.FromResult(false);
        public void SetSessionAuthenticated(bool value) => IsSessionAuthenticated = value;
    }

    private sealed class StubLocalizationService : ILocalizationService
    {
        public string CurrentLanguage => "en";
        public event EventHandler? LanguageChanged { add { } remove { } }
        public string GetString(string key) => key;
        public void SetLanguage(string languageCode) { }
    }

    private sealed class EmptyServiceProvider : IServiceProvider
    {
        public object? GetService(Type serviceType) => null;
    }

    private sealed class StubBackupService : IBackupService
    {
        public Task<BackupItem?> CreateBackupAsync() => Task.FromResult<BackupItem?>(null);
        public Task<List<BackupItem>> GetBackupsAsync() => Task.FromResult(new List<BackupItem>());
        public Task<bool> RestoreBackupAsync(string backupFilePath) => Task.FromResult(false);
        public Task<bool> ImportAndRestoreBackupAsync(Stream sourceStream, string? sourceFileName = null) => Task.FromResult(false);
        public Task<bool> DeleteBackupAsync(string backupFilePath) => Task.FromResult(false);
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
