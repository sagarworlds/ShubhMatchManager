using System.Reflection;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Graphics;
using ShubhMatchManager.Features.Lock;
using ShubhMatchManager.Features.Matches;
using ShubhMatchManager.Features.Payments;
using ShubhMatchManager.Features.Profiles;
using ShubhMatchManager.Models;
using ShubhMatchManager.Services;
using Xunit;

namespace ShubhMatchManager.Tests;

// Issue #73: unlocking built a new shell, discarding a half-filled form and the page it was on.
[Collection(CurrentApplicationCollection.Name)]
public class LockStatePreservationTests
{
    [Fact]
    public async Task Unlocking_PutsBackTheSameApp_OnTheSamePage_WithWhatWasTyped()
    {
        using var app = await RunningApp.StartAsync();
        var name = new Entry();
        var form = await app.OpenPageAsync(new ContentPage { Content = name });
        name.Text = "half-typed";

        for (var resume = 0; resume < 2; resume++)
        {
            app.Lock();
            Assert.IsType<LockScreen>(app.Window.Page);
            Assert.Null(app.Shell.Window); // nothing of the app is on screen
            Assert.Null(Shell.Current);

            app.Unlock();
            Assert.Same(app.Shell, app.Window.Page);
            Assert.Same(form, app.Shell.CurrentPage);
            Assert.Equal("half-typed", name.Text);
        }
    }

    [Fact]
    public async Task LockingAgainWhileLocked_KeepsTheAppSetAsideTheFirstTime()
    {
        using var app = await RunningApp.StartAsync();
        app.Lock();
        var lockScreen = app.Window.Page;

        app.Navigator.ShowLockScreen(app.Window, () => throw new InvalidOperationException("A lock screen is already up."));
        Assert.Same(lockScreen, app.Window.Page);

        app.Unlock();
        Assert.Same(app.Shell, app.Window.Page);
    }

    [Fact]
    public async Task TheAppSetAside_KeepsItsNativeViewsConnected_UntilItIsBack()
    {
        using var app = await RunningApp.StartAsync();
        var disconnected = new List<IView>();
        app.Shell.Handler = new FakeHandler(disconnected);

        app.Lock();
        Assert.Empty(disconnected);
        app.Unlock();

        Assert.Empty(disconnected);
        Assert.Equal(HandlerDisconnectPolicy.Automatic, HandlerProperties.GetDisconnectPolicy(app.Shell));
    }

    [Fact]
    public async Task OpenPickers_AreClosed_SoTheirDialogsDoNotSitOnTheLockScreen()
    {
        using var app = await RunningApp.StartAsync();
        var date = new DatePicker();
        var choice = new Picker();
        var time = new TimePicker();
        await app.OpenPageAsync(new ContentPage { Content = new VerticalStackLayout { new Border { Content = date }, choice, time } });
        date.IsOpen = choice.IsOpen = time.IsOpen = true;

        app.Lock();

        Assert.False(date.IsOpen);
        Assert.False(choice.IsOpen);
        Assert.False(time.IsOpen);
    }

    [Fact]
    public async Task OnlyTheReturnFromTheLock_IsMarked_SoUnsavedInputIsNotReloadedOver()
    {
        using var app = await RunningApp.StartAsync();
        var page = new ReloadingPage();
        await app.OpenPageAsync(page);

        app.Lock();
        app.Unlock();
        await app.OpenPageAsync(new ContentPage());
        await app.Shell.GoToAsync("..");

        // Opened, returned from the lock, returned from another page.
        Assert.Equal([false, true, false], page.AppearedFromLock);
    }

    [Fact]
    public async Task AnAppSetAsideFromAnotherWindow_IsDroppedForANewOne()
    {
        using var app = await RunningApp.StartAsync();
        app.Lock();
        var waiting = app.Navigator.WaitForAppAsync();
        var otherWindow = new Window(new LockScreen());
        var newShell = new AppShell();

        app.Navigator.ShowApp(otherWindow, () => newShell);

        Assert.Same(newShell, otherWindow.Page);
        Assert.False(await waiting);
    }

