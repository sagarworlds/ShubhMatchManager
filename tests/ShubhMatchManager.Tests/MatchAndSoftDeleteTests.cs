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
    // ── Issue #71: deleting a match says what goes with it ──

    [Fact]
    public async Task DeleteImpact_CountsExactlyWhatTheDeleteRemovesOrUnlinks()
    {
        using var dbEnv = new TestSqliteDb();
        var matchService = new MatchService(dbEnv.Factory);
        var (matchId, otherMatchId) = await CreateTwoMatchesAsync(dbEnv);

        Assert.Equal(new MatchDeleteImpact(Meetings: 2, HasMarriageRecord: true, LinkedPayments: 1, IsCaseClosed: false), await matchService.GetDeleteImpactAsync(matchId));
        Assert.Equal(new MatchDeleteImpact(Meetings: 1, HasMarriageRecord: false, LinkedPayments: 0, IsCaseClosed: false), await matchService.GetDeleteImpactAsync(otherMatchId));

        await matchService.DeleteAsync(matchId);

        await using var db = dbEnv.Factory.CreateDbContext();
        Assert.Equal(otherMatchId, Assert.Single(db.Meetings).MatchRecordId);
        Assert.Empty(db.Marriages);
        Assert.Null(Assert.Single(db.Payments).MatchRecordId);
        Assert.Single(db.PaymentLineItems);
        Assert.Single(db.PaymentHistories);
    }

    [Fact]
    public async Task DeletingAMatch_WarnsAboutEverythingItTakesWithIt()
    {
        using var dbEnv = new TestSqliteDb();
        var (matchId, _) = await CreateTwoMatchesAsync(dbEnv);

        var question = await AskToDeleteAsync(dbEnv, matchId);

        Assert.Equal(
            "Delete match?\n\n" +
            "This also permanently deletes:\n" +
            "• Meetings: 2\n" +
            "• The marriage record, with its date, final payments and remarks\n\n" +
            "Linked payments are kept with their receipts, but no longer linked to a match: 1",
            question);
    }

    [Fact]
    public async Task DeletingAMatchWithNothingAttached_AsksOnlyToDeleteTheMatch()
    {
        using var dbEnv = new TestSqliteDb();
        await CreateTwoMatchesAsync(dbEnv);
        var matchService = new MatchService(dbEnv.Factory);
        await using (var db = dbEnv.Factory.CreateDbContext())
        {
            db.Meetings.RemoveRange(db.Meetings);
            await db.SaveChangesAsync();
        }

        var bareMatch = (await matchService.GetAllAsync()).Single(m => m.Marriage is null);

        Assert.Equal("Delete match?", await AskToDeleteAsync(dbEnv, bareMatch.Id));
    }

    [Fact]
    public void EveryRecordThatPointsAtAMatch_IsCoveredByTheDeleteWarning()
    {
        using var dbEnv = new TestSqliteDb();
        using var db = dbEnv.Factory.CreateDbContext();

        var references = db.Model.FindEntityType(typeof(MatchRecord))!.GetReferencingForeignKeys()
            .Select(key => $"{key.DeclaringEntityType.ClrType.Name}:{key.DeleteBehavior}")
            .Order();

        // A new entry here needs a line in MatchDeleteImpact and in the delete confirmation.
        Assert.Equal(["Marriage:Cascade", "Meeting:Cascade", "Payment:SetNull"], references);
    }

    // ── A closed marriage case is kept ──

    [Fact]
    public async Task ClosedCase_CannotBeDeletedUntilItIsReopened()
    {
        using var dbEnv = new TestSqliteDb();
        var matchService = new MatchService(dbEnv.Factory);
        var (matchId, _) = await CreateTwoMatchesAsync(dbEnv);
        SetCaseClosed(dbEnv, true);

        Assert.True((await matchService.GetDeleteImpactAsync(matchId)).IsCaseClosed);
        await Assert.ThrowsAsync<ClosedCaseException>(() => matchService.DeleteAsync(matchId));

        await using (var db = dbEnv.Factory.CreateDbContext())
        {
            Assert.Equal(2, db.MatchRecords.Count());
            Assert.Single(db.Marriages);
            Assert.Equal(3, db.Meetings.Count());
            Assert.Equal(matchId, Assert.Single(db.Payments).MatchRecordId);
        }

        SetCaseClosed(dbEnv, false);
        await matchService.DeleteAsync(matchId);

        await using var after = dbEnv.Factory.CreateDbContext();
        Assert.Single(after.MatchRecords);
        Assert.Empty(after.Marriages);
    }

    [Fact]
    public async Task DeletingAClosedCaseMatch_SaysHowToReopenInsteadOfAsking()
    {
        using var dbEnv = new TestSqliteDb();
        var (matchId, _) = await CreateTwoMatchesAsync(dbEnv);
        SetCaseClosed(dbEnv, true);
        var dialogs = new LockedDialogTests.ScriptedDialogs();

        await TapDeleteAsync(dbEnv, matchId, dialogs);

        Assert.Empty(dialogs.Questions);
        Assert.Equal(
            "The marriage case is closed, so this match cannot be deleted. To delete it, tap Finalize Marriage, then Reopen Case.",
            Assert.Single(dialogs.Alerts));
        Assert.NotNull(await new MatchService(dbEnv.Factory).GetByIdAsync(matchId));
    }

    [Fact]
    public async Task ACaseClosedWhileTheQuestionIsOpen_StillKeepsTheMatch()
    {
        using var dbEnv = new TestSqliteDb();
        var (matchId, _) = await CreateTwoMatchesAsync(dbEnv);
        var dialogs = new LockedDialogTests.ScriptedDialogs { WhileOpen = () => SetCaseClosed(dbEnv, true) };

        await TapDeleteAsync(dbEnv, matchId, dialogs);

        Assert.Single(dialogs.Questions);
        Assert.Single(dialogs.Alerts);
        Assert.NotNull(await new MatchService(dbEnv.Factory).GetByIdAsync(matchId));
    }

    /// <summary>Closes or reopens the only marriage record in the database.</summary>
    private static void SetCaseClosed(TestSqliteDb dbEnv, bool closed)
    {
        using var db = dbEnv.Factory.CreateDbContext();
        db.Marriages.Single().IsCaseClosed = closed;
        db.SaveChanges();
    }

    private static async Task<string> AskToDeleteAsync(TestSqliteDb dbEnv, int matchId)
    {
        var dialogs = new LockedDialogTests.ScriptedDialogs();
        await TapDeleteAsync(dbEnv, matchId, dialogs);
        return Assert.Single(dialogs.Questions);
    }

    private static async Task TapDeleteAsync(TestSqliteDb dbEnv, int matchId, IDialogService dialogs)
    {
        var vm = new MatchDetailViewModel(new MatchService(dbEnv.Factory), dialogs, new AppLockNavigator()) { MatchIdStr = matchId.ToString() };
        await vm.LoadCommand.ExecuteAsync(null);

        await vm.DeleteMatchCommand.ExecuteAsync(null);
    }

    /// <summary>A match with two meetings, a marriage and a linked payment, and a second with one meeting.</summary>
    private static async Task<(int MatchId, int OtherMatchId)> CreateTwoMatchesAsync(TestSqliteDb dbEnv)
    {
        var matchService = new MatchService(dbEnv.Factory);
        var payments = new PaymentService(dbEnv.Factory);
        int groomId, matchId, otherMatchId;
        await using (var db = dbEnv.Factory.CreateDbContext())
        {
            var groom = TestSqliteDb.MakeProfile("M0001", "Groom", Gender.Male);
            var bride = TestSqliteDb.MakeProfile("F0001", "Bride", Gender.Female);
            var otherBride = TestSqliteDb.MakeProfile("F0002", "Other Bride", Gender.Female);
            db.Profiles.AddRange(groom, bride, otherBride);
            await db.SaveChangesAsync();
            var match = new MatchRecord { GroomProfileId = groom.Id, BrideProfileId = bride.Id };
            var other = new MatchRecord { GroomProfileId = groom.Id, BrideProfileId = otherBride.Id };
            db.MatchRecords.AddRange(match, other);
            await db.SaveChangesAsync();
            (groomId, matchId, otherMatchId) = (groom.Id, match.Id, other.Id);
        }

        await matchService.AddMeetingAsync(matchId, DateTime.Today.AddDays(1), "Pune");
        await matchService.AddMeetingAsync(matchId, DateTime.Today.AddDays(2), "Pune");
        await matchService.AddMeetingAsync(otherMatchId, DateTime.Today.AddDays(3), "Pune");
        await matchService.SaveMarriageAsync(matchId, DateTime.Today, 1000m, 2000m, "", isCaseClosed: false);

        var category = await payments.CreateFeeCategoryAsync("Test fee", 1000m);
        var payment = await payments.GetOrCreatePaymentAsync(groomId, PaymentSide.Groom, matchId);
        await payments.RecordPaymentAsync(payment.Id, category.Id, 1000m, 1, 500m, null, null, PaymentMode.Cash, null, DateTime.Today);
        return (matchId, otherMatchId);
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

        var detail = new ProfileDetailViewModel(profileService, matchService, new PaymentService(dbEnv.Factory), new PdfExportService(), new PageDialogService(), new AppLockNavigator())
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

        var editor = new AddEditProfileViewModel(profileService, matchService, new PageDialogService(), new AppLockNavigator()) { EditProfileId = groomId.ToString() };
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
