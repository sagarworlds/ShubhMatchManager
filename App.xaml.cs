using Microsoft.Extensions.Logging;
using ShubhMatchManager.Data;
using ShubhMatchManager.Services;

namespace ShubhMatchManager;

public partial class App : Application
{
    private readonly ISecurityService _security;
    private readonly ICloudBackupService _cloudBackup;
    private readonly IDbContextFactory<AppDbContext> _factory;
    private readonly IServiceProvider _serviceProvider;
    private bool _dbInitialized;
    private Window? _window;

    public App(ISecurityService security, ICloudBackupService cloudBackup, IDbContextFactory<AppDbContext> factory, IServiceProvider serviceProvider, ILocalizationService localizationService)
    {
        InitializeComponent();
        Helpers.LocalizationResourceManager.Instance.Init(localizationService);
        _security = security;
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
            db.Database.EnsureCreated();
            // Touch the Profiles table to verify the schema is fully applied.
            _ = db.Profiles.FirstOrDefault();
            EnsureDefaultSettings(db);

#if DEBUG
            // Fake profiles are for development only; never seed a real/restored DB.
            Data.DbSeeder.SeedDummyData(db);
#endif
            _dbInitialized = true;
        }
        catch (Microsoft.Data.Sqlite.SqliteException ex)
        {
            // SQLITE_BUSY, I/O errors or an older restored schema are NOT proof the data is
            // disposable, so release builds only log and keep the user's data untouched.
            logger?.LogError(ex, "Database initialization failed (SQLite error {Code}).", ex.SqliteErrorCode);
#if DEBUG
            // Development convenience only: rebuild the schema (there are no EF migrations yet).
            logger?.LogWarning("DEBUG build: deleting and recreating the database.");
            db.Database.EnsureDeleted();
            db.Database.EnsureCreated();
            EnsureDefaultSettings(db);
            Data.DbSeeder.SeedDummyData(db);
            _dbInitialized = true;
#endif
        }
    }

    private static void EnsureDefaultSettings(AppDbContext db)
    {
        if (db.AppSettings.Find(1) is not null) return;

        db.AppSettings.Add(new Models.AppSettings
        {
            Id = 1,
            BrokerName = string.Empty,
            BusinessName = "Shubh Match Manager",
            PreferredLanguage = "mr",
            ThemePreference = Models.ThemePreference.System,
            IsPinEnabled = false,
            IsBiometricEnabled = false,
            CreatedAt = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            UpdatedAt = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc)
        });
        db.SaveChanges();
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

    protected override void OnSleep()
    {
        base.OnSleep();
        // De-authenticate on backgrounding; otherwise the flag stays true after the first unlock
        // and OnResume would never lock again.
        _security.SetSessionAuthenticated(false);
    }

    protected override async void OnResume()
    {
        base.OnResume();

        // async void: an unhandled exception here would crash the app, so catch and log.
        try
        {
            await using var db = _factory.CreateDbContext();
            var settings = await db.AppSettings.FindAsync(1);
            if (settings?.IsPinEnabled == true && !_security.IsSessionAuthenticated)
            {
                if (_window is not null)
                    _window.Page = CreateLockPage();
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
        catch (Exception ex) when (ex is Microsoft.Data.Sqlite.SqliteException or InvalidOperationException)
        {
            _serviceProvider.GetService<ILogger<App>>()?.LogError(ex, "OnResume lock check failed.");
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
        catch
        {
            // Fallback to default theme if db read fails
        }
    }
}