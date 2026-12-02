using System.Text.Json;
using ShubhMatchManager.Data;
using ShubhMatchManager.Helpers;
using ShubhMatchManager.Models;

namespace ShubhMatchManager.Services;

public interface IMatchService
{
    Task<List<MatchRecord>> GetAllAsync(MatchStatus? status = null);
    Task<List<MatchRecord>> GetByProfileIdAsync(int profileId);
    Task<MatchRecord?> GetByIdAsync(int id);
    Task<MatchRecord> CreateManualMatchAsync(int groomProfileId, int brideProfileId, string notes = "");
    Task UpdateStatusAsync(int id, MatchStatus newStatus, string? notes = null);
    /// <summary>Saves the broker notes of a match. Throws InvalidOperationException if the match does not exist.</summary>
    Task UpdateNotesAsync(int id, string notes);
    /// <summary>Persists a new Scheduled meeting for the match and returns it. Throws InvalidOperationException if the match does not exist.</summary>
    Task<Meeting> AddMeetingAsync(int matchId, DateTime meetingDate, string location, string notes = "");
    Task<string> DeleteAsync(int id);
    Task<int> GetAutoMatchPendingCountAsync();
    Task RunAutoMatchForProfileAsync(int profileId);
    Task<List<(Profile Candidate, CompatibilityResult Score)>> FindMatchesForProfileAsync(int profileId);
}

public record CompatibilityResult(int TotalScore, List<MatchCompatibilityCalculator.CriterionScore> Breakdown);

public class MatchService(AppDbContext db) : IMatchService
{
    private readonly AppDbContext _db = db;

    public Task<List<MatchRecord>> GetAllAsync(MatchStatus? status = null)
    {
        var q = _db.MatchRecords
            .AsNoTracking()
            .Include(m => m.GroomProfile)
            .Include(m => m.BrideProfile)
            .Include(m => m.Meetings)
            .Include(m => m.Marriage)
            .AsQueryable();

        if (status.HasValue) q = q.Where(m => m.Status == status.Value);
        return q.OrderByDescending(m => m.CreatedAt).ToListAsync();
    }

    public Task<List<MatchRecord>> GetByProfileIdAsync(int profileId) =>
        _db.MatchRecords
            .AsNoTracking()
            .Include(m => m.GroomProfile)
            .Include(m => m.BrideProfile)
            .Include(m => m.Meetings)
            .Where(m => m.GroomProfileId == profileId || m.BrideProfileId == profileId)
            .OrderByDescending(m => m.CreatedAt)
            .ToListAsync();

    public Task<MatchRecord?> GetByIdAsync(int id) =>
        _db.MatchRecords
            .AsNoTracking()
            .Include(m => m.GroomProfile)
            .Include(m => m.BrideProfile)
            .Include(m => m.Meetings)
            .Include(m => m.Marriage)
            .FirstOrDefaultAsync(m => m.Id == id);

    public async Task<MatchRecord> CreateManualMatchAsync(int groomProfileId, int brideProfileId, string notes = "")
    {
        // Soft-deleted profiles are treated as non-existent (they only have IsDeleted set,
        // IsActive stays true), so they must not be matched.
        var groom = await _db.Profiles.FindAsync(groomProfileId);
        if (groom is null || groom.IsDeleted)
            throw new InvalidOperationException("Groom profile not found");
        var bride = await _db.Profiles.FindAsync(brideProfileId);
        if (bride is null || bride.IsDeleted)
            throw new InvalidOperationException("Bride profile not found");

        // Roles are directional: scoring and the unique (Groom, Bride) index assume
        // groom is Male and bride is Female. Reject swapped/same-gender pairs instead of
        // storing a record that auto-match could later duplicate in reverse.
        if (groom.Gender != Gender.Male || bride.Gender != Gender.Female)
            throw new InvalidOperationException(
                "A match requires a male groom profile and a female bride profile");

        // Check if match already exists
        var existing = await _db.MatchRecords.FirstOrDefaultAsync(m =>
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

        _db.MatchRecords.Add(match);
        await _db.SaveChangesAsync();
        return match;
    }

    public async Task UpdateStatusAsync(int id, MatchStatus newStatus, string? notes = null)
    {
        var match = await _db.MatchRecords.FindAsync(id)
            ?? throw new InvalidOperationException("Match not found");

        match.Status = newStatus;
        match.UpdatedAt = DateTime.UtcNow;

        if (!string.IsNullOrWhiteSpace(notes))
            match.BrokerNotes = notes;

        await _db.SaveChangesAsync();
    }

    public async Task UpdateNotesAsync(int id, string notes)
    {
        var match = await _db.MatchRecords.FindAsync(id)
            ?? throw new InvalidOperationException("Match not found");
        match.BrokerNotes = notes ?? string.Empty;
        match.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
    }

    public async Task<Meeting> AddMeetingAsync(int matchId, DateTime meetingDate, string location, string notes = "")
    {
        var match = await _db.MatchRecords.FindAsync(matchId)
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
        _db.Meetings.Add(meeting);
        match.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return meeting;
    }

    public async Task<string> DeleteAsync(int id)
    {
        var match = await _db.MatchRecords.FindAsync(id);
        if (match is null) return "Match not found";
        _db.MatchRecords.Remove(match);
        await _db.SaveChangesAsync();
        return "Deleted";
    }

    /// <summary>Count of auto-matches with Suggested status (pending broker review)</summary>
    public Task<int> GetAutoMatchPendingCountAsync() =>
        _db.MatchRecords
            .Where(m => m.IsAutoMatch && m.Status == MatchStatus.Suggested)
            .CountAsync();

    /// <summary>
    /// Runs auto-match for a given profile against all active profiles of the opposite gender.
    /// Creates/updates MatchRecord entries for pairs scoring >= threshold.
    /// </summary>
    public async Task RunAutoMatchForProfileAsync(int profileId)
    {
        var profile = await _db.Profiles.FindAsync(profileId);
        if (profile is null || !profile.IsActive || profile.IsDeleted) return;

        var oppositeGender = profile.Gender == Gender.Male ? Gender.Female : Gender.Male;
        var candidates = await _db.Profiles
            .Where(p => p.Gender == oppositeGender && p.IsActive && !p.IsDeleted)
            .ToListAsync();

        foreach (var candidate in candidates)
        {
            // Determine groom/bride
            var groomProfile = profile.Gender == Gender.Male ? profile : candidate;
            var brideProfile = profile.Gender == Gender.Female ? profile : candidate;

            // Skip if already a non-auto match exists
            var existing = await _db.MatchRecords.FirstOrDefaultAsync(m =>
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
                _db.MatchRecords.Add(new MatchRecord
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

        await _db.SaveChangesAsync();
    }

    /// <summary>Returns ranked match candidates for a given profile with compatibility scores</summary>
    public async Task<List<(Profile Candidate, CompatibilityResult Score)>> FindMatchesForProfileAsync(int profileId)
    {
        var profile = await _db.Profiles.FindAsync(profileId);
        if (profile is null || profile.IsDeleted) return [];

        var oppositeGender = profile.Gender == Gender.Male ? Gender.Female : Gender.Male;
        var candidates = await _db.Profiles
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
