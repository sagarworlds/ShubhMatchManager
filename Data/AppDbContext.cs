using Microsoft.EntityFrameworkCore;
using ShubhMatchManager.Models;

namespace ShubhMatchManager.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    // ── DbSets ────────────────────────────────────────────────────────────
    public DbSet<Profile> Profiles => Set<Profile>();
    public DbSet<FeeCategory> FeeCategories => Set<FeeCategory>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<PaymentLineItem> PaymentLineItems => Set<PaymentLineItem>();
    public DbSet<PaymentHistory> PaymentHistories => Set<PaymentHistory>();
    public DbSet<MatchRecord> MatchRecords => Set<MatchRecord>();
    public DbSet<Meeting> Meetings => Set<Meeting>();
    public DbSet<Marriage> Marriages => Set<Marriage>();
    public DbSet<Document> Documents => Set<Document>();
    public DbSet<AppSettings> AppSettings => Set<AppSettings>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // ── Profile ───────────────────────────────────────────────────────
        modelBuilder.Entity<Profile>(e =>
        {
            e.HasIndex(p => p.ProfileId).IsUnique();
            e.HasIndex(p => p.Gender);
            e.HasIndex(p => p.Religion);
            e.HasIndex(p => p.City);
            e.HasIndex(p => p.IsActive);
            e.Property(p => p.AnnualSalary).HasColumnType("decimal(18,2)");
            e.Property(p => p.WeightKg).HasColumnType("decimal(5,2)");
        });

        // ── FeeCategory ───────────────────────────────────────────────────
        modelBuilder.Entity<FeeCategory>(e =>
        {
            e.Property(f => f.DefaultAmount).HasColumnType("decimal(18,2)");

            // Seed 12 default categories. Broker can add unlimited custom ones in Settings.
            // Changing DefaultAmount only affects new line items — existing snapshots are protected.
            e.HasData(
                // ── Core (billed once per profile side) ───────────────────────
                new FeeCategory
                {
                    Id = FeeCategory.RegistrationFeeId,
                    Name = "Registration Fee",
                    IsSystemCategory = true,
                    DefaultAmount = 500,
                    SupportsQuantity = false,
                    IsActive = true,
                    SortOrder = 1,
                    Icon = "📋",
                    Description = "One-time registration fee when a new profile is added",
                    CreatedAt = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                    UpdatedAt = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc)
                },
                new FeeCategory
                {
                    Id = FeeCategory.MatchingFeeId,
                    Name = "Matching Fee",
                    IsSystemCategory = true,
                    DefaultAmount = 2000,
                    SupportsQuantity = false,
                    IsActive = true,
                    SortOrder = 2,
                    Icon = "💑",
                    Description = "Fee charged when a match is proposed between two profiles",
                    CreatedAt = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                    UpdatedAt = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc)
                },
                new FeeCategory
                {
                    Id = FeeCategory.MeetingFeeId,
                    Name = "Meeting Fee",
                    IsSystemCategory = true,
                    DefaultAmount = 500,
                    SupportsQuantity = true,
                    IsActive = true,
                    SortOrder = 3,
                    Icon = "🤝",
                    Description = "Fee charged per family meeting arranged by the broker",
                    CreatedAt = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                    UpdatedAt = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc)
                },
                new FeeCategory
                {
                    Id = FeeCategory.MarriageSuccessFeeId,
                    Name = "Marriage Success Fee",
                    IsSystemCategory = true,
                    DefaultAmount = 10000,
                    SupportsQuantity = false,
                    IsActive = true,
                    SortOrder = 4,
                    Icon = "🎉",
                    Description = "Final fee charged on successful marriage finalization",
                    CreatedAt = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                    UpdatedAt = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc)
                },
                // ── Quantity-based defaults ─────────────────────────────────────
                new FeeCategory
                {
                    Id = FeeCategory.ExtraMeetingId,
                    Name = "Extra Meeting",
                    IsSystemCategory = true,
                    DefaultAmount = 500,
                    SupportsQuantity = true,
                    IsActive = true,
                    SortOrder = 5,
                    Icon = "📅",
                    Description = "Additional meetings beyond the standard included meetings",
                    CreatedAt = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                    UpdatedAt = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc)
                },
                new FeeCategory
                {
                    Id = FeeCategory.HoroscopeMatchingId,
                    Name = "Horoscope Matching",
                    IsSystemCategory = true,
                    DefaultAmount = 200,
                    SupportsQuantity = true,
                    IsActive = true,
                    SortOrder = 6,
                    Icon = "⭐",
                    Description = "Kundali / horoscope compatibility check fee",
                    CreatedAt = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                    UpdatedAt = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc)
                },
                new FeeCategory
                {
                    Id = FeeCategory.HomeVisitId,
                    Name = "Home Visit",
                    IsSystemCategory = true,
                    DefaultAmount = 1000,
                    SupportsQuantity = true,
                    IsActive = true,
                    SortOrder = 7,
                    Icon = "🏠",
                    Description = "Fee for broker visiting the family's home",
                    CreatedAt = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                    UpdatedAt = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc)
                },
                new FeeCategory
                {
                    Id = FeeCategory.PremiumMatchSearchId,
                    Name = "Premium Match Search",
                    IsSystemCategory = true,
                    DefaultAmount = 2000,
                    SupportsQuantity = false,
                    IsActive = true,
                    SortOrder = 8,
                    Icon = "🔍",
                    Description = "Dedicated deep search for compatible profiles",
                    CreatedAt = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                    UpdatedAt = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc)
                },
                new FeeCategory
                {
                    Id = FeeCategory.VipServiceId,
                    Name = "VIP Service",
                    IsSystemCategory = true,
                    DefaultAmount = 5000,
                    SupportsQuantity = false,
                    IsActive = true,
                    SortOrder = 9,
                    Icon = "👑",
                    Description = "Priority service with dedicated broker attention",
                    CreatedAt = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                    UpdatedAt = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc)
                },
                new FeeCategory
                {
                    Id = FeeCategory.BackgroundVerifyId,
                    Name = "Background Verification",
                    IsSystemCategory = true,
                    DefaultAmount = 1500,
                    SupportsQuantity = false,
                    IsActive = true,
                    SortOrder = 10,
                    Icon = "🔎",
                    Description = "Background check and verification of profile details",
                    CreatedAt = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                    UpdatedAt = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc)
                },
                new FeeCategory
                {
                    Id = FeeCategory.DocumentVerifyId,
                    Name = "Document Verification",
                    IsSystemCategory = true,
                    DefaultAmount = 500,
                    SupportsQuantity = false,
                    IsActive = true,
                    SortOrder = 11,
                    Icon = "📄",
                    Description = "Verification of educational/professional documents",
                    CreatedAt = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                    UpdatedAt = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc)
                },
                new FeeCategory
                {
                    Id = FeeCategory.MobileNumberFeeId,
                    Name = "Personal Mobile Number",
                    IsSystemCategory = true,
                    DefaultAmount = 200,
                    SupportsQuantity = false,
                    IsActive = true,
                    SortOrder = 12,
                    Icon = "📞",
                    Description = "Fee for sharing bride/groom's personal mobile number directly",
                    CreatedAt = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                    UpdatedAt = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc)
                }
            );
        });


        // ── Payment ───────────────────────────────────────────────────────
        modelBuilder.Entity<Payment>(e =>
        {
            e.HasOne(p => p.Profile)
             .WithMany(pr => pr.Payments)
             .HasForeignKey(p => p.ProfileId)
             .OnDelete(DeleteBehavior.Cascade);

            e.HasOne(p => p.MatchRecord)
             .WithMany(mr => mr.Payments)
             .HasForeignKey(p => p.MatchRecordId)
             .OnDelete(DeleteBehavior.SetNull);

            e.HasIndex(p => p.ProfileId);
        });

        // ── PaymentLineItem ───────────────────────────────────────────────
        modelBuilder.Entity<PaymentLineItem>(e =>
        {
            e.Property(li => li.DefaultAmountSnapshot).HasColumnType("decimal(18,2)");
            e.Property(li => li.ChargedAmount).HasColumnType("decimal(18,2)");
            e.Property(li => li.PaidAmount).HasColumnType("decimal(18,2)");

            e.HasOne(li => li.Payment)
             .WithMany(p => p.LineItems)
             .HasForeignKey(li => li.PaymentId)
             .OnDelete(DeleteBehavior.Cascade);

            e.HasOne(li => li.FeeCategory)
             .WithMany(fc => fc.PaymentLineItems)
             .HasForeignKey(li => li.FeeCategoryId)
             .OnDelete(DeleteBehavior.Restrict); // don't delete line items if category deactivated
        });

        // ── PaymentHistory ────────────────────────────────────────────────
        modelBuilder.Entity<PaymentHistory>(e =>
        {
            e.Property(h => h.Amount).HasColumnType("decimal(18,2)");

            e.HasOne(h => h.Payment)
             .WithMany(p => p.History)
             .HasForeignKey(h => h.PaymentId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        // ── MatchRecord ───────────────────────────────────────────────────
        modelBuilder.Entity<MatchRecord>(e =>
        {
            e.HasOne(m => m.GroomProfile)
             .WithMany()
             .HasForeignKey(m => m.GroomProfileId)
             .OnDelete(DeleteBehavior.Restrict);

            e.HasOne(m => m.BrideProfile)
             .WithMany()
             .HasForeignKey(m => m.BrideProfileId)
             .OnDelete(DeleteBehavior.Restrict);

            e.HasIndex(m => m.Status);
            e.HasIndex(m => new { m.GroomProfileId, m.BrideProfileId }).IsUnique();
        });

        // ── Meeting ───────────────────────────────────────────────────────
        modelBuilder.Entity<Meeting>(e =>
        {
            e.HasOne(m => m.MatchRecord)
             .WithMany(mr => mr.Meetings)
             .HasForeignKey(m => m.MatchRecordId)
             .OnDelete(DeleteBehavior.Cascade);

            e.HasIndex(m => m.MeetingDate);
        });

        // ── Marriage ──────────────────────────────────────────────────────
        modelBuilder.Entity<Marriage>(e =>
        {
            e.Property(m => m.FinalPaymentGroomSide).HasColumnType("decimal(18,2)");
            e.Property(m => m.FinalPaymentBrideSide).HasColumnType("decimal(18,2)");

            e.HasOne(m => m.MatchRecord)
             .WithOne(mr => mr.Marriage)
             .HasForeignKey<Marriage>(m => m.MatchRecordId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        // ── Document ──────────────────────────────────────────────────────
        modelBuilder.Entity<Document>(e =>
        {
            e.HasOne(d => d.Profile)
             .WithMany(p => p.Documents)
             .HasForeignKey(d => d.ProfileId)
             .OnDelete(DeleteBehavior.Cascade);

            e.HasIndex(d => d.ProfileId);
        });

        // ── AppSettings ───────────────────────────────────────────────────
        modelBuilder.Entity<AppSettings>(e =>
        {
            e.HasData(new AppSettings
            {
                Id = 1,
                BrokerName = string.Empty,
                BusinessName = "Shubh Match Manager",
                PreferredLanguage = "mr",
                ThemePreference = ThemePreference.System,
                IsPinEnabled = false,
                IsBiometricEnabled = false,
                CreatedAt = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                UpdatedAt = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc)
            });
        });
    }
}
