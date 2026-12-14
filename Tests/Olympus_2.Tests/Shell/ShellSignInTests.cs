using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Shell;

/// <summary>
/// The sign-in screen's feedback where you are looking (SHL-07) and the idle lock's warning and "Kept while locked" list (SHL-10).
/// </summary>
public class ShellSignInTests
{
    private sealed class ManualTime : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 12, 9, 9, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan span) => _now += span;
    }

    /// <summary>Points the remembered username at a file of the test's own, and back afterwards.</summary>
    private sealed class OwnLastSignIn : IDisposable
    {
        private readonly Func<string?> _was = LastSignIn.FilePath;

        public OwnLastSignIn()
        {
            var path = Path.Combine(Path.GetTempPath(), "olympus-shell-tests", Guid.NewGuid().ToString("N"), LastSignIn.FileName);
            LastSignIn.FilePath = () => path;
        }

        public void Dispose() => LastSignIn.FilePath = _was;
    }

    [Fact]
    public void The_idle_lock_warns_a_minute_before_and_any_input_takes_the_warning_away()
    {
        var time = new ManualTime();
        var idle = new IdleLock(time, () => true, () => false, 15);
        var vm = new IdleLockViewModel(idle, () => new User { UserId = 1, Username = "phys" }, () => { });
        var changes = 0;
        idle.WarningChanged += (_, _) => changes++;

        time.Advance(TimeSpan.FromMinutes(13.9));
        idle.Check();
        Assert.False(vm.IsWarning);
        Assert.Null(vm.WarningText);

        time.Advance(TimeSpan.FromMinutes(0.2));
        idle.Check();
        Assert.True(vm.IsWarning);
        Assert.Equal("Olympus locks in 60 s because nothing has been used for 14 minutes.", vm.WarningText);

        vm.StaySignedInCommand.Execute(null);                 // Stay Signed In (or any key or click)
        Assert.False(vm.IsWarning);
        Assert.Equal(2, changes);

        time.Advance(TimeSpan.FromMinutes(14.5));
        idle.Check();
        Assert.True(vm.IsWarning);
        time.Advance(TimeSpan.FromMinutes(0.5));
        Assert.True(idle.Check());
        Assert.False(vm.IsWarning);                            // locked: the card shows instead of the warning
    }

    [Fact]
    public void The_lock_card_lists_what_is_kept()
    {
        var time = new ManualTime();
        var idle = new IdleLock(time, () => true, () => false, 5);
        var vm = new IdleLockViewModel(idle, () => new User { UserId = 1, Username = "phys" }, () => { })
        {
            DescribeKept = () => ["Open page: Shielding, with any unsaved changes", "Running: 1 simulation"]
        };
        Assert.False(vm.HasKeptItems);

        time.Advance(TimeSpan.FromMinutes(5));
        Assert.True(idle.Check());
        Assert.True(vm.HasKeptItems);
        Assert.Equal("Running: 1 simulation", vm.KeptItems[1]);
    }

    [Fact]
    public void The_main_window_says_which_page_is_kept_while_locked()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = new User { Username = "kept", FirstName = "Kept", AccessLevel = AccessLevels.Physicist };
        try
        {
            HomeViewModel? home = null;
            PageFactory? factory = null;
            factory = new PageFactory(name => name switch
            {
                ApplicationPageNames.Login => new LoginViewModel(),
                ApplicationPageNames.Home => home ??= new HomeViewModel(factory!),
                _ => new PageViewModel { PageName = name }
            });
            var main = new MainViewModel(factory);
            Assert.Empty(main.DescribeKeptWhileLocked());   // the sign-in screen keeps nothing
            main.GoToHomeCommand.Execute(null);
            Assert.Contains("Open page: Dashboard", main.DescribeKeptWhileLocked());
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void Sign_in_errors_stay_under_the_password_until_you_type_and_the_button_says_what_it_is_doing()
    {
        using var _ = new OwnLastSignIn();
        var login = new LoginViewModel();
        Assert.Equal(LoginViewModel.SignInText, login.SignInButtonText);

        login.IsCheckingPassword = true;
        Assert.Equal(LoginViewModel.SigningInText, login.SignInButtonText);
        login.BusyText = LoginViewModel.CheckingWithSyncText;
        Assert.Equal(LoginViewModel.CheckingWithSyncText, login.SignInButtonText);
        login.IsCheckingPassword = false;
        Assert.Equal(LoginViewModel.SignInText, login.SignInButtonText);
        Assert.Null(login.BusyText);

        login.SignInError = "Incorrect username or password";
        Assert.True(login.HasSignInError);
        login.PasswordText = "x";
        Assert.False(login.HasSignInError);
        login.SignInError = "Incorrect username or password";
        login.UsernameText = "someone";
        Assert.False(login.HasSignInError);
    }

    [Fact]
    public async Task A_slow_check_with_the_sync_service_offers_Cancel_in_place_of_Exit()
    {
        using var _ = new OwnLastSignIn();
        var login = new LoginViewModel { CancelOfferedAfter = TimeSpan.FromMilliseconds(20) };
        login.IsCheckingPassword = true;
        var stop = login.BeginSyncCheck();
        Assert.Equal(LoginViewModel.CheckingWithSyncText, login.SignInButtonText);
        Assert.False(login.CanCancelSyncCheck);
        Assert.True(login.ShowsExit);

        for (var i = 0; i < 100 && !login.CanCancelSyncCheck; i++) await Task.Delay(20, TestContext.Current.CancellationToken);
        Assert.True(login.CanCancelSyncCheck);
        Assert.False(login.ShowsExit);

        login.CancelSyncCheckCommand.Execute(null);
        Assert.True(stop.IsCancellationRequested);
        Assert.False(login.CanCancelSyncCheck);

        login.IsCheckingPassword = false;                  // the sign-in stopped checking: nothing is left waiting
        Assert.True(login.ShowsExit);
        Assert.Null(login.BusyText);
    }

    [Fact]
    public void The_last_username_is_filled_in_and_Not_you_forgets_it()
    {
        using var _ = new OwnLastSignIn();
        Assert.False(new LoginViewModel().IsUsernameRemembered);

        LastSignIn.Save("zthompson");
        var login = new LoginViewModel();
        Assert.Equal(("zthompson", true), (login.UsernameText, login.IsUsernameRemembered));

        login.ForgetUsernameCommand.Execute(null);
        Assert.Equal((string.Empty, false), (login.UsernameText, login.IsUsernameRemembered));
        Assert.Null(LastSignIn.Read());
    }

    [AvaloniaFact]
    public async Task A_failed_sign_in_shows_its_reason_on_the_sign_in_screen_and_a_good_one_is_remembered()
    {
        using var own = new OwnLastSignIn();
        using var db = TestDatabase.Create();
        UserManager.AddUser(new User { Username = "remember.me", FirstName = "Rem", AccessLevel = AccessLevels.Physicist }, "right-pass");
        HomeViewModel? home = null;
        PageFactory? factory = null;
        factory = new PageFactory(name => name switch
        {
            ApplicationPageNames.Login => new LoginViewModel(),
            ApplicationPageNames.Home => home ??= new HomeViewModel(factory!),
            _ => new PageViewModel { PageName = name }
        });
        var main = new MainViewModel(factory);
        try
        {
            var login = Assert.IsType<LoginViewModel>(main.CurrentPage);
            await main.LoginCommand.ExecuteAsync(new[] { "remember.me", "wrong-pass" });
            Assert.Equal("Incorrect username or password", login.SignInError);

            await main.LoginCommand.ExecuteAsync(new[] { "remember.me", "right-pass" });
            Assert.IsType<HomeViewModel>(main.CurrentPage);
            Assert.Equal("remember.me", LastSignIn.Read());
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    private static MainViewModel NewShell()
    {
        HomeViewModel? home = null;
        PageFactory? factory = null;
        factory = new PageFactory(name => name switch
        {
            ApplicationPageNames.Login => new LoginViewModel(),
            ApplicationPageNames.Home => home ??= new HomeViewModel(factory!),
            _ => new PageViewModel { PageName = name }
        });
        return new MainViewModel(factory);
    }

    /// <summary>As a new install: the default administrator only, never signed in with.</summary>
    private static void MakeNewInstall()
    {
        using var connection = Db.Open();
        Db.Execute(connection, "DELETE FROM Users WHERE Username <> 'Admin'");
        Db.Execute(connection, "UPDATE Users SET PasswordResetFlag = 1");
    }

    [AvaloniaFact]
    public void A_new_computer_offers_the_live_sync_server_on_the_sign_in_screen()
    {
        using var own = new OwnLastSignIn();
        using var db = TestDatabase.Create();
        MakeNewInstall();

        var login = Assert.IsType<LoginViewModel>(NewShell().CurrentPage);

        Assert.True(login.IsServerSignInOffered);
        Assert.True(login.SignsInWithServer);
        Assert.Equal("https://sync.olympusmedicalphysics.com", login.ServerAddressText);
        Assert.Contains("sync account", login.Description);

        login.UseSyncServer = false;   // untick: the usual local sign-in
        Assert.False(login.SignsInWithServer);
        Assert.Equal("Sign in with your Olympus credentials.", login.Description);
    }

    [AvaloniaFact]
    public void A_computer_in_use_does_not_offer_a_sync_server_at_sign_in()
    {
        using var own = new OwnLastSignIn();
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();   // its administrator has signed in

        var login = Assert.IsType<LoginViewModel>(NewShell().CurrentPage);

        Assert.False(login.IsServerSignInOffered);
        Assert.False(login.SignsInWithServer);
    }

    [AvaloniaFact]
    public async Task A_plain_http_server_is_refused_at_sign_in_and_nothing_changes()
    {
        using var own = new OwnLastSignIn();
        using var db = TestDatabase.Create();
        MakeNewInstall();
        var main = NewShell();
        var login = Assert.IsType<LoginViewModel>(main.CurrentPage);
        login.ServerAddressText = "http://sync.example.com";

        await main.LoginCommand.ExecuteAsync(new[] { "pat", "pat-password" });

        Assert.Same(login, main.CurrentPage);
        Assert.Contains("https://", login.SignInError);
        Assert.False(login.IsCheckingPassword);
        Assert.Null(Olympus_2.Services.Sync.SyncSettings.ServerAddress(GlobalConfig.ConnectionString));
    }
}
