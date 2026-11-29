using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

public class LoadStateTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    /// <summary>Pumps the UI thread until the task finishes (a pool read posts its result back to it).</summary>
    private static void PumpUntil(Task task)
    {
        var deadline = DateTime.UtcNow + Patience;
        while (!task.IsCompleted)
        {
            Assert.True(DateTime.UtcNow < deadline, "The load did not finish in time.");
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(1);
        }

        Dispatcher.UIThread.RunJobs();
    }

    private static string ReadLog()
    {
        using var stream = new FileStream(LogService.CurrentFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return new StreamReader(stream).ReadToEnd();
    }

    [AvaloniaFact]
    public async Task Loader_reads_inline_by_default()
    {
        Assert.True(Loader.RunInline);
        var caller = Environment.CurrentManagedThreadId;
        var task = Loader.Read(() => Environment.CurrentManagedThreadId);
        Assert.True(task.IsCompletedSuccessfully);
        Assert.Equal(caller, await task);
    }

    [AvaloniaFact]
    public async Task Loader_reads_on_the_pool_when_not_inline()
    {
        var caller = Environment.CurrentManagedThreadId;
        Loader.RunInline = false;
        try
        {
            var reader = await Loader.Read(() => Environment.CurrentManagedThreadId).WaitAsync(Patience);
            Assert.NotEqual(caller, reader);
        }
        finally
        {
            Loader.RunInline = true;
        }
    }

    [AvaloniaFact]
    public async Task Heavy_runs_on_the_pool_when_not_inline()
    {
        var caller = Environment.CurrentManagedThreadId;
        Assert.Equal(caller, await Loader.Heavy(() => Environment.CurrentManagedThreadId));
        Loader.RunHeavyInline = false;
        try
        {
            var worker = await Loader.Heavy(() => Environment.CurrentManagedThreadId).WaitAsync(Patience);
            Assert.NotEqual(caller, worker);
        }
        finally
        {
            Loader.RunHeavyInline = true;
        }
    }

    [Fact]
    public void LoadState_applies_the_result_and_clears_IsLoading()
    {
        var state = new LoadState();
        var applied = new List<int>();
        var task = state.Run("units", () => 42, applied.Add);

        Assert.True(task.IsCompleted);   // inline: finished before Run returns
        Assert.Equal(new[] { 42 }, applied);
        Assert.False(state.IsLoading);
        Assert.Null(state.Error);
        Assert.False(state.HasError);
    }

    [Fact]
    public void LoadState_failure_keeps_data_sets_Error_and_logs()
    {
        var state = new LoadState();
        var applied = new List<int>();
        var what = $"units {Guid.NewGuid():N}";

        state.Run<int>(what, () => throw new InvalidOperationException("boom"), applied.Add);
        Assert.Empty(applied);
        Assert.Equal("boom", state.Error);
        Assert.True(state.HasError);
        Assert.False(state.IsLoading);
        Assert.Contains($"[ERROR] Could not load {what}", ReadLog());

        var other = new LoadState();
        other.Run<int>("units", () => throw new Exception("x"), applied.Add);
        Assert.Empty(applied);
        Assert.Equal("Could not load units.", other.Error);
    }

    [Fact]
    public void LoadState_Retry_reruns_the_failed_load_and_clears_Error()
    {
        var state = new LoadState();
        var applied = new List<int>();
        var calls = 0;
        state.Run("units", () => ++calls == 1 ? throw new InvalidOperationException("boom") : 7, applied.Add);
        Assert.True(state.HasError);
        Assert.Empty(applied);

        state.RetryCommand.Execute(null);

        Assert.Equal(new[] { 7 }, applied);
        Assert.False(state.HasError);
        Assert.Null(state.Error);
        Assert.Equal(2, calls);
    }

    [Fact]
    public void Error_shows_the_most_recent_failure_that_is_still_failing()
    {
        var state = new LoadState();
        state.Run<int>("a", () => throw new InvalidOperationException("a failed"), _ => { });
        state.Run<int>("b", () => throw new InvalidOperationException("b failed"), _ => { });
        state.Run("a", () => 1, _ => { });   // frees a's slot in a dictionary
        state.Run<int>("c", () => throw new InvalidOperationException("c failed"), _ => { });   // c reuses it, so it enumerates before b
        Assert.Equal("c failed", state.Error);

        // d fails and succeeds while b and c are still failing: the message is recomputed from the failures that remain.
        state.Run<int>("d", () => throw new InvalidOperationException("d failed"), _ => { });
        state.Run("d", () => 1, _ => { });
        Assert.Equal("c failed", state.Error);

        state.Run("b", () => 1, _ => { });
        Assert.Equal("c failed", state.Error);

        state.Run("c", () => 1, _ => { });
        Assert.Null(state.Error);
        Assert.False(state.HasError);
    }

    [Fact]
    public void Forget_drops_a_failed_load_and_its_retry()
    {
        var state = new LoadState();
        var applied = 0;
        var fail = true;
        state.Run("a", () => fail ? throw new InvalidOperationException("a failed") : 1, _ => applied++);
        state.Run<int>("b", () => throw new InvalidOperationException("b failed"), _ => { });
        Assert.Equal("b failed", state.Error);

        state.Forget("b");
        Assert.Equal("a failed", state.Error);   // the failure that remains

        state.Forget("a");
        state.Forget("never loaded");            // nothing to drop: no error
        Assert.False(state.HasError);

        fail = false;
        state.RetryCommand.Execute(null);
        Assert.Equal(0, applied);                // a forgotten load is not retried
    }

    [Fact]
    public void Retry_skips_a_failure_that_an_earlier_rerun_already_reloaded()
    {
        var state = new LoadState();
        var fail = true;
        var details = new List<string>();
        void LoadDetails(string from) =>
            state.Run("details", () => fail ? throw new InvalidOperationException("details failed") : from, details.Add);

        // The list fails, then its details fail on their own; a list reload always reloads the details.
        state.Run("list", () => fail ? throw new InvalidOperationException("list failed") : 1, _ => LoadDetails("from the list"));
        LoadDetails("stale");
        Assert.Equal("details failed", state.Error);

        fail = false;
        state.RetryCommand.Execute(null);

        Assert.Equal(new[] { "from the list" }, details);   // the stale details load was not run a second time
        Assert.False(state.HasError);
    }

    [AvaloniaFact]
    public void Forget_supersedes_a_running_load()
    {
        var state = new LoadState();
        var applied = 0;
        using var gate = new ManualResetEventSlim(false);
        Loader.RunInline = false;
        try
        {
            var running = state.Run("units", () =>
            {
                gate.Wait(Patience);
                return 1;
            }, _ => applied++);

            state.Forget("units");
            gate.Set();
            PumpUntil(running);

            Assert.Equal(0, applied);
            Assert.False(state.HasError);
            Assert.False(state.IsLoading);
        }
        finally
        {
            gate.Set();
            Loader.RunInline = true;
        }
    }

    [AvaloniaFact]
    public void LoadState_ignores_a_superseded_load()
    {
        var state = new LoadState();
        var applied = new List<int>();
        var applyThreads = new List<int>();
        var caller = Environment.CurrentManagedThreadId;
        using var gate = new ManualResetEventSlim(false);
        Loader.RunInline = false;
        try
        {
            var first = state.Run("units", () =>
            {
                gate.Wait(Patience);
                return 1;
            }, v =>
            {
                applied.Add(v);
                applyThreads.Add(Environment.CurrentManagedThreadId);
            });
            var second = state.Run("units", () => 2, v =>
            {
                applied.Add(v);
                applyThreads.Add(Environment.CurrentManagedThreadId);
            });

            PumpUntil(second);
            Assert.Equal(new[] { 2 }, applied);
            Assert.True(state.IsLoading);   // the first is still reading

            gate.Set();
            PumpUntil(first);

            Assert.Equal(new[] { 2 }, applied);
            Assert.All(applyThreads, id => Assert.Equal(caller, id));   // applied on the calling (UI) thread
            Assert.False(state.IsLoading);
            Assert.False(state.HasError);
        }
        finally
        {
            gate.Set();
            Loader.RunInline = true;
        }
    }

    public static TheoryData<Exception, string> Mappings() => new()
    {
        { new UnauthorizedAccessException("Not allowed."), "Fallback." },   // WP-74: never thrown by Olympus code, so not shown
        { new InvalidOperationException("Broken rule."), "Fallback." },   // WP-74: never thrown by Olympus code, so not shown
        { new ArgumentException("Bad value."), "Fallback." },
        { new SqliteException("busy", 5), UserMessages.DatabaseBusy },
        { new SqliteException("locked", 6), UserMessages.DatabaseBusy },
        { new SqliteException("corrupt", 11), "Fallback." },
        { new Exception("x"), "Fallback." },
    };

    [Theory]
    [MemberData(nameof(Mappings))]
    public void UserMessages_For_maps_exceptions(Exception error, string expected)
    {
        Assert.Equal(expected, UserMessages.For(error, "Fallback."));
    }

    [Fact]
    public void The_database_busy_message_is_plain()
    {
        Assert.Equal("The database is busy. Try again in a moment.", UserMessages.DatabaseBusy);
    }

    private sealed class Probe : ViewModelBase
    {
        public string? Run(Action action) => Attempt(action);
        public string? Run(Action action, string fallback) => Attempt(action, fallback);
        public bool RunWithToast(Action action) => Try("Saving", action, "Saved.", "Could not save.");
        public Task<string?> RunAsync(Func<Task> action, string fallback) => AttemptAsync(action, fallback);
        public Task<bool> RunWithToastAsync(Func<Task> action) => TryAsync("Saving", action, "Saved.", "Could not save.");
    }

    [AvaloniaFact]
    public async Task AttemptAsync_returns_null_on_success_and_the_message_on_failure()
    {
        var probe = new Probe();
        Assert.Null(await probe.RunAsync(() => Task.CompletedTask, "Could not export."));
        Assert.Equal("Could not export.", await probe.RunAsync(() => Task.FromException(new IOException("disk")), "Could not export."));

        // A failure after an await is caught too, and our own exception types keep their message.
        Assert.Equal("refused", await probe.RunAsync(async () =>
        {
            await Task.Yield();
            throw new UnauthorizedAccessException("refused");
        }, "Could not export."));

        Assert.True(await probe.RunWithToastAsync(() => Task.CompletedTask));
        Assert.False(await probe.RunWithToastAsync(() => Task.FromException(new IOException("disk"))));
    }

    [Fact]
    public void Attempt_returns_null_on_success_and_the_message_on_failure()
    {
        var probe = new Probe();
        Assert.Null(probe.Run(() => { }));
        Assert.Equal("boom", probe.Run(() => throw new InvalidOperationException("boom")));
        Assert.Equal("That didn't work. The details are in the log.", probe.Run(() => throw new Exception("x")));
        Assert.Equal("Could not save.", probe.Run(() => throw new Exception("x"), "Could not save."));
        Assert.Equal("boom", probe.Run(() => throw new ArgumentException("boom"), "Could not save."));

        // No ToastManager: Try still reports the outcome and shows nothing.
        Assert.True(probe.RunWithToast(() => { }));
        Assert.False(probe.RunWithToast(() => throw new Exception("x")));
    }

    [AvaloniaFact]
    public void Sign_in_leaves_IsCheckingPassword_false()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        var login = new LoginViewModel();
        HomeViewModel? home = null;
        PageFactory? factory = null;
        factory = new PageFactory(name => name switch
        {
            ApplicationPageNames.Login => login,
            ApplicationPageNames.Home => home ??= new HomeViewModel(factory!),
            _ => new DashboardViewModel()
        });
        var main = new MainViewModel(factory);
        var changes = new List<bool>();
        login.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(LoginViewModel.IsCheckingPassword)) changes.Add(login.IsCheckingPassword);
        };

        main.LoginCommand.Execute(new[] { "Admin", "Admin" });

        Assert.Equal(new[] { true, false }, changes);
        Assert.False(login.IsCheckingPassword);
        Assert.IsType<HomeViewModel>(main.CurrentPage);
        Assert.True(main.IsAdministrator);
        Assert.Equal("Admin", GlobalConfig.currentUser?.Username);
    }

    [AvaloniaFact]
    public void Save_and_Sign_In_sets_IsCheckingPassword_and_a_second_save_meanwhile_does_nothing()
    {
        using var db = TestDatabase.Create();                           // the default Admin must choose a new password
        var login = new LoginViewModel();
        HomeViewModel? home = null;
        PageFactory? factory = null;
        factory = new PageFactory(name => name switch
        {
            ApplicationPageNames.Login => login,
            ApplicationPageNames.Home => home ??= new HomeViewModel(factory!),
            _ => new DashboardViewModel()
        });
        var main = new MainViewModel(factory);
        login.UsernameText = "Admin";
        login.PasswordText = "Admin";                                   // typed at sign-in; the save checks it again
        main.LoginCommand.Execute(login.LoginParameters);
        Assert.True(login.IsPasswordChangeRequired);
        login.NewPassword = login.ConfirmNewPassword = "brand-new";

        var changes = new List<bool>();
        User? secondSave = null;
        var secondTried = false;
        login.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(LoginViewModel.IsCheckingPassword)) return;
            changes.Add(login.IsCheckingPassword);
            if (!login.IsCheckingPassword || secondTried) return;
            secondTried = true;
            secondSave = login.TryCompletePasswordChange();         // a second click while the first save runs
        };

        main.LoginCommand.Execute(login.LoginParameters);

        Assert.Equal(new[] { true, false }, changes);
        Assert.True(secondTried);
        Assert.Null(secondSave);
        Assert.False(login.IsCheckingPassword);
        Assert.IsType<HomeViewModel>(main.CurrentPage);
        Assert.Equal("Admin", GlobalConfig.currentUser?.Username);
    }

    [Fact]
    public void CheckPassword_does_not_sign_anyone_in()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();

        var result = UserAuthentication.CheckPassword("Admin", "Admin", out var account);

        Assert.Equal(SignInResult.Succeeded, result);
        Assert.NotNull(account);
        Assert.Null(GlobalConfig.currentUser);

        Assert.True(UserAuthentication.CompleteSignIn(account!));
        Assert.Equal(account!.UserId, GlobalConfig.currentUser?.UserId);
    }

    [Fact]
    public void Sign_in_fails_cleanly_when_the_sign_in_cannot_be_recorded()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        Db.Execute("CREATE TRIGGER block_users BEFORE UPDATE ON Users BEGIN SELECT RAISE(ABORT, 'blocked'); END");

        // The password check alone succeeds under the trigger, so no re-hash UPDATE fires: only the last sign-in one is blocked.
        Assert.Equal(SignInResult.Succeeded, UserAuthentication.CheckPassword("Admin", "Admin", out _));

        var result = UserAuthentication.SignIn("Admin", "Admin", out var account);

        Assert.Equal(SignInResult.Unavailable, result);   // a busy database, not a wrong password (A18-10)
        Assert.Null(account);
        Assert.Null(GlobalConfig.currentUser);
    }
}
