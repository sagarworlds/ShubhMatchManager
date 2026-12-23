using System.Text.Json;
using ShubhMatchManager.Data;
using ShubhMatchManager.Helpers;
using ShubhMatchManager.Models;

namespace ShubhMatchManager.Services;

public interface IMatchService
{
    Task<List<MatchRecord>> GetAllAsync(MatchStatus? status = null);
    Task<List<Marriage>> GetAllMarriagesAsync();
    Task<Marriage> SaveMarriageAsync(int matchRecordId, DateTime marriageDate, decimal groomFinalPayment, decimal brideFinalPayment, string remarks, bool isCaseClosed);
    /// <summary>
    /// Matches of a profile, newest first. Matches with a soft-deleted partner are left out, as in
    /// the lists and counts, unless <paramref name="includeDeletedPartners"/> is set. A profile's own
    /// screen sets it, so the broker can see and remove everything that still refers to the profile.
    /// </summary>
    Task<List<MatchRecord>> GetByProfileIdAsync(int profileId, bool includeDeletedPartners = false);
    /// <summary>
    /// True if any match record refers to the profile, including ones hidden by soft deletion.
    /// Use it for integrity rules, which must not depend on what the lists show.
    /// </summary>
    Task<bool> HasAnyMatchesAsync(int profileId);
    Task<MatchRecord?> GetByIdAsync(int id);
    Task<MatchRecord> CreateManualMatchAsync(int groomProfileId, int brideProfileId, string notes = "");
    Task UpdateStatusAsync(int id, MatchStatus newStatus, string? notes = null);
    /// <summary>Saves the broker notes of a match. Throws InvalidOperationException if the match does not exist.</summary>
    Task UpdateNotesAsync(int id, string notes);
    /// <summary>Persists a new Scheduled meeting for the match and returns it. Throws InvalidOperationException if the match does not exist.</summary>
    Task<Meeting> AddMeetingAsync(int matchId, DateTime meetingDate, string location, string notes = "");
    /// <summary>
    /// Removes a match. Its meetings and marriage record are deleted with it; payments linked to it
    /// are kept and unlinked. Use <see cref="GetDeleteImpactAsync"/> to tell the user beforehand.
    /// Throws <see cref="ClosedCaseException"/>, changing nothing, while the marriage case is closed.
    /// </summary>
    Task<string> DeleteAsync(int id);
    /// <summary>
    /// Counts what <see cref="DeleteAsync"/> would take with it or unlink, and says whether a closed
    /// case forbids it. Changes nothing.
    /// </summary>
    Task<MatchDeleteImpact> GetDeleteImpactAsync(int id);
    Task<int> GetAutoMatchPendingCountAsync();
    Task RunAutoMatchForProfileAsync(int profileId);
    Task<List<(Profile Candidate, CompatibilityResult Score)>> FindMatchesForProfileAsync(int profileId);
}

/// <summary>What deleting a match affects besides the match itself.</summary>
/// <param name="Meetings">Meetings deleted with the match.</param>
/// <param name="HasMarriageRecord">True when a marriage record is deleted with the match.</param>
/// <param name="LinkedPayments">Payments that are kept but unlinked.</param>
/// <param name="IsCaseClosed">True when the marriage case is closed, so the match cannot be deleted.</param>
public record MatchDeleteImpact(int Meetings, bool HasMarriageRecord, int LinkedPayments, bool IsCaseClosed);

/// <summary>A match was not deleted because its marriage case is closed. Reopening the case allows it.</summary>
public sealed class ClosedCaseException(int matchId)
    : InvalidOperationException($"Match {matchId} has a closed marriage case. Reopen the case before deleting the match.");

public record CompatibilityResult(int TotalScore, List<MatchCompatibilityCalculator.CriterionScore> Breakdown);

public class MatchService(IDbContextFactory<AppDbContext> factory) : IMatchService
{
    private readonly IDbContextFactory<AppDbContext> _factory = factory;

