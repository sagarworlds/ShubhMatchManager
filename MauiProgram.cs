using CommunityToolkit.Maui;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ShubhMatchManager.Data;
using ShubhMatchManager.Features.Dashboard;
using ShubhMatchManager.Features.Lock;
using ShubhMatchManager.Features.Matches;
using ShubhMatchManager.Features.Marriages;
using ShubhMatchManager.Features.More;
using ShubhMatchManager.Features.Payments;
using ShubhMatchManager.Features.Profiles;
using ShubhMatchManager.Features.Reports;
using ShubhMatchManager.Features.Search;
using ShubhMatchManager.Features.Settings;
using ShubhMatchManager.Services;

namespace ShubhMatchManager;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();

        builder
            .UseMauiApp<App>()
            .UseMauiCommunityToolkit()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
            });

#if ANDROID
        Plugin.Fingerprint.CrossFingerprint.SetCurrentActivityResolver(
            () => Microsoft.Maui.ApplicationModel.Platform.CurrentActivity!);
#endif

        // ── Database ──────────────────────────────────────────────────────
        var dbPath = Constants.GetDbPath();
        // DbContext is NOT thread-safe, so we register a factory and every operation creates
        // (and disposes) its own short-lived context. A single shared singleton context was
        // used concurrently by the UI and background backup tasks.
        builder.Services.AddDbContextFactory<AppDbContext>(options =>
            options.UseSqlite($"Data Source={dbPath}"));

        // ── Services ──────────────────────────────────────────────────────
        builder.Services.AddSingleton<IFileStorageService, FileStorageService>();
        builder.Services.AddSingleton<IProfileService, ProfileService>();
        builder.Services.AddSingleton<IMatchService, MatchService>();
        builder.Services.AddSingleton<IPaymentService, PaymentService>();
        builder.Services.AddSingleton<IReportService, ReportService>();
        builder.Services.AddSingleton<ILocalizationService, LocalizationService>();
        builder.Services.AddSingleton<ISecurityService, SecurityService>();
        builder.Services.AddSingleton<IBackupService, BackupService>();
        builder.Services.AddSingleton<ICloudBackupService, CloudBackupService>();
        builder.Services.AddSingleton<IPdfExportService, PdfExportService>();
        // Every question goes through the guard: native dialogs stay tappable over the lock screen.
        builder.Services.AddSingleton<IDialogService>(services => new LockGuardedDialogService(
            new PageDialogService(services.GetService<ILogger<PageDialogService>>()),
            services.GetRequiredService<ISecurityService>(),
            services.GetService<ILogger<LockGuardedDialogService>>()));
        builder.Services.AddSingleton<IAppLockNavigator, AppLockNavigator>();
#if ANDROID
        builder.Services.AddSingleton<IBioDataPdfWriter, AndroidBioDataPdfWriter>();
#endif

        // ── ViewModels ────────────────────────────────────────────────────
        builder.Services.AddTransient<Features.Onboarding.FirstRunRestoreViewModel>();
        builder.Services.AddTransient<LockViewModel>();
        builder.Services.AddTransient<DashboardViewModel>();
        builder.Services.AddTransient<ProfileListViewModel>();
        builder.Services.AddTransient<ProfileDetailViewModel>();
        builder.Services.AddTransient<AddEditProfileViewModel>();
        builder.Services.AddTransient<SearchViewModel>();
        builder.Services.AddTransient<MatchResultsViewModel>();
        builder.Services.AddTransient<PaymentListViewModel>();
        builder.Services.AddTransient<PaymentDetailViewModel>();
        builder.Services.AddTransient<AddPaymentViewModel>();
        builder.Services.AddTransient<MatchListViewModel>();
        builder.Services.AddTransient<MatchDetailViewModel>();
        builder.Services.AddTransient<MarriageListViewModel>();
        builder.Services.AddTransient<MarriageDetailViewModel>();
        builder.Services.AddTransient<ReportsViewModel>();
        builder.Services.AddTransient<SettingsViewModel>();
        builder.Services.AddTransient<MoreViewModel>();

        // ── Pages ─────────────────────────────────────────────────────────
        builder.Services.AddTransient<AppShell>();
        builder.Services.AddTransient<Features.Onboarding.FirstRunRestorePage>();
        builder.Services.AddTransient<LockPage>();
        builder.Services.AddTransient<DashboardPage>();
        builder.Services.AddTransient<ProfileListPage>();
        builder.Services.AddTransient<ProfileDetailPage>();
        builder.Services.AddTransient<AddEditProfilePage>();
        builder.Services.AddTransient<SearchPage>();
        builder.Services.AddTransient<MatchResultsPage>();
        builder.Services.AddTransient<PaymentListPage>();
        builder.Services.AddTransient<PaymentDetailPage>();
        builder.Services.AddTransient<AddPaymentPage>();
        builder.Services.AddTransient<MatchListPage>();
        builder.Services.AddTransient<MatchDetailPage>();
        builder.Services.AddTransient<MarriageListPage>();
        builder.Services.AddTransient<MarriageDetailPage>();
        builder.Services.AddTransient<ReportsPage>();
        builder.Services.AddTransient<SettingsPage>();
        builder.Services.AddTransient<MorePage>();

        // ── Logging ───────────────────────────────────────────────────────
        // Debug output is compiled out of Release builds, so warnings and errors are also recorded
        // in every build, without profile data: see AppLoggerProvider.
        builder.Logging.AddProvider(new AppLoggerProvider(
#if ANDROID
            new LogcatLogSink(),
#endif
            new FileLogSink(Path.Combine(FileSystem.AppDataDirectory, "logs"))));
#if DEBUG
        builder.Logging.AddDebug();
#endif

        return builder.Build();
    }
}
