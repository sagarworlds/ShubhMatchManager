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
        // Timestamps are stored as UTC, so month boundaries are built from UtcNow (not the
        // local DateTime.Today) and bounded half-open: [monthStart, nextMonthStart).
        var utcNow = DateTime.UtcNow;
        var monthStart = new DateTime(utcNow.Year, utcNow.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var nextMonthStart = monthStart.AddMonths(1);
        var nextWeek = today.AddDays(7);

        var maleCount = await db.Profiles.AsNoTracking().CountAsync(p => p.Gender == Gender.Male && p.IsActive && !p.IsDeleted);
        var femaleCount = await db.Profiles.AsNoTracking().CountAsync(p => p.Gender == Gender.Female && p.IsActive && !p.IsDeleted);
        var newThisMonth = await db.Profiles.AsNoTracking().CountAsync(p => p.CreatedAt >= monthStart && p.CreatedAt < nextMonthStart && !p.IsDeleted);
        var autoMatchPending = await db.MatchRecords
            .AsNoTracking()
            .CountAsync(m => m.IsAutoMatch
                          && m.Status == MatchStatus.Suggested
                          && !m.GroomProfile.IsDeleted
                          && !m.BrideProfile.IsDeleted);
        var activeMatches = await db.MatchRecords
            .AsNoTracking()
            .CountAsync(m => m.Status != MatchStatus.Rejected
                          && m.Status != MatchStatus.Married
                          && !m.GroomProfile.IsDeleted
                          && !m.BrideProfile.IsDeleted);
        var upcomingMeetings = await db.Meetings
            .AsNoTracking()
            .CountAsync(m => m.MeetingDate >= today && m.MeetingDate <= nextWeek
                          && m.Status == MeetingStatus.Scheduled
                          && !m.MatchRecord.GroomProfile.IsDeleted
                          && !m.MatchRecord.BrideProfile.IsDeleted);

        // Pending payments (exclude soft-deleted profiles)
        var allPayments = await db.Payments
            .AsNoTracking()
            .Include(p => p.LineItems)
            .Include(p => p.History)
            .Where(p => !p.Profile.IsDeleted)
            .ToListAsync();
        var pendingPayments = allPayments.Where(p => p.Balance > 0).ToList();
        var pendingCount = pendingPayments.Count;
        var pendingAmount = pendingPayments.Sum(p => p.Balance);

        var marriages = await db.Marriages.AsNoTracking().CountAsync(m => m.IsCaseClosed);

        var incomeThisMonth = await SumAmountsAsync(db, monthStart, nextMonthStart);

        return new DashboardStats(
            maleCount, femaleCount, newThisMonth,
            autoMatchPending, activeMatches, upcomingMeetings,
            pendingCount, pendingAmount, marriages, incomeThisMonth);
    }

    /// <summary>
    /// Total payment income with <c>from &lt;= Date &lt;= to</c> (both inclusive, as callers pass
    /// an end-of-period instant). Summed client-side; see <see cref="SumAmountsAsync"/>.
    /// </summary>
    public async Task<decimal> GetIncomeAsync(DateTime from, DateTime to)
    {
        await using var db = _factory.CreateDbContext();
        // Convert the inclusive upper bound to an exclusive one; a tick-precision bound
        // never drops the final moment of the period the way "23:59:59" did.
        var exclusiveEnd = to == DateTime.MaxValue ? to : to.AddTicks(1);
        return await SumAmountsAsync(db, from, exclusiveEnd);
    }

    /// <summary>Income per month ("Jan".."Dec") for <paramref name="year"/> (UTC calendar year).</summary>
    public async Task<Dictionary<string, decimal>> GetMonthlyIncomeAsync(int year)
    {
        await using var db = _factory.CreateDbContext();
        var result = new Dictionary<string, decimal>();
        var monthNames = new[] { "Jan", "Feb", "Mar", "Apr", "May", "Jun",
                                  "Jul", "Aug", "Sep", "Oct", "Nov", "Dec" };

        // Half-open [startOfYear, startOfNextYear): includes every instant of Dec 31.
        var startOfYear = new DateTime(year, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var startOfNextYear = startOfYear.AddYears(1);

        // EF Core's SQLite provider cannot translate SUM over decimal (stored as TEXT), so
        // project just date+amount, materialize, and group/sum on the client.
        var rows = await db.PaymentHistories
            .AsNoTracking()
            .Where(h => h.Date >= startOfYear && h.Date < startOfNextYear)
            .Select(h => new { h.Date, h.Amount })
            .ToListAsync();
        var monthlyGrouped = rows
            .GroupBy(r => r.Date.Month)
            .ToDictionary(g => g.Key, g => g.Sum(r => r.Amount));

        for (int m = 1; m <= 12; m++)
        {
            result[monthNames[m - 1]] = monthlyGrouped.TryGetValue(m, out decimal val) ? val : 0m;
        }
        return result;
    }

    /// <summary>
    /// Sums payment amounts in the half-open range [start, endExclusive). EF Core's SQLite
    /// provider throws on server-side decimal SUM, so only the Amount column is loaded and
    /// summed in memory (payment history volumes are small).
    /// </summary>
    private static async Task<decimal> SumAmountsAsync(AppDbContext db, DateTime start, DateTime endExclusive)
    {
        var amounts = await db.PaymentHistories
            .AsNoTracking()
            .Where(h => h.Date >= start && h.Date < endExclusive)
            .Select(h => h.Amount)
            .ToListAsync();
        return amounts.Sum();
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
        return payments.Where(p => p.Balance > 0).Sum(p => p.Balance);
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
