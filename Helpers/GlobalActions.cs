using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ShubhMatchManager.Services;
using ShubhMatchManager.Models;

namespace ShubhMatchManager.Helpers;

public partial class GlobalActions : ObservableObject
{
    public static GlobalActions Instance { get; } = new();

    private GlobalActions() { }

    [RelayCommand]
    private async Task ShowThemeOptionsAsync()
    {
        var action = await MainThread.InvokeOnMainThreadAsync(async () =>
            await Shell.Current.DisplayActionSheetAsync(
                LocalizationResourceManager.Instance["Settings_ThemeAppearance"] ?? "Theme", 
                LocalizationResourceManager.Instance["Common_Cancel"] ?? "Cancel", 
                null, 
                "System", "Light", "Dark")
        );

        if (Enum.TryParse<ThemePreference>(action, out var theme))
        {
            var factory = IPlatformApplication.Current?.Services.GetService<IDbContextFactory<Data.AppDbContext>>();
            if (factory != null)
            {
                await using var db = factory.CreateDbContext();
                var settings = await db.AppSettings.FindAsync(1);
                if (settings != null)
                {
                    settings.ThemePreference = theme;
                    await db.SaveChangesAsync();
                }
            }
            
            Application.Current!.UserAppTheme = theme switch
            {
                ThemePreference.Light => AppTheme.Light,
                ThemePreference.Dark => AppTheme.Dark,
                _ => AppTheme.Unspecified
            };
        }
    }

    [RelayCommand]
    private async Task ShowLanguageOptionsAsync()
    {
        var mr = "मराठी (Marathi)";
        var hi = "हिन्दी (Hindi)";
        var en = "English";

        var action = await MainThread.InvokeOnMainThreadAsync(async () =>
            await Shell.Current.DisplayActionSheetAsync(
                LocalizationResourceManager.Instance["Settings_PreferredLanguage"] ?? "Language", 
                LocalizationResourceManager.Instance["Common_Cancel"] ?? "Cancel", 
                null, 
                mr, hi, en)
        );

        var langCode = action == mr ? "mr" : action == hi ? "hi" : action == en ? "en" : null;
        
        if (langCode != null)
        {
            var locService = IPlatformApplication.Current?.Services.GetService<ILocalizationService>();
            locService?.SetLanguage(langCode);
        }
    }
}
