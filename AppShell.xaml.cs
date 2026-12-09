using ShubhMatchManager.Features.Lock;
using ShubhMatchManager.Services;

namespace ShubhMatchManager;

public partial class AppShell : Shell
{
    private readonly ISecurityService _security;

    public AppShell(ISecurityService security)
    {
        InitializeComponent();
        _security = security;

        RegisterRoutes();
    }

    private static void RegisterRoutes()
    {
        Routing.RegisterRoute("lock", typeof(LockPage));
        Routing.RegisterRoute("LockPage", typeof(LockPage));

        Routing.RegisterRoute("profile-detail", typeof(Features.Profiles.ProfileDetailPage));
        Routing.RegisterRoute("ProfileDetailPage", typeof(Features.Profiles.ProfileDetailPage));

        Routing.RegisterRoute("add-edit-profile", typeof(Features.Profiles.AddEditProfilePage));
        Routing.RegisterRoute("AddEditProfilePage", typeof(Features.Profiles.AddEditProfilePage));

        Routing.RegisterRoute("match-results", typeof(Features.Search.MatchResultsPage));
        Routing.RegisterRoute("MatchResultsPage", typeof(Features.Search.MatchResultsPage));

        Routing.RegisterRoute("payment-detail", typeof(Features.Payments.PaymentDetailPage));
        Routing.RegisterRoute("PaymentDetailPage", typeof(Features.Payments.PaymentDetailPage));

        Routing.RegisterRoute("add-payment", typeof(Features.Payments.AddPaymentPage));
        Routing.RegisterRoute("AddPaymentPage", typeof(Features.Payments.AddPaymentPage));

        Routing.RegisterRoute("matches", typeof(Features.Matches.MatchListPage));
        Routing.RegisterRoute("match-list", typeof(Features.Matches.MatchListPage));
        Routing.RegisterRoute("MatchListPage", typeof(Features.Matches.MatchListPage));

        Routing.RegisterRoute("match-detail", typeof(Features.Matches.MatchDetailPage));
        Routing.RegisterRoute("MatchDetailPage", typeof(Features.Matches.MatchDetailPage));

        Routing.RegisterRoute("marriage-list", typeof(Features.Marriages.MarriageListPage));
        Routing.RegisterRoute("MarriageListPage", typeof(Features.Marriages.MarriageListPage));

        Routing.RegisterRoute("marriage-detail", typeof(Features.Marriages.MarriageDetailPage));
        Routing.RegisterRoute("MarriageDetailPage", typeof(Features.Marriages.MarriageDetailPage));

        Routing.RegisterRoute("reports", typeof(Features.Reports.ReportsPage));
        Routing.RegisterRoute("ReportsPage", typeof(Features.Reports.ReportsPage));

        Routing.RegisterRoute("settings", typeof(Features.Settings.SettingsPage));
        Routing.RegisterRoute("SettingsPage", typeof(Features.Settings.SettingsPage));
    }
}
