using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Messages;
using Olympus_2.Services;
using Olympus_2.Services.OfflinePack;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Shell;

/// <summary>
/// The shell's header tools and history: quick capture (SHL.01), Back and Forward (SHL.05), Copy Link (SHL.06), the Undo list
/// (SHL.12), the header timer (SHL.13), the resume and sidebar options (SHL.07, SHL.15) and the offline readiness indicator (SHL.16).
/// </summary>
public class ShellToolsTests : IDisposable
{
    public void Dispose() => GlobalConfig.currentUser = null;

    /// <summary>A test database with the Admin account signed in (TestDatabase.Create signs out).</summary>
    private static TestDatabase AsAdmin()
    {
        var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        return db;
    }

    [Fact]
    public void Back_and_forward_step_through_the_visits_like_a_browser()
    {
        var history = new ShellHistory();
        var t0 = new DateTime(2026, 12, 11, 9, 0, 0);
        history.Visit(new ShellVisit(ApplicationPageNames.Dashboard, "Dashboard"), t0);
        history.Visit(new ShellVisit(ApplicationPageNames.FollowUps, "Follow-ups"), t0.AddMinutes(1));
        history.Visit(new ShellVisit(ApplicationPageNames.SiteWorkspace, "Site Workspace"), t0.AddMinutes(2));
        // The record shown on its page soon after the page is one visit, not two.
        history.Visit(new ShellVisit(ApplicationPageNames.SiteWorkspace, "North Clinic", 4), t0.AddMinutes(2).AddSeconds(1));
        Assert.Equal("Follow-ups", history.BackTarget!.Title);

        Assert.Equal(ApplicationPageNames.FollowUps, history.Back()!.Page);
        Assert.Equal(ApplicationPageNames.Dashboard, history.Back()!.Page);
        Assert.False(history.CanGoBack);
        Assert.Null(history.Back());
        Assert.Equal(ApplicationPageNames.FollowUps, history.Forward()!.Page);

        // A new visit after Back drops the forward list; the same place again is not added twice.
        history.Visit(new ShellVisit(ApplicationPageNames.Boards, "Boards"), t0.AddMinutes(5));
        history.Visit(new ShellVisit(ApplicationPageNames.Boards, "Boards (2)"), t0.AddMinutes(6));
        Assert.False(history.CanGoForward);
        Assert.Equal("Boards (2)", history.Current!.Title);
        Assert.Equal(ApplicationPageNames.FollowUps, history.Back()!.Page);

        history.Clear();
        Assert.Null(history.Current);
        Assert.False(history.CanGoBack || history.CanGoForward);
    }

    [Fact]
    public void A_site_link_opens_the_site_for_an_account_that_sees_it()
    {
        using var db = AsAdmin();
        var (site, unit) = db.AddSiteAndUnit("North Clinic", "SN-N1");

        var link = RecordLinks.LinkFor(site.SiteID!.Value, null);
        Assert.NotNull(link);
        Assert.StartsWith("olympus://site/", link);
        var parsed = RecordLinks.Parse(link);
        Assert.Equal(RecordLinkKind.Site, parsed!.Kind);
        var hit = RecordLinks.Resolve(parsed, GlobalConfig.currentUser);
        Assert.Equal((SearchHit.Site, site.SiteID), (hit!.Kind, hit.SiteId));

        // A unit on screen gives the unit's link; a client account without the site gets nothing.
        Assert.StartsWith("olympus://unit/", RecordLinks.LinkFor(site.SiteID.Value, unit.id));
        Assert.Null(RecordLinks.Resolve(parsed, new User { UserId = 9002, Username = "cli", AccessLevel = AccessLevels.Client }));
    }

