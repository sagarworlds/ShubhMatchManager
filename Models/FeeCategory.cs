using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ShubhMatchManager.Models;

public class FeeCategory
{
    [Key]
    public int Id { get; set; }

    [Required, MaxLength(100)]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// True for seeded categories. These cannot be deleted (only deactivated or renamed).
    /// The broker can add unlimited custom categories without any developer changes.
    /// </summary>
    public bool IsSystemCategory { get; set; } = false;

    /// <summary>
    /// Default unit price for this fee. Changing this ONLY affects new line items.
    /// Existing PaymentLineItem.DefaultAmountSnapshot values are never touched.
    /// </summary>
    public decimal DefaultAmount { get; set; } = 0;

    /// <summary>
    /// True if this fee category supports quantity > 1.
    /// e.g. "Extra Meeting × 3" makes sense, but "Registration Fee × 3" doesn't.
    /// </summary>
    public bool SupportsQuantity { get; set; } = false;

    public bool IsActive { get; set; } = true;

    public int SortOrder { get; set; } = 99;

    [MaxLength(300)]
    public string? Description { get; set; }

    /// <summary>
    /// Optional icon/emoji for display. E.g. "📞", "⭐", "🏠"
    /// </summary>
    [MaxLength(10)]
    public string? Icon { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    // Navigation
    public ICollection<PaymentLineItem> PaymentLineItems { get; set; } = [];

    // ── System category IDs (seeded) ──────────────────────────────────────
    // Core (always billed once per profile side)
    public const int RegistrationFeeId       = 1;
    public const int MatchingFeeId           = 2;
    public const int MeetingFeeId            = 3;
    public const int MarriageSuccessFeeId    = 4;

    // Quantity-based defaults (broker can modify or disable)
    public const int ExtraMeetingId          = 5;
    public const int HoroscopeMatchingId     = 6;
    public const int HomeVisitId             = 7;
    public const int PremiumMatchSearchId    = 8;
    public const int VipServiceId            = 9;
    public const int BackgroundVerifyId      = 10;
    public const int DocumentVerifyId        = 11;
    public const int MobileNumberFeeId       = 12;  // "Bride/Groom Personal Mobile No"

    [NotMapped]
    public string DisplayName => !string.IsNullOrWhiteSpace(Icon)
        ? $"{Icon} {Name}"
        : Name;
}
