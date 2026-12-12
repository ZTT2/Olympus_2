using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus.Sync.Contracts;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Olympus_2.Views.SimMed;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// The idle lock (D227, HIPAA checklist row 19): it locks after the set time without input, input starts the time again, Off
/// never locks, a running Sim Med scenario holds it, only the locking account's password unlocks, Sign out instead and five
/// wrong passwords sign out, the patient monitor and Sim Med panels are never covered, and nothing open is lost.
/// </summary>
public class IdleLockTests
{
    private sealed class ManualTime : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan span) => _now += span;
    }

    /// <summary>A page with an edit in progress and (when asked) unsaved work that asks before it is left.</summary>
    private sealed class EditingPage : PageViewModel, IPageLeaveGuard
    {
        public string Draft { get; set; } = string.Empty;
        public bool HasUnsavedWork { get; set; }
        public Action? Afterwards { get; private set; }

        public bool TryLeave(Action leave)
        {
            if (!HasUnsavedWork) return true;
            Afterwards = leave;
            return false;
        }

        public void Settle()
        {
            HasUnsavedWork = false;
            Afterwards?.Invoke();
        }
    }

    private static IdleLock Clock(ManualTime time, int? minutes = 15, bool signedIn = true, Func<bool>? held = null) =>
        new(time, () => signedIn, held ?? (() => false), minutes);

    [Fact]
    public void Locks_after_the_set_time_without_input()
    {
        var time = new ManualTime();
        var idle = Clock(time);
        var changes = 0;
        idle.LockChanged += (_, _) => changes++;

        time.Advance(TimeSpan.FromMinutes(14.9));
        Assert.False(idle.Check());
        time.Advance(TimeSpan.FromMinutes(0.1));
        Assert.True(idle.Check());
        Assert.True(idle.IsLocked);
        Assert.Equal(1, changes);
    }

    [Fact]
    public void Input_starts_the_time_again()
    {
        var time = new ManualTime();
        var idle = Clock(time, minutes: 5);

        time.Advance(TimeSpan.FromMinutes(4));
        idle.NoteInput();
        time.Advance(TimeSpan.FromMinutes(4));
        Assert.False(idle.Check());
        time.Advance(TimeSpan.FromMinutes(1));
        Assert.True(idle.Check());
    }

    [Fact]
    public void Off_never_locks_and_nobody_signed_in_never_locks()
    {
        var time = new ManualTime();
        var off = Clock(time, minutes: null);
        var signedOut = Clock(time, signedIn: false);

        time.Advance(TimeSpan.FromDays(2));
        Assert.False(off.Check());
        Assert.False(signedOut.Check());
    }

    [Fact]
    public void A_running_scenario_holds_the_timer_and_the_full_time_is_left_after_it()
    {
        var time = new ManualTime();
        var running = true;
        var idle = Clock(time, held: () => running);

        time.Advance(TimeSpan.FromHours(3));
        Assert.False(idle.Check());

        running = false;
        time.Advance(TimeSpan.FromMinutes(14));
        Assert.False(idle.Check());
        time.Advance(TimeSpan.FromMinutes(1));
        Assert.True(idle.Check());
    }

    [AvaloniaFact]
    public void Starting_a_Sim_Med_scenario_holds_the_lock_until_the_page_closes()
    {
        var console = new SimMedViewModel();
        try
        {
            Assert.False(console.HoldsIdleLock);
            console.StartScenarioCommand.Execute(null);
            Assert.True(console.HoldsIdleLock);
            Assert.True(SimMedViewModel.AnyScenarioRunning);
        }
        finally
        {
            console.Dispose();
        }

        Assert.False(console.HoldsIdleLock);
    }

    [Theory]
    [InlineData(null, 15)]
    [InlineData("Off", null)]
    [InlineData("off", null)]
    [InlineData("30", 30)]
    [InlineData("2", 5)]
    [InlineData("600", 60)]
    [InlineData("soon", 15)]
    public void The_stored_setting_reads_back_within_its_range(string? stored, int? expected) =>
        Assert.Equal(expected, IdleLock.Parse(stored));

    [Fact]
    public void The_setting_is_saved_on_this_computer_and_does_not_sync()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        Assert.Equal(IdleLock.DefaultMinutes, IdleLock.ReadSetting());

        IdleLock.SaveSetting(30);
        Assert.Equal(30, IdleLock.ReadSetting());
        IdleLock.SaveSetting(null);
        Assert.Null(IdleLock.ReadSetting());
        Assert.Throws<ArgumentOutOfRangeException>(() => IdleLock.SaveSetting(3));

        var settings = SyncSchema.Find("AppSettings");
        Assert.NotNull(settings);
        Assert.DoesNotContain(IdleLock.MinutesKey, settings!.SyncedKeys ?? []);
    }

    /// <summary>Signed in as Admin on the editing page, with the shell's idle clock in the test's hand.</summary>
    private static (MainViewModel Main, HomeViewModel Home, EditingPage Page, ManualTime Time) SignedIn()
    {
        var time = new ManualTime();
        var page = new EditingPage { PageName = ApplicationPageNames.Shielding };
        HomeViewModel? home = null;
        PageFactory? factory = null;
        factory = new PageFactory(name => name switch
        {
            ApplicationPageNames.Login => new LoginViewModel(),
            ApplicationPageNames.Home => home ??= new HomeViewModel(factory!),
            ApplicationPageNames.Shielding => page,
            _ => new PageViewModel { PageName = name }
        });
        var main = new MainViewModel(factory, time, () => false);
        main.LoginCommand.Execute(new[] { "Admin", "Admin" });
        var shell = Assert.IsType<HomeViewModel>(main.CurrentPage);
        shell.GoToShieldingCommand.Execute(null);
        Assert.Same(page, shell.CurrentView);
        return (main, shell, page, time);
    }

    private static void LockNow(MainViewModel main, ManualTime time)
    {
        time.Advance(TimeSpan.FromMinutes(IdleLock.DefaultMinutes));
        main.IdleLock.Check();
        Assert.True(main.IdleLock.IsShown);
    }

    [AvaloniaFact]
    public void Unlocking_needs_the_accounts_own_password_and_keeps_the_page_and_the_edit()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        try
        {
            var (main, home, page, time) = SignedIn();
            page.Draft = "half-typed note";
            LockNow(main, time);
            Assert.Contains("Admin", main.IdleLock.AccountText);

            main.IdleLock.Password = "wrong";
            main.IdleLock.UnlockCommand.Execute(null);
            Assert.True(main.IdleLock.IsLocked);
            Assert.StartsWith(IdleLockViewModel.WrongPasswordMessage, main.IdleLock.Message);
            Assert.Equal(string.Empty, main.IdleLock.Password);

            main.IdleLock.Password = "Admin";
            main.IdleLock.UnlockCommand.Execute(null);
            Assert.False(main.IdleLock.IsLocked);
            Assert.NotNull(main.CurrentUser);
            Assert.Same(home, main.CurrentPage);
            Assert.Same(page, home.CurrentView);
            Assert.Equal("half-typed note", page.Draft);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Another_accounts_password_does_not_unlock()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        try
        {
            TestSupport.TestUsers.AddAccount("other", AccessLevels.Physicist);
            var (main, _, _, time) = SignedIn();
            LockNow(main, time);

            main.IdleLock.Password = "test-pass";
            main.IdleLock.UnlockCommand.Execute(null);
            Assert.True(main.IdleLock.IsLocked);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void Suspended_account_cannot_unlock()
    {
        using var db = TestDatabase.Create();
        try
        {
            TestSupport.TestUsers.SignInAsAdmin(db);
            var pat = TestSupport.TestUsers.AddAccount("pat", AccessLevels.Physicist);
            Assert.True(IdleLock.IsOwnPassword(pat, "test-pass"));

            // ADM.03: suspended on this computer (or by a pulled row) while the lock screen showed: the right password no longer unlocks.
            UserManager.SetSuspended(pat.UserId!.Value, suspended: true);
            Assert.False(IdleLock.IsOwnPassword(pat, "test-pass"));

            // ADM.10: the same for an access end date that has passed.
            UserManager.SetSuspended(pat.UserId!.Value, suspended: false);
            Assert.True(IdleLock.IsOwnPassword(pat, "test-pass"));
            var ended = UserManager.GetUser(pat.UserId)!;
            ended.ActiveUntil = DateTime.Today.AddDays(-1);
            UserManager.UpdateUser(ended);
            Assert.False(IdleLock.IsOwnPassword(pat, "test-pass"));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Sign_out_instead_signs_out_and_lifts_the_lock()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        try
        {
            var (main, _, _, time) = SignedIn();
            LockNow(main, time);

            main.IdleLock.SignOutInsteadCommand.Execute(null);
            Assert.Null(main.CurrentUser);
            Assert.False(main.IdleLock.IsLocked);
            Assert.IsType<LoginViewModel>(main.CurrentPage);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Sign_out_instead_waits_for_the_unsaved_work_question_and_a_cancel_keeps_it_locked()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        try
        {
            var (main, _, page, time) = SignedIn();
            page.HasUnsavedWork = true;
            LockNow(main, time);

            // The page asks: the lock screen steps aside for the question, but the app stays locked.
            main.IdleLock.SignOutInsteadCommand.Execute(null);
            Assert.NotNull(main.CurrentUser);
            Assert.True(main.IdleLock.IsLocked);
            Assert.False(main.IdleLock.IsShown);

            // Cancel: the question closes, still signed in, so the lock screen comes back.
            main.IdleLock.SignOutQuestionClosed();
            Assert.True(main.IdleLock.IsShown);

            // Again, and this time Save or Discard: signed out, lock lifted.
            main.IdleLock.SignOutInsteadCommand.Execute(null);
            page.Settle();
            Assert.Null(main.CurrentUser);
            Assert.False(main.IdleLock.IsLocked);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Five_wrong_passwords_sign_out()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        try
        {
            var (main, _, _, time) = SignedIn();
            LockNow(main, time);

            for (var i = 1; i < IdleLockViewModel.MaxAttempts; i++)
            {
                main.IdleLock.Password = "wrong";
                main.IdleLock.UnlockCommand.Execute(null);
                Assert.NotNull(main.CurrentUser);
            }

            main.IdleLock.Password = "wrong";
            main.IdleLock.UnlockCommand.Execute(null);
            Assert.Null(main.CurrentUser);
            Assert.False(main.IdleLock.IsLocked);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Signing_out_any_other_way_lifts_the_lock()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        try
        {
            var (main, _, _, time) = SignedIn();
            LockNow(main, time);
            main.LogoutCommand.Execute(null);
            Assert.False(main.IdleLock.IsLocked);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void The_patient_monitor_and_Sim_Med_panels_are_exempt_and_the_viewer_windows_are_not()
    {
        Assert.True(typeof(IIdleLockExempt).IsAssignableFrom(typeof(PatientMonitorWindow)));
        Assert.True(typeof(IIdleLockExempt).IsAssignableFrom(typeof(SimMedPanelWindow)));
        Assert.False(typeof(IIdleLockExempt).IsAssignableFrom(typeof(DicomViewerWindow)));
        Assert.False(typeof(IIdleLockExempt).IsAssignableFrom(typeof(ViewerSidePanelWindow)));
        Assert.False(typeof(IIdleLockExempt).IsAssignableFrom(typeof(MainWindow)));
    }

    private sealed class ExemptWindow : Window, IIdleLockExempt;

    [AvaloniaFact]
    public void A_lock_covers_every_other_visible_window_but_never_an_exempt_one()
    {
        var main = new Window();
        var viewer = new Window();
        var monitor = new ExemptWindow();
        var hidden = new Window();
        main.Show();
        viewer.Show();
        monitor.Show();
        try
        {
            var covered = IdleLockInput.WindowsToCover([main, viewer, monitor, hidden], main);
            Assert.Equal([viewer], covered);
        }
        finally
        {
            main.Close();
            viewer.Close();
            monitor.Close();
        }
    }

    [AvaloniaFact]
    public void The_main_window_can_read_whether_a_dialog_is_open()
    {
        var host = new ShadUI.DialogHost();
        Assert.True((AvaloniaPropertyRegistry.Instance.FindRegistered(host, "HasOpenDialog")
                     ?? AvaloniaPropertyRegistry.Instance.FindRegistered(host, "IsDialogOpen")) is not null);
        Assert.False(MainWindow.HasOpenDialog(host));
    }
}