    public async Task<List<MatchRecord>> GetAllAsync(MatchStatus? status = null)
    {
        await using var db = _factory.CreateDbContext();
        var q = db.MatchRecords
            .AsNoTracking()
            .Include(m => m.GroomProfile)
            .Include(m => m.BrideProfile)
            .Include(m => m.Meetings)
            .Include(m => m.Marriage)
            .Where(m => !m.GroomProfile.IsDeleted && !m.BrideProfile.IsDeleted);

        if (status.HasValue) q = q.Where(m => m.Status == status.Value);
        return await q.OrderByDescending(m => m.CreatedAt).ToListAsync();
    }

    public async Task<List<Marriage>> GetAllMarriagesAsync()
    {
        await using var db = _factory.CreateDbContext();
        return await db.Marriages
            .AsNoTracking()
            .Include(m => m.MatchRecord)
                .ThenInclude(mr => mr.GroomProfile)
            .Include(m => m.MatchRecord)
                .ThenInclude(mr => mr.BrideProfile)
            .OrderByDescending(m => m.MarriageDate)
            .ToListAsync();
    }

    public async Task<Marriage> SaveMarriageAsync(
        int matchRecordId,
        DateTime marriageDate,
        decimal groomFinalPayment,
        decimal brideFinalPayment,
        string remarks,
        bool isCaseClosed)
    {
        if (groomFinalPayment < 0)
            throw new ArgumentOutOfRangeException(nameof(groomFinalPayment), "Payment cannot be negative.");
        if (brideFinalPayment < 0)
            throw new ArgumentOutOfRangeException(nameof(brideFinalPayment), "Payment cannot be negative.");

        await using var db = _factory.CreateDbContext();
        var match = await db.MatchRecords
            .Include(m => m.Marriage)
            .FirstOrDefaultAsync(m => m.Id == matchRecordId)
            ?? throw new InvalidOperationException("Match record not found.");

        var now = DateTime.UtcNow;
        if (match.Marriage is null)
        {
            match.Marriage = new Marriage
            {
                MatchRecordId = matchRecordId,
                MarriageDate = marriageDate,
                FinalPaymentGroomSide = groomFinalPayment,
                FinalPaymentBrideSide = brideFinalPayment,
                Remarks = remarks ?? string.Empty,
                IsCaseClosed = isCaseClosed,
                CreatedAt = now,
                UpdatedAt = now
            };
        }
        else
        {
            match.Marriage.MarriageDate = marriageDate;
            match.Marriage.FinalPaymentGroomSide = groomFinalPayment;
            match.Marriage.FinalPaymentBrideSide = brideFinalPayment;
            match.Marriage.Remarks = remarks ?? string.Empty;
            match.Marriage.IsCaseClosed = isCaseClosed;
            match.Marriage.UpdatedAt = now;
        }

        match.Status = MatchStatus.Married;
        match.UpdatedAt = now;
        await db.SaveChangesAsync();
        return match.Marriage;
    }

    public async Task<List<MatchRecord>> GetByProfileIdAsync(int profileId, bool includeDeletedPartners = false)
    {
        await using var db = _factory.CreateDbContext();
        var q = db.MatchRecords
            .AsNoTracking()
            .Include(m => m.GroomProfile)
            .Include(m => m.BrideProfile)
            .Include(m => m.Meetings)
            .Where(m => m.GroomProfileId == profileId || m.BrideProfileId == profileId);

        if (!includeDeletedPartners) q = q.Where(m => !m.GroomProfile.IsDeleted && !m.BrideProfile.IsDeleted);

        return await q.OrderByDescending(m => m.CreatedAt).ToListAsync();
    }

    public async Task<bool> HasAnyMatchesAsync(int profileId)
    {
        await using var db = _factory.CreateDbContext();
        return await db.MatchRecords.AnyAsync(m => m.GroomProfileId == profileId || m.BrideProfileId == profileId);
    }

    public async Task<MatchRecord?> GetByIdAsync(int id)
    {
        await using var db = _factory.CreateDbContext();
        return await db.MatchRecords
            .AsNoTracking()
            .Include(m => m.GroomProfile)
            .Include(m => m.BrideProfile)
            .Include(m => m.Meetings)
            .Include(m => m.Marriage)
            .FirstOrDefaultAsync(m => m.Id == id);
    }

