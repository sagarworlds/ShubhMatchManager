using System.Data.Common;
using System.Resources;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;

namespace ShubhMatchManager.Services;

// ── Localization Service ────────────────────────────────────────────────────

public interface ILocalizationService
{
    string GetString(string key);
    void SetLanguage(string languageCode); // "mr", "hi", "en"
    string CurrentLanguage { get; }
    event EventHandler? LanguageChanged;
}

public class LocalizationService : ILocalizationService
{
    private ResourceManager? _resourceManager;
    private string _currentLanguage = "mr";
    private System.Globalization.CultureInfo _currentCulture = new("mr-IN");

    public string CurrentLanguage => _currentLanguage;
    public event EventHandler? LanguageChanged;

    public LocalizationService()
    {
        var savedLang = Preferences.Get("AppLanguage", "mr");
        SetLanguage(savedLang);
    }

    public void SetLanguage(string languageCode)
    {
        _currentLanguage = languageCode;
        Preferences.Set("AppLanguage", languageCode);

        _currentCulture = new System.Globalization.CultureInfo(languageCode == "mr" ? "mr-IN"
            : languageCode == "hi" ? "hi-IN" : "en-IN");

        System.Globalization.CultureInfo.DefaultThreadCurrentUICulture = _currentCulture;
        System.Threading.Thread.CurrentThread.CurrentUICulture = _currentCulture;

        _resourceManager = new ResourceManager(
            "ShubhMatchManager.Resources.Localization.AppResources",
            typeof(LocalizationService).Assembly);

        LanguageChanged?.Invoke(this, EventArgs.Empty);
    }

    public string GetString(string key)
    {
        try
        {
            return _resourceManager?.GetString(key, _currentCulture) ?? key;
        }
        catch
        {
            return key;
        }
    }
}

// ── Security Service ────────────────────────────────────────────────────────

public interface ISecurityService
{
    Task<bool> SetPinAsync(string pin);
    /// <summary>
    /// Validates the PIN. Returns false (without checking) while the account is locked out
    /// after repeated failures; see <see cref="GetLockoutRemaining"/>.
    /// </summary>
    Task<bool> ValidatePinAsync(string pin);
    /// <summary>Time left before PIN attempts are accepted again; <see cref="TimeSpan.Zero"/> if not locked.</summary>
    TimeSpan GetLockoutRemaining();
    Task<bool> IsBiometricAvailableAsync();
    Task<bool> AuthenticateWithBiometricAsync(string reason);
    string? LastBiometricError => null;
    bool IsSessionAuthenticated { get; }
    void SetSessionAuthenticated(bool value);
    /// <summary>
    /// Completes when the app may be used: at once if the PIN lock is off or the session is unlocked,
    /// otherwise at the next successful unlock. Await it before acting on the result of an external
    /// screen such as the file picker, during which the app locks itself again.
    /// </summary>
    Task WaitForUnlockAsync();
    /// <summary>
    /// Whether the PIN lock is switched on. If the setting cannot be read, answers as it was last
    /// read, and true if it never was, so that a caller fails closed.
    /// </summary>
    Task<bool> IsPinLockEnabledAsync();
    /// <summary>The same as <see cref="IsPinLockEnabledAsync"/>, for app start, which cannot await.</summary>
    bool IsPinLockEnabled();
    event EventHandler<bool>? AuthenticationChanged;
}

public class SecurityService : ISecurityService
{
    private readonly IDbContextFactory<AppDbContext> _factory;
    private readonly ILogger<SecurityService>? _logger;
    private readonly IPreferences? _preferences;
    private readonly RememberedLockSettings _remembered;
    private bool _isAuthenticated = false;
    private string? _lastBiometricError;

    public string? LastBiometricError => _lastBiometricError;

    public event EventHandler<bool>? AuthenticationChanged;

    // PBKDF2 parameters. Stored as "v2$<iterations>$<hex hash>" in PinHash so the cost can
    // be raised later; legacy single-pass SHA-256 hashes (no '$') are still accepted once
    // and transparently upgraded on the next successful login.
    private const int Pbkdf2Iterations = 210_000;
    private const int HashBytes = 32;
    private const string HashPrefix = "v2";

    // Lockout policy: free attempts, then exponentially growing delay (capped).
    private const int FreeAttempts = 5;
    private static readonly TimeSpan BaseLockout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan MaxLockout = TimeSpan.FromHours(1);
    private const string FailedAttemptsKey = "PinFailedAttempts";
    private const string LockoutUntilKey = "PinLockoutUntilUtcTicks";

