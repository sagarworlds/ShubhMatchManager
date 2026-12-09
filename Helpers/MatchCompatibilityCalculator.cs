using ShubhMatchManager.Models;

namespace ShubhMatchManager.Helpers;

/// <summary>
/// Calculates a compatibility score (0–100) between a groom and bride profile.
/// Each criterion is weighted and produces a breakdown for display.
/// </summary>
public static class MatchCompatibilityCalculator
{
    public record CriterionScore(string Criterion, int Score, int MaxScore, string Reason);

    public record CompatibilityResult(int TotalScore, List<CriterionScore> Breakdown);

    public static CompatibilityResult Calculate(Profile groom, Profile bride)
    {
        var breakdown = new List<CriterionScore>();

        // ── Religion (25 pts) ─────────────────────────────────────────────
        var religionScore = ScoreExactMatch(groom.Religion, bride.Religion, 25,
            "Religion", "Same religion", "Different religion");
        breakdown.Add(religionScore);

        // ── Caste (20 pts) ────────────────────────────────────────────────
        var casteScore = ScoreExactMatch(groom.Caste, bride.Caste, 20,
            "Caste", "Same caste", "Different caste");
        breakdown.Add(casteScore);

        // ── Location (15 pts) ─────────────────────────────────────────────
        int locationPts;
        string locationReason;
        if (!string.IsNullOrWhiteSpace(groom.City) &&
            string.Equals(groom.City, bride.City, StringComparison.OrdinalIgnoreCase))
        {
            locationPts = 15;
            locationReason = $"Same city ({groom.City})";
        }
        else if (!string.IsNullOrWhiteSpace(groom.State) &&
                 string.Equals(groom.State, bride.State, StringComparison.OrdinalIgnoreCase))
        {
            locationPts = 8;
            locationReason = $"Same state ({groom.State})";
        }
        else
        {
            locationPts = 0;
            locationReason = "Different state";
        }
        breakdown.Add(new CriterionScore("Location", locationPts, 15, locationReason));

        // ── Age Compatibility (15 pts) ────────────────────────────────────
        int ageDiff = Math.Abs(groom.Age - bride.Age);
        int agePts;
        string ageReason;
        if (ageDiff <= 3)
        {
            agePts = 15;
            ageReason = $"{ageDiff} year(s) age difference";
        }
        else if (ageDiff <= 5)
        {
            agePts = 10;
            ageReason = $"{ageDiff} year(s) age difference";
        }
        else if (ageDiff <= 7)
        {
            agePts = 5;
            ageReason = $"{ageDiff} year(s) age difference";
        }
        else
        {
            agePts = 0;
            ageReason = $"{ageDiff} year(s) age difference (too large)";
        }
        breakdown.Add(new CriterionScore("Age", agePts, 15, ageReason));

        // ── Education (10 pts) ────────────────────────────────────────────
        int groomEduRank = Constants.GetEducationRank(groom.Education);
        int brideEduRank = Constants.GetEducationRank(bride.Education);
        int eduPts;
        string eduReason;
        if (groomEduRank == 0 || brideEduRank == 0)
        {
            eduPts = 0;
            eduReason = "Education level not specified";
        }
        else
        {
            int eduDiff = Math.Abs(groomEduRank - brideEduRank);
            eduPts = eduDiff == 0 ? 10 : eduDiff == 1 ? 5 : 0;
            eduReason = eduDiff == 0 ? "Same education level"
                : eduDiff == 1 ? "One level difference" : "Significant education gap";
        }
        breakdown.Add(new CriterionScore("Education", eduPts, 10, eduReason));

        // ── Marital Status (10 pts) ───────────────────────────────────────
        int maritalPts;
        string maritalReason;
        if (groom.MaritalStatus == bride.MaritalStatus)
        {
            maritalPts = groom.MaritalStatus == MaritalStatus.NeverMarried ? 10 : 8;
            maritalReason = $"Both {groom.MaritalStatus.ToString().ToLower().Replace("never", "never-")}";
        }
        else
        {
            maritalPts = 2;
            maritalReason = "Different marital background";
        }
        breakdown.Add(new CriterionScore("Marital Status", maritalPts, 10, maritalReason));

        // ── Sub-Caste (5 pts) ─────────────────────────────────────────────
        var subCasteScore = ScoreExactMatch(groom.SubCaste, bride.SubCaste, 5,
            "Sub-Caste", "Same sub-caste", "Different sub-caste");
        breakdown.Add(subCasteScore);

        int total = Math.Min(100, breakdown.Sum(b => b.Score));
        return new CompatibilityResult(total, breakdown);
    }

    private static CriterionScore ScoreExactMatch(
        string? a, string? b, int maxPts,
        string criterion, string successReason, string failReason)
    {
        bool match = !string.IsNullOrWhiteSpace(a) &&
                     !string.IsNullOrWhiteSpace(b) &&
                     string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);
        return new CriterionScore(criterion, match ? maxPts : 0, maxPts,
            match ? successReason : failReason);
    }
}