    [Fact]
    public void Quick_capture_saves_a_task_a_pinned_note_and_a_message()
    {
        using var db = AsAdmin();
        CalendarTaskRepository.EnsureTables();
        var (site, unit) = db.AddSiteAndUnit("North Clinic", "SN-N1");
        (int SiteId, int? UnitId)? shown = null;
        var capture = new QuickCaptureViewModel(() => shown, () => GlobalConfig.currentUser);

        // Nothing on screen: a task only.
        capture.OpenCommand.Execute(null);
        Assert.True(capture.IsOpen);
        Assert.False(capture.CanNote || capture.CanMessage);
        capture.Kind = QuickCaptureKind.Message;
        capture.Text = "Please book CT 2";
        Assert.Equal("Open a site or unit to send a message to its site.", capture.Problem());

        shown = (site.SiteID!.Value, unit.id);
        capture.OpenCommand.Execute(null);
        Assert.True(capture.CanNote && capture.CanMessage);

        capture.Kind = QuickCaptureKind.Task;
        capture.Text = "MR 1 coil 4 noisy, retest";
        capture.SaveCommand.Execute(null);
        Assert.Null(capture.Error);
        Assert.False(capture.IsOpen);
        Assert.Equal("", capture.Text);
        var task = Assert.Single(CalendarTaskRepository.GetTasksForUnit(unit.id!.Value, DateTime.Now));
        Assert.Equal("MR 1 coil 4 noisy, retest", task.Name);
        Assert.False(task.IsScheduled);

        capture.OpenCommand.Execute(null);
        capture.Kind = QuickCaptureKind.Note;
        capture.Text = "Coil 4 noisy";
        capture.SaveCommand.Execute(null);
        Assert.Null(capture.Error);
        Assert.Contains(UnitNotes.Pinned([unit.id.Value]), n => n.Body == "Coil 4 noisy");

        capture.OpenCommand.Execute(null);
        capture.Kind = QuickCaptureKind.Message;
        capture.Text = "Please book CT 2 for Tuesday";
        capture.SaveCommand.Execute(null);
        Assert.Null(capture.Error);
        var data = Conversations.Read(null);
        var conversation = Assert.Single(data.Conversations);
        Assert.Equal((site.SiteID.Value, "Please book CT 2 for Tuesday"), (conversation.SiteId, conversation.Subject));
        Assert.Equal("Please book CT 2 for Tuesday", Assert.Single(data.Messages).Body);
    }

    [Fact]
    public void Quick_capture_is_for_staff_and_checks_the_line()
    {
        using var db = AsAdmin();   // the capture reads Sites; without a database the test depends on run order
        var client = new User { UserId = 9002, Username = "cli", AccessLevel = AccessLevels.Client };
        var capture = new QuickCaptureViewModel(() => (1, null), () => client);
        Assert.False(capture.CanCapture);
        capture.OpenCommand.Execute(null);
        Assert.False(capture.IsOpen);

        var staff = new QuickCaptureViewModel(() => (1, null), () => new User { UserId = 1, Username = "p", AccessLevel = AccessLevels.Physicist });
        staff.OpenCommand.Execute(null);
        Assert.Equal("Write something first.", staff.Problem());
        staff.Text = new string('x', QuickCaptureViewModel.MaxTaskName + 1);
        Assert.NotNull(staff.Problem());
        staff.Kind = QuickCaptureKind.Note;
        Assert.Equal("Open a unit to pin a note on it.", staff.Problem());

        Assert.Equal("Short", QuickCaptureViewModel.MessageSubject("  Short \n second line"));
        Assert.Equal(58, QuickCaptureViewModel.MessageSubject(new string('y', 80)).Length);
    }

    [Fact]
    public void The_header_timer_saves_its_time_on_the_site()
    {
        using var db = AsAdmin();
        var (site, _) = db.AddSiteAndUnit("North Clinic", "SN-N1");
        var now = new DateTime(2026, 12, 11, 9, 0, 0);
        int? shown = null;
        var timer = new HeaderTimerViewModel(() => shown, () => GlobalConfig.currentUser, () => now);

        Assert.False(timer.CanStart);   // no site on screen
        shown = site.SiteID;
        timer.Follow();
        Assert.True(timer.CanStart);
        timer.StartCommand.Execute(null);
        Assert.True(timer.IsRunning);
        Assert.Equal("North Clinic", timer.SiteName);

        now = now.AddMinutes(1).AddSeconds(30);
        timer.Tick();
        Assert.Equal("00:01:30", timer.ElapsedText);
        shown = null;   // the clock goes on across pages
        Assert.True(timer.StopAndSave());
        Assert.False(timer.IsRunning);

        var entry = Assert.Single(TimeEntries.For("Sites", site.SiteID!.Value));
        Assert.Equal((HeaderTimerViewModel.Part, 90), (entry.Part, entry.Seconds));
    }

    [Fact]
    public void A_client_account_cannot_start_the_header_timer()
    {
        var client = new User { UserId = 9002, Username = "cli", AccessLevel = AccessLevels.Client };
        var timer = new HeaderTimerViewModel(() => 1, () => client);
        Assert.False(timer.CanStart);
        timer.StartCommand.Execute(null);
        Assert.False(timer.IsRunning);
    }

