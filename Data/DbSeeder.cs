using ShubhMatchManager.Models;

namespace ShubhMatchManager.Data;

public static class DbSeeder
{
    public static void SeedDummyData(AppDbContext db)
    {
        // Don't seed if there's already data
        if (db.Profiles.Any()) return;

        var now = DateTime.UtcNow;

        // --- Profiles ---
        var male1 = new Profile { ProfileId = "M1001", FullName = "Rahul Sharma", Gender = Gender.Male, DateOfBirth = new DateTime(1994, 5, 10), HeightCm = 175, WeightKg = 70, MaritalStatus = MaritalStatus.NeverMarried, Religion = "Hindu", Caste = "Brahmin", MotherTongue = "Marathi", Education = "B.E. Computer Science", Occupation = "Software Engineer", AnnualSalary = 1200000, City = "Pune", State = "Maharashtra", MobileNumber = "9876543210", IsActive = true, CreatedAt = now.AddDays(-10), UpdatedAt = now };
        var male2 = new Profile { ProfileId = "M1002", FullName = "Amit Patil", Gender = Gender.Male, DateOfBirth = new DateTime(1992, 8, 22), HeightCm = 180, WeightKg = 78, MaritalStatus = MaritalStatus.NeverMarried, Religion = "Hindu", Caste = "Maratha", MotherTongue = "Marathi", Education = "MBA", Occupation = "Business Owner", AnnualSalary = 2000000, City = "Mumbai", State = "Maharashtra", MobileNumber = "9876543211", IsActive = true, CreatedAt = now.AddDays(-5), UpdatedAt = now };
        var male3 = new Profile { ProfileId = "M1003", FullName = "Vikram Singh", Gender = Gender.Male, DateOfBirth = new DateTime(1990, 1, 15), HeightCm = 172, WeightKg = 68, MaritalStatus = MaritalStatus.Divorced, Religion = "Hindu", Caste = "Rajput", MotherTongue = "Hindi", Education = "B.Com", Occupation = "Bank Manager", AnnualSalary = 900000, City = "Nagpur", State = "Maharashtra", MobileNumber = "9876543212", IsActive = true, CreatedAt = now.AddDays(-2), UpdatedAt = now };

        var female1 = new Profile { ProfileId = "F1001", FullName = "Priya Kadam", Gender = Gender.Female, DateOfBirth = new DateTime(1996, 2, 14), HeightCm = 162, WeightKg = 55, MaritalStatus = MaritalStatus.NeverMarried, Religion = "Hindu", Caste = "Maratha", MotherTongue = "Marathi", Education = "MBBS", Occupation = "Doctor", AnnualSalary = 1500000, City = "Pune", State = "Maharashtra", MobileNumber = "9876543213", IsActive = true, CreatedAt = now.AddDays(-8), UpdatedAt = now };
        var female2 = new Profile { ProfileId = "F1002", FullName = "Sneha Joshi", Gender = Gender.Female, DateOfBirth = new DateTime(1995, 11, 5), HeightCm = 165, WeightKg = 58, MaritalStatus = MaritalStatus.NeverMarried, Religion = "Hindu", Caste = "Brahmin", MotherTongue = "Marathi", Education = "MBA", Occupation = "HR Manager", AnnualSalary = 800000, City = "Nashik", State = "Maharashtra", MobileNumber = "9876543214", IsActive = true, CreatedAt = now.AddDays(-3), UpdatedAt = now };
        var female3 = new Profile { ProfileId = "F1003", FullName = "Neha Verma", Gender = Gender.Female, DateOfBirth = new DateTime(1993, 7, 30), HeightCm = 160, WeightKg = 52, MaritalStatus = MaritalStatus.NeverMarried, Religion = "Hindu", Caste = "Khatri", MotherTongue = "Hindi", Education = "M.Sc", Occupation = "Teacher", AnnualSalary = 450000, City = "Mumbai", State = "Maharashtra", MobileNumber = "9876543215", IsActive = true, CreatedAt = now.AddDays(-1), UpdatedAt = now };

        db.Profiles.AddRange(male1, male2, male3, female1, female2, female3);
        db.SaveChanges();

        // --- Matches ---
        var match1 = new MatchRecord
        {
            GroomProfileId = male1.Id,
            BrideProfileId = female2.Id,
            Status = MatchStatus.Suggested,
            CreatedAt = now.AddDays(-2),
            UpdatedAt = now
        };
        var match2 = new MatchRecord
        {
            GroomProfileId = male2.Id,
            BrideProfileId = female1.Id,
            Status = MatchStatus.MeetingDone,
            CreatedAt = now.AddDays(-4),
            UpdatedAt = now
        };
        db.MatchRecords.AddRange(match1, match2);
        db.SaveChanges();

        // --- Meetings ---
        var meeting = new Meeting
        {
            MatchRecordId = match2.Id,
            MeetingDate = now.AddDays(-1),
            Location = "Hotel Taj, Mumbai",
            Status = MeetingStatus.Completed,
            Notes = "Both families liked each other. Moving forward.",
            CreatedAt = now.AddDays(-2)
        };
        db.Meetings.Add(meeting);

        // --- Payments ---
        var payment1 = new Payment
        {
            ProfileId = male1.Id,
            Side = PaymentSide.Groom,
            CreatedAt = male1.CreatedAt,
            UpdatedAt = male1.CreatedAt,
            LineItems = new List<PaymentLineItem>
            {
                new PaymentLineItem { FeeCategoryId = FeeCategory.RegistrationFeeId, DefaultAmountSnapshot = 500, ChargedAmount = 500, Quantity = 1, PaidAmount = 500 }
            },
            History = new List<PaymentHistory>
            {
                new PaymentHistory { Amount = 500, PaymentMode = PaymentMode.UPI, Date = male1.CreatedAt, CreatedAt = male1.CreatedAt }
            }
        };

        var payment2 = new Payment
        {
            ProfileId = female1.Id,
            Side = PaymentSide.Bride,
            CreatedAt = female1.CreatedAt,
            UpdatedAt = female1.CreatedAt,
            LineItems = new List<PaymentLineItem>
            {
                new PaymentLineItem { FeeCategoryId = FeeCategory.RegistrationFeeId, DefaultAmountSnapshot = 500, ChargedAmount = 500, Quantity = 1, PaidAmount = 250 }
            },
            History = new List<PaymentHistory>
            {
                new PaymentHistory { Amount = 250, PaymentMode = PaymentMode.Cash, Date = female1.CreatedAt, CreatedAt = female1.CreatedAt }
            }
        };

        var payment3 = new Payment
        {
            ProfileId = male2.Id,
            Side = PaymentSide.Groom,
            CreatedAt = male2.CreatedAt,
            UpdatedAt = male2.CreatedAt,
            LineItems = new List<PaymentLineItem>
            {
                new PaymentLineItem { FeeCategoryId = FeeCategory.PremiumMatchSearchId, DefaultAmountSnapshot = 2000, ChargedAmount = 2000, Quantity = 1, PaidAmount = 2000 }
            },
            History = new List<PaymentHistory>
            {
                new PaymentHistory { Amount = 2000, PaymentMode = PaymentMode.Bank, Date = male2.CreatedAt, CreatedAt = male2.CreatedAt, ReceiptNumber = "HDFC123456" }
            }
        };

        db.Payments.AddRange(payment1, payment2, payment3);
        db.SaveChanges();
    }
}
