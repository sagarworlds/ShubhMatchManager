using ShubhMatchManager.Data;
using ShubhMatchManager.Models;

namespace ShubhMatchManager.Services;

public interface IPaymentService
{
    Task<Payment?> GetPaymentAsync(int profileId, PaymentSide side, int? matchRecordId = null);
    Task<List<Payment>> GetAllForProfileAsync(int profileId);
    Task<Payment> GetOrCreatePaymentAsync(int profileId, PaymentSide side, int? matchRecordId = null);
    Task AddPaymentHistoryAsync(int paymentId, decimal amount, PaymentMode mode, string? receipt, string? notes, DateTime? date = null);
    /// <param name="quantity">Number of units (e.g. 3 extra meetings)</param>
    /// <param name="paidAmount">Amount paid in this transaction; ADDED to the line item's running PaidAmount</param>
    /// <param name="customTitle">Override label (e.g. 'Extra Phone Follow-up') for broker-defined one-off charges</param>
    Task UpsertLineItemAsync(int paymentId, int feeCategoryId, decimal chargedAmount, int quantity,
        decimal paidAmount, string? notes, string? customTitle = null);
    Task<List<(Profile Profile, decimal Balance, PaymentSide Side)>> GetPendingPaymentsAsync();
    Task<decimal> GetTotalIncomeAsync(DateTime from, DateTime to);
    Task<decimal> GetTotalConcessionAsync(DateTime from, DateTime to);
    Task<decimal> GetTotalSurchargeAsync(DateTime from, DateTime to);
    Task<List<FeeCategory>> GetActiveFeeCategoriesAsync();
    Task<FeeCategory> CreateFeeCategoryAsync(string name, decimal defaultAmount,
        string? description = null, bool supportsQuantity = true, string? icon = null);
    Task UpdateFeeCategoryDefaultAsync(int id, decimal newDefault);
    Task DeleteFeeCategoryAsync(int id);
    Task UpdatePaymentHistoryAsync(int historyId, decimal amount, PaymentMode mode, string? receiptNumber, string? notes, DateTime date);
    Task DeletePaymentHistoryAsync(int historyId);
    Task DeleteLineItemAsync(int lineItemId);
}

public class PaymentService(IDbContextFactory<AppDbContext> factory) : IPaymentService
{
    private readonly IDbContextFactory<AppDbContext> _factory = factory;

    public async Task<Payment?> GetPaymentAsync(int profileId, PaymentSide side, int? matchRecordId = null)
    {
        await using var db = _factory.CreateDbContext();
        return await db.Payments
            .AsNoTracking()
            .Include(p => p.LineItems).ThenInclude(li => li.FeeCategory)
            .Include(p => p.History)
            .FirstOrDefaultAsync(p => p.ProfileId == profileId && p.Side == side);
    }

    public async Task<List<Payment>> GetAllForProfileAsync(int profileId)
    {
        await using var db = _factory.CreateDbContext();
        return await db.Payments
            .AsNoTracking()
            .Include(p => p.LineItems).ThenInclude(li => li.FeeCategory)
            .Include(p => p.History)
            .Where(p => p.ProfileId == profileId)
            .ToListAsync();
    }

