using ShubhMatchManager.Data;
using ShubhMatchManager.Services;

namespace ShubhMatchManager;

public partial class App : Application
{
    private readonly ISecurityService _security;
    private readonly ICloudBackupService _cloudBackup;
    private readonly IDbContextFactory<AppDbContext> _factory;
    private readonly IServiceProvider _serviceProvider;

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
        Page rootPage = isSetupDone 
            ? _serviceProvider.GetRequiredService<AppShell>() 
            : _serviceProvider.GetRequiredService<Features.Onboarding.FirstRunRestorePage>();
            
        return new Window(rootPage);
    }

    private void EnsureDatabaseInitialized()
    {
        using var db = _factory.CreateDbContext();
        try
        {
            db.Database.EnsureCreated();
            // Try querying the Profiles table to ensure the schema is fully applied.
            // If the DB was created in a previous run with a partial schema, this throws.
            _ = db.Profiles.FirstOrDefault();
            
            // Seed dummy data if needed
            Data.DbSeeder.SeedDummyData(db);
        }
        catch (Microsoft.Data.Sqlite.SqliteException)
        {
            // Schema mismatch detected (e.g. missing tables). Rebuild for development.
            db.Database.EnsureDeleted();
            db.Database.EnsureCreated();
            
            // Seed dummy data
            Data.DbSeeder.SeedDummyData(db);
        }
        catch
        {
            // Ignore if DB is already created
        }
    }

    protected override async void OnStart()
    {
        base.OnStart();
        EnsureDatabaseInitialized();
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

    protected override async void OnResume()
    {
        base.OnResume();
        EnsureDatabaseInitialized();

        // Re-lock the app when resumed if PIN is enabled
        await using var db = _factory.CreateDbContext();
        var settings = await db.AppSettings.FindAsync(1);
        if (settings?.IsPinEnabled == true && !_security.IsSessionAuthenticated)
        {
            if (Application.Current?.Windows.Count > 0)
                Application.Current.Windows[0].Page = _serviceProvider.GetRequiredService<Features.Lock.LockPage>();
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