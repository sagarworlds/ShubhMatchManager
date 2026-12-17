using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ShubhMatchManager.Models;
using ShubhMatchManager.Services;

namespace ShubhMatchManager.Helpers;

public partial class GlobalActions : ObservableObject
{
    public static GlobalActions Instance { get; } = new();

    private GlobalActions() { }

    private static async Task<string?> ShowActionSheetAsync(string title, string cancel, params string[] buttons)
    {
        return await MainThread.InvokeOnMainThreadAsync(async () =>
        {
            if (Shell.Current is not null)
                return await Shell.Current.DisplayActionSheetAsync(title, cancel, null, buttons);

            var page = Application.Current?.Windows.FirstOrDefault()?.Page;
            if (page is not null)
                return await page.DisplayActionSheetAsync(title, cancel, null, buttons);

            return null;
        });
    }

    [RelayCommand]
    private async Task ShowThemeOptionsAsync()
    {
        var systemLabel = LocalizationResourceManager.Instance.GetString("Settings_ThemeSystem", "System");
        var lightLabel = LocalizationResourceManager.Instance.GetString("Settings_ThemeLight", "Light");
        var darkLabel = LocalizationResourceManager.Instance.GetString("Settings_ThemeDark", "Dark");

        var action = await ShowActionSheetAsync(
            LocalizationResourceManager.Instance.GetString("Settings_ThemeAppearance", "Theme"),
            LocalizationResourceManager.Instance.GetString("Common_Cancel", "Cancel"),
            systemLabel, lightLabel, darkLabel);

        ThemePreference? selectedTheme = action == systemLabel ? ThemePreference.System
            : action == lightLabel ? ThemePreference.Light
            : action == darkLabel ? ThemePreference.Dark
            : null;

        if (selectedTheme is ThemePreference theme)
        {
            var factory = IPlatformApplication.Current?.Services.GetService<IDbContextFactory<Data.AppDbContext>>();
            if (factory != null)
            {
                await using var db = factory.CreateDbContext();
                var settings = await db.AppSettings.FindAsync(1);
                if (settings != null)
                {
                    settings.ThemePreference = theme;
                    settings.UpdatedAt = DateTime.UtcNow;
                    await db.SaveChangesAsync();
                }
            }

            if (Application.Current is not null)
            {
                Application.Current.UserAppTheme = theme switch
                {
                    ThemePreference.Light => AppTheme.Light,
                    ThemePreference.Dark => AppTheme.Dark,
                    _ => AppTheme.Unspecified
                };
            }
        }
    }

    [RelayCommand]
    private async Task ShowLanguageOptionsAsync()
    {
        var mr = "मराठी (Marathi)";
        var hi = "हिन्दी (Hindi)";
        var en = "English";

        var action = await ShowActionSheetAsync(
            LocalizationResourceManager.Instance["Settings_PreferredLanguage"] ?? "Language",
            LocalizationResourceManager.Instance["Common_Cancel"] ?? "Cancel",
            mr, hi, en);

        var langCode = action == mr ? "mr" : action == hi ? "hi" : action == en ? "en" : null;

        if (langCode != null)
        {
            var locService = IPlatformApplication.Current?.Services.GetService<ILocalizationService>();
            locService?.SetLanguage(langCode);

            var factory = IPlatformApplication.Current?.Services.GetService<IDbContextFactory<Data.AppDbContext>>();
            if (factory != null)
            {
                await using var db = factory.CreateDbContext();
                var settings = await db.AppSettings.FindAsync(1);
                if (settings != null)
                {
                    settings.PreferredLanguage = langCode;
                    settings.UpdatedAt = DateTime.UtcNow;
                    await db.SaveChangesAsync();
                }
            }
        }
    }
}
