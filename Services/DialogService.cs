namespace ShubhMatchManager.Services;

/// <summary>
/// Dialogs shown on whatever page the app displays at the moment they are requested. Use it where
/// the root page can change while an operation is pending, for example when the app re-locks.
/// </summary>
public interface IDialogService
{
    /// <summary>Asks a yes/no question. Returns false if there is no page to ask on.</summary>
    Task<bool> ConfirmAsync(string title, string message, string accept, string cancel);

    /// <summary>Shows a message. Does nothing but log if there is no page to show it on.</summary>
    Task AlertAsync(string title, string message, string cancel);
}

public class PageDialogService : IDialogService
{
    // Shell.Current is null whenever the root page is not the Shell, e.g. on the lock screen.
    private static Page? CurrentPage => Shell.Current ?? Application.Current?.Windows.FirstOrDefault()?.Page;

    public async Task<bool> ConfirmAsync(string title, string message, string accept, string cancel)
    {
        if (CurrentPage is { } page) return await page.DisplayAlertAsync(title, message, accept, cancel);

        System.Diagnostics.Debug.WriteLine($"No page to ask '{title}' on; treating it as declined.");
        return false;
    }

    public async Task AlertAsync(string title, string message, string cancel)
    {
        if (CurrentPage is { } page) await page.DisplayAlertAsync(title, message, cancel);
        else System.Diagnostics.Debug.WriteLine($"No page to show '{title}: {message}' on.");
    }
}
