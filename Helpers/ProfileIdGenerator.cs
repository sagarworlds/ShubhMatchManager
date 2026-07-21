using ShubhMatchManager.Data;

namespace ShubhMatchManager.Helpers;

public static class ProfileIdGenerator
{
    /// <summary>
    /// Generates the next ProfileId in format SM-M-0001 or SM-F-0001.
    /// Queries the DB for the highest existing sequence number for the given gender.
    /// </summary>
    public static async Task<string> GenerateAsync(AppDbContext db, Gender gender)
    {
        var prefix = gender == Gender.Male ? "SM-M-" : "SM-F-";

        // Get all ProfileIds for this gender and find the max sequence
        var existingIds = await db.Profiles
            .Where(p => p.Gender == gender && p.ProfileId.StartsWith(prefix))
            .Select(p => p.ProfileId)
            .ToListAsync();

        int maxSeq = 0;
        foreach (var id in existingIds)
        {
            if (id.Length > prefix.Length &&
                int.TryParse(id[prefix.Length..], out int seq))
            {
                if (seq > maxSeq) maxSeq = seq;
            }
        }

        return $"{prefix}{(maxSeq + 1):D4}";
    }
}
