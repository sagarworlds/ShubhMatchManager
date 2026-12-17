using ShubhMatchManager.Helpers;
using ShubhMatchManager.Models;
using ShubhMatchManager.Services;
using Xunit;

namespace ShubhMatchManager.Tests;

public class ProfileAndMatchEngineTests
{
    [Fact]
    public async Task ProfileService_SearchAndDeleteGuards_WorkAcrossFiltersAndSoftDelete()
    {
        using var dbEnv = new TestSqliteDb();
        var profileService = new ProfileService(dbEnv.Factory, new FileStorageService());
        var matchService = new MatchService(dbEnv.Factory);

        var p1 = TestSqliteDb.MakeProfile("M0001", "Aarav Deshmukh", Gender.Male, ageYears: 28);
        p1.City = "Pune";
        p1.AnnualSalary = 1200000m;

        var p2 = TestSqliteDb.MakeProfile("F0001", "Priya Kulkarni", Gender.Female, ageYears: 25);
        p2.City = "Mumbai";
        p2.AnnualSalary = 900000m;

        var p3 = TestSqliteDb.MakeProfile("F0002", "Meera Joshi", Gender.Female, ageYears: 34);
        p3.City = "Pune";
        p3.IsDeleted = true; // should never appear in search

        await using (var db = dbEnv.Factory.CreateDbContext())
        {
            db.Profiles.AddRange(p1, p2, p3);
            await db.SaveChangesAsync();
        }

        var puneFemales = await profileService.SearchAsync(new ProfileSearchFilters(Gender: Gender.Female, City: "Pune"));
        Assert.Empty(puneFemales); // p3 is soft-deleted

        var ageFiltered = await profileService.SearchAsync(new ProfileSearchFilters(Gender: Gender.Female, MinAge: 24, MaxAge: 26));
        Assert.Single(ageFiltered);
        Assert.Equal("Priya Kulkarni", ageFiltered[0].FullName);

        // Hard delete is blocked once a MatchRecord exists
        await matchService.CreateManualMatchAsync(p1.Id, p2.Id);
        await Assert.ThrowsAsync<InvalidOperationException>(() => profileService.DeleteAsync(p1.Id));
    }

    [Fact]
    public void MatchCompatibilityCalculator_HandlesEducationNullsAndScoringBounds()
    {
        var groom = TestSqliteDb.MakeProfile("M0001", "Groom", Gender.Male, ageYears: 28);
        groom.SubCaste = "96K";
        groom.Education = "Post Graduate (MBA)";

        var bride = TestSqliteDb.MakeProfile("F0001", "Bride", Gender.Female, ageYears: 26);
        bride.SubCaste = "96K";
        bride.Education = "Graduate (B.E./B.Tech.)";

        var strong = MatchCompatibilityCalculator.Calculate(groom, bride);
        Assert.InRange(strong.TotalScore, 85, 100);
        Assert.Equal(strong.Breakdown.Sum(b => b.Score), strong.TotalScore);

        var blankEduBride = TestSqliteDb.MakeProfile("F0002", "Bride2", Gender.Female, ageYears: 40);
        blankEduBride.Religion = "Other";
        blankEduBride.Caste = "Other";
        blankEduBride.City = "Nagpur";
        blankEduBride.State = "Delhi";
        blankEduBride.Education = null!;
        blankEduBride.MaritalStatus = MaritalStatus.Divorced;

        var weak = MatchCompatibilityCalculator.Calculate(groom, blankEduBride);
        Assert.True(weak.TotalScore < strong.TotalScore);
        Assert.Equal(0, weak.Breakdown.Single(b => b.Criterion == "Education").Score);
    }
}
