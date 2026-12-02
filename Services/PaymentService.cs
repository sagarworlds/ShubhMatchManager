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

public class PaymentService(AppDbContext db) : IPaymentService
{
    private readonly AppDbContext _db = db;

    public Task<Payment?> GetPaymentAsync(int profileId, PaymentSide side, int? matchRecordId = null)
    {
        return _db.Payments
            .AsNoTracking()
            .Include(p => p.LineItems).ThenInclude(li => li.FeeCategory)
            .Include(p => p.History)
            .FirstOrDefaultAsync(p => p.ProfileId == profileId && p.Side == side);
    }

    public Task<List<Payment>> GetAllForProfileAsync(int profileId) =>
        _db.Payments
            .AsNoTracking()
            .Include(p => p.LineItems).ThenInclude(li => li.FeeCategory)
            .Include(p => p.History)
            .Where(p => p.ProfileId == profileId)
            .ToListAsync();

    public async Task<Payment> GetOrCreatePaymentAsync(int profileId, PaymentSide side, int? matchRecordId = null)
    {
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
        _db.Payments.Add(payment);
        await _db.SaveChangesAsync();
        return payment;
    }

    public async Task AddPaymentHistoryAsync(int paymentId, decimal amount, PaymentMode mode,
        string? receipt, string? notes, DateTime? date = null)
    {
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
        _db.PaymentHistories.Add(history);

        // Update payment timestamp
        var payment = await _db.Payments.FindAsync(paymentId);
        if (payment is not null) payment.UpdatedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync();
    }

    public async Task UpsertLineItemAsync(int paymentId, int feeCategoryId,
        decimal chargedAmount, int quantity, decimal paidAmount, string? notes,
        string? customTitle = null)
    {
        // Normalise blank titles to null so "no title" is a single, well-defined key.
        customTitle = string.IsNullOrWhiteSpace(customTitle) ? null : customTitle;

        // Match the title exactly (EF translates == with a null parameter to IS NULL).
        // Treating a null title as a wildcard would overwrite an unrelated custom-titled
        // line item of the same category.
        var existing = await _db.PaymentLineItems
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
            var category = await _db.FeeCategories.FindAsync(feeCategoryId);
            var snapshot = category?.DefaultAmount ?? 0;

            _db.PaymentLineItems.Add(new PaymentLineItem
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
        await _db.SaveChangesAsync();
    }

    public async Task<List<(Profile Profile, decimal Balance, PaymentSide Side)>> GetPendingPaymentsAsync()
    {
        var payments = await _db.Payments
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
        var payments = await _db.Payments
            .Include(p => p.LineItems)
            .Include(p => p.History)
            .Where(p => !p.Profile.IsDeleted)
            .ToListAsync();
        return payments.Sum(p => p.Balance);
    }

    public async Task<decimal> GetTotalIncomeAsync(DateTime from, DateTime to)
    {
        return await _db.PaymentHistories
            .Where(h => h.Date >= from && h.Date <= to)
            .SumAsync(h => h.Amount);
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

    public Task<List<FeeCategory>> GetActiveFeeCategoriesAsync() =>
        _db.FeeCategories
           .AsNoTracking()
           .Where(fc => fc.IsActive)
           .OrderBy(fc => fc.SortOrder)
           .ThenBy(fc => fc.Name)
           .ToListAsync();

    public async Task<FeeCategory> CreateFeeCategoryAsync(string name, decimal defaultAmount,
        string? description = null, bool supportsQuantity = true, string? icon = null)
    {
        var maxSort = await _db.FeeCategories.MaxAsync(fc => (int?)fc.SortOrder) ?? 12;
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
        _db.FeeCategories.Add(cat);
        await _db.SaveChangesAsync();
        return cat;
    }

    public async Task UpdateFeeCategoryDefaultAsync(int id, decimal newDefault)
    {
        var cat = await _db.FeeCategories.FindAsync(id);
        if (cat is null) return;
        // Only DefaultAmount is updated; existing PaymentLineItem snapshots are unchanged
        cat.DefaultAmount = newDefault;
        cat.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
    }

    public async Task DeleteFeeCategoryAsync(int id)
    {
        var cat = await _db.FeeCategories.FindAsync(id);
        if (cat is null || cat.IsSystemCategory) return;

        bool inUse = await _db.PaymentLineItems.AnyAsync(li => li.FeeCategoryId == id);
        if (inUse)
        {
            // Soft delete — just deactivate
            cat.IsActive = false;
            cat.UpdatedAt = DateTime.UtcNow;
        }
        else
        {
            _db.FeeCategories.Remove(cat);
        }
        await _db.SaveChangesAsync();
    }

    public async Task UpdatePaymentHistoryAsync(int historyId, decimal amount, PaymentMode mode, string? receiptNumber, string? notes, DateTime date)
    {
        var history = await _db.PaymentHistories.FindAsync(historyId);
        if (history is null) return;

        history.Amount = amount;
        history.PaymentMode = mode;
        history.ReceiptNumber = receiptNumber;
        history.Notes = notes;
        history.Date = date;

        var payment = await _db.Payments.FindAsync(history.PaymentId);
        if (payment is not null) payment.UpdatedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync();
    }

    public async Task DeletePaymentHistoryAsync(int historyId)
    {
        var history = await _db.PaymentHistories.FindAsync(historyId);
        if (history is null) return;

        int paymentId = history.PaymentId;
        _db.PaymentHistories.Remove(history);

        var payment = await _db.Payments.FindAsync(paymentId);
        if (payment is not null) payment.UpdatedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync();
    }

    public async Task DeleteLineItemAsync(int lineItemId)
    {
        var lineItem = await _db.PaymentLineItems.FindAsync(lineItemId);
        if (lineItem is null) return;

        int paymentId = lineItem.PaymentId;
        _db.PaymentLineItems.Remove(lineItem);

        var payment = await _db.Payments.FindAsync(paymentId);
        if (payment is not null) payment.UpdatedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync();
    }
}
