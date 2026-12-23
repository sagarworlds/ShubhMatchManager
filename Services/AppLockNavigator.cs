namespace ShubhMatchManager.Services;

/// <summary>
/// Shows the PIN lock screen and takes it down again without discarding the app underneath, so that
/// unsaved input and the page the user was on are still there after unlocking.
/// </summary>
public interface IAppLockNavigator
{
    /// <summary>
    /// Makes the lock screen the window's only page. The app is set aside, off screen, for
    /// <see cref="ShowApp"/> to put back. Does nothing if a lock screen is already showing.
    /// </summary>
    void ShowLockScreen(Window window, Func<Page> createLockScreen);

    /// <summary>
    /// Puts back the app that was set aside from <paramref name="window"/>, or shows a new one if
    /// there is none. Call it only after a successful unlock.
    /// </summary>
    void ShowApp(Window window, Func<Page> createApp);

    /// <summary>
    /// Completes when the app is not set aside: at once, or else when it is put back. The result is
    /// false if it was discarded instead. Await it before reporting the outcome of work that can
    /// finish while the app is locked.
    /// </summary>
    Task<bool> WaitForAppAsync();

    /// <summary>Goes back one page, once the app is on screen again.</summary>
    Task GoBackAsync();
}

/// <inheritdoc cref="IAppLockNavigator"/>
public sealed class AppLockNavigator : IAppLockNavigator
{
    private static readonly BindableProperty ReturningFromLockProperty = BindableProperty.CreateAttached(
        "ReturningFromLock", typeof(bool), typeof(AppLockNavigator), false);

    private sealed record SetAsideApp(Window Window, Shell App, TaskCompletionSource<bool> PutBack);

    private SetAsideApp? _setAside;

    /// <summary>
    /// True while <paramref name="page"/> is appearing only because the lock screen is being taken
    /// down. A page holding unsaved input must not reload over it then.
    /// </summary>
    public static bool IsReturningFromLock(Page page) => (bool)page.GetValue(ReturningFromLockProperty);

    public void ShowLockScreen(Window window, Func<Page> createLockScreen)
    {
        if (window.Page is ILockScreen) return;

        // Created first: if this throws, the app must not be left marked as set aside.
        var lockScreen = createLockScreen();
        var app = window.Page as Shell;
        if (app is not null) SetAside(window, app);
        window.Page = lockScreen;

        // Only once the lock screen is up: a failure here must not leave the app open.
        if (app is not null) CloseOpenPickers(app);
    }

    public void ShowApp(Window window, Func<Page> createApp)
    {
        if (_setAside is { } aside && ReferenceEquals(aside.Window, window))
        {
            PutBack(aside);
            return;
        }

        // An app set aside from a window that no longer exists cannot be shown in this one.
        Discard();
        window.Page = createApp();
    }

    public Task<bool> WaitForAppAsync() => _setAside?.PutBack.Task ?? Task.FromResult(true);

    public async Task GoBackAsync()
    {
        if (await WaitForAppAsync() && Shell.Current is { } app)
            await app.GoToAsync("..");
    }

    private void SetAside(Window window, Shell app)
    {
        Discard();
        // Replacing the window's page would disconnect the app's native views, and MAUI's Android
        // Shell renderer does not survive being reconnected: its old tab renderer stays subscribed
        // to the Shell. So the views are kept connected while the app is off screen.
        HandlerProperties.SetDisconnectPolicy(app, HandlerDisconnectPolicy.Manual);
        // Asynchronous continuations: waiters resume after the app is back, not while it is being put back.
        _setAside = new(window, app, new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously));
    }

    private void PutBack(SetAsideApp aside)
    {
        // Appearing is raised while the page is assigned, so the mark only has to last that long.
        var page = aside.App.CurrentPage;
        page?.SetValue(ReturningFromLockProperty, true);
        // A failure here is deliberately not caught: MAUI ignores later assignments to a page
        // property whose change threw, so carrying on could leave the next lock screen unshown.
        try
        {
            aside.Window.Page = aside.App;
        }
        finally
        {
            page?.SetValue(ReturningFromLockProperty, false);
        }

        _setAside = null;
        HandlerProperties.SetDisconnectPolicy(aside.App, HandlerDisconnectPolicy.Automatic);
        aside.PutBack.TrySetResult(true);
    }

    private void Discard()
    {
        if (_setAside is not { } aside) return;

        _setAside = null;
        HandlerProperties.SetDisconnectPolicy(aside.App, HandlerDisconnectPolicy.Automatic);
        aside.PutBack.TrySetResult(false);
    }

    private static void CloseOpenPickers(Shell app)
    {
        // A picker's dialog is a separate native window: left open, it would sit on the lock screen.
        foreach (var element in app.CurrentPage?.GetVisualTreeDescendants() ?? [])
        {
            switch (element)
            {
                case Picker picker: picker.IsOpen = false; break;
                case DatePicker datePicker: datePicker.IsOpen = false; break;
                case TimePicker timePicker: timePicker.IsOpen = false; break;
            }
        }
    }
}