    /// <param name="factory">Creates the database contexts.</param>
    /// <param name="logger">Records failures.</param>
    /// <param name="preferences">Device preferences; the platform's own when not given.</param>
    public SecurityService(
        IDbContextFactory<AppDbContext> factory,
        ILogger<SecurityService>? logger = null,
        IPreferences? preferences = null)
    {
        _factory = factory;
        _logger = logger;
        _preferences = preferences;
        _remembered = new RememberedLockSettings(() => Store, logger);
    }

    // Looked up at each use: there is no platform default when the service is constructed headless.
    private IPreferences Store => _preferences ?? Preferences.Default;

    public TimeSpan GetLockoutRemaining()
    {
        var until = new DateTime(Store.Get(LockoutUntilKey, 0L), DateTimeKind.Utc);
        var remaining = until - DateTime.UtcNow;
        return remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
    }

    private void RegisterFailure()
    {
        // Counter and lockout live in Preferences (not the DB) so they need no schema change.
        // NOTE: they are local to the device; they slow on-device guessing but cannot stop
        // offline cracking of a copied DB - that is what the PBKDF2 cost is for.
        var failures = Store.Get(FailedAttemptsKey, 0) + 1;
        Store.Set(FailedAttemptsKey, failures);
        if (failures < FreeAttempts) return;

        var exponent = Math.Min(failures - FreeAttempts, 16); // avoid overflow before the cap
        var delay = TimeSpan.FromTicks(Math.Min(BaseLockout.Ticks << exponent, MaxLockout.Ticks));
        Store.Set(LockoutUntilKey, (DateTime.UtcNow + delay).Ticks);
    }

    private void ResetFailures()
    {
        Store.Remove(FailedAttemptsKey);
        Store.Remove(LockoutUntilKey);
    }

    public bool IsSessionAuthenticated => _isAuthenticated;

    public void SetSessionAuthenticated(bool value)
    {
        _isAuthenticated = value;
        AuthenticationChanged?.Invoke(this, value);
    }

    public async Task WaitForUnlockAsync()
    {
        if (_isAuthenticated) return;

        // Asynchronous continuations: the waiter must resume after the unlock screen has finished
        // switching to the app, not in the middle of SetSessionAuthenticated.
        var unlocked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnAuthenticationChanged(object? sender, bool authenticated)
        {
            if (authenticated) unlocked.TrySetResult();
        }

        // Subscribe before reading the setting so that an unlock in between is not missed.
        AuthenticationChanged += OnAuthenticationChanged;
        try
        {
            var settings = await ReadLockSettingsAsync();
            if (settings?.IsPinEnabled != true || _isAuthenticated) return;

            await unlocked.Task;
        }
        finally
        {
            AuthenticationChanged -= OnAuthenticationChanged;
        }
    }

    public async Task<bool> IsPinLockEnabledAsync()
        => (await ReadLockSettingsAsync())?.IsPinEnabled == true;

    public bool IsPinLockEnabled()
    {
        try
        {
            using var db = _factory.CreateDbContext();
            var settings = db.AppSettings.Find(1);
            _remembered.Remember(settings);
            return settings?.IsPinEnabled == true;
        }
        catch (Exception ex)
        {
            return RecallAfter(ex).IsPinEnabled;
        }
    }

    // The settings for locking and unlocking: from the database, else as last remembered.
    private async Task<AppSettings?> ReadLockSettingsAsync()
    {
        try
        {
            await using var db = _factory.CreateDbContext();
            var settings = await db.AppSettings.FindAsync(1);
            _remembered.Remember(settings);
            return settings;
        }
        catch (Exception ex)
        {
            return RecallAfter(ex);
        }
    }

    // The catches that lead here are broad on purpose: no kind of failure may be what drops the lock.
    private AppSettings RecallAfter(Exception ex)
    {
        _logger?.LogError(ex, "Could not read the PIN lock settings; using the remembered ones.");
        return _remembered.Recall();
    }

    public async Task<bool> SetPinAsync(string pin)
    {
        if (string.IsNullOrWhiteSpace(pin) || pin.Length != 6) return false;

        var salt = Guid.NewGuid().ToString("N");
        var hash = ComputeHash(pin, salt);
        ResetFailures();

        await using var db = _factory.CreateDbContext();
        var settings = await db.AppSettings.FindAsync(1);
        if (settings is null) return false;

        settings.PinHash = hash;
        settings.PinSalt = salt;
        settings.IsPinEnabled = true;
        settings.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        _remembered.Remember(settings);
        return true;
    }

