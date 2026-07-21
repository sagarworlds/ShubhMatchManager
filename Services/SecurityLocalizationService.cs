using System.Resources;
using System.Security.Cryptography;
using System.Text;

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
        // ResourceManager loads the correct .resx file based on culture
        System.Threading.Thread.CurrentThread.CurrentUICulture =
            new System.Globalization.CultureInfo(languageCode == "mr" ? "mr-IN"
                : languageCode == "hi" ? "hi-IN" : "en-IN");

        _resourceManager = new ResourceManager(
            "ShubhMatchManager.Resources.Localization.AppResources",
            typeof(LocalizationService).Assembly);

        LanguageChanged?.Invoke(this, EventArgs.Empty);
    }

    public string GetString(string key)
    {
        try
        {
            return _resourceManager?.GetString(key) ?? key;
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
    Task<bool> ValidatePinAsync(string pin);
    Task<bool> IsBiometricAvailableAsync();
    Task<bool> AuthenticateWithBiometricAsync(string reason);
    bool IsSessionAuthenticated { get; }
    void SetSessionAuthenticated(bool value);
    event EventHandler<bool>? AuthenticationChanged;
}

public class SecurityService : ISecurityService
{
    private readonly AppDbContext _db;
    private bool _isAuthenticated = false;

    public event EventHandler<bool>? AuthenticationChanged;

    public SecurityService(AppDbContext db) => _db = db;

    public bool IsSessionAuthenticated => _isAuthenticated;

    public void SetSessionAuthenticated(bool value)
    {
        _isAuthenticated = value;
        AuthenticationChanged?.Invoke(this, value);
    }

    public async Task<bool> SetPinAsync(string pin)
    {
        if (string.IsNullOrWhiteSpace(pin) || pin.Length != 6) return false;

        var salt = Guid.NewGuid().ToString("N");
        var hash = ComputeHash(pin, salt);

        var settings = await _db.AppSettings.FindAsync(1);
        if (settings is null) return false;

        settings.PinHash = hash;
        settings.PinSalt = salt;
        settings.IsPinEnabled = true;
        settings.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return true;
    }

    public async Task<bool> ValidatePinAsync(string pin)
    {
        var settings = await _db.AppSettings.FindAsync(1);
        if (settings?.PinHash is null || settings.PinSalt is null) return false;

        var hash = ComputeHash(pin, settings.PinSalt);
        return hash == settings.PinHash;
    }

    public Task<bool> IsBiometricAvailableAsync()
    {
        try
        {
            return Plugin.Fingerprint.CrossFingerprint.Current
                .IsAvailableAsync(allowAlternativeAuthentication: false);
        }
        catch
        {
            return Task.FromResult(false);
        }
    }

    public async Task<bool> AuthenticateWithBiometricAsync(string reason)
    {
        try
        {
            var request = new Plugin.Fingerprint.Abstractions.AuthenticationRequestConfiguration(
                "Shubh Match Manager", reason);
            var result = await Plugin.Fingerprint.CrossFingerprint.Current.AuthenticateAsync(request);
            return result.Authenticated;
        }
        catch
        {
            return false;
        }
    }

    private static string ComputeHash(string pin, string salt)
    {
        var combined = Encoding.UTF8.GetBytes(pin + salt);
        var hash = SHA256.HashData(combined);
        return Convert.ToHexString(hash);
    }
}
