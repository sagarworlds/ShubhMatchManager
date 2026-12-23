using System.Net;
using System.Text;
using ShubhMatchManager.Models;

namespace ShubhMatchManager.Services;

public record PdfExportOptions(
    bool IncludePhoto = true,
    bool IncludePersonalDetails = true,
    bool IncludeProfessional = true,
    bool IncludeLocation = true,
    bool IncludeContact = true,
    bool IncludeExpectations = true
);

public interface IPdfExportService
{
    /// <summary>Exports the profile's bio-data to a shareable file and returns the file's path.</summary>
    Task<string> GenerateProfilePdfAsync(Profile profile, PdfExportOptions? options = null);
}

/// <summary>Draws a bio-data into a PDF file with the platform's own PDF and text engines.</summary>
public interface IBioDataPdfWriter
{
    /// <summary>Writes the PDF, replacing any file already at <paramref name="filePath"/>.</summary>
    Task WriteAsync(BioDataDocument document, string filePath);
}

public class PdfExportService : IPdfExportService
{
    private readonly IBioDataPdfWriter? _pdfWriter;
    private readonly string? _outputDirectory;
    private readonly ILogger<PdfExportService>? _logger;

    /// <param name="pdfWriter">
    /// Registered only where the platform can draw a PDF (Android). Without one the bio-data is
    /// exported as an HTML page.
    /// </param>
    /// <param name="outputDirectory">Where to write; the app's cache directory if null.</param>
    public PdfExportService(IBioDataPdfWriter? pdfWriter = null, string? outputDirectory = null,
        ILogger<PdfExportService>? logger = null)
    {
        _logger = logger;
        _pdfWriter = pdfWriter;
        _outputDirectory = outputDirectory;
    }

