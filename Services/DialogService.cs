using Microsoft.Extensions.Logging;

namespace ShubhMatchManager.Services;

/// <summary>
/// Dialogs shown on whatever page the app displays at the moment they are requested. Ask every
/// question through this service, never through a page: the app registers it behind
/// <see cref="LockGuardedDialogService"/>, which ignores answers given once the PIN lock has engaged.
/// </summary>
public interface IDialogService
{
    /// <summary>Asks a yes/no question. Returns false if declined or if the question could not be asked.</summary>
    Task<bool> ConfirmAsync(string title, string message, string accept, string cancel);

    /// <summary>Asks for a line of text. Returns null if cancelled or if the question could not be asked.</summary>
    Task<string?> PromptAsync(string title, string message, string initialValue = "", int maxLength = -1, Keyboard? keyboard = null);

    /// <summary>
    /// Offers a list of choices. Returns the label tapped (which may be <paramref name="cancel"/>),
    /// or null if nothing was chosen or the question could not be asked.
    /// </summary>
    Task<string?> ActionSheetAsync(string title, string cancel, params string[] buttons);

    /// <summary>Shows a message. Does nothing but log if there is no page to show it on.</summary>
    Task AlertAsync(string title, string message, string cancel);
}

/// <summary>Marks the page that locks the app, so that no dialog is asked or believed while it shows.</summary>
public interface ILockScreen { }

/// <summary>Shows dialogs on the Shell, or on the window's page when the Shell is not the root.</summary>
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

    public async Task<string?> PromptAsync(string title, string message, string initialValue = "", int maxLength = -1, Keyboard? keyboard = null)
    {
        if (CurrentPage is { } page)
            return await page.DisplayPromptAsync(title, message, maxLength: maxLength, keyboard: keyboard, initialValue: initialValue);

        System.Diagnostics.Debug.WriteLine($"No page to ask '{title}' on; treating it as cancelled.");
        return null;
    }

    public async Task<string?> ActionSheetAsync(string title, string cancel, params string[] buttons)
    {
        if (CurrentPage is { } page) return await page.DisplayActionSheetAsync(title, cancel, null, buttons);

        System.Diagnostics.Debug.WriteLine($"No page to offer '{title}' on; treating it as cancelled.");
        return null;
    }

    public async Task AlertAsync(string title, string message, string cancel)
    {
        if (CurrentPage is { } page) await page.DisplayAlertAsync(title, message, cancel);
        else System.Diagnostics.Debug.WriteLine($"No page to show '{title}: {message}' on.");
    }
}

/// <summary>
/// Turns every answer given after the PIN lock engaged into "cancel". A native dialog stays on top of
/// the lock screen, and stays tappable, so without this a delete could run without the PIN.
/// </summary>
/// <remarks>
/// An answer is also dropped when the app was unlocked again before it was given: unlocking replaces
/// the pages, so the question no longer belongs to anything the user is looking at.
/// </remarks>
public class LockGuardedDialogService(
    IDialogService inner,
    ISecurityService security,
    ILogger<LockGuardedDialogService>? logger = null) : IDialogService
{
    public Task<bool> ConfirmAsync(string title, string message, string accept, string cancel)
        => AskAsync(() => inner.ConfirmAsync(title, message, accept, cancel), declined: false);

    public Task<string?> PromptAsync(string title, string message, string initialValue = "", int maxLength = -1, Keyboard? keyboard = null)
        => AskAsync(() => inner.PromptAsync(title, message, initialValue, maxLength, keyboard), declined: (string?)null);

    public Task<string?> ActionSheetAsync(string title, string cancel, params string[] buttons)
        => AskAsync(() => inner.ActionSheetAsync(title, cancel, buttons), declined: (string?)null);

    // Closing a message decides nothing, so there is no answer to guard.
    public Task AlertAsync(string title, string message, string cancel) => inner.AlertAsync(title, message, cancel);

    private static bool IsLockScreenShowing => Application.Current?.Windows.Any(w => w.Page is ILockScreen) == true;

    private async Task<T> AskAsync<T>(Func<Task<T>> ask, T declined)
    {
        if (IsLockScreenShowing) return declined;

        var lockEngaged = false;
        void OnAuthenticationChanged(object? sender, bool authenticated)
        {
            if (!authenticated) lockEngaged = true;
        }

        security.AuthenticationChanged += OnAuthenticationChanged;
        try
        {
            var answer = await ask();

            // The session is also marked unauthenticated when the app is backgrounded with the PIN
            // lock off, which must not throw answers away.
            if (!IsLockScreenShowing && !(lockEngaged && await security.IsPinLockEnabledAsync())) return answer;

            logger?.LogInformation("Ignored the answer to a dialog because the app locked while it was open.");
            return declined;
        }
        finally
        {
            security.AuthenticationChanged -= OnAuthenticationChanged;
        }
    }
}
