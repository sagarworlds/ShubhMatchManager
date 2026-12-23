using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ShubhMatchManager.Models;

public class MatchRecord
{
    [Key]
    public int Id { get; set; }

    public int GroomProfileId { get; set; }
    public Profile GroomProfile { get; set; } = null!;

    public int BrideProfileId { get; set; }
    public Profile BrideProfile { get; set; } = null!;

    /// <summary>0–100 compatibility percentage</summary>
    public int CompatibilityScore { get; set; }

    /// <summary>JSON breakdown of individual scoring criteria</summary>
    [MaxLength(2000)]
    public string? CompatibilityBreakdown { get; set; }

    public MatchStatus Status { get; set; } = MatchStatus.Suggested;

    /// <summary>True if auto-match engine created this; false if broker created manually</summary>
    public bool IsAutoMatch { get; set; } = false;

    [MaxLength(2000)]
    public string BrokerNotes { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    // Navigation
    public ICollection<Meeting> Meetings { get; set; } = [];
    public Marriage? Marriage { get; set; }
    public ICollection<Payment> Payments { get; set; } = [];

    /// <summary>True when either side is a soft-deleted profile. Requires both profiles to be loaded.</summary>
    [NotMapped]
    public bool InvolvesDeletedProfile => GroomProfile?.IsDeleted == true || BrideProfile?.IsDeleted == true;

    [NotMapped]
    public string CompatibilityLabel => CompatibilityScore switch
    {
        >= 85 => "Excellent Match",
        >= 70 => "Very Good Match",
        >= 55 => "Good Match",
        >= 40 => "Fair Match",
        _ => "Low Compatibility"
    };
}

public class Meeting
{
    [Key]
    public int Id { get; set; }

    public int MatchRecordId { get; set; }
    public MatchRecord MatchRecord { get; set; } = null!;

    public DateTime MeetingDate { get; set; }

    [MaxLength(200)]
    public string Location { get; set; } = string.Empty;

    [MaxLength(1000)]
    public string Notes { get; set; } = string.Empty;

    public MeetingStatus Status { get; set; } = MeetingStatus.Scheduled;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class Marriage
{
    [Key]
    public int Id { get; set; }

    public int MatchRecordId { get; set; }
    public MatchRecord MatchRecord { get; set; } = null!;

    public DateTime MarriageDate { get; set; }

    public decimal FinalPaymentGroomSide { get; set; }
    public decimal FinalPaymentBrideSide { get; set; }

    [MaxLength(1000)]
    public string Remarks { get; set; } = string.Empty;

    public bool IsCaseClosed { get; set; } = false;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    [NotMapped]
    public decimal TotalFinalPayment => FinalPaymentGroomSide + FinalPaymentBrideSide;
}
