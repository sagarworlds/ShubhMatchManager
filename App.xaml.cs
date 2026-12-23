using Microsoft.Extensions.Logging;
using ShubhMatchManager.Data;
using ShubhMatchManager.Services;

namespace ShubhMatchManager;

public partial class App : Application
{
    private readonly ISecurityService _security;
    private readonly IAppLockNavigator _lockNavigator;
    private readonly ICloudBackupService _cloudBackup;
    private readonly IDbContextFactory<AppDbContext> _factory;
    private readonly IServiceProvider _serviceProvider;
    private bool _dbInitialized;

    public App(ISecurityService security, ICloudBackupService cloudBackup, IDbContextFactory<AppDbContext> factory, IServiceProvider serviceProvider, ILocalizationService localizationService, IAppLockNavigator lockNavigator)
    {
        InitializeComponent();
        Helpers.LocalizationResourceManager.Instance.Init(localizationService);
        _security = security;
        _lockNavigator = lockNavigator;
        _cloudBackup = cloudBackup;
        _factory = factory;
        _serviceProvider = serviceProvider;

        // Ensure SQLite database & tables exist before setting up UI bindings
        EnsureDatabaseInitialized();
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        bool isSetupDone = Preferences.Get("IsInitialSetupDone", false);
        Page rootPage;
        if (!isSetupDone)
        {
            rootPage = _serviceProvider.GetRequiredService<Features.Onboarding.FirstRunRestorePage>();
        }
        else if (IsPinLockRequired())
        {
            rootPage = _serviceProvider.GetRequiredService<Features.Lock.LockPage>();
        }
        else
        {
            rootPage = _serviceProvider.GetRequiredService<AppShell>();
        }

        return new Window(rootPage);
    }

    private bool IsPinLockRequired()
    {
        if (_security.IsSessionAuthenticated) return false;

        try
        {
            using var db = _factory.CreateDbContext();
            var settings = db.AppSettings.Find(1);
            return settings?.IsPinEnabled == true;
        }
        catch (Exception ex)
        {
            _serviceProvider.GetService<ILogger<App>>()?.LogError(ex, "Failed to read PIN lock setting.");
            return false;
        }
    }

    /// <summary>
    /// Ensures the SQLite schema exists. Runs once per process (not on every resume) so a
    /// transient SqliteException during a resume can never trigger schema recreation.
    /// </summary>
    private void EnsureDatabaseInitialized()
    {
        if (_dbInitialized) return;

        using var db = _factory.CreateDbContext();
        var logger = _serviceProvider.GetService<ILogger<App>>();
        try
        {
            DatabaseInitializer.Initialize(db);

#if DEBUG
            // Fake profiles are for development only; never seed a real/restored DB.
            Data.DbSeeder.SeedDummyData(db);
#endif
            _dbInitialized = true;
        }
        catch (InvalidDataException ex)
        {
            // An unrecognised schema is never rebuilt, not even in DEBUG: the data may be the only copy.
            logger?.LogError(ex, "Database schema is not recognised; the data was left untouched.");
        }
        catch (Microsoft.Data.Sqlite.SqliteException ex)
        {
            // SQLITE_BUSY, I/O errors or an older restored schema are NOT proof the data is
            // disposable, so release builds only log and keep the user's data untouched.
            logger?.LogError(ex, "Database initialization failed (SQLite error {Code}).", ex.SqliteErrorCode);
#if DEBUG
            // Development convenience only: rebuild the schema cleanly from migrations.
            logger?.LogWarning("DEBUG build: deleting and recreating the database.");
            db.Database.EnsureDeleted();
            DatabaseInitializer.Initialize(db);
            Data.DbSeeder.SeedDummyData(db);
            _dbInitialized = true;
#endif
        }
    }

    protected override async void OnStart()
    {
        base.OnStart();
        try
        {
            await ApplyThemeAsync();

            bool isSetupDone = Preferences.Get("IsInitialSetupDone", false);
            if (isSetupDone)
            {
                // Perform silent daily cloud backup check in background
                _ = Task.Run(async () =>
                {
                    await _cloudBackup.PerformDailyAutoBackupCheckAsync();
                });
            }
        }
        catch (Exception ex)
        {
            _serviceProvider.GetService<ILogger<App>>()?.LogError(ex, "Error in OnStart.");
        }
    }

    protected override void OnSleep()
    {
        base.OnSleep();
        _security.SetSessionAuthenticated(false);
    }

    protected override async void OnResume()
    {
        base.OnResume();
        try
        {
            bool isSetupDone = Preferences.Get("IsInitialSetupDone", false);
            if (!isSetupDone) return;

            // Re-lock the app when resumed if PIN is enabled
            await using var db = _factory.CreateDbContext();
            var settings = await db.AppSettings.FindAsync(1);
            if (settings?.IsPinEnabled == true && !_security.IsSessionAuthenticated)
            {
                // Sets the app aside instead of discarding it, so unsaved input survives the lock.
                if (Windows.Count > 0)
                    _lockNavigator.ShowLockScreen(Windows[0], () => _serviceProvider.GetRequiredService<Features.Lock.LockPage>());
            }
            else
            {
                // Trigger daily background cloud backup check on resume
                _ = Task.Run(async () =>
                {
                    await _cloudBackup.PerformDailyAutoBackupCheckAsync();
                });
            }
        }
        catch (Exception ex)
        {
            _serviceProvider.GetService<ILogger<App>>()?.LogError(ex, "Error in OnResume.");
        }
    }

    private async Task ApplyThemeAsync()
    {
        try
        {
            await using var db = _factory.CreateDbContext();
            var settings = await db.AppSettings.FindAsync(1);
            if (settings is null) return;

            UserAppTheme = settings.ThemePreference switch
            {
                Models.ThemePreference.Light => AppTheme.Light,
                Models.ThemePreference.Dark => AppTheme.Dark,
                _ => AppTheme.Unspecified
            };
        }
        catch (Exception ex)
        {
            // The default theme is kept.
            _serviceProvider.GetService<ILogger<App>>()?.LogWarning(ex, "Reading the theme setting failed.");
        }
    }
}