using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ShubhMatchManager.Models;

public class Profile
{
    [Key]
    public int Id { get; set; }

    /// <summary>Formatted display ID, e.g. SM-M-0001 or SM-F-0001</summary>
    [MaxLength(20)]
    public string ProfileId { get; set; } = string.Empty;

    public Gender Gender { get; set; }

    // ── Personal ──────────────────────────────────────────────────────────
    [Required, MaxLength(100)]
    public string FullName { get; set; } = string.Empty;

    public DateTime DateOfBirth { get; set; }

    /// <summary>Age in completed calendar years as of today.</summary>
    [NotMapped]
    public int Age => CalculateAge(DateOfBirth, DateTime.Today);

    /// <summary>
    /// Calendar age: year difference, minus one if the birthday has not occurred yet in
    /// <paramref name="today"/>'s year. Unlike dividing days by 365.25 this is exact around
    /// birthdays and leap years, and matches the <c>today.AddYears(-n)</c> bounds used by the
    /// search age filter.
    /// </summary>
    public static int CalculateAge(DateTime dateOfBirth, DateTime today)
    {
        var age = today.Year - dateOfBirth.Year;
        // AddYears maps Feb 29 to Feb 28 in non-leap years, consistent with the search filter.
        if (dateOfBirth.Date > today.Date.AddYears(-age)) age--;
        return age;
    }

    /// <summary>Height in cm</summary>
    public int? HeightCm { get; set; }

    /// <summary>Weight in kg</summary>
    public decimal? WeightKg { get; set; }

    public MaritalStatus MaritalStatus { get; set; } = MaritalStatus.NeverMarried;

    // ── Social ────────────────────────────────────────────────────────────
    [MaxLength(50)]
    public string Religion { get; set; } = string.Empty;

    [MaxLength(50)]
    public string Caste { get; set; } = string.Empty;

    [MaxLength(50)]
    public string SubCaste { get; set; } = string.Empty;

    [MaxLength(50)]
    public string MotherTongue { get; set; } = string.Empty;

    // ── Professional ──────────────────────────────────────────────────────
    [MaxLength(100)]
    public string Education { get; set; } = string.Empty;

    [MaxLength(100)]
    public string Occupation { get; set; } = string.Empty;

    public decimal? AnnualSalary { get; set; }

    [MaxLength(500)]
    public string BusinessDetails { get; set; } = string.Empty;

    // ── Location ──────────────────────────────────────────────────────────
    [MaxLength(100)]
    public string City { get; set; } = string.Empty;

    [MaxLength(100)]
    public string State { get; set; } = string.Empty;

    [MaxLength(500)]
    public string Address { get; set; } = string.Empty;

    // ── Contact ───────────────────────────────────────────────────────────
    [MaxLength(20)]
    public string MobileNumber { get; set; } = string.Empty;

    [MaxLength(20)]
    public string ParentContact { get; set; } = string.Empty;

    // ── Media ─────────────────────────────────────────────────────────────
    [MaxLength(500)]
    public string? PhotoPath { get; set; }

    [MaxLength(4000)]
    public string? PhotoGalleryJson { get; set; }

    [MaxLength(500)]
    public string? HoroscopePath { get; set; }

    // ── Preferences ───────────────────────────────────────────────────────
    [MaxLength(1000)]
    public string Expectations { get; set; } = string.Empty;

    [MaxLength(1000)]
    public string Notes { get; set; } = string.Empty;

    // ── Flags ─────────────────────────────────────────────────────────────
    public bool IsActive { get; set; } = true;
    public bool IsFavorite { get; set; } = false;
    public bool IsDeleted { get; set; } = false;

    // ── Audit ─────────────────────────────────────────────────────────────
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    // ── Navigation ────────────────────────────────────────────────────────
    public ICollection<Payment> Payments { get; set; } = [];
    public ICollection<Document> Documents { get; set; } = [];

    [NotMapped]
    public string HeightFormatted
    {
        get
        {
            if (!HeightCm.HasValue) return "-";
            int totalInches = (int)Math.Round(HeightCm.Value / 2.54);
            return $"{totalInches / 12}'{totalInches % 12}\" ({HeightCm} cm)";
        }
    }

    [NotMapped]
    public string DisplayName => $"{FullName} ({ProfileId})";

    [NotMapped]
    public string AgeDisplay => $"{Age} yrs";

    [NotMapped]
    public string ProfileSubtitle => $"{ProfileId} | Age: {Age} yrs | {City}";

    [NotMapped]
    public List<string> AllPhotos
    {
        get
        {
            var list = new List<string>();
            if (!string.IsNullOrWhiteSpace(PhotoPath)) list.Add(PhotoPath);
            if (!string.IsNullOrWhiteSpace(PhotoGalleryJson))
            {
                try
                {
                    var extras = System.Text.Json.JsonSerializer.Deserialize<List<string>>(PhotoGalleryJson);
                    if (extras != null)
                    {
                        foreach (var p in extras)
                        {
                            if (!string.IsNullOrWhiteSpace(p) && !list.Contains(p))
                                list.Add(p);
                        }
                    }
                }
                catch { }
            }
            return list;
        }
    }
}
