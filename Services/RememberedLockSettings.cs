namespace ShubhMatchManager.Services;

/// <summary>
/// A copy of the PIN lock settings kept in the device preferences, for when the database cannot be
/// read. Without it an unreadable database would have to either open the app or shut out everyone,
/// including people who know the PIN or never set one.
/// </summary>
/// <remarks>
/// Only the salted hash is copied, the same as the database holds, into storage private to the app.
/// </remarks>
internal sealed class RememberedLockSettings(Func<IPreferences> preferences, ILogger? logger)
{
    private const string EnabledKey = "PinLockEnabled";
    private const string HashKey = "PinLockHash";
    private const string SaltKey = "PinLockSalt";

    /// <summary>Records what was just read from, or written to, the database. Never throws.</summary>
    /// <param name="settings">The stored settings, or null if the database holds none.</param>
    public void Remember(AppSettings? settings)
    {
        try
        {
            var store = preferences();
            store.Set(EnabledKey, settings?.IsPinEnabled == true);
            store.Set(HashKey, settings?.PinHash ?? string.Empty);
            store.Set(SaltKey, settings?.PinSalt ?? string.Empty);
        }
        catch (Exception ex)
        {
            // The answer just read from the database is still good.
            logger?.LogWarning(ex, "Could not remember the PIN lock settings.");
        }
    }

    /// <summary>
    /// The settings as last remembered. The lock is on if nothing was ever remembered or the
    /// preferences cannot be read either. Never throws.
    /// </summary>
    public AppSettings Recall()
    {
        try
        {
            var store = preferences();
            var hash = store.Get(HashKey, string.Empty);
            var salt = store.Get(SaltKey, string.Empty);
            return new AppSettings
            {
                IsPinEnabled = store.Get(EnabledKey, true),
                PinHash = hash.Length > 0 ? hash : null,
                PinSalt = salt.Length > 0 ? salt : null
            };
        }
        catch (Exception ex)
        {
            logger?.LogError(ex, "Could not recall the PIN lock settings; treating the lock as on.");
            return new AppSettings { IsPinEnabled = true };
        }
    }
}
