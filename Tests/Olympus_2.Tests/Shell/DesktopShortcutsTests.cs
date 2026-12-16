using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.Shell;

/// <summary>The taskbar list and the key for every program (Q85), with fakes: no test reaches the taskbar or a key of this computer.</summary>
public sealed class DesktopShortcutsTests : IDisposable
{
    private sealed class FakeTaskbar : ITaskbarList
    {
        public bool IsSupported => true;
        public int Writes { get; private set; }
        public IReadOnlyList<TaskbarUnit> Units { get; private set; } = [new("left", "Left by a crash")];
        public void Show(IReadOnlyList<TaskbarUnit> units) => (Units, Writes) = (units, Writes + 1);
    }

    /// <summary>Windows refuses everything, with the types that its error codes come as.</summary>
    private sealed class Broken(Func<Exception> error) : ITaskbarList, IGlobalKey
    {
        public bool IsSupported => true;
        public int Calls { get; private set; }
        private Exception Next()
        {
            Calls++;
            return error();
        }
        public void Show(IReadOnlyList<TaskbarUnit> units) => throw Next();
        public bool Register(GlobalKeyChoice key, Action pressed) => throw Next();
        public void Unregister() => throw Next();
    }

    private sealed class FakeKey : IGlobalKey
    {
        public bool IsSupported => true;
        public HashSet<string> Taken { get; } = [];
        public string? Held { get; private set; }
        public Action? Press { get; private set; }

        public bool Register(GlobalKeyChoice key, Action pressed)
        {
            Unregister();
            if (Taken.Contains(key.Text)) return false;
            (Held, Press) = (key.Text, pressed);
            return true;
        }

