using System.Globalization;
using System.Resources;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using ShubhMatchManager.Services;
using Xunit;

namespace ShubhMatchManager.Tests;

public class LocalizationAndManifestTests
{
    internal static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "ShubhMatchManager.csproj")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate ShubhMatchManager.csproj");
    }

    private static Dictionary<string, string> LoadResxKeys(string path)
    {
        var doc = XDocument.Load(path);
        var dict = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var data in doc.Root!.Elements("data"))
        {
            var name = data.Attribute("name")?.Value ?? throw new InvalidDataException($"Missing name in {path}");
            var value = data.Element("value")?.Value ?? string.Empty;
            Assert.True(dict.TryAdd(name, value), $"Duplicate key '{name}' in {path}");
        }
        return dict;
    }

    [Fact]
    public void AllLocalizationResxFiles_HaveIdenticalKeysAndNonEmptyValues()
    {
        var root = FindRepoRoot();
        var en = LoadResxKeys(Path.Combine(root, "Resources", "Localization", "AppResources.resx"));
        var mr = LoadResxKeys(Path.Combine(root, "Resources", "Localization", "AppResources.mr.resx"));
        var hi = LoadResxKeys(Path.Combine(root, "Resources", "Localization", "AppResources.hi.resx"));

        Assert.Equal(en.Keys.OrderBy(k => k, StringComparer.Ordinal), mr.Keys.OrderBy(k => k, StringComparer.Ordinal));
        Assert.Equal(en.Keys.OrderBy(k => k, StringComparer.Ordinal), hi.Keys.OrderBy(k => k, StringComparer.Ordinal));

        foreach (var (name, dict) in new[] { ("en", en), ("mr", mr), ("hi", hi) })
        {
            foreach (var kv in dict)
            {
                Assert.False(string.IsNullOrWhiteSpace(kv.Value), $"Empty value for '{kv.Key}' in {name}");
            }
        }
    }

    [Fact]
    public void EveryReferencedLocalizationKeyInXamlAndCSharp_ExistsInAllResxFiles()
    {
        var root = FindRepoRoot();
        var en = LoadResxKeys(Path.Combine(root, "Resources", "Localization", "AppResources.resx"));
        var mr = LoadResxKeys(Path.Combine(root, "Resources", "Localization", "AppResources.mr.resx"));
        var hi = LoadResxKeys(Path.Combine(root, "Resources", "Localization", "AppResources.hi.resx"));

        var sourceFiles = Directory.EnumerateFiles(root, "*.*", SearchOption.AllDirectories)
            .Where(f => (f.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
                     && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
                     && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
                     && !f.Contains($"{Path.DirectorySeparatorChar}tests{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
            .ToList();

        var keyPattern = new Regex(@"(?:loc:Translate\s+([A-Za-z0-9_]+)|LocalizationResourceManager\.Instance\[""([^""]+)""\]|LocalizationResourceManager\.Instance\.(?:GetString|Format)\(\s*""([^""]+)""|_localizationService\.GetString\(\s*""([^""]+)"")");
        var referencedKeys = new HashSet<string>(StringComparer.Ordinal);

        foreach (var file in sourceFiles)
        {
            var text = File.ReadAllText(file);
            foreach (Match m in keyPattern.Matches(text))
            {
                var key = m.Groups[1].Success ? m.Groups[1].Value
                        : m.Groups[2].Success ? m.Groups[2].Value
                        : m.Groups[3].Success ? m.Groups[3].Value
                        : m.Groups[4].Value;
                referencedKeys.Add(key);
            }
        }

        Assert.NotEmpty(referencedKeys);
        foreach (var key in referencedKeys)
        {
            Assert.True(en.ContainsKey(key), $"Missing key '{key}' in AppResources.resx");
            Assert.True(mr.ContainsKey(key), $"Missing key '{key}' in AppResources.mr.resx");
            Assert.True(hi.ContainsKey(key), $"Missing key '{key}' in AppResources.hi.resx");
        }
    }

    [Fact]
    public void CompiledResourceManager_ResolvesLockEnterPinAndMoreKeysInAllCultures()
    {
        var rm = new ResourceManager(
            "ShubhMatchManager.Resources.Localization.AppResources",
            typeof(LocalizationService).Assembly);

        foreach (var cultureName in new[] { "en-IN", "mr-IN", "hi-IN" })
        {
            var culture = new CultureInfo(cultureName);
            var enterPin = rm.GetString("Lock_EnterPin", culture);
            Assert.False(string.IsNullOrWhiteSpace(enterPin));
            Assert.NotEqual("Lock_EnterPin", enterPin);

            foreach (var key in new[] { "Nav_More", "Nav_Matches", "Nav_Marriages", "Nav_Reports", "Nav_Settings", "Common_Cancel", "Common_Confirm", "Common_Yes", "Common_No", "Payment_CollectPaymentButton" })
            {
                var val = rm.GetString(key, culture);
                Assert.False(string.IsNullOrWhiteSpace(val), $"Missing compiled resource '{key}' for {cultureName}");
                Assert.NotEqual(key, val);
            }
        }
    }

    [Fact]
    public void AndroidManifest_DeclaresDialQueriesIntent()
    {
        var root = FindRepoRoot();
        var doc = XDocument.Load(Path.Combine(root, "Platforms", "Android", "AndroidManifest.xml"));
        XNamespace androidNs = "http://schemas.android.com/apk/res/android";

        var hasDialQuery = doc.Root!
            .Elements("queries")
            .Elements("intent")
            .Any(intent =>
                intent.Elements("action").Any(a => a.Attribute(androidNs + "name")?.Value == "android.intent.action.DIAL") &&
                intent.Elements("data").Any(d => d.Attribute(androidNs + "scheme")?.Value == "tel"));

        Assert.True(hasDialQuery);
    }

    [Fact]
    public void AndroidManifest_KeepsAppDataOutOfGoogleBackup()
    {
        var root = FindRepoRoot();
        var doc = XDocument.Load(Path.Combine(root, "Platforms", "Android", "AndroidManifest.xml"));
        XNamespace androidNs = "http://schemas.android.com/apk/res/android";

        var allowBackup = doc.Root!.Element("application")!.Attribute(androidNs + "allowBackup");

        Assert.Equal("false", allowBackup?.Value);
    }

    [Fact]
    public void ProfileListPage_FloatingAddButtonIsNotBlockedByInputTransparentCascade()
    {
        var root = FindRepoRoot();
        var doc = XDocument.Load(Path.Combine(root, "Features", "Profiles", "ProfileListPage.xaml"));
        var hasBlockingAbsoluteLayout = doc.Descendants()
            .Where(e => e.Name.LocalName == "AbsoluteLayout")
            .Any(e => e.Attribute("InputTransparent")?.Value == "True"
                   && e.Attribute("CascadeInputTransparent")?.Value != "False");

        Assert.False(hasBlockingAbsoluteLayout);

        var hasAddButton = doc.Descendants()
            .Where(e => e.Name.LocalName == "Button")
            .Any(b => b.Attribute("Command")?.Value.Contains("NavigateToAddProfileCommand") == true);

        Assert.True(hasAddButton);
    }

    [Fact]
    public void MauiProgram_RegistersFingerprintActivityResolverForAndroid()
    {
        var root = FindRepoRoot();
        var code = File.ReadAllText(Path.Combine(root, "MauiProgram.cs"));
        Assert.Contains("#if ANDROID", code);
        Assert.Contains("CrossFingerprint.SetCurrentActivityResolver", code);
    }

    [Fact]
    public void MatchDetailViewModel_StatusSheetExcludesMarried()
    {
        var root = FindRepoRoot();
        var code = File.ReadAllText(Path.Combine(root, "Features", "Matches", "MatchDetailViewModel.cs"));
        var methodStart = code.IndexOf("private async Task UpdateStatusAsync()", StringComparison.Ordinal);
        var methodEnd = code.IndexOf("private async Task AddMeetingAsync()", methodStart, StringComparison.Ordinal);
        var updateStatusBody = code[methodStart..methodEnd];

        Assert.Contains("MatchStatus.Rejected", updateStatusBody);
        Assert.DoesNotContain("MatchStatus.Married", updateStatusBody);
        Assert.DoesNotContain("Status_Married", updateStatusBody);
    }
}