    public async Task<Payment> GetOrCreatePaymentAsync(int profileId, PaymentSide side, int? matchRecordId = null)
    {
        await using var db = _factory.CreateDbContext();
        var existing = await GetPaymentAsync(profileId, side, matchRecordId);
        if (existing is not null) return existing;

        var payment = new Payment
        {
            ProfileId = profileId,
            Side = side,
            MatchRecordId = matchRecordId,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        db.Payments.Add(payment);
        await db.SaveChangesAsync();
        return payment;
    }

    public async Task AddPaymentHistoryAsync(int paymentId, decimal amount, PaymentMode mode,
        string? receipt, string? notes, DateTime? date = null)
    {
        await using var db = _factory.CreateDbContext();
        var history = new PaymentHistory
        {
            PaymentId = paymentId,
            Amount = amount,
            PaymentMode = mode,
            ReceiptNumber = receipt,
            Notes = notes,
            Date = date ?? DateTime.Today,
            CreatedAt = DateTime.UtcNow
        };
        db.PaymentHistories.Add(history);

        // Update payment timestamp
        var payment = await db.Payments.FindAsync(paymentId);
        if (payment is not null) payment.UpdatedAt = DateTime.UtcNow;

        await db.SaveChangesAsync();
    }

    public async Task UpsertLineItemAsync(int paymentId, int feeCategoryId,
        decimal chargedAmount, int quantity, decimal paidAmount, string? notes,
        string? customTitle = null)
    {
        await using var db = _factory.CreateDbContext();
        // Normalise blank titles to null so "no title" is a single, well-defined key.
        customTitle = string.IsNullOrWhiteSpace(customTitle) ? null : customTitle;

        // Match the title exactly (EF translates == with a null parameter to IS NULL).
        // Treating a null title as a wildcard would overwrite an unrelated custom-titled
        // line item of the same category.
        var existing = await db.PaymentLineItems
            .FirstOrDefaultAsync(li => li.PaymentId == paymentId && li.FeeCategoryId == feeCategoryId
                && li.CustomTitle == customTitle);

        if (existing is not null)
        {
            existing.ChargedAmount = chargedAmount;
            existing.Quantity = quantity;
            // paidAmount is the amount being paid NOW (the caller also appends the same
            // amount to PaymentHistory), so accumulate rather than overwrite. Otherwise
            // PaymentLineItem.BalanceDue drifts from Payment.Balance (derived from history).
            existing.PaidAmount += paidAmount;
            existing.Notes = notes;
            // NOTE: DefaultAmountSnapshot is NEVER updated after initial creation
        }
        else
        {
            // Snapshot the default unit price NOW — captured once, forever immutable
            var category = await db.FeeCategories.FindAsync(feeCategoryId);
            var snapshot = category?.DefaultAmount ?? 0;

            db.PaymentLineItems.Add(new PaymentLineItem
            {
                PaymentId = paymentId,
                FeeCategoryId = feeCategoryId,
                DefaultAmountSnapshot = snapshot,   // captured once, forever
                ChargedAmount = chargedAmount,
                Quantity = quantity,
                PaidAmount = paidAmount,
                CustomTitle = customTitle,
                Notes = notes
            });
        }
        await db.SaveChangesAsync();
    }

    public async Task<List<(Profile Profile, decimal Balance, PaymentSide Side)>> GetPendingPaymentsAsync()
    {
        await using var db = _factory.CreateDbContext();
        var payments = await db.Payments
            .Include(p => p.Profile)
            .Include(p => p.LineItems)
            .Include(p => p.History)
            .Where(p => !p.Profile.IsDeleted)
            .ToListAsync();

        return payments
            .Where(p => p.Balance > 0)
            .Select(p => (p.Profile, p.Balance, p.Side))
            .OrderByDescending(x => x.Balance)
            .ToList();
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

    public async Task<decimal> GetTotalIncomeAsync(DateTime from, DateTime to)
    {
        await using var db = _factory.CreateDbContext();
        return await db.PaymentHistories
            .Where(h => h.Date >= from && h.Date <= to)
            .SumAsync(h => h.Amount);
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

    public async Task<List<FeeCategory>> GetActiveFeeCategoriesAsync()
    {
        await using var db = _factory.CreateDbContext();
        return await db.FeeCategories
           .AsNoTracking()
           .Where(fc => fc.IsActive)
           .OrderBy(fc => fc.SortOrder)
           .ThenBy(fc => fc.Name)
           .ToListAsync();
    }

    public async Task<FeeCategory> CreateFeeCategoryAsync(string name, decimal defaultAmount,
        string? description = null, bool supportsQuantity = true, string? icon = null)
    {
        await using var db = _factory.CreateDbContext();
        var maxSort = await db.FeeCategories.MaxAsync(fc => (int?)fc.SortOrder) ?? 12;
        var cat = new FeeCategory
        {
            Name = name,
            DefaultAmount = defaultAmount,
            IsSystemCategory = false,
            IsActive = true,
            SupportsQuantity = supportsQuantity,
            SortOrder = maxSort + 1,
            Description = description,
            Icon = icon,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        db.FeeCategories.Add(cat);
        await db.SaveChangesAsync();
        return cat;
    }

    public async Task UpdateFeeCategoryDefaultAsync(int id, decimal newDefault)
    {
        await using var db = _factory.CreateDbContext();
        var cat = await db.FeeCategories.FindAsync(id);
        if (cat is null) return;
        // Only DefaultAmount is updated; existing PaymentLineItem snapshots are unchanged
        cat.DefaultAmount = newDefault;
        cat.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
    }

    public async Task DeleteFeeCategoryAsync(int id)
    {
        await using var db = _factory.CreateDbContext();
        var cat = await db.FeeCategories.FindAsync(id);
        if (cat is null || cat.IsSystemCategory) return;

        bool inUse = await db.PaymentLineItems.AnyAsync(li => li.FeeCategoryId == id);
        if (inUse)
        {
            // Soft delete — just deactivate
            cat.IsActive = false;
            cat.UpdatedAt = DateTime.UtcNow;
        }
        else
        {
            db.FeeCategories.Remove(cat);
        }
        await db.SaveChangesAsync();
    }

    public async Task UpdatePaymentHistoryAsync(int historyId, decimal amount, PaymentMode mode, string? receiptNumber, string? notes, DateTime date)
    {
        await using var db = _factory.CreateDbContext();
        var history = await db.PaymentHistories.FindAsync(historyId);
        if (history is null) return;

        history.Amount = amount;
        history.PaymentMode = mode;
        history.ReceiptNumber = receiptNumber;
        history.Notes = notes;
        history.Date = date;

        var payment = await db.Payments.FindAsync(history.PaymentId);
        if (payment is not null) payment.UpdatedAt = DateTime.UtcNow;

        await db.SaveChangesAsync();
    }

    public async Task DeletePaymentHistoryAsync(int historyId)
    {
        await using var db = _factory.CreateDbContext();
        var history = await db.PaymentHistories.FindAsync(historyId);
        if (history is null) return;

        int paymentId = history.PaymentId;
        db.PaymentHistories.Remove(history);

        var payment = await db.Payments.FindAsync(paymentId);
        if (payment is not null) payment.UpdatedAt = DateTime.UtcNow;

        await db.SaveChangesAsync();
    }

    public async Task DeleteLineItemAsync(int lineItemId)
    {
        await using var db = _factory.CreateDbContext();
        var lineItem = await db.PaymentLineItems.FindAsync(lineItemId);
        if (lineItem is null) return;

        int paymentId = lineItem.PaymentId;
        db.PaymentLineItems.Remove(lineItem);

        var payment = await db.Payments.FindAsync(paymentId);
        if (payment is not null) payment.UpdatedAt = DateTime.UtcNow;

        await db.SaveChangesAsync();
    }
}