        public void Unregister() => (Held, Press) = (null, null);
    }

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "olympus-desktop-" + Guid.NewGuid().ToString("N"));
    private readonly StartPageStore _store;
    private readonly FakeTaskbar _taskbar = new();
    private readonly FakeKey _key = new();
    private readonly List<string> _told = [];
    private readonly DesktopShortcuts _before = DesktopShortcuts.Current;
    private static readonly User Dana = new() { UserId = 7, Username = "dana", AccessLevel = AccessLevels.Physicist };

    public DesktopShortcutsTests() => _store = new StartPageStore(() => Path.Combine(_folder, "start-page.json"));

    public void Dispose()
    {
        DesktopShortcuts.Current = _before;
        GlobalConfig.currentUser = null;
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    private DesktopShortcuts Shortcuts(bool realUnits = false) => new(_taskbar, _key, _store,
        realUnits ? null : (places, _) => places.Select(p => new TaskbarUnit("uid" + p.Id, p.Title)).ToList())
    {
        Notify = (title, _) => _told.Add(title),
        RecentUnits = () => Enumerable.Range(1, 9).Select(i => new ShellPlace { Kind = SearchHit.Unit, Id = i, Title = $"CT {i}" }).ToList()
    };

    private void Choose(Action<StartPageState> change)
    {
        var state = _store.Load(Dana.UserId ?? 0);
        change(state);
        _store.Save(Dana.UserId ?? 0, state);
    }

    [Fact]
    public void Unit_names_are_off_at_first_and_go_at_the_lock_at_sign_out_and_at_start()
    {
        var shortcuts = Shortcuts();
        shortcuts.Start();
        Assert.Empty(_taskbar.Units);

        shortcuts.SignedIn(Dana);
        shortcuts.UnitsChanged();
        Assert.Empty(_taskbar.Units);   // not asked for

        Choose(s => s.UnitsOnTaskbar = true);
        shortcuts.Apply();
        Assert.Equal(DesktopShortcuts.UnitsShown, _taskbar.Units.Count);
        shortcuts.SetLocked(true);
        Assert.Empty(_taskbar.Units);
        shortcuts.UnitsChanged();       // a late change while locked
        Assert.Empty(_taskbar.Units);
        shortcuts.SetLocked(false);
        Assert.NotEmpty(_taskbar.Units);
        shortcuts.SignedOut();
        Assert.Empty(_taskbar.Units);
        shortcuts.SignedIn(new User { UserId = 8, AccessLevel = AccessLevels.Physicist });   // another account did not ask for it
        Assert.Empty(_taskbar.Units);
    }

    [Fact]
    public void A_shell_that_refuses_never_stops_the_start_a_sign_in_or_a_sign_out()
    {
        foreach (var error in new Func<Exception>[] { () => new FileNotFoundException(), () => new DirectoryNotFoundException(), () => new OutOfMemoryException(), () => new InvalidOperationException() })
        {
            var broken = new Broken(error);
            var shortcuts = new DesktopShortcuts(broken, broken, _store, (_, _) => [new TaskbarUnit("a", "CT 1")]) { Notify = (title, _) => _told.Add(title) };
            shortcuts.Start();
            Assert.Equal(1, broken.Calls);
            Choose(s => s.UnitsOnTaskbar = true);
            shortcuts.SignedIn(Dana);
            shortcuts.SetLocked(true);
            shortcuts.SetLocked(false);
            shortcuts.SignedOut();
            Assert.True(broken.Calls > 5);
            Assert.Empty(_told);   // not "another program uses the key"

            var none = DesktopShortcuts.For(() => throw error(), () => throw error());
            Assert.False(none.IsSupported);
            none.Start();
        }
    }

    [Fact]
    public async Task Names_that_were_read_before_a_lock_do_not_go_up_after_it()
    {
        Choose(s => s.UnitsOnTaskbar = true);
        using var started = new ManualResetEventSlim();
        using var goOn = new ManualResetEventSlim();
        var shortcuts = new DesktopShortcuts(_taskbar, _key, _store, (_, _) =>
        {
            started.Set();
            goOn.Wait(TimeSpan.FromSeconds(10), CancellationToken.None);
            return [new TaskbarUnit("a", "CT 1")];
        });
        var inline = Loader.RunHeavyInline;
        Loader.RunHeavyInline = false;
        try
        {
            shortcuts.SignedIn(Dana);
            Assert.True(started.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
            shortcuts.SetLocked(true);
            goOn.Set();
            await Task.Delay(200, TestContext.Current.CancellationToken);
            Assert.Empty(_taskbar.Units);
        }
        finally
        {
            Loader.RunHeavyInline = inline;
        }
    }

    [Fact]
    public void A_taken_key_is_told_once_and_then_quiet()
    {
        _key.Taken.Add("Win+Alt+O");
        var shortcuts = Shortcuts();
        shortcuts.SignedIn(Dana);
        shortcuts.SignedOut();
        shortcuts.SignedIn(Dana);
        Assert.Single(_told);
        Assert.Null(_key.Held);

        Choose(s => s.CaptureKey = "Win+Alt+Q");
        shortcuts.Apply();
        Assert.Equal("Win+Alt+Q", _key.Held);
        shortcuts.SignedOut();
        Assert.Null(_key.Held);
        Choose(s => s.CaptureKey = GlobalKeyChoice.Off);
        shortcuts.SignedIn(Dana);
        Assert.Null(_key.Held);
        Assert.Single(_told);
    }

    [Fact]
    public void A_client_account_gets_no_key_and_an_unknown_key_text_is_the_default()
    {
        Shortcuts().SignedIn(new User { UserId = 9, AccessLevel = AccessLevels.Client });
        Assert.Null(_key.Held);
        Assert.Equal("Win+Alt+O", GlobalKeyChoice.Named("Alt+F4")!.Text);
        Assert.Null(AppRequest.Parse("--quick-capture"));
        Assert.Equal(AppRequest.Show, AppRequest.Parse(new AppRequest(AppRequestKind.QuickCapture).ToLine()));   // no other process can ask for it
    }

    [AvaloniaFact]
    public void Requests_wait_for_the_sign_in_and_the_unlock_and_use_the_accounts_rights()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        var (_, unit) = db.AddSiteAndUnit("Mercy Hospital", "SN-Q85");
        var uid = Db.Query("SELECT Uid FROM Units WHERE ID = $id", r => r.Str(0), ("$id", unit.id)).Single()!;
        DesktopShortcuts.Current = Shortcuts(realUnits: true);
        var main = SwitchPracticeTests.Shell();
        var forward = 0;
        main.ComeForward = () => forward++;

        main.Take(new AppRequest(AppRequestKind.OpenUnit, uid));
        Assert.True(main.HasWaitingRequest);          // nobody is signed in
        SignInAsAdmin(db);
        main.CurrentUser = GlobalConfig.currentUser;
        main.GoToHomeCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.False(main.HasWaitingRequest);
        var home = Assert.IsType<HomeViewModel>(main.CurrentPage);
        Assert.Equal(ApplicationPageNames.SiteWorkspace, home.CurrentPageName);

        // Locked: the key brings the window, and the box opens after the unlock only.
        main.IdleLock.Lock.LockNow();
        _key.Press!();
        Assert.Equal(1, forward);
        Assert.True(main.HasWaitingRequest);
        Assert.False(home.QuickCapture.IsOpen);
        main.IdleLock.Lock.Unlock();
        Assert.False(main.HasWaitingRequest);
        Assert.True(home.QuickCapture.IsOpen);

        // What the last account asked for does not run for the next one.
        main.IdleLock.Lock.LockNow();
        main.Take(new AppRequest(AppRequestKind.NewFollowUp));
        main.IdleLock.Lock.Unlock();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(ApplicationPageNames.FollowUps, home.CurrentPageName);
        main.Take(AppRequest.Show);
        Assert.False(main.HasWaitingRequest);

        // Nor does the next account find what the last one wrote, and the key never starts with a message or a note.
        home.QuickCapture.Text = "Words of the first account";
        home.QuickCapture.Kind = QuickCaptureKind.Message;
        main.LogoutCommand.Execute(null);
        Assert.Null(GlobalConfig.currentUser);
        Assert.False(home.QuickCapture.IsOpen);
        Assert.Equal(("", QuickCaptureKind.Task, false), (home.QuickCapture.Text, home.QuickCapture.Kind, home.QuickCapture.CanMessage));
        GlobalConfig.currentUser = main.CurrentUser = ProblemReportTests.AddPhysicist("second");
        main.GoToHomeCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        home.QuickCapture.Kind = QuickCaptureKind.Note;
        main.Take(new AppRequest(AppRequestKind.QuickCapture));
        Assert.True(home.QuickCapture.IsOpen);
        Assert.Equal(("", QuickCaptureKind.Task), (home.QuickCapture.Text, home.QuickCapture.Kind));
        home.QuickCapture.Text = "Half a line";
        main.Take(new AppRequest(AppRequestKind.QuickCapture));
        Assert.Equal("Half a line", home.QuickCapture.Text);   // the same account's own line stays
        SignInAsAdmin(db);

        Assert.Equal(unit.id, DesktopShortcuts.FindUnit(uid, GlobalConfig.currentUser)!.Id);
        Assert.Null(DesktopShortcuts.FindUnit(uid, new User { UserId = 99, AccessLevel = AccessLevels.Client }));
        Assert.Null(DesktopShortcuts.FindUnit("no-such-unit", GlobalConfig.currentUser));
    }
}
