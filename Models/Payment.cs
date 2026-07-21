using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ShubhMatchManager.Models;

public class Payment
{
    [Key]
    public int Id { get; set; }

    public int ProfileId { get; set; }
    public Profile Profile { get; set; } = null!;

    public PaymentSide Side { get; set; }

    /// <summary>Optional: links this payment to a specific match</summary>
    public int? MatchRecordId { get; set; }
    public MatchRecord? MatchRecord { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    // Navigation
    public ICollection<PaymentLineItem> LineItems { get; set; } = [];
    public ICollection<PaymentHistory> History { get; set; } = [];

    // ── Computed (not stored) ─────────────────────────────────────────────
    [NotMapped]
    public decimal TotalCharged => LineItems.Sum(li => li.TotalCharged);

    [NotMapped]
    public decimal TotalPaid => History.Sum(h => h.Amount);

    [NotMapped]
    public decimal Balance => TotalCharged - TotalPaid;

    [NotMapped]
    public decimal TotalDefault => LineItems.Sum(li => li.TotalDefault);

    [NotMapped]
    public decimal TotalDefaultAmount => TotalDefault;

    [NotMapped]
    public decimal TotalConcession => LineItems.Sum(li => li.ConcessionAmount);

    [NotMapped]
    public decimal TotalSurcharge => LineItems.Sum(li => li.SurchargeAmount);

    [NotMapped]
    public bool HasVariance => TotalConcession > 0 || TotalSurcharge > 0;
}

public class PaymentLineItem
{
    [Key]
    public int Id { get; set; }

    public int PaymentId { get; set; }
    public Payment Payment { get; set; } = null!;

    public int FeeCategoryId { get; set; }
    public FeeCategory FeeCategory { get; set; } = null!;

    /// <summary>
    /// Snapshot of FeeCategory.DefaultAmount (unit price) at time of entry.
    /// NEVER updated after creation — protects history from future default changes.
    /// </summary>
    public decimal DefaultAmountSnapshot { get; set; }

    /// <summary>Unit price the broker decided to charge this profile</summary>
    public decimal ChargedAmount { get; set; }

    /// <summary>
    /// Number of units. Defaults to 1.
    /// Example: 3 × Extra Phone Follow-up × ₹500 = ₹1,500
    /// </summary>
    public int Quantity { get; set; } = 1;

    /// <summary>How much has been received so far for this entire line item (all units)</summary>
    public decimal PaidAmount { get; set; }

    /// <summary>Optional title override — used when broker types a fully custom charge name</summary>
    [MaxLength(200)]
    public string? CustomTitle { get; set; }

    [MaxLength(500)]
    public string? Notes { get; set; }

    // ── Display name: custom title overrides category name ─────────────
    [NotMapped]
    public string DisplayName => !string.IsNullOrWhiteSpace(CustomTitle)
        ? CustomTitle
        : FeeCategory?.Name ?? "Charge";

    // ── Totals (unit × quantity) ─────────────────────────────────────────
    [NotMapped]
    public decimal TotalCharged => ChargedAmount * Quantity;

    [NotMapped]
    public decimal TotalDefault => DefaultAmountSnapshot * Quantity;

    // ── Variance (on unit price, scaled by quantity) ─────────────────────
    [NotMapped]
    public decimal ConcessionAmountPerUnit =>
        ChargedAmount < DefaultAmountSnapshot ? DefaultAmountSnapshot - ChargedAmount : 0;

    [NotMapped]
    public decimal SurchargeAmountPerUnit =>
        ChargedAmount > DefaultAmountSnapshot ? ChargedAmount - DefaultAmountSnapshot : 0;

    /// <summary>Total concession across all units</summary>
    [NotMapped]
    public decimal ConcessionAmount => ConcessionAmountPerUnit * Quantity;

    /// <summary>Total surcharge across all units</summary>
    [NotMapped]
    public decimal SurchargeAmount => SurchargeAmountPerUnit * Quantity;

    [NotMapped]
    public VarianceType VarianceType => ChargedAmount < DefaultAmountSnapshot
        ? VarianceType.Concession
        : ChargedAmount > DefaultAmountSnapshot
            ? VarianceType.Surcharge
            : VarianceType.None;

    [NotMapped]
    public decimal VarianceAmount => ConcessionAmount > 0 ? ConcessionAmount : SurchargeAmount;

    [NotMapped]
    public decimal ConcessionPercent => DefaultAmountSnapshot > 0
        ? Math.Round(ConcessionAmountPerUnit / DefaultAmountSnapshot * 100, 1)
        : 0;

    /// <summary>Remaining amount to collect: TotalCharged − PaidAmount</summary>
    [NotMapped]
    public decimal BalanceDue => TotalCharged - PaidAmount;
}

public class PaymentHistory
{
    [Key]
    public int Id { get; set; }

    public int PaymentId { get; set; }
    public Payment Payment { get; set; } = null!;

    public DateTime Date { get; set; } = DateTime.Today;
    public decimal Amount { get; set; }
    public PaymentMode PaymentMode { get; set; } = PaymentMode.Cash;

    [MaxLength(50)]
    public string? ReceiptNumber { get; set; }

    [MaxLength(500)]
    public string? Notes { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