    public async Task<MatchRecord> CreateManualMatchAsync(int groomProfileId, int brideProfileId, string notes = "")
    {
        await using var db = _factory.CreateDbContext();
        // Soft-deleted profiles are treated as non-existent (they only have IsDeleted set,
        // IsActive stays true), so they must not be matched.
        var groom = await db.Profiles.FindAsync(groomProfileId);
        if (groom is null || groom.IsDeleted)
            throw new InvalidOperationException("Groom profile not found");
        var bride = await db.Profiles.FindAsync(brideProfileId);
        if (bride is null || bride.IsDeleted)
            throw new InvalidOperationException("Bride profile not found");

        // Roles are directional: scoring and the unique (Groom, Bride) index assume
        // groom is Male and bride is Female. Reject swapped/same-gender pairs instead of
        // storing a record that auto-match could later duplicate in reverse.
        if (groom.Gender != Gender.Male || bride.Gender != Gender.Female)
            throw new InvalidOperationException(
                "A match requires a male groom profile and a female bride profile");

        // Check if match already exists
        var existing = await db.MatchRecords.FirstOrDefaultAsync(m =>
            m.GroomProfileId == groomProfileId && m.BrideProfileId == brideProfileId);
        if (existing is not null) return existing;

        var result = MatchCompatibilityCalculator.Calculate(groom, bride);
        var breakdown = JsonSerializer.Serialize(result.Breakdown);

        var match = new MatchRecord
        {
            GroomProfileId = groomProfileId,
            BrideProfileId = brideProfileId,
            CompatibilityScore = result.TotalScore,
            CompatibilityBreakdown = breakdown,
            Status = MatchStatus.Suggested,
            IsAutoMatch = false,
            BrokerNotes = notes,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };

        db.MatchRecords.Add(match);
        await db.SaveChangesAsync();
        return match;
    }

    public async Task UpdateStatusAsync(int id, MatchStatus newStatus, string? notes = null)
    {
        await using var db = _factory.CreateDbContext();
        var match = await db.MatchRecords
            .Include(m => m.Marriage)
            .FirstOrDefaultAsync(m => m.Id == id)
            ?? throw new InvalidOperationException("Match not found");

        if (newStatus == MatchStatus.Married && match.Marriage is null)
            throw new InvalidOperationException(
                "Cannot set match status to Married without a Marriage record. Use Finalize Marriage instead.");

        if (match.Marriage is not null && newStatus != MatchStatus.Married)
            throw new InvalidOperationException(
                "Cannot change status of a match that already has a Marriage record.");

        match.Status = newStatus;
        match.UpdatedAt = DateTime.UtcNow;

        if (!string.IsNullOrWhiteSpace(notes))
            match.BrokerNotes = notes;

        await db.SaveChangesAsync();
    }

    public async Task UpdateNotesAsync(int id, string notes)
    {
        await using var db = _factory.CreateDbContext();
        var match = await db.MatchRecords.FindAsync(id)
            ?? throw new InvalidOperationException("Match not found");
        match.BrokerNotes = notes ?? string.Empty;
        match.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
    }

    public async Task<Meeting> AddMeetingAsync(int matchId, DateTime meetingDate, string location, string notes = "")
    {
        await using var db = _factory.CreateDbContext();
        var match = await db.MatchRecords.FindAsync(matchId)
            ?? throw new InvalidOperationException("Match not found");

        var meeting = new Meeting
        {
            MatchRecordId = matchId,
            MeetingDate = meetingDate,
            Location = location.Trim(),
            Notes = notes,
            Status = MeetingStatus.Scheduled,
            CreatedAt = DateTime.UtcNow
        };
        db.Meetings.Add(meeting);
        match.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return meeting;
    }

    public async Task<MatchDeleteImpact> GetDeleteImpactAsync(int id)
    {
        await using var db = _factory.CreateDbContext();
        // Null when the match has no marriage record.
        var caseClosed = await db.Marriages
            .Where(m => m.MatchRecordId == id)
            .Select(m => (bool?)m.IsCaseClosed)
            .FirstOrDefaultAsync();
        return new MatchDeleteImpact(
            await db.Meetings.CountAsync(m => m.MatchRecordId == id),
            caseClosed is not null,
            await db.Payments.CountAsync(p => p.MatchRecordId == id),
            caseClosed == true);
    }