    [Fact]
    public async Task TheLockScreenIsShown_EvenIfClosingAPickerFails()
    {
        using var app = await RunningApp.StartAsync();
        var date = new DatePicker { IsOpen = true };
        await app.OpenPageAsync(new ContentPage { Content = date });
        date.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(DatePicker.IsOpen)) throw new InvalidOperationException("The dialog would not close.");
        };

        Assert.Throws<InvalidOperationException>(app.Lock);

        Assert.IsType<LockScreen>(app.Window.Page);
    }

    [Fact]
    public async Task EnteringThePin_PutsBackTheApp()
    {
        using var app = await RunningApp.StartAsync();
        using var dbEnv = new TestSqliteDb();
        app.Lock();
        var lockScreen = new LockViewModel(
            new SecurityAndSettingsTests.FakeSecurityService(), dbEnv.Factory, new SecurityAndSettingsTests.EmptyServiceProvider(), app.Navigator);

        foreach (var digit in "123456")
            await lockScreen.DigitPressedCommand.ExecuteAsync(digit.ToString());

        Assert.Same(app.Shell, app.Window.Page);
    }

    /// <summary>
    /// A save or delete can still be running when the app locks. Its follow-up (message, leaving the
    /// page) must happen after unlocking: left on a filled form, the user would save it twice.
    /// </summary>
    [Theory]
    [InlineData("record a payment")]
    [InlineData("add a profile")]
    [InlineData("delete a profile")]
    [InlineData("delete a match")]
    public async Task WorkThatFinishesWhileLocked_IsReportedAndItsPageClosedAfterUnlocking(string work)
    {
        using var app = await RunningApp.StartAsync();
        using var dbEnv = new TestSqliteDb();
        var profiles = new ProfileService(dbEnv.Factory, new MatchAndSoftDeleteTests.NoFileStorage());
        var matches = new MatchService(dbEnv.Factory);
        var payments = new PaymentService(dbEnv.Factory);
        var groom = await profiles.CreateAsync(TestSqliteDb.MakeProfile("", "Groom", Gender.Male));
        var dialogs = new LockedDialogTests.ScriptedDialogs();
        var page = await app.OpenPageAsync(new ContentPage());

        Task command;
        Func<Task> tapAgain = () => Task.CompletedTask;
        Func<Task> assertDoneOnce;
        switch (work)
        {
            case "record a payment":
                var payment = new AddPaymentViewModel(
                    Interrupting<IPaymentService>.Before(payments, nameof(IPaymentService.RecordPaymentAsync), app.Lock),
                    profiles, dialogs, app.Navigator)
                {
                    ProfileIdStr = groom.Id.ToString(),
                    SideStr = "Groom",
                    SelectedFeeCategory = (await payments.GetActiveFeeCategoriesAsync()).First(),
                    ChargedAmount = 5000m,
                    PaidAmount = 2000m
                };
                command = payment.SaveCommand.ExecuteAsync(null);
                tapAgain = () => payment.SaveCommand.ExecuteAsync(null);
                assertDoneOnce = async () =>
                    Assert.Single((await payments.GetPaymentAsync(groom.Id, PaymentSide.Groom))!.LineItems);
                break;

            case "add a profile":
                var editor = new AddEditProfileViewModel(
                    Interrupting<IProfileService>.Before(profiles, nameof(IProfileService.CreateAsync), app.Lock),
                    matches, dialogs, app.Navigator)
                {
                    FullName = "New Bride",
                    MobileNumber = "9876500000",
                    SelectedGenderIndex = (int)Gender.Female
                };
                command = editor.SaveCommand.ExecuteAsync(null);
                tapAgain = () => editor.SaveCommand.ExecuteAsync(null);
                assertDoneOnce = async () => Assert.Equal(2, (await profiles.GetAllAsync()).Count);
                break;

            case "delete a profile":
                var detail = new ProfileDetailViewModel(
                    Interrupting<IProfileService>.Before(profiles, nameof(IProfileService.DeleteAsync), app.Lock),
                    matches, payments, new PdfExportService(), dialogs, app.Navigator)
                { ProfileId = groom.Id.ToString() };
                command = detail.DeleteProfileCommand.ExecuteAsync(null);
                assertDoneOnce = async () => Assert.Empty(await profiles.GetAllAsync());
                break;

            default:
                var bride = await profiles.CreateAsync(TestSqliteDb.MakeProfile("", "Bride", Gender.Female));
                var match = await matches.CreateManualMatchAsync(groom.Id, bride.Id);
                var matchPage = new MatchDetailViewModel(
                    Interrupting<IMatchService>.Before(matches, nameof(IMatchService.DeleteAsync), app.Lock),
                    dialogs, app.Navigator)
                { MatchIdStr = match.Id.ToString() };
                await matchPage.LoadCommand.ExecuteAsync(null);
                command = matchPage.DeleteMatchCommand.ExecuteAsync(null);
                assertDoneOnce = async () => Assert.Null(await matches.GetByIdAsync(match.Id));
                break;
        }

        Assert.False(command.IsCompleted);
        Assert.IsType<LockScreen>(app.Window.Page);
        Assert.Empty(dialogs.Alerts); // no outcome is announced over the lock screen
        Assert.Same(page, app.Shell.CurrentPage);
        // Pressing Save again before the first save has been reported must not save twice.
        await tapAgain().WaitAsync(TimeSpan.FromSeconds(10));

        app.Unlock();
        await command.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Same(app.Home, app.Shell.CurrentPage);
        await assertDoneOnce();
    }

    // The pages are XAML, which is not compiled into these tests, so their source is checked.
    [Theory]
    [InlineData("Features/Matches/MatchDetailPage.xaml.cs")]
    [InlineData("Features/Marriages/MarriageDetailPage.xaml.cs")]
    [InlineData("Features/Payments/AddPaymentPage.xaml.cs")]
    [InlineData("Features/Search/SearchPage.xaml.cs")]
    [InlineData("Features/Settings/SettingsPage.xaml.cs")]
    public void PagesWithUnsavedInput_DoNotReloadOnTheReturnFromTheLock(string page)
    {
        var source = File.ReadAllText(Path.Combine(LocalizationAndManifestTests.FindRepoRoot(), page));

        Assert.Contains("if (AppLockNavigator.IsReturningFromLock(this)) return;", source);
    }

    [Fact]
    public void ResumingWithThePinOn_GoesThroughTheNavigator()
    {
        var source = File.ReadAllText(Path.Combine(LocalizationAndManifestTests.FindRepoRoot(), "App.xaml.cs"));

        Assert.Contains("_lockNavigator.ShowLockScreen(Windows[0]", source);
    }

    private sealed class LockScreen : ContentPage, ILockScreen { }

    private sealed class ReloadingPage : ContentPage
    {
        public List<bool> AppearedFromLock { get; } = [];

        protected override void OnAppearing()
        {
            base.OnAppearing();
            AppearedFromLock.Add(AppLockNavigator.IsReturningFromLock(this));
        }
    }

    /// <summary>A current application showing a shell, as on a device after start-up.</summary>
    private sealed class RunningApp : IDisposable
    {
        private sealed class HostApplication(Page root) : Application
        {
            protected override Window CreateWindow(IActivationState? activationState) => new(root);
        }

        // Shell navigation needs a dispatcher; this one runs everything at once.
        private sealed class InlineDispatcher : IDispatcherProvider, IDispatcher
        {
            public IDispatcher GetForCurrentThread() => this;
            public bool IsDispatchRequired => false;
            public bool Dispatch(Action action) { action(); return true; }
            public bool DispatchDelayed(TimeSpan delay, Action action) { action(); return true; }
            public IDispatcherTimer CreateTimer() => throw new NotSupportedException();
        }

        public Window Window { get; }
        public AppShell Shell { get; } = new();
        public ContentPage Home { get; } = new();
        public AppLockNavigator Navigator { get; } = new();

        private RunningApp()
        {
            DispatcherProvider.SetCurrent(new InlineDispatcher());
            Shell.Items.Add(new ShellContent { Content = Home });
            IApplication application = new HostApplication(Shell);
            Window = (Window)application.CreateWindow(null);
        }

        public static Task<RunningApp> StartAsync() => Task.FromResult(new RunningApp());

        public async Task<ContentPage> OpenPageAsync(ContentPage page)
        {
            await Shell.Navigation.PushAsync(page);
            return page;
        }

        /// <summary>What App.OnResume does when the PIN lock is on.</summary>
        public void Lock() => Navigator.ShowLockScreen(Window, () => new LockScreen());

        /// <summary>What the lock screen does once the PIN is accepted.</summary>
        public void Unlock() => Navigator.ShowApp(Window, () => new AppShell());

        public void Dispose()
        {
            Application.Current = null;
            DispatcherProvider.SetCurrent(null);
        }
    }

    /// <summary>Records which views were told to disconnect from their native views.</summary>
    private sealed class FakeHandler(List<IView> disconnected) : IViewHandler
    {
        public IView? VirtualView { get; private set; }
        Microsoft.Maui.IElement? IElementHandler.VirtualView => VirtualView;
        public object? PlatformView => null;
        public IMauiContext? MauiContext => null;
        public bool HasContainer { get; set; }
        public object? ContainerView => null;
        public void SetVirtualView(Microsoft.Maui.IElement view) => VirtualView = (IView)view;
        public void DisconnectHandler() => disconnected.Add(VirtualView!);
        public void SetMauiContext(IMauiContext mauiContext) { }
        public void UpdateValue(string property) { }
        public void Invoke(string command, object? args = null) { }
        public Size GetDesiredSize(double widthConstraint, double heightConstraint) => Size.Zero;
        public void PlatformArrange(Rect frame) { }
    }

    /// <summary>A service that runs an action just before one of its methods, as a resume would.</summary>
    public class Interrupting<T> : DispatchProxy where T : class
    {
        private T _inner = null!;
        private string _method = "";
        private Action _interrupt = () => { };

        public static T Before(T inner, string method, Action interrupt)
        {
            var proxy = Create<T, Interrupting<T>>();
            var interrupting = (Interrupting<T>)(object)proxy;
            (interrupting._inner, interrupting._method, interrupting._interrupt) = (inner, method, interrupt);
            return proxy;
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            if (targetMethod!.Name == _method) _interrupt();
            return targetMethod.Invoke(_inner, args);
        }
    }
}
