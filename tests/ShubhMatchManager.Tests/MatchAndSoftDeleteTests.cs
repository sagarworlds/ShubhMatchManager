using ShubhMatchManager.Features.Matches;
using ShubhMatchManager.Features.Profiles;
using ShubhMatchManager.Models;
using ShubhMatchManager.Services;
using Xunit;

namespace ShubhMatchManager.Tests;

public class MatchAndSoftDeleteTests
{
    [Fact]
    public async Task UpdateStatusAsync_CannotSetOrClearMarriedWithoutMarriageInvariant()
    {
        using var dbEnv = new TestSqliteDb();
        await using (var db = dbEnv.Factory.CreateDbContext())
        {
            db.Profiles.AddRange(
                TestSqliteDb.MakeProfile("M0001", "Aarav", Gender.Male),
                TestSqliteDb.MakeProfile("F0001", "Priya", Gender.Female));
            await db.SaveChangesAsync();
        }

        var matchService = new MatchService(dbEnv.Factory);
        var match = await matchService.CreateManualMatchAsync(1, 2);

        // Cannot jump to Married via UpdateStatusAsync when no Marriage row exists
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            matchService.UpdateStatusAsync(match.Id, MatchStatus.Married));

        var afterBlocked = await matchService.GetByIdAsync(match.Id);
        Assert.Equal(MatchStatus.Suggested, afterBlocked!.Status);

        // SaveMarriageAsync creates Marriage and marks Status = Married
        await matchService.SaveMarriageAsync(match.Id, DateTime.Today, 5000m, 5000m, "Done", isCaseClosed: true);
        var married = await matchService.GetByIdAsync(match.Id);
        Assert.Equal(MatchStatus.Married, married!.Status);
        Assert.NotNull(married.Marriage);