    public async Task<string> DeleteAsync(int id)
    {
        await using var db = _factory.CreateDbContext();
        var match = await db.MatchRecords.FindAsync(id);
        if (match is null) return "Match not found";
        // A closed case is the record of a completed marriage and its final payments, which the
        // cascade would erase. Enforced here so that no screen can get around it.
        if (await db.Marriages.AnyAsync(m => m.MatchRecordId == id && m.IsCaseClosed))
            throw new ClosedCaseException(id);
        db.MatchRecords.Remove(match);
        await db.SaveChangesAsync();
        return "Deleted";
    }

    /// <summary>Count of auto-matches with Suggested status (pending broker review)</summary>
    public async Task<int> GetAutoMatchPendingCountAsync()
    {
        await using var db = _factory.CreateDbContext();
        return await db.MatchRecords
            .Where(m => m.IsAutoMatch
                     && m.Status == MatchStatus.Suggested
                     && !m.GroomProfile.IsDeleted
                     && !m.BrideProfile.IsDeleted)
            .CountAsync();
    }

    /// <summary>
    /// Runs auto-match for a given profile against all active profiles of the opposite gender.
    /// Creates/updates MatchRecord entries for pairs scoring >= threshold.
    /// </summary>
    public async Task RunAutoMatchForProfileAsync(int profileId)
    {
        await using var db = _factory.CreateDbContext();
        var profile = await db.Profiles.FindAsync(profileId);
        if (profile is null || !profile.IsActive || profile.IsDeleted) return;

        var oppositeGender = profile.Gender == Gender.Male ? Gender.Female : Gender.Male;
        var candidates = await db.Profiles
            .Where(p => p.Gender == oppositeGender && p.IsActive && !p.IsDeleted)
            .ToListAsync();

        foreach (var candidate in candidates)
        {
            // Determine groom/bride
            var groomProfile = profile.Gender == Gender.Male ? profile : candidate;
            var brideProfile = profile.Gender == Gender.Female ? profile : candidate;

            // Skip if already a non-auto match exists
            var existing = await db.MatchRecords.FirstOrDefaultAsync(m =>
                m.GroomProfileId == groomProfile.Id && m.BrideProfileId == brideProfile.Id);

            if (existing is not null && !existing.IsAutoMatch) continue;

            var result = MatchCompatibilityCalculator.Calculate(groomProfile, brideProfile);
            var breakdownJson = JsonSerializer.Serialize(result.Breakdown);

            if (existing is not null)
            {
                // Update score of existing auto-match
                existing.CompatibilityScore = result.TotalScore;
                existing.CompatibilityBreakdown = breakdownJson;
                existing.UpdatedAt = DateTime.UtcNow;
            }
            else if (result.TotalScore >= Constants.AutoMatchMinScore)
            {
                db.MatchRecords.Add(new MatchRecord
                {
                    GroomProfileId = groomProfile.Id,
                    BrideProfileId = brideProfile.Id,
                    CompatibilityScore = result.TotalScore,
                    CompatibilityBreakdown = breakdownJson,
                    Status = MatchStatus.Suggested,
                    IsAutoMatch = true,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                });
            }
        }

        await db.SaveChangesAsync();
    }

    /// <summary>Returns ranked match candidates for a given profile with compatibility scores</summary>
    public async Task<List<(Profile Candidate, CompatibilityResult Score)>> FindMatchesForProfileAsync(int profileId)
    {
        await using var db = _factory.CreateDbContext();
        var profile = await db.Profiles.FindAsync(profileId);
        if (profile is null || profile.IsDeleted) return [];

        var oppositeGender = profile.Gender == Gender.Male ? Gender.Female : Gender.Male;
        var candidates = await db.Profiles
            .Where(p => p.Gender == oppositeGender && p.IsActive && !p.IsDeleted)
            .ToListAsync();

        var results = candidates
            .Select(c =>
            {
                var groom = profile.Gender == Gender.Male ? profile : c;
                var bride = profile.Gender == Gender.Female ? profile : c;
                var calc = MatchCompatibilityCalculator.Calculate(groom, bride);
                return (c, new CompatibilityResult(calc.TotalScore, calc.Breakdown));
            })
            .Where(r => r.Item2.TotalScore >= Constants.AutoMatchMinScore)
            .OrderByDescending(r => r.Item2.TotalScore)
            .ToList();

        return results;
    }
}
