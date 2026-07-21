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

public class ReportService : IReportService
{
    private readonly AppDbContext _db;
    public ReportService(AppDbContext db) => _db = db;

    public async Task<DashboardStats> GetDashboardStatsAsync()
    {
        var today = DateTime.Today;
        var monthStart = new DateTime(today.Year, today.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var nextWeek = today.AddDays(7);

        var maleCount = await _db.Profiles.CountAsync(p => p.Gender == Gender.Male && p.IsActive);
        var femaleCount = await _db.Profiles.CountAsync(p => p.Gender == Gender.Female && p.IsActive);
        var newThisMonth = await _db.Profiles.CountAsync(p => p.CreatedAt >= monthStart);
        var autoMatchPending = await _db.MatchRecords
            .CountAsync(m => m.IsAutoMatch && m.Status == MatchStatus.Suggested);
        var activeMatches = await _db.MatchRecords
            .CountAsync(m => m.Status != MatchStatus.Rejected && m.Status != MatchStatus.Married);
        var upcomingMeetings = await _db.Meetings
            .CountAsync(m => m.MeetingDate >= today && m.MeetingDate <= nextWeek
                          && m.Status == MeetingStatus.Scheduled);

        // Pending payments
        var allPayments = await _db.Payments
            .Include(p => p.LineItems)
            .Include(p => p.History)
            .ToListAsync();
        var pendingPayments = allPayments.Where(p => p.Balance > 0).ToList();
        var pendingCount = pendingPayments.Count;
        var pendingAmount = pendingPayments.Sum(p => p.Balance);

        var marriages = await _db.Marriages.CountAsync(m => m.IsCaseClosed);

        var incomeThisMonth = await _db.PaymentHistories
            .Where(h => h.Date >= today.AddDays(-(today.Day - 1)))
            .SumAsync(h => (decimal?)h.Amount) ?? 0;

        return new DashboardStats(
            maleCount, femaleCount, newThisMonth,
            autoMatchPending, activeMatches, upcomingMeetings,
            pendingCount, pendingAmount, marriages, incomeThisMonth);
    }

    public Task<decimal> GetIncomeAsync(DateTime from, DateTime to) =>
        _db.PaymentHistories
           .Where(h => h.Date >= from && h.Date <= to)
           .SumAsync(h => (decimal?)h.Amount)
           .ContinueWith(t => t.Result ?? 0);

    public async Task<Dictionary<string, decimal>> GetMonthlyIncomeAsync(int year)
    {
        var result = new Dictionary<string, decimal>();
        var monthNames = new[] { "Jan", "Feb", "Mar", "Apr", "May", "Jun",
                                  "Jul", "Aug", "Sep", "Oct", "Nov", "Dec" };

        for (int m = 1; m <= 12; m++)
        {
            var from = new DateTime(year, m, 1);
            var to = from.AddMonths(1).AddDays(-1);
            var income = await _db.PaymentHistories
                .Where(h => h.Date >= from && h.Date <= to)
                .SumAsync(h => (decimal?)h.Amount) ?? 0;
            result[monthNames[m - 1]] = income;
        }
        return result;
    }

    public Task<int> GetActiveProfileCountAsync() =>
        _db.Profiles.CountAsync(p => p.IsActive);

    public Task<int> GetInactiveProfileCountAsync() =>
        _db.Profiles.CountAsync(p => !p.IsActive);

    public Task<int> GetSuccessfulMarriagesCountAsync() =>
        _db.Marriages.CountAsync(m => m.IsCaseClosed);

    public async Task<decimal> GetPendingPaymentsAmountAsync()
    {
        var payments = await _db.Payments
            .Include(p => p.LineItems)
            .Include(p => p.History)
            .ToListAsync();
        return payments.Sum(p => p.Balance);
    }

    public async Task<decimal> GetTotalConcessionAsync(DateTime from, DateTime to)
    {
        var items = await _db.PaymentLineItems
            .Include(li => li.Payment)
            .Where(li => li.Payment.CreatedAt >= from && li.Payment.CreatedAt <= to)
            .ToListAsync();
        return items.Sum(li => li.ConcessionAmount);
    }

    public async Task<decimal> GetTotalSurchargeAsync(DateTime from, DateTime to)
    {
        var items = await _db.PaymentLineItems
            .Include(li => li.Payment)
            .Where(li => li.Payment.CreatedAt >= from && li.Payment.CreatedAt <= to)
            .ToListAsync();
        return items.Sum(li => li.SurchargeAmount);
    }
}