    public async Task<bool> ValidatePinAsync(string pin)
    {
        if (string.IsNullOrWhiteSpace(pin)) return false;

        var settings = await ReadLockSettingsAsync();
        if (settings?.PinHash is null || settings.PinSalt is null) return false;

        if (GetLockoutRemaining() > TimeSpan.Zero) return false;

        var valid = await Task.Run(() => VerifyHash(pin, settings.PinSalt, settings.PinHash));
        if (!valid)
        {
            RegisterFailure();
            return false;
        }

        ResetFailures();

        // Upgrade legacy SHA-256 hashes now that we hold the correct plaintext PIN.
        if (!settings.PinHash.StartsWith(HashPrefix + "$", StringComparison.Ordinal))
        {
            await UpgradeHashAsync(pin);
        }
        return true;
    }

    private async Task UpgradeHashAsync(string pin)
    {
        try
        {
            await using var db = _factory.CreateDbContext();
            var settings = await db.AppSettings.FindAsync(1);
            if (settings?.PinSalt is null) return;

            settings.PinHash = await Task.Run(() => ComputeHash(pin, settings.PinSalt));
            settings.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            _remembered.Remember(settings);
        }
        catch (Exception ex) when (ex is DbException or DbUpdateException or InvalidOperationException)
        {
            // The PIN was right; the stronger hash can be written another time.
            _logger?.LogWarning(ex, "Could not upgrade the stored PIN hash.");
        }
    }

    public async Task<bool> IsBiometricAvailableAsync()
    {
        try
        {
            return await Plugin.Fingerprint.CrossFingerprint.Current
                .IsAvailableAsync(allowAlternativeAuthentication: false);
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Biometric availability check failed.");
            return false;
        }
    }

    public async Task<bool> AuthenticateWithBiometricAsync(string reason)
    {
        _lastBiometricError = null;
        try
        {
            var request = new Plugin.Fingerprint.Abstractions.AuthenticationRequestConfiguration(
                "Shubh Match Manager", reason);
            var result = await Plugin.Fingerprint.CrossFingerprint.Current.AuthenticateAsync(request);
            if (!result.Authenticated)
            {
                _logger?.LogWarning(
                    "Biometric authentication did not succeed: Status={Status}, Error={Error}",
                    result.Status, result.ErrorMessage);

                if (result.Status is not Plugin.Fingerprint.Abstractions.FingerprintAuthenticationResultStatus.Canceled
                    and not Plugin.Fingerprint.Abstractions.FingerprintAuthenticationResultStatus.FallbackRequested
                    and not Plugin.Fingerprint.Abstractions.FingerprintAuthenticationResultStatus.Failed)
                {
                    _lastBiometricError = !string.IsNullOrWhiteSpace(result.ErrorMessage)
                        ? result.ErrorMessage
                        : $"Biometric authentication unavailable ({result.Status}).";
                }
            }
            return result.Authenticated;
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Biometric authentication failed.");
            _lastBiometricError = ex.Message;
            return false;
        }
    }

    private static string ComputeHash(string pin, string salt)
    {
        var hash = Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes(pin), Encoding.UTF8.GetBytes(salt),
            Pbkdf2Iterations, HashAlgorithmName.SHA256, HashBytes);
        return $"{HashPrefix}${Pbkdf2Iterations}${Convert.ToHexString(hash)}";
    }

    private bool VerifyHash(string pin, string salt, string stored)
    {
        byte[] expected;
        byte[] actual;
        try
        {
            var parts = stored.Split('$');
            if (parts.Length == 3 && parts[0] == HashPrefix && int.TryParse(parts[1], out var iterations))
            {
                expected = Convert.FromHexString(parts[2]);
                actual = Rfc2898DeriveBytes.Pbkdf2(
                    Encoding.UTF8.GetBytes(pin), Encoding.UTF8.GetBytes(salt),
                    iterations, HashAlgorithmName.SHA256, expected.Length);
            }
            else
            {
                // Legacy format: single salted SHA-256, hex encoded.
                expected = Convert.FromHexString(stored);
                actual = SHA256.HashData(Encoding.UTF8.GetBytes(pin + salt));
            }
        }
        catch (FormatException ex)
        {
            _logger?.LogError(ex, "The stored PIN hash is malformed.");
            return false;
        }
        // Constant-time comparison so timing does not leak how many bytes matched.
        return CryptographicOperations.FixedTimeEquals(expected, actual);
    }
}
