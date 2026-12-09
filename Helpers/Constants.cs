namespace ShubhMatchManager.Helpers;

public static class Constants
{
    public const string DbFileName = "shubhmatch.db3";
    public const string PhotosFolder = "photos";
    public const string DocumentsFolder = "documents";

    // Supported languages
    public static readonly string[] SupportedLanguages = ["mr", "hi", "en"];

    public static string GetDbPath() =>
        Path.Combine(FileSystem.AppDataDirectory, DbFileName);

    public static string GetPhotosDir(string profileId) =>
        Path.Combine(FileSystem.AppDataDirectory, PhotosFolder, profileId);

    public static string GetDocumentsDir(string profileId) =>
        Path.Combine(FileSystem.AppDataDirectory, DocumentsFolder, profileId);

    // Compatibility thresholds
    public const int AutoMatchMinScore = 40; // minimum score to create auto-match

    // Indian states list
    public static readonly string[] IndianStates =
    [
        "Andhra Pradesh", "Arunachal Pradesh", "Assam", "Bihar",
        "Chhattisgarh", "Goa", "Gujarat", "Haryana", "Himachal Pradesh",
        "Jharkhand", "Karnataka", "Kerala", "Madhya Pradesh", "Maharashtra",
        "Manipur", "Meghalaya", "Mizoram", "Nagaland", "Odisha",
        "Punjab", "Rajasthan", "Sikkim", "Tamil Nadu", "Telangana",
        "Tripura", "Uttar Pradesh", "Uttarakhand", "West Bengal",
        "Andaman and Nicobar Islands", "Chandigarh", "Dadra and Nagar Haveli",
        "Daman and Diu", "Delhi", "Jammu and Kashmir", "Ladakh", "Lakshadweep",
        "Puducherry"
    ];

    public static readonly string[] CommonReligions =
    [
        "Hindu", "Muslim", "Christian", "Sikh", "Buddhist", "Jain", "Other"
    ];

    public static readonly string[] CommonEducationLevels =
    [
        "10th Pass", "12th Pass", "Diploma", "ITI", "Graduate (B.A.)",
        "Graduate (B.Com.)", "Graduate (B.Sc.)", "Graduate (B.E./B.Tech.)",
        "Graduate (MBBS)", "Post Graduate (M.A.)", "Post Graduate (M.Com.)",
        "Post Graduate (M.Sc.)", "Post Graduate (M.E./M.Tech.)",
        "Post Graduate (MBA)", "Post Graduate (MD)", "PhD", "Other"
    ];

    // Education rank for compatibility scoring
    public static int GetEducationRank(string? education)
    {
        if (string.IsNullOrWhiteSpace(education)) return 0;

        var e = education.Trim();
        if (e.Contains("PhD", StringComparison.OrdinalIgnoreCase) ||
            e.Contains("Doctorate", StringComparison.OrdinalIgnoreCase))
            return 6;

        if (e.StartsWith("Post Graduate", StringComparison.OrdinalIgnoreCase) ||
            e.Contains("MBA", StringComparison.OrdinalIgnoreCase) ||
            e.Equals("MD", StringComparison.OrdinalIgnoreCase) ||
            e.Contains("M.E.", StringComparison.OrdinalIgnoreCase) ||
            e.Contains("M.Tech", StringComparison.OrdinalIgnoreCase) ||
            e.Contains("M.Sc", StringComparison.OrdinalIgnoreCase) ||
            e.Contains("M.Com", StringComparison.OrdinalIgnoreCase) ||
            e.Contains("M.A.", StringComparison.OrdinalIgnoreCase) ||
            e.Contains("MCA", StringComparison.OrdinalIgnoreCase))
            return 5;

        if (e.StartsWith("Graduate", StringComparison.OrdinalIgnoreCase) ||
            e.Contains("MBBS", StringComparison.OrdinalIgnoreCase) ||
            e.Contains("B.E.", StringComparison.OrdinalIgnoreCase) ||
            e.Contains("B.Tech", StringComparison.OrdinalIgnoreCase) ||
            e.Contains("B.Sc", StringComparison.OrdinalIgnoreCase) ||
            e.Contains("B.Com", StringComparison.OrdinalIgnoreCase) ||
            e.Contains("B.A.", StringComparison.OrdinalIgnoreCase) ||
            e.Contains("BCA", StringComparison.OrdinalIgnoreCase))
            return 4;

        if (e.Contains("Diploma", StringComparison.OrdinalIgnoreCase) ||
            e.Contains("ITI", StringComparison.OrdinalIgnoreCase))
            return 3;

        if (e.Contains("12th", StringComparison.OrdinalIgnoreCase))
            return 2;

        if (e.Contains("10th", StringComparison.OrdinalIgnoreCase))
            return 1;

        return 0;
    }
}