    [Fact]
    public void The_undo_list_lists_the_journal_newest_first_and_undoes()
    {
        var journal = new UndoJournal();
        var undone = new List<string>();
        var history = new UndoListViewModel(journal, () => new DateTime(2026, 12, 11, 14, 5, 0), static reload => reload());
        Assert.False(history.HasItems);

        journal.Record(new ReversibleAction("Moved card", () => undone.Add("card")));
        journal.Record(new ReversibleAction("Edited unit", () => undone.Add("unit")));
        Assert.Equal(new[] { "Edited unit", "Moved card" }, history.Items.Select(i => i.Message));
        Assert.Equal("14:05", history.Items[0].WhenText);
        Assert.Contains("2 changes", history.Tip);

        history.UndoCommand.Execute(history.Items[1]);
        Assert.Equal(new[] { "card" }, undone);
        Assert.Equal("Undone: Moved card", history.Status);
        Assert.Equal("Edited unit", Assert.Single(history.Items).Message);

        history.Forget();
        Assert.False(history.HasItems);
    }

    [Fact]
    public void The_shell_options_are_kept_per_account()
    {
        var path = Path.Combine(Path.GetTempPath(), "olympus-shell-" + Guid.NewGuid().ToString("N"), StartPageStore.FileName);
        try
        {
            var store = new StartPageStore(() => path);
            var defaults = store.Load(7);
            Assert.True(defaults.SidebarCounts && defaults.OfferResume && defaults.OfflineReadiness);
            Assert.Null(defaults.LastPage);

            var state = store.Load(7);
            state.SidebarCounts = false;
            state.OfflineReadiness = false;
            state.LastPage = nameof(ApplicationPageNames.SiteWorkspace);
            state.LastTitle = "CT 2";
            state.LastSiteId = 4;
            state.LastUnitId = 12;
            Assert.True(store.Save(7, state));

            var again = store.Load(7);
            Assert.False(again.SidebarCounts || again.OfflineReadiness);
            Assert.True(again.OfferResume);
            Assert.Equal((nameof(ApplicationPageNames.SiteWorkspace), "CT 2", 4, 12), (again.LastPage, again.LastTitle, again.LastSiteId, again.LastUnitId));
            Assert.True(store.Load(8).SidebarCounts);   // another account keeps the defaults
        }
        finally
        {
            if (Path.GetDirectoryName(path) is { } folder && Directory.Exists(folder)) Directory.Delete(folder, true);
        }
    }

    [Fact]
    public void Offline_readiness_shows_the_next_working_days_sites()
    {
        Assert.Equal(new DateTime(2026, 12, 14), OfflineReadiness.NextWorkingDay(new DateTime(2026, 12, 11)));   // Friday → Monday
        Assert.Equal(new DateTime(2026, 12, 9), OfflineReadiness.NextWorkingDay(new DateTime(2026, 12, 8, 17, 0, 0)));

        var readiness = new OfflineReadinessViewModel(() => null);
        readiness.Apply(new DateTime(2026, 12, 14), []);
        Assert.False(readiness.IsVisible);

        var prepared = new DateTime(2026, 12, 11, 8, 12, 0);
        readiness.Apply(new DateTime(2026, 12, 14),
        [
            new OfflineReadinessSite(1, "North Clinic", prepared, true, ""),
            new OfflineReadinessSite(2, "Cedar Ridge", null, false, "")
        ]);
        Assert.True(readiness.IsVisible);
        Assert.False(readiness.IsReady);
        Assert.Equal("Offline: 1 to prepare", readiness.PillText);
        Assert.Equal("North Clinic ready · 2026-12-11 08:12", readiness.Sites[0].Text);
        Assert.Equal("Cedar Ridge: not prepared", readiness.Sites[1].Text);

        readiness.IsTurnedOn = false;   // Settings › Start page
        Assert.False(readiness.IsVisible);
    }

    [Fact]
    public void Offline_readiness_lists_the_sites_of_my_tasks_on_that_day()
    {
        using var db = AsAdmin();
        CalendarTaskRepository.EnsureTables();
        var me = GlobalConfig.currentUser!;
        var (north, unit) = db.AddSiteAndUnit("North Clinic", "SN-N1");
        db.AddSiteAndUnit("South Clinic", "SN-S1");
        var day = new DateTime(2026, 12, 14);
        CalendarTaskRepository.SaveTask(new CalendarTask
        {
            Name = "Annual test", AssignedUserId = me.UserId ?? 0, IsScheduled = true, StartAt = day.AddHours(9), EndAt = day.AddHours(11),
            UnitId = unit.id
        }, [], [], me);

        var sites = OfflineReadiness.Sites(me, day);
        var site = Assert.Single(sites);
        Assert.Equal((north.SiteID!.Value, false), (site.SiteId, site.IsPrepared));
        Assert.Empty(OfflineReadiness.Sites(me, day.AddDays(1)));
        Assert.Empty(OfflineReadiness.Sites(new User { UserId = 9002, Username = "cli", AccessLevel = AccessLevels.Client }, day));
    }
}
