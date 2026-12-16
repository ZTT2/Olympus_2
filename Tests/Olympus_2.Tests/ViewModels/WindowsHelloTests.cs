using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// Windows Hello (Q33) with a fake in place of Windows: what it may do (lift the idle lock, confirm one signature), when it must not,
/// and what turns it off. No test reaches the real Windows Hello.
/// </summary>
public sealed class WindowsHelloTests : IDisposable
{
    private sealed class FakeHello : IWindowsHello
    {
        public HelloResult Answer { get; set; } = HelloResult.Confirmed;
        public Action? WhileAsking { get; set; }
        public TaskCompletionSource<HelloResult>? Later { get; set; }
        public string? Computer { get; set; } = "computer-1";
        public List<string> Asked { get; } = [];
        public string? WindowsUser { get; set; } = "S-1-5-21-1-2-3-1001";
        public Task<bool> IsAvailableAsync() => Task.FromResult(true);

        public Task<HelloResult> ConfirmAsync(string message)
        {
            Asked.Add(message);
            WhileAsking?.Invoke();
            return Later?.Task ?? Task.FromResult(Answer);
        }
    }

    private sealed class ManualTime : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 12, 15, 9, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan span) => _now += span;
    }

    private const string Secret = "correct horse";
    private readonly TestDatabase _db = TestDatabase.Create();
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "olympus-hello-" + Guid.NewGuid().ToString("N"));
    private readonly FakeHello _windows = new();
    private readonly ManualTime _time = new();
    private readonly PasswordSession _session;
    private readonly HelloUnlock _hello;
    private readonly User _dana;

    public WindowsHelloTests()
    {
        _db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        _dana = Account("dana");
        GlobalConfig.currentUser = _dana;
        _session = new PasswordSession(_time);
        _session.Note(_dana.UserId);
        _hello = new HelloUnlock(_windows, new HelloStore(() => Path.Combine(_folder, HelloStore.FileName)), _session);
    }

    public void Dispose()
    {
        GlobalConfig.currentUser = null;
        HelloUnlock.Current = HelloUnlock.For(new NoWindowsHello());
        _db.Dispose();
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    private static User Account(string name) => UserManager.GetUser(UserManager.AddUser(
        new User { Username = name, FirstName = name, LastName = "Test", Title = "DABR", AccessLevel = AccessLevels.Physicist }, Secret))!;

    private static Task<bool?> Check(User user, string password) => Task.FromResult(IdleLock.IsOwnPassword(user, password));

    private async Task TurnOn() => Assert.Null(await _hello.TurnOnAsync(_dana, Secret, Check));

    private static int AuditRows(string text) => AuditTrail.Recent().Count(e => (e.NewValue ?? "").Contains(text, StringComparison.Ordinal));

    // ------------------------------------------------------------- on and off

    [Fact]
    public async Task It_is_off_until_the_person_turns_it_on_with_the_right_password_and_Windows_Hello()
    {
        Assert.Equal(HelloState.Off, _hello.StateFor(_dana));
        Assert.Equal("Incorrect password.", await _hello.TurnOnAsync(_dana, "wrong", Check));
        Assert.Empty(_windows.Asked);   // Windows is not asked before the password is right
        _windows.Answer = HelloResult.Cancelled;
        Assert.NotNull(await _hello.TurnOnAsync(_dana, Secret, Check));
        Assert.Equal(HelloState.Off, _hello.StateFor(_dana));
        _windows.Answer = HelloResult.Confirmed;
        await TurnOn();
        Assert.Equal(HelloState.On, _hello.StateFor(_dana));
        Assert.Equal(HelloState.Off, _hello.StateFor(Other()));
    }

    private User Other()
    {
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        var other = Account("pat");
        GlobalConfig.currentUser = _dana;
        return other;
    }

    [Fact]
    public async Task The_file_holds_no_password_no_hash_of_it_and_no_Windows_account()
    {
        await TurnOn();
        var text = File.ReadAllText(Path.Combine(_folder, HelloStore.FileName));
        var stored = Db.Query("SELECT Password FROM Users WHERE ID = $id", r => r.Str(0), ("$id", _dana.UserId)).Single()!;
        Assert.DoesNotContain(Secret, text);
        Assert.DoesNotContain(stored, text);
        Assert.DoesNotContain(_windows.WindowsUser!, text);
    }

    [Fact]
    public async Task A_changed_password_turns_it_off()
    {
        await TurnOn();
        UserManager.ChangePassword(_dana.UserId, Secret, "another horse");
        Assert.Equal(HelloState.Off, _hello.StateFor(_dana));
        Assert.Equal(HelloResult.Unavailable, await _hello.ConfirmAsync(_dana, "x"));
        Assert.Single(_windows.Asked);   // only the one of Turn On
    }

    [Theory]
    [InlineData("UPDATE Users SET SuspendedDate = '2026-01-01' WHERE ID = $id")]
    [InlineData("UPDATE Users SET PasswordResetFlag = 1 WHERE ID = $id")]
    [InlineData("UPDATE Users SET Username = 'someone' WHERE ID = $id")]
    [InlineData("DELETE FROM Users WHERE ID = $id")]
    public async Task An_account_that_may_not_sign_in_or_is_another_one_turns_it_off(string change)
    {
        await TurnOn();
        Db.Execute(change, ("$id", _dana.UserId));
        Assert.Equal(HelloState.Off, _hello.StateFor(_dana));
    }

    [Fact]
    public async Task Another_Windows_user_turns_it_off_for_good()
    {
        await TurnOn();
        var first = _windows.WindowsUser;
        _windows.WindowsUser = "S-1-5-21-1-2-3-1002";
        Assert.Equal(HelloState.Off, _hello.StateFor(_dana));
        _windows.WindowsUser = first;
        Assert.Equal(HelloState.Off, _hello.StateFor(_dana));
    }

    [Fact]
    public async Task Another_computer_turns_it_off_and_the_audit_trail_says_so_once()
    {
        await TurnOn();
        _windows.Computer = "computer-2";
        Assert.Equal(HelloState.Off, _hello.StateFor(_dana));
        Assert.Equal(HelloState.Off, _hello.StateFor(_dana));
        Assert.Equal(1, AuditRows(HelloUnlock.TurnedOffItself));
        _windows.Computer = null;   // an id that can't be read never turns it on
        Assert.NotNull(await _hello.TurnOnAsync(_dana, Secret, Check));
    }

    [Fact]
    public async Task A_choice_that_can_not_be_removed_is_audited_once()
    {
        await TurnOn();
        var file = new FileInfo(Path.Combine(_folder, HelloStore.FileName));
        file.IsReadOnly = true;
        try
        {
            _windows.Computer = "computer-2";
            for (var look = 0; look < 3; look++) Assert.Equal(HelloState.Off, _hello.StateFor(_dana));
            Assert.Equal(1, AuditRows(HelloUnlock.TurnedOffItself));
        }
        finally
        {
            file.IsReadOnly = false;
        }
        Assert.Equal(HelloState.Off, _hello.StateFor(_dana));
        await TurnOn();
        _windows.Computer = "computer-3";
        Assert.Equal(HelloState.Off, _hello.StateFor(_dana));
        Assert.Equal(2, AuditRows(HelloUnlock.TurnedOffItself));   // turned on again in between
    }

    [Theory]
    [InlineData("damaged")]
    [InlineData("null")]
    public async Task An_unreadable_file_asks_for_the_password_until_each_person_chooses_again(string content)
    {
        var other = Other();
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, HelloStore.FileName), content);
        Assert.Equal(HelloState.PasswordNeeded, _hello.StateFor(_dana));
        Assert.Equal(HelloResult.Unavailable, await _hello.ConfirmAsync(_dana, "x"));

        Assert.Null(await _hello.TurnOffAsync(_dana, Secret, Check));
        Assert.Equal(HelloState.Off, _hello.StateFor(_dana));
        Assert.Equal(HelloState.PasswordNeeded, _hello.StateFor(other));   // nobody can tell whether it was on for Pat
        await TurnOn();
        Assert.Equal(HelloState.On, _hello.StateFor(_dana));
    }

    [Fact]
    public async Task Turning_it_off_takes_the_password_or_Windows_Hello()
    {
        await TurnOn();
        Assert.Equal("Incorrect password.", await _hello.TurnOffAsync(_dana, "wrong", Check));
        _windows.Answer = HelloResult.Cancelled;
        Assert.NotNull(await _hello.TurnOffAsync(_dana, null, Check));
        _session.End();
        _windows.Answer = HelloResult.Confirmed;
        Assert.NotNull(await _hello.TurnOffAsync(_dana, null, Check));   // the password has to come first
        Assert.Equal(HelloState.PasswordNeeded, _hello.StateFor(_dana));
        Assert.Null(await _hello.TurnOffAsync(_dana, Secret, Check));
        Assert.Equal(HelloState.Off, _hello.StateFor(_dana));

        _session.Note(_dana.UserId);
        await TurnOn();
        Assert.Null(await _hello.TurnOffAsync(_dana, null, Check));
        Assert.Equal(HelloState.Off, _hello.StateFor(_dana));
    }

    [Fact]
    public async Task Without_the_audit_entry_it_is_not_turned_off_by_the_person()
    {
        await TurnOn();
        Db.Execute("ALTER TABLE AuditLog RENAME TO AuditLogGone");
        Assert.NotNull(await _hello.TurnOffAsync(_dana, Secret, Check));
        Assert.Equal(HelloState.On, _hello.StateFor(_dana));
    }

    [Fact]
    public async Task Without_a_password_in_this_session_or_after_twelve_hours_the_password_comes_first()
    {
        await TurnOn();
        _time.Advance(PasswordSession.Longest);
        Assert.Equal(HelloState.PasswordNeeded, _hello.StateFor(_dana));
        Assert.Equal(HelloResult.Unavailable, await _hello.ConfirmAsync(_dana, "x"));
        _session.Note(_dana.UserId);
        Assert.Equal(HelloState.On, _hello.StateFor(_dana));
        _session.End();   // signed out, or Olympus started again
        Assert.Equal(HelloState.PasswordNeeded, _hello.StateFor(_dana));
        _session.Note(_dana.UserId + 1);   // a password of another account
        Assert.Equal(HelloState.PasswordNeeded, _hello.StateFor(_dana));
        _session.Note(_dana.UserId);
        _time.Advance(TimeSpan.FromHours(-1));   // the clock was set back
        Assert.Equal(HelloState.PasswordNeeded, _hello.StateFor(_dana));
    }

    [Fact]
    public async Task An_account_suspended_while_Windows_asks_is_not_confirmed()
    {
        await TurnOn();
        _windows.WhileAsking = () => Db.Execute("UPDATE Users SET SuspendedDate = '2026-01-01' WHERE ID = $id", ("$id", _dana.UserId));
        Assert.Equal(HelloResult.Unavailable, await _hello.ConfirmAsync(_dana, "x"));
    }

    [Fact]
    public void Sign_in_and_sign_out_start_and_end_the_password_session()
    {
        Assert.Equal(SignInResult.Succeeded, UserAuthentication.SignIn("dana", Secret, out _));
        Assert.True(PasswordSession.Current.IsOpenFor(_dana.UserId!.Value));
        UserAuthentication.Logout();
        Assert.False(PasswordSession.Current.IsOpenFor(_dana.UserId!.Value));
    }

    // ------------------------------------------------------------- the idle lock

    private IdleLockViewModel Locked(Func<User?>? user = null)
    {
        var lockVm = new IdleLockViewModel(new IdleLock(_time, () => true, () => false, 5), user ?? (() => _dana), () => { }, hello: _hello);
        Assert.True(lockVm.Lock.LockNow());
        return lockVm;
    }

    [AvaloniaFact]
    public async Task It_lifts_the_lock_and_the_audit_trail_names_it()
    {
        Assert.False(Locked().CanUseHello);
        await TurnOn();
        var vm = Locked();
        Assert.True(vm.CanUseHello);
        vm.UnlockWithHelloCommand.Execute(null);
        Assert.False(vm.IsLocked);
        Assert.Equal(1, AuditRows("Unlocked with Windows Hello"));
    }

    [AvaloniaFact]
    public async Task A_cancelled_question_keeps_the_lock_and_the_password_still_works()
    {
        await TurnOn();
        var vm = Locked();
        _windows.Answer = HelloResult.Cancelled;
        vm.UnlockWithHelloCommand.Execute(null);
        Assert.True(vm.IsLocked);
        Assert.True(vm.HasMessage);
        Assert.Equal(0, AuditRows("Unlocked with Windows Hello"));
        vm.Password = Secret;
        vm.UnlockCommand.Execute(null);
        Assert.False(vm.IsLocked);
    }

    [AvaloniaFact]
    public async Task An_answer_for_an_account_that_is_no_longer_signed_in_lifts_nothing()
    {
        await TurnOn();
        User? signedIn = _dana;
        var vm = Locked(() => signedIn);
        _windows.WhileAsking = () => signedIn = new User { UserId = _dana.UserId + 1, Username = "pat" };
        vm.UnlockWithHelloCommand.Execute(null);
        Assert.True(vm.IsLocked);
    }

    [AvaloniaFact]
    public async Task An_account_suspended_before_the_unlock_keeps_the_lock()
    {
        await TurnOn();
        var ended = 0;
        var vm = new IdleLockViewModel(new IdleLock(_time, () => true, () => false, 5), () => _dana, () => { }, hello: _hello, mayContinue: _ => false)
        {
            EndAccount = () => ended++
        };
        Assert.True(vm.Lock.LockNow());
        vm.UnlockWithHelloCommand.Execute(null);
        Assert.True(vm.IsLocked);
        Assert.Equal(1, ended);
        Assert.Equal(0, AuditRows("Unlocked with Windows Hello"));
    }

    // ------------------------------------------------------------- Sign and Lock

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_late_answer_signs_nothing_once_the_dialog_is_gone_or_the_lock_came_on(bool dialogGone)
    {
        await TurnOn();
        var signed = new List<string?>();
        var vm = Signer(signed);
        _windows.Later = new TaskCompletionSource<HelloResult>();
        var signing = vm.SignCommand.ExecuteAsync(null);
        if (dialogGone) vm.Closed();   // Esc or a click outside the dialog
        else
        {
            var idle = new IdleLock(_time, () => true, () => false, 5);
            idle.LockNow();
            idle.Unlock();
        }
        _windows.Later.SetResult(HelloResult.Confirmed);
        await signing;
        Assert.Empty(signed);
        if (dialogGone) return;
        _windows.Later = null;
        await vm.SignCommand.ExecuteAsync(null);   // a new confirmation after the unlock signs
        Assert.Equal(["Windows Hello"], signed);
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Esc_or_a_click_beside_the_dialog_while_Windows_asks_signs_nothing(bool escape)
    {
        var (_, unit) = _db.AddSiteAndUnit("Mercy Hospital", "SN-H1");
        var site = EquipmentManager.GetSites().Single(s => s.Name == "Mercy Hospital");
        var session = new Olympus_2.Models.Testing.TestSession
        {
            UnitId = unit.id!.Value, UnitType = "CT", TestDate = DateTime.Today, Status = Olympus_2.Models.Testing.TestSession.Complete,
            TestType = "Annual survey", Physicist = "dana Test"
        };
        Olympus_2.Models.Testing.TestManager.SaveSession(session);
        await TurnOn();
        HelloUnlock.Current = _hello;
        var dialogs = new DialogManager();
        UnitTabDialogs.Register(dialogs);
        var testing = new UnitTestingViewModel(dialogs, readOnly: false, (_, _, _) => { });
        testing.Load(unit, site);
        var (window, host) = DialogProbe.Show(dialogs);
        testing.SelectedSession = testing.Sessions.Single(s => s.Id == session.Id);
        testing.SignCommand.Execute(null);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        testing.Check?.SignAnywayCommand.Execute(null);
        Assert.True(DialogProbe.IsOpen(host));
        var signer = Assert.IsType<SignTestViewModel>(testing.Signer);
        signer.SignedBy = "Dana";
        signer.Credentials = "DABR";

        _windows.Later = new TaskCompletionSource<HelloResult>();
        var signing = signer.SignCommand.ExecuteAsync(null);
        Assert.Equal(2, _windows.Asked.Count);   // Turn On, and the question that still waits
        if (escape) window.KeyPress(Avalonia.Input.Key.Escape, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.Escape, null);
        else
        {
            window.MouseDown(new Avalonia.Point(20, 500), Avalonia.Input.MouseButton.Left);
            window.MouseUp(new Avalonia.Point(20, 500), Avalonia.Input.MouseButton.Left);
        }
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        _windows.Later.SetResult(HelloResult.Confirmed);
        await signing;

        Assert.False(Olympus_2.Models.Testing.TestManager.GetSession(session.Id!.Value)!.IsSigned);
        Assert.DoesNotContain(AuditTrail.For("TestSession", session.Id!.Value.ToString()), e => e.Action is AuditTrail.Signed or AuditTrail.Confirmed);
        Assert.Null(testing.Signer);   // the dialog did go away
        window.Close();
    }

    [Fact]
    public void Typed_text_can_never_stand_for_a_method()
    {
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        Assert.Throws<ArgumentException>(() => AuditTrail.RecordConfirmation(transaction, "TestSession", "1", "Windows Hello)"));
        AuditTrail.RecordConfirmation(transaction, "TestSession", "1", "password");
        transaction.Commit();
        var entry = Assert.Single(AuditTrail.For("TestSession", "1"));
        Assert.Equal((AuditTrail.Confirmed, "password", "dana"), (entry.Action, entry.NewValue, entry.UserName));
    }

    private SignTestViewModel Signer(List<string?> signed) =>
        new(new DialogManager(), "Sign Test", "Annual survey", null, (_, _, method) => signed.Add(method), hello: _hello) { SignedBy = "Dana", Credentials = "DABR" };

    [AvaloniaFact]
    public void With_it_off_signing_is_as_before()
    {
        var signed = new List<string?>();
        var vm = Signer(signed);
        Assert.False(vm.AsksToConfirm);
        vm.SignCommand.Execute(null);
        Assert.Equal([null], signed);
        Assert.Empty(_windows.Asked);
    }

    [AvaloniaFact]
    public async Task Each_signature_gets_one_confirmation_of_its_own()
    {
        await TurnOn();
        var signed = new List<string?>();
        Signer(signed).SignCommand.Execute(null);
        Signer(signed).SignCommand.Execute(null);
        Assert.Equal(["Windows Hello", "Windows Hello"], signed);
        Assert.Equal(3, _windows.Asked.Count);   // Turn On and the two signatures
    }

    [AvaloniaFact]
    public async Task Cancelled_not_ready_closed_or_signed_out_signs_nothing()
    {
        await TurnOn();
        var signed = new List<string?>();
        var vm = Signer(signed);
        _windows.Answer = HelloResult.Cancelled;
        vm.SignCommand.Execute(null);
        Assert.True(vm.HasValidationMessage);
        Assert.False(vm.UsesPassword);

        _windows.Answer = HelloResult.Confirmed;
        _windows.WhileAsking = () => GlobalConfig.currentUser = null;
        vm.SignCommand.Execute(null);
        GlobalConfig.currentUser = _dana;
        _windows.WhileAsking = () => vm.CancelCommand.Execute(null);
        vm.SignCommand.Execute(null);
        Assert.Empty(signed);

        _windows.WhileAsking = null;
        var next = Signer(signed);
        _windows.Answer = HelloResult.Unavailable;
        next.SignCommand.Execute(null);
        Assert.True(next.ShowsPassword);
        Assert.Empty(signed);
    }

    [AvaloniaFact]
    public async Task The_password_is_offered_and_a_wrong_one_signs_nothing()
    {
        await TurnOn();
        var signed = new List<string?>();
        var vm = Signer(signed);
        vm.SwitchMethodCommand.Execute(null);
        vm.Password = "wrong";
        vm.SignCommand.Execute(null);
        Assert.Empty(signed);
        vm.SignCommand.Execute(null);   // the box was emptied: the old entry is not used again
        Assert.Empty(signed);
        vm.Password = Secret;
        vm.SignCommand.Execute(null);
        Assert.Equal(["password"], signed);
        Assert.Single(_windows.Asked);
    }

    [AvaloniaFact]
    public async Task After_the_session_ran_out_signing_takes_the_password_only()
    {
        await TurnOn();
        _session.End();
        var signed = new List<string?>();
        var vm = Signer(signed);
        Assert.True(vm.ShowsPassword);
        Assert.False(vm.CanSwitch);
        vm.SignCommand.Execute(null);
        Assert.Empty(signed);
    }

    [AvaloniaFact]
    public async Task Settings_shows_it_turns_it_on_and_off_and_writes_the_audit_trail()
    {
        var notices = new List<string>();
        var vm = new WindowsHelloViewModel(notices.Add, _hello);
        await vm.Load();
        Assert.True(vm.IsShown);
        Assert.False(vm.IsOn);
        Assert.False(vm.TurnOnCommand.CanExecute(null));
        vm.Password = Secret;
        await vm.TurnOnCommand.ExecuteAsync(null);
        Assert.True(vm.IsOn);
        Assert.Null(vm.Password);
        _windows.Answer = HelloResult.Cancelled;
        await vm.TurnOffCommand.ExecuteAsync(null);
        Assert.True(vm.IsOn);
        Assert.True(vm.HasMessage);
        vm.Password = Secret;
        await vm.TurnOffCommand.ExecuteAsync(null);
        Assert.False(vm.IsOn);
        Assert.Equal(2, AuditTrail.Recent().Count(e => e.Field == "Windows Hello"));
        Assert.Equal(2, notices.Count);
    }

    [Fact]
    public async Task Without_Windows_Hello_nothing_shows()
    {
        var vm = new WindowsHelloViewModel(_ => { }, HelloUnlock.For(new NoWindowsHello()));
        await vm.Load();
        Assert.False(vm.IsShown);
    }
}
