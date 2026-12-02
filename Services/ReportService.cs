using ShubhMatchManager.Data;
using ShubhMatchManager.Models;

namespace ShubhMatchManager.Services;

public record DashboardStats(
    int TotalMaleProfiles,
    int TotalFemaleProfiles,
    int NewProfilesThisMonth,
    int AutoMatchesPending,
    int ActiveMatches,
    int UpcomingMeetings,
    int PendingPaymentsCount,
    decimal PendingPaymentsAmount,
    int SuccessfulMarriages,
    decimal IncomeThisMonth
);

public interface IReportService
{
    Task<DashboardStats> GetDashboardStatsAsync();
    Task<decimal> GetIncomeAsync(DateTime from, DateTime to);
    Task<Dictionary<string, decimal>> GetMonthlyIncomeAsync(int year);
    Task<int> GetActiveProfileCountAsync();
    Task<int> GetInactiveProfileCountAsync();
    Task<int> GetSuccessfulMarriagesCountAsync();
    Task<decimal> GetPendingPaymentsAmountAsync();
    Task<decimal> GetTotalConcessionAsync(DateTime from, DateTime to);
    Task<decimal> GetTotalSurchargeAsync(DateTime from, DateTime to);
}

public class ReportService(IDbContextFactory<AppDbContext> factory) : IReportService
{
    private readonly IDbContextFactory<AppDbContext> _factory = factory;

    public async Task<DashboardStats> GetDashboardStatsAsync()
    {
        await using var db = _factory.CreateDbContext();
        var today = DateTime.Today;
        var monthStart = new DateTime(today.Year, today.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var nextWeek = today.AddDays(7);

        var maleCount = await db.Profiles.AsNoTracking().CountAsync(p => p.Gender == Gender.Male && p.IsActive && !p.IsDeleted);
        var femaleCount = await db.Profiles.AsNoTracking().CountAsync(p => p.Gender == Gender.Female && p.IsActive && !p.IsDeleted);
        var newThisMonth = await db.Profiles.AsNoTracking().CountAsync(p => p.CreatedAt >= monthStart && !p.IsDeleted);
        var autoMatchPending = await db.MatchRecords
            .AsNoTracking()
            .CountAsync(m => m.IsAutoMatch && m.Status == MatchStatus.Suggested);
        var activeMatches = await db.MatchRecords
            .AsNoTracking()
            .CountAsync(m => m.Status != MatchStatus.Rejected && m.Status != MatchStatus.Married);
        var upcomingMeetings = await db.Meetings
            .AsNoTracking()
            .CountAsync(m => m.MeetingDate >= today && m.MeetingDate <= nextWeek
                          && m.Status == MeetingStatus.Scheduled);

        // Pending payments
        var allPayments = await db.Payments
            .AsNoTracking()
            .Include(p => p.LineItems)
            .Include(p => p.History)
            .ToListAsync();
        var pendingPayments = allPayments.Where(p => p.Balance > 0).ToList();
        var pendingCount = pendingPayments.Count;
        var pendingAmount = pendingPayments.Sum(p => p.Balance);

        var marriages = await db.Marriages.AsNoTracking().CountAsync(m => m.IsCaseClosed);

        var incomeThisMonth = await db.PaymentHistories
            .AsNoTracking()
            .Where(h => h.Date >= monthStart)
            .SumAsync(h => (decimal?)h.Amount) ?? 0;

        return new DashboardStats(
            maleCount, femaleCount, newThisMonth,
            autoMatchPending, activeMatches, upcomingMeetings,
            pendingCount, pendingAmount, marriages, incomeThisMonth);
    }

    public async Task<decimal> GetIncomeAsync(DateTime from, DateTime to)
    {
        await using var db = _factory.CreateDbContext();
        return await db.PaymentHistories
           .Where(h => h.Date >= from && h.Date <= to)
           .SumAsync(h => (decimal?)h.Amount)
           .ContinueWith(t => t.Result ?? 0);
    }

    public async Task<Dictionary<string, decimal>> GetMonthlyIncomeAsync(int year)
    {
        await using var db = _factory.CreateDbContext();
        var result = new Dictionary<string, decimal>();
        var monthNames = new[] { "Jan", "Feb", "Mar", "Apr", "May", "Jun",
                                  "Jul", "Aug", "Sep", "Oct", "Nov", "Dec" };

        var startOfYear = new DateTime(year, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var endOfYear = new DateTime(year, 12, 31, 23, 59, 59, DateTimeKind.Utc);

        var monthlyGrouped = await db.PaymentHistories
            .AsNoTracking()
            .Where(h => h.Date >= startOfYear && h.Date <= endOfYear)
            .GroupBy(h => h.Date.Month)
            .Select(g => new { Month = g.Key, Total = g.Sum(h => h.Amount) })
            .ToDictionaryAsync(x => x.Month, x => x.Total);

        for (int m = 1; m <= 12; m++)
        {
            result[monthNames[m - 1]] = monthlyGrouped.TryGetValue(m, out decimal val) ? val : 0m;
        }
        return result;
    }

    public async Task<int> GetActiveProfileCountAsync()
    {
        await using var db = _factory.CreateDbContext();
        return await db.Profiles.CountAsync(p => p.IsActive && !p.IsDeleted);
    }

    public async Task<int> GetInactiveProfileCountAsync()
    {
        await using var db = _factory.CreateDbContext();
        return await db.Profiles.CountAsync(p => !p.IsActive && !p.IsDeleted);
    }

    public async Task<int> GetSuccessfulMarriagesCountAsync()
    {
        await using var db = _factory.CreateDbContext();
        return await db.Marriages.CountAsync(m => m.IsCaseClosed);
    }

    public async Task<decimal> GetPendingPaymentsAmountAsync()
    {
        await using var db = _factory.CreateDbContext();
        var payments = await db.Payments
            .Include(p => p.LineItems)
            .Include(p => p.History)
            .Where(p => !p.Profile.IsDeleted)
            .ToListAsync();
        return payments.Sum(p => p.Balance);
    }

    public async Task<decimal> GetTotalConcessionAsync(DateTime from, DateTime to)
    {
        await using var db = _factory.CreateDbContext();
        var items = await db.PaymentLineItems
            .Include(li => li.Payment)
            .Where(li => li.Payment.CreatedAt >= from && li.Payment.CreatedAt <= to)
            .ToListAsync();
        return items.Sum(li => li.ConcessionAmount);
    }

    public async Task<decimal> GetTotalSurchargeAsync(DateTime from, DateTime to)
    {
        await using var db = _factory.CreateDbContext();
        var items = await db.PaymentLineItems
            .Include(li => li.Payment)
            .Where(li => li.Payment.CreatedAt >= from && li.Payment.CreatedAt <= to)
            .ToListAsync();
        return items.Sum(li => li.SurchargeAmount);
    }
}
