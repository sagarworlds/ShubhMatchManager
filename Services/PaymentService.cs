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
    /// <summary>
    /// Validates and records a payment atomically: upserts the line item AND appends the
    /// PaymentHistory row in a single SaveChanges so the two can never diverge.
    /// Throws <see cref="ArgumentOutOfRangeException"/> for negative amounts / quantity &lt; 1 and
    /// <see cref="InvalidOperationException"/> if the line item would be overpaid.
    /// </summary>
    Task RecordPaymentAsync(int paymentId, int feeCategoryId, decimal chargedAmount, int quantity,
        decimal paidAmount, string? notes, string? customTitle, PaymentMode mode, string? receipt, DateTime? date);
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
    private readonly SemaphoreSlim _paymentLock = new(1, 1);

    public async Task<Payment?> GetPaymentAsync(int profileId, PaymentSide side, int? matchRecordId = null)
    {
        await using var db = _factory.CreateDbContext();
        var query = db.Payments
            .AsNoTracking()
            .Include(p => p.LineItems).ThenInclude(li => li.FeeCategory)
            .Include(p => p.History)
            .Where(p => p.ProfileId == profileId && p.Side == side);

        // Only narrow by match when one is given; callers without a match keep the old
        // "any payment of this profile/side" behaviour.
        if (matchRecordId.HasValue)
            query = query.Where(p => p.MatchRecordId == matchRecordId);

        return await query.FirstOrDefaultAsync();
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
        await _paymentLock.WaitAsync();
        try
        {
            await using var db = _factory.CreateDbContext();
            var query = db.Payments
                .AsNoTracking()
                .Include(p => p.LineItems).ThenInclude(li => li.FeeCategory)
                .Include(p => p.History)
                .Where(p => p.ProfileId == profileId && p.Side == side);

            if (matchRecordId.HasValue)
                query = query.Where(p => p.MatchRecordId == matchRecordId);

            var existing = await query.FirstOrDefaultAsync();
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
        finally
        {
            _paymentLock.Release();
        }
    }

    public async Task AddPaymentHistoryAsync(int paymentId, decimal amount, PaymentMode mode,
        string? receipt, string? notes, DateTime? date = null)
    {
        if (amount <= 0)
            throw new ArgumentOutOfRangeException(nameof(amount), "Payment amount must be greater than zero.");

        await _paymentLock.WaitAsync();
        try
        {
            await using var db = _factory.CreateDbContext();
            var payment = await db.Payments
                .Include(p => p.LineItems)
                .Include(p => p.History)
                .FirstOrDefaultAsync(p => p.Id == paymentId)
                ?? throw new InvalidOperationException("Payment record not found.");

            var totalCharged = payment.LineItems.Sum(li => li.TotalCharged);
            var newTotalPaid = payment.History.Sum(h => h.Amount) + amount;
            if (newTotalPaid > totalCharged)
                throw new InvalidOperationException(
                    $"Total paid (₹{newTotalPaid:N0}) cannot exceed total charged (₹{totalCharged:N0}).");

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
            // EF fix-up adds history to the tracked payment.History list when PaymentId matches;
            // guard against adding a second duplicate reference before reconciling.
            if (!payment.History.Contains(history))
                payment.History.Add(history);
            payment.UpdatedAt = DateTime.UtcNow;

            ReconcileLineItemPaidAmounts(payment);
            await db.SaveChangesAsync();
        }
        finally
        {
            _paymentLock.Release();
        }
    }

    public async Task UpsertLineItemAsync(int paymentId, int feeCategoryId,
        decimal chargedAmount, int quantity, decimal paidAmount, string? notes,
        string? customTitle = null)
    {
        await using var db = _factory.CreateDbContext();
        await ApplyLineItemAsync(db, paymentId, feeCategoryId, chargedAmount, quantity, paidAmount, notes, customTitle, allowMergeExisting: true);
        await db.SaveChangesAsync();
    }

    public async Task RecordPaymentAsync(int paymentId, int feeCategoryId, decimal chargedAmount, int quantity,
        decimal paidAmount, string? notes, string? customTitle, PaymentMode mode, string? receipt, DateTime? date)
    {
        await using var db = _factory.CreateDbContext();
        await ApplyLineItemAsync(db, paymentId, feeCategoryId, chargedAmount, quantity, paidAmount, notes, customTitle, allowMergeExisting: false);

        if (paidAmount > 0)
        {
            db.PaymentHistories.Add(new PaymentHistory
            {
                PaymentId = paymentId,
                Amount = paidAmount,
                PaymentMode = mode,
                ReceiptNumber = receipt,
                Notes = notes,
                Date = date ?? DateTime.Today,
                CreatedAt = DateTime.UtcNow
            });
            var payment = await db.Payments.FindAsync(paymentId);
            if (payment is not null) payment.UpdatedAt = DateTime.UtcNow;
        }

        // One SaveChanges = one transaction: line item PaidAmount and history stay in sync.
        await db.SaveChangesAsync();
    }

    /// <summary>Validates the inputs and stages the line-item insert/update on <paramref name="db"/> (does not save).</summary>
    private static async Task ApplyLineItemAsync(AppDbContext db, int paymentId, int feeCategoryId,
        decimal chargedAmount, int quantity, decimal paidAmount, string? notes, string? customTitle, bool allowMergeExisting)
    {
        if (chargedAmount < 0)
            throw new ArgumentOutOfRangeException(nameof(chargedAmount), "Charged amount cannot be negative.");
        if (paidAmount < 0)
            throw new ArgumentOutOfRangeException(nameof(paidAmount), "Paid amount cannot be negative.");
        if (quantity < 1)
            throw new ArgumentOutOfRangeException(nameof(quantity), "Quantity must be at least 1.");

        // Normalise blank titles to null so "no title" is a single, well-defined key.
        customTitle = string.IsNullOrWhiteSpace(customTitle) ? null : customTitle;

        PaymentLineItem? existing = allowMergeExisting
            ? await db.PaymentLineItems.FirstOrDefaultAsync(li =>
                li.PaymentId == paymentId && li.FeeCategoryId == feeCategoryId && li.CustomTitle == customTitle)
            : null;

        // Reject overpayment BEFORE touching any tracked entity.
        var resultingPaid = (existing?.PaidAmount ?? 0) + paidAmount;
        if (resultingPaid > chargedAmount * quantity)
            throw new InvalidOperationException(
                $"Paid amount (₹{resultingPaid:N0}) cannot exceed the total charged (₹{chargedAmount * quantity:N0}).");

        if (existing is not null)
        {
            existing.ChargedAmount = chargedAmount;
            existing.Quantity = quantity;
            existing.PaidAmount += paidAmount;
            existing.Notes = notes;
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
        return payments.Where(p => p.Balance > 0).Sum(p => p.Balance);
    }

    public async Task<decimal> GetTotalIncomeAsync(DateTime from, DateTime to)
    {
        await using var db = _factory.CreateDbContext();
        // EF Core's SQLite provider cannot translate SUM over decimal (stored as TEXT), so
        // load only the amounts and sum on the client. Range stays inclusive (callers pass an
        // end-of-period instant); AddTicks(1) makes it half-open without losing the last tick.
        var exclusiveEnd = to == DateTime.MaxValue ? to : to.AddTicks(1);
        var amounts = await db.PaymentHistories
            .AsNoTracking()
            .Where(h => h.Date >= from && h.Date < exclusiveEnd)
            .Select(h => h.Amount)
            .ToListAsync();
        return amounts.Sum();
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
        if (amount <= 0)
            throw new ArgumentOutOfRangeException(nameof(amount), "Payment amount must be greater than zero.");

        await using var db = _factory.CreateDbContext();
        var history = await db.PaymentHistories.FindAsync(historyId);
        if (history is null) return;

        var payment = await db.Payments
            .Include(p => p.LineItems)
            .Include(p => p.History)
            .FirstOrDefaultAsync(p => p.Id == history.PaymentId);
        if (payment is null) return;

        var totalCharged = payment.LineItems.Sum(li => li.TotalCharged);
        var otherPaid = payment.History.Where(h => h.Id != historyId).Sum(h => h.Amount);
        if (otherPaid + amount > totalCharged)
            throw new InvalidOperationException(
                $"Updated total paid (₹{otherPaid + amount:N0}) cannot exceed total charged (₹{totalCharged:N0}).");

        history.Amount = amount;
        history.PaymentMode = mode;
        history.ReceiptNumber = receiptNumber;
        history.Notes = notes;
        history.Date = date;
        payment.UpdatedAt = DateTime.UtcNow;

        ReconcileLineItemPaidAmounts(payment);
        await db.SaveChangesAsync();
    }

    public async Task DeletePaymentHistoryAsync(int historyId)
    {
        await using var db = _factory.CreateDbContext();
        var history = await db.PaymentHistories.FindAsync(historyId);
        if (history is null) return;

        var payment = await db.Payments
            .Include(p => p.LineItems)
            .Include(p => p.History)
            .FirstOrDefaultAsync(p => p.Id == history.PaymentId);

        db.PaymentHistories.Remove(history);
        if (payment is not null)
        {
            payment.History.Remove(history);
            payment.UpdatedAt = DateTime.UtcNow;
            ReconcileLineItemPaidAmounts(payment);
        }

        await db.SaveChangesAsync();
    }

    public async Task DeleteLineItemAsync(int lineItemId)
    {
        await using var db = _factory.CreateDbContext();
        var lineItem = await db.PaymentLineItems.FindAsync(lineItemId);
        if (lineItem is null) return;

        var payment = await db.Payments
            .Include(p => p.LineItems)
            .Include(p => p.History)
            .FirstOrDefaultAsync(p => p.Id == lineItem.PaymentId);

        if (payment is not null)
        {
            var remainingCharged = payment.LineItems.Where(li => li.Id != lineItemId).Sum(li => li.TotalCharged);
            var totalPaid = payment.History.Sum(h => h.Amount);
            if (remainingCharged < totalPaid)
                throw new InvalidOperationException(
                    "Cannot remove this charge while recorded receipts exceed the remaining total. Delete or reduce the payment receipts first.");

            payment.LineItems.Remove(lineItem);
            payment.UpdatedAt = DateTime.UtcNow;
            ReconcileLineItemPaidAmounts(payment);
        }

        db.PaymentLineItems.Remove(lineItem);
        await db.SaveChangesAsync();
    }

    private static void ReconcileLineItemPaidAmounts(Payment payment)
    {
        decimal remainingToAllocate = payment.History.Sum(h => h.Amount);
        foreach (var item in payment.LineItems.OrderBy(li => li.Id))
        {
            decimal alloc = Math.Min(item.TotalCharged, Math.Max(0m, remainingToAllocate));
            item.PaidAmount = alloc;
            remainingToAllocate -= alloc;
        }
    }
}