        // Once Marriage exists, UpdateStatusAsync cannot flip status away from Married
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            matchService.UpdateStatusAsync(match.Id, MatchStatus.Accepted));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            matchService.UpdateStatusAsync(match.Id, MatchStatus.Rejected));

        var stillMarried = await matchService.GetByIdAsync(match.Id);
        Assert.Equal(MatchStatus.Married, stillMarried!.Status);
    }

    [Fact]
    public async Task SoftDeletingProfile_ExcludesMatchesAndMeetingsFromDashboardAndMatchQueries()
    {
        using var dbEnv = new TestSqliteDb();
        await using (var db = dbEnv.Factory.CreateDbContext())
        {
            var groom = TestSqliteDb.MakeProfile("M0001", "Vikram", Gender.Male);
            var bride1 = TestSqliteDb.MakeProfile("F0001", "Sneha", Gender.Female);
            var bride2 = TestSqliteDb.MakeProfile("F0002", "Neha", Gender.Female);
            db.Profiles.AddRange(groom, bride1, bride2);
            await db.SaveChangesAsync();

            var autoMatch = new MatchRecord
            {
                GroomProfileId = groom.Id,
                BrideProfileId = bride1.Id,
                CompatibilityScore = 80,
                Status = MatchStatus.Suggested,
                IsAutoMatch = true
            };
            var manualMatch = new MatchRecord
            {
                GroomProfileId = groom.Id,
                BrideProfileId = bride2.Id,
                CompatibilityScore = 75,
                Status = MatchStatus.Accepted,
                IsAutoMatch = false
            };
            db.MatchRecords.AddRange(autoMatch, manualMatch);
            await db.SaveChangesAsync();

            db.Meetings.Add(new Meeting
            {
                MatchRecordId = autoMatch.Id,
                MeetingDate = DateTime.Today.AddDays(2),
                Location = "Pune Cafe",
                Status = MeetingStatus.Scheduled
            });
            await db.SaveChangesAsync();
        }

        var reportService = new ReportService(dbEnv.Factory);
        var matchService = new MatchService(dbEnv.Factory);
        var profileService = new ProfileService(dbEnv.Factory, new FileStorageService());

        var beforeStats = await reportService.GetDashboardStatsAsync();
        Assert.Equal(1, beforeStats.AutoMatchesPending);
        Assert.Equal(2, beforeStats.ActiveMatches);
        Assert.Equal(1, beforeStats.UpcomingMeetings);
        Assert.Equal(2, (await matchService.GetAllAsync()).Count);
        Assert.Equal(1, await matchService.GetAutoMatchPendingCountAsync());

        // Soft-delete bride1 (who has the auto-match and scheduled meeting)
        await profileService.SoftDeleteAsync(2);

        var afterStats = await reportService.GetDashboardStatsAsync();
        Assert.Equal(0, afterStats.AutoMatchesPending);
        Assert.Equal(1, afterStats.ActiveMatches);
        Assert.Equal(0, afterStats.UpcomingMeetings);

        var remainingMatches = await matchService.GetAllAsync();
        Assert.Single(remainingMatches);
        Assert.Equal(3, remainingMatches[0].BrideProfileId);
        Assert.Equal(0, await matchService.GetAutoMatchPendingCountAsync());
        Assert.Single(await matchService.GetByProfileIdAsync(1));

        var listVm = new MatchListViewModel(matchService);
        await listVm.LoadCommand.ExecuteAsync(null);
        Assert.Single(listVm.AllMatches);
        Assert.Equal(0, listVm.AutoMatchCount);
    }
    // ── Issue #66: matches hidden by soft deletion still count for integrity ──

    [Fact]
    public async Task HiddenMatch_IsShownOnTheProfileSoItCanBeRemovedBeforeDeleting()
    {
        using var dbEnv = new TestSqliteDb();
        var (profileService, matchService, groomId) = await CreateCoupleWithDeletedBrideAsync(dbEnv);

        // Lists and counts keep hiding it (#62), but it still exists.
        Assert.Empty(await matchService.GetAllAsync());
        Assert.Empty(await matchService.GetByProfileIdAsync(groomId));
        Assert.True(await matchService.HasAnyMatchesAsync(groomId));

        var detail = new ProfileDetailViewModel(profileService, matchService, new PaymentService(dbEnv.Factory), new PdfExportService(), new PageDialogService())
        {
            ProfileId = groomId.ToString()
        };
        await detail.LoadProfileCommand.ExecuteAsync(null);

        var hidden = Assert.Single(detail.ProfileMatches);
        Assert.True(hidden.InvolvesDeletedProfile);

        // Nothing is cascaded: the delete stays blocked until the broker removes the match.
        await Assert.ThrowsAsync<InvalidOperationException>(() => profileService.DeleteAsync(groomId));
        await matchService.DeleteAsync(hidden.Id);
        await profileService.DeleteAsync(groomId);

        Assert.Null(await profileService.GetByIdAsync(groomId));
    }

    [Fact]
    public async Task ChangingGender_IsBlockedByMatchesWithSoftDeletedPartners()
    {
        using var dbEnv = new TestSqliteDb();
        var (profileService, matchService, groomId) = await CreateCoupleWithDeletedBrideAsync(dbEnv);

        var editor = new AddEditProfileViewModel(profileService, matchService, new PageDialogService()) { EditProfileId = groomId.ToString() };
        Assert.True(SpinWait.SpinUntil(() => editor.IsEditMode, TimeSpan.FromSeconds(5)), "Profile did not load.");
        editor.SelectedGenderIndex = (int)Gender.Female;

        var error = await Record.ExceptionAsync(() => editor.SaveCommand.ExecuteAsync(null));

        Assert.Equal(Gender.Male, (await profileService.GetByIdAsync(groomId))!.Gender);
        Assert.Null(error);
        Assert.Equal((int)Gender.Male, editor.SelectedGenderIndex);
    }

    private static async Task<(ProfileService Profiles, MatchService Matches, int GroomId)> CreateCoupleWithDeletedBrideAsync(TestSqliteDb dbEnv)
    {
        var profileService = new ProfileService(dbEnv.Factory, new NoFileStorage());
        var matchService = new MatchService(dbEnv.Factory);

        var groom = TestSqliteDb.MakeProfile("M0001", "Vikram", Gender.Male);
        var bride = TestSqliteDb.MakeProfile("F0001", "Sneha", Gender.Female);
        await using (var db = dbEnv.Factory.CreateDbContext())
        {
            db.Profiles.AddRange(groom, bride);
            await db.SaveChangesAsync();
        }

        await matchService.CreateManualMatchAsync(groom.Id, bride.Id);
        await profileService.SoftDeleteAsync(bride.Id);
        return (profileService, matchService, groom.Id);
    }

    // Headless tests have no app data directory; these tests only care about the database.
    internal sealed class NoFileStorage : IFileStorageService
    {
        public Task<string?> SavePhotoAsync(string sourceFilePath, string profileId) => Task.FromResult<string?>(null);
        public Task<string?> ImportPhotoAsync(string sourceFilePath, string profileId) => Task.FromResult<string?>(null);
        public Task DeleteUnreferencedPhotosAsync(string profileId, IEnumerable<string> keepPaths) => Task.CompletedTask;
        public Task<string?> SaveDocumentAsync(string sourceFilePath, string profileId, string fileName) => Task.FromResult<string?>(null);
        public Task DeleteProfileFilesAsync(string profileId) => Task.CompletedTask;
        public Task<bool> FileExistsAsync(string filePath) => Task.FromResult(false);
    }

}