    public async Task<string> GenerateProfilePdfAsync(Profile profile, PdfExportOptions? options = null)
    {
        options ??= new PdfExportOptions();

        string safeFileName = SanitizeFileName($"{profile.ProfileId}_{(profile.FullName ?? "Profile")}_BioData");
        string directory = _outputDirectory ?? FileSystem.CacheDirectory;

        if (_pdfWriter is not null)
        {
            string pdfPath = Path.Combine(directory, safeFileName + ".pdf");
            await _pdfWriter.WriteAsync(BioDataDocument.From(profile, options), pdfPath);
            return pdfPath;
        }

        string filePath = Path.Combine(directory, safeFileName + ".html");

        // Embedded as a data URI: a file:// path would not load in a copy shared via WhatsApp/email.
        string? photoSrc = options.IncludePhoto ? await TryGetPhotoDataUriAsync(profile.PhotoPath) : null;
        string photoImgTag = photoSrc is not null
            ? $"<img src='{photoSrc}' style='width:110px;height:110px;border-radius:55px;object-fit:cover;border:3px solid #FFFFFF;box-shadow:0 4px 10px rgba(0,0,0,0.15);'/>"
            : "<div style='font-size:48px;text-align:center;'>👤</div>";

        string personalSection = options.IncludePersonalDetails ? $$"""
            <div class="section-title">Personal Information</div>
            <div class="grid">
                <div class="field"><span class="label">Full Name</span><span class="value">{{E(profile.FullName)}}</span></div>
                <div class="field"><span class="label">Date of Birth</span><span class="value">{{profile.DateOfBirth:dd MMM yyyy}} ({{profile.Age}} yrs)</span></div>
                <div class="field"><span class="label">Marital Status</span><span class="value">{{E(profile.MaritalStatus)}}</span></div>
                <div class="field"><span class="label">Height / Weight</span><span class="value">{{E(profile.HeightFormatted)}} / {{(profile.WeightKg.HasValue ? $"{profile.WeightKg} kg" : "Undisclosed")}}</span></div>
                <div class="field"><span class="label">Religion / Caste</span><span class="value">{{E(profile.Religion)}} - {{E(profile.Caste)}} {{(string.IsNullOrWhiteSpace(profile.SubCaste) ? "" : $"({E(profile.SubCaste)})")}}</span></div>
                <div class="field"><span class="label">Mother Tongue</span><span class="value">{{E(profile.MotherTongue)}}</span></div>
            </div>
        """ : "";

        string professionalSection = options.IncludeProfessional ? $$"""
            <div class="section-title">Education & Profession</div>
            <div class="grid">
                <div class="field"><span class="label">Education</span><span class="value">{{E(profile.Education)}}</span></div>
                <div class="field"><span class="label">Occupation</span><span class="value">{{E(profile.Occupation)}}</span></div>
                <div class="field"><span class="label">Annual Salary</span><span class="value">{{(profile.AnnualSalary.HasValue ? $"₹{profile.AnnualSalary:N0}" : "Undisclosed")}}</span></div>
                <div class="field"><span class="label">Business / Work Details</span><span class="value">{{E(profile.BusinessDetails)}}</span></div>
            </div>
        """ : "";

        string locationSection = options.IncludeLocation || options.IncludeContact ? $$"""
            <div class="section-title">Location & Contacts</div>
            <div class="grid">
                {{(options.IncludeLocation ? $"<div class='field'><span class='label'>City / State</span><span class='value'>{E(profile.City)}, {E(profile.State)}</span></div>" : "")}}
                {{(options.IncludeContact ? $"<div class='field'><span class='label'>Mobile Number</span><span class='value'>📞 {E(profile.MobileNumber)}</span></div>" : "")}}
                {{(options.IncludeContact ? $"<div class='field full-width'><span class='label'>Parent Contact</span><span class='value'>👨‍👩‍👧 {E(profile.ParentContact)}</span></div>" : "")}}
                {{(options.IncludeContact ? $"<div class='field full-width'><span class='label'>Address</span><span class='value'>{E(profile.Address)}</span></div>" : "")}}
            </div>
        """ : "";

        string expectationsSection = options.IncludeExpectations ? $$"""
            <div class="section-title">Partner Expectations</div>
            <div class="field full-width"><span class="value">{{(string.IsNullOrWhiteSpace(profile.Expectations) ? "None specified" : E(profile.Expectations))}}</span></div>
        """ : "";

        string htmlContent = $$"""
        <!DOCTYPE html>
        <html>
        <head>
            <meta charset="utf-8" />
            <title>Matrimonial Bio-Data - {{E(profile.FullName)}}</title>
            <style>
                body { font-family: 'Segoe UI', Arial, sans-serif; margin: 0; padding: 24px; background-color: #F8FAFC; color: #1E293B; }
                .card { max-width: 680px; margin: 0 auto; background: #FFFFFF; border-radius: 16px; box-shadow: 0 8px 24px rgba(0,0,0,0.08); overflow: hidden; border: 1px solid #E2E8F0; }
                .header { background: linear-gradient(135deg, #4F46E5, #3730A3); color: white; padding: 24px; text-align: center; }
                .header h1 { margin: 10px 0 4px 0; font-size: 24px; font-weight: bold; }
                .header p { margin: 0; opacity: 0.9; font-size: 13px; }
                .badge { display: inline-block; background: rgba(255,255,255,0.2); padding: 4px 14px; border-radius: 12px; font-size: 12px; margin-top: 10px; font-weight: 600; }
                .content { padding: 24px; }
                .section-title { color: #4F46E5; font-size: 12px; font-weight: bold; text-transform: uppercase; letter-spacing: 1.2px; margin-top: 18px; margin-bottom: 10px; border-bottom: 2px solid #EEF2FF; padding-bottom: 4px; }
                .grid { display: grid; grid-template-columns: 1fr 1fr; gap: 10px; }
                .field { background: #F8FAFC; padding: 8px 12px; border-radius: 8px; border: 1px solid #F1F5F9; }
                .label { font-size: 10px; color: #64748B; font-weight: bold; text-transform: uppercase; display: block; }
                .value { font-size: 13px; font-weight: 600; color: #0F172A; margin-top: 2px; }
                .full-width { grid-column: span 2; }
                .footer { background: #F1F5F9; text-align: center; padding: 14px; font-size: 11px; color: #64748B; border-top: 1px solid #E2E8F0; }
            </style>
        </head>
        <body>
            <div class="card">
                <div class="header">
                    {{photoImgTag}}
                    <h1>{{E(profile.FullName)}}</h1>
                    <p>Profile ID: <strong>{{E(profile.ProfileId)}}</strong> | Gender: <strong>{{E(profile.Gender)}}</strong></p>
                    <div class="badge">Age: {{profile.Age}} yrs | City: {{E(profile.City)}}</div>
                </div>

                <div class="content">
                    {{personalSection}}
                    {{professionalSection}}
                    {{locationSection}}
                    {{expectationsSection}}
                </div>

                <div class="footer">
                    Generated by <strong>Shubh Match Manager</strong> • Confidential Matrimonial Bio-Data
                </div>
            </div>
        </body>
        </html>
        """;

        await File.WriteAllTextAsync(filePath, htmlContent);
        return filePath;
    }

    /// <summary>HTML-encodes user data so names/notes containing &lt;, &amp; or quotes cannot break or inject markup.</summary>
    private static string E(object? value) => WebUtility.HtmlEncode(value?.ToString() ?? string.Empty);

    /// <summary>Replaces invalid file-name characters (e.g. '/' in "A/B Patil") and spaces with '_'.</summary>
    private static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var sb = new StringBuilder(name.Length);
        foreach (var c in name)
            sb.Append(char.IsWhiteSpace(c) || Array.IndexOf(invalid, c) >= 0 ? '_' : c);
        return sb.ToString();
    }

    private async Task<string?> TryGetPhotoDataUriAsync(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;

        var mime = Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".png" => "image/png",
            ".gif" => "image/gif",
            ".webp" => "image/webp",
            ".jpg" or ".jpeg" => "image/jpeg",
            _ => null
        };
        if (mime is null) return null;

        try
        {
            var bytes = await File.ReadAllBytesAsync(path);
            return $"data:{mime};base64,{Convert.ToBase64String(bytes)}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The export still works without the photo; log why it is missing.
            _logger?.LogWarning(ex, "A photo could not be embedded in the exported bio-data.");
            return null;
        }
    }
}
