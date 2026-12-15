using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Boards;
using Olympus_2.Models.Planning;
using Olympus_2.Models.Testing;
using Olympus_2.Services.Sync;
using Olympus.Sync.Tests.Harness;

namespace Olympus.Sync.Tests;

/// <summary>The planning tables on real installations (QoL B2): public holidays loaded twice, and who keeps the note of a time off on a computer.</summary>
public sealed class PlanningSyncTests
{
    private static readonly DateTime From = new(2026, 12, 21), To = new(2026, 12, 24);

    private static readonly LoadedHoliday[] Loaded =
        [new(new DateTime(2026, 12, 25), "Christmas Day", null, true), new(new DateTime(2026, 7, 4), "Independence Day", null, true)];

    private static User Person(SyncHarness h, Installation at, string username) =>
        h.As(at, () => UserManager.GetUsers().Single(u => u.Username == username));

    /// <summary>The first computer, with the administrator's own record on the sync service (a founding upload sends it).</summary>
    private static async Task<Installation> FirstAsync(SyncHarness h)
    {
        var a = await h.AddAsync("A");
        var admin = Person(h, a, SyncHarness.AdminUsername);
        admin.FirstName = "Ada";
        h.As(a, () => UserManager.UpdateUser(admin), admin);
        await h.SyncAsync(a);
        return a;
    }

    private static int Add(SyncHarness h, Installation at, string username, int level) =>
        h.As(at, () => UserManager.SaveAccount(new User { Username = username, FirstName = username, LastName = "X", AccessLevel = level }, "local-password-1", [], null, false));

    private static void SetServicePassword(SyncHarness h, Installation at, string username)
    {
        var accounts = h.Service<Olympus.SyncService.Accounts.AccountStore>();
        accounts.SetPassword(accounts.FindByUserUid(Fixtures.Scalar(at, "SELECT Uid FROM Users WHERE Username = $u", ("$u", username))!)!.AccountUid,
            Olympus.Sync.Contracts.PasswordHasher.Hash(SyncHarness.ServicePassword, 1000));
    }

    private static async Task SignInAsync(SyncHarness h, Installation at, string username, int level)
    {
        at.Context = at.Context with { Account = username, LocalAccessLevel = level };
        await h.SignInAsync(at, username);
        using var connection = at.Open();
        SyncStore.SetSessionAccount(connection, username);
    }

    private static string[] Notes(Installation at)
    {
        using var connection = at.Open();
        return Db.Query(connection, "SELECT Body FROM TimeOffNotes ORDER BY Body", r => r.GetString(0)).ToArray();
    }

    [Fact]
    public async Task Two_computers_that_load_the_same_year_end_with_one_row_each_and_no_conflict()
    {
        using var h = new SyncHarness();
        var a = await FirstAsync(h);
        await h.SyncAsync(a);
        var b = await h.AddAsync("B");
        await h.SyncAsync(b);
        foreach (var at in new[] { a, b }) h.As(at, () => Assert.Equal(2, PublicHolidays.Store("US", Loaded)), Person(h, at, SyncHarness.AdminUsername));
        var uids = new[] { a, b }.Select(at => Fixtures.Scalar(at, "SELECT Uid FROM PublicHolidays WHERE Name = 'Christmas Day'")).ToList();
        Assert.Equal(2, uids.Distinct().Count());   // random: nobody can compute one beforehand
        await h.SyncAllAsync();
        foreach (var at in new[] { a, b })
        {
            Assert.Equal(2, Fixtures.Count(at, "SELECT COUNT(*) FROM PublicHolidays"));
            Assert.Equal(0, Fixtures.Count(at, "SELECT COUNT(*) FROM SyncConflicts"));
            Assert.Equal(0, Fixtures.Count(at, "SELECT COUNT(*) FROM SyncOutbox WHERE TableName = 'PublicHolidays'"));
        }

        Projection.AssertConverged(a, b, "PublicHolidays");
    }

    /// <summary>An edit of a day both computers know that meets another row's name is a conflict to settle; the row stays here.</summary>
    [Fact]
    public async Task An_edited_holiday_is_never_dropped_as_a_duplicate()
    {
        using var h = new SyncHarness();
        var a = await FirstAsync(h);
        await h.SyncAsync(a);
        var b = await h.AddAsync("B");
        await h.SyncAsync(b);
        User adminA = Person(h, a, SyncHarness.AdminUsername), adminB = Person(h, b, SyncHarness.AdminUsername);
        h.As(a, () => PublicHolidays.Save(0, From, "Office closed"), adminA);
        await h.SyncAllAsync();
        h.As(a, () => PublicHolidays.Save(0, To, "Founders Day"), adminA);
        await h.SyncAsync(a);
        h.As(b, () => PublicHolidays.Save((int)Fixtures.Count(b, "SELECT ID FROM PublicHolidays"), To, "Founders Day"), adminB);
        await h.SyncAsync(b);
        Assert.Equal(1, Fixtures.Count(b, "SELECT COUNT(*) FROM SyncConflicts WHERE TableName = 'PublicHolidays'"));
        Assert.Equal(2, Fixtures.Count(b, "SELECT COUNT(*) FROM PublicHolidays"));
    }

    [Fact]
    public async Task A_computer_keeps_only_the_notes_its_signed_in_account_may_read()
    {
        using var h = new SyncHarness();
        var a = await FirstAsync(h);
        int pat = Add(h, a, "pat", AccessLevels.Physicist), dana = Add(h, a, "dana", AccessLevels.Physicist);
        var admin = Person(h, a, SyncHarness.AdminUsername);
        h.As(a, () => { TimeOffStore.Save(0, pat, From, To, "Pat's operation", admin); TimeOffStore.Save(0, dana, From, To, "Dana's wedding", admin); }, admin);
        await h.SyncAllAsync();
        foreach (var name in new[] { "pat", "dana" }) SetServicePassword(h, a, name);
        Assert.Equal(["Dana's wedding", "Pat's operation"], Notes(a));

        // Another account signs in on the same database: only its own note stays, and the other's is not deleted anywhere.
        await SignInAsync(h, a, "pat", AccessLevels.Physicist);
        await h.SyncAsync(a);
        Assert.Equal(["Pat's operation"], Notes(a));
        Assert.Equal(0, Fixtures.Count(a, "SELECT COUNT(*) FROM SyncDeleteMarkers"));
        await SignInAsync(h, a, "dana", AccessLevels.Physicist);
        await h.SyncAsync(a);
        Assert.Equal(["Dana's wedding"], Notes(a));   // pulled again: the cursor had passed it long ago

        await SignInAsync(h, a, SyncHarness.AdminUsername, AccessLevels.Administrator);
        await h.SyncAsync(a);
        Assert.Equal(["Dana's wedding", "Pat's operation"], Notes(a));
    }

    [Fact]
    public async Task A_note_not_sent_yet_waits_for_its_own_account()
    {
        using var h = new SyncHarness();
        var a = await FirstAsync(h);
        var pat = Add(h, a, "pat", AccessLevels.Physicist);
        Add(h, a, "dana", AccessLevels.Physicist);
        await h.SyncAllAsync();
        foreach (var name in new[] { "pat", "dana" }) SetServicePassword(h, a, name);
        await SignInAsync(h, a, "pat", AccessLevels.Physicist);
        h.As(a, () => TimeOffStore.Save(0, pat, From, To, "Pat's operation", Person(h, a, "pat")), Person(h, a, "pat"));
        await SignInAsync(h, a, "dana", AccessLevels.Physicist);
        await h.SyncAsync(a);
        Assert.Equal(["Pat's operation"], Notes(a));   // the only copy there is
        await SignInAsync(h, a, "pat", AccessLevels.Physicist);
        await h.SyncAsync(a);
        await SignInAsync(h, a, "dana", AccessLevels.Physicist);
        await h.SyncAsync(a);
        Assert.Empty(Notes(a));
        Assert.Equal(1, h.ServiceCount("SELECT COUNT(*) FROM Rows WHERE TableName = 'TimeOffNotes' AND Deleted = 0"));
    }

    [Fact]
    public async Task A_demoted_administrator_loses_the_notes_and_a_new_one_gets_the_older_ones()
    {
        using var h = new SyncHarness();
        var a = await FirstAsync(h);
        int pat = Add(h, a, "pat", AccessLevels.Physicist), dana = Add(h, a, "dana", AccessLevels.Physicist);
        var admin = Person(h, a, SyncHarness.AdminUsername);
        h.As(a, () => TimeOffStore.Save(0, pat, From, To, "Pat's operation", admin), admin);
        await h.SyncAllAsync();
        SetServicePassword(h, a, "dana");
        var b = await h.AddAsync("B", username: "dana", accessLevel: AccessLevels.Physicist, join: true);
        await h.SyncAsync(b);
        Assert.Empty(Notes(b));

        void SetLevel(int level) => h.As(a, () =>
        {
            var user = UserManager.GetUser(dana)!;
            user.AccessLevel = level;
            UserManager.UpdateUser(user);
        }, admin);

        SetLevel(AccessLevels.Administrator);
        await h.SyncAsync(a);
        await SignInAsync(h, b, "dana", AccessLevels.Administrator);
        await h.SyncAsync(b);
        Assert.Equal(["Pat's operation"], Notes(b));

        SetLevel(AccessLevels.Physicist);
        await h.SyncAsync(a);
        await SignInAsync(h, b, "dana", AccessLevels.Physicist);
        await h.SyncAsync(b);
        Assert.Empty(Notes(b));
        Assert.Equal(1, h.ServiceCount("SELECT COUNT(*) FROM Rows WHERE TableName = 'TimeOffNotes' AND Deleted = 0"));
    }

    /// <summary>Q69: the computer whose push lacks the holders wins by the usual rules, and the pull of the same run gives it the list back.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_computer_that_did_not_know_the_handover_gets_the_holders_back(bool signs)
    {
        using var h = new SyncHarness();
        var a = await FirstAsync(h);
        var pat = Add(h, a, "pat", AccessLevels.Physicist);
        var admin = Person(h, a, SyncHarness.AdminUsername);
        var unit = h.AddSiteAndUnit(a);
        h.As(a, () => TestManager.SaveSession(new TestSession { UnitId = unit, TestType = "Annual", TestDate = From, Physicist = admin.DisplayName, Status = TestSession.Draft }), admin);
        var id = (int)Fixtures.Count(a, "SELECT ID FROM TestSessions");
        var uid = Fixtures.Uid(a, "TestSessions", id);
        await h.SyncAsync(a);
        var b = await h.AddAsync("B");
        await h.SyncAsync(b);
        var adminB = Person(h, b, SyncHarness.AdminUsername);
        h.As(b, () => DraftHandover.HandOver((int)Fixtures.Count(b, "SELECT ID FROM TestSessions"), Person(h, b, "pat").UserId!.Value, null, adminB), adminB);
        await h.SyncAsync(b);
        var holders = Fixtures.Scalar(b, "SELECT DraftHolders FROM TestSessions");
        Assert.Equal(2, holders!.Split(' ').Length);

        await Fixtures.Later();
        if (signs)
        {
            h.EditSession(a, uid, s => s.Status = TestSession.Complete);
            h.SignSession(a, uid, admin.DisplayName);
        }
        else h.EditSession(a, uid, s => s.Notes = "Changed without the handover");
        Assert.Null(Fixtures.Scalar(a, "SELECT DraftHolders FROM TestSessions"));
        await h.SyncAsync(a);
        Assert.Equal(holders, Fixtures.Scalar(a, "SELECT DraftHolders FROM TestSessions"));
        Assert.Equal(0, Fixtures.Count(a, "SELECT COUNT(*) FROM SyncOutbox WHERE TableName = 'TestSessions'"));
        await h.SyncAllAsync();
        Projection.AssertConverged(a, b, "TestSessions");
        Assert.Equal(signs ? 1 : 0, Fixtures.Count(b, "SELECT COUNT(*) FROM TestSessions WHERE SignedDate IS NOT NULL"));

        if (signs) return;
        using (var connection = a.Open()) Db.Execute(connection, "UPDATE TestSessions SET DraftHolders = NULL");   // on the service's current version
        await h.SyncAsync(a);
        Assert.Equal(holders, Fixtures.Scalar(a, "SELECT DraftHolders FROM TestSessions"));
    }

    /// <summary>A day moved on two computers: the one whose move lost is told which visits stay elsewhere, until it is settled.</summary>
    [Fact]
    public async Task A_visit_of_a_moved_day_that_did_not_move_is_named_in_a_notice()
    {
        using var h = new SyncHarness();
        var a = await FirstAsync(h);
        var admin = Person(h, a, SyncHarness.AdminUsername);
        var visit = h.As(a, () => CalendarTaskRepository.SaveTask(new CalendarTask
        {
            Name = "Annual CT survey", Kind = TaskKind.Visit, StartAt = From.AddHours(9), EndAt = From.AddHours(12), AssignedUserId = admin.UserId!.Value, AssignedUserName = admin.DisplayName
        }, [], [], admin), admin);
        h.As(a, () => CalendarTaskRepository.SaveTask(new CalendarTask
        {
            Name = "Call the vendor", Kind = TaskKind.Task, StartAt = From.AddHours(13), EndAt = From.AddHours(14), AssignedUserId = admin.UserId!.Value, AssignedUserName = admin.DisplayName
        }, [], [], admin), admin);
        await h.SyncAsync(a);
        var b = await h.AddAsync("B");
        await h.SyncAsync(b);
        var adminB = Person(h, b, SyncHarness.AdminUsername);
        IReadOnlyList<LostMove> Lost(Installation at) => h.As(at, () => LostMoves.For(adminB), Person(h, at, SyncHarness.AdminUsername));

        h.As(b, () => DayReschedule.Apply(DayReschedule.Preview(adminB, From, To, adminB), adminB), adminB);
        Assert.Empty(Lost(b));
        await Fixtures.Later();
        h.As(a, () =>
        {
            var task = CalendarTaskRepository.GetTask(visit)!;
            CalendarTaskRepository.MovePlaces([(new TaskPlace(visit, task.AssignedUserId, task.StartAt, task.EndAt),
                new TaskPlace(visit, task.AssignedUserId, task.StartAt.AddDays(1), task.EndAt.AddDays(1)))], admin);
        }, admin);
        await h.SyncAsync(a);
        await h.SyncAsync(b);

        var lost = Assert.Single(Lost(b));   // the call moved: only the visit is named
        Assert.Equal(("Annual CT survey", From.AddDays(1).AddHours(9)), (lost.Name, lost.StartAt));
        Assert.Empty(Lost(a));
        var notice = Assert.Single(Olympus_2.ViewModels.Notifications.NotificationBuilder.Build(
            Olympus_2.Services.Notifications.NotificationSources.Empty with { LostMoves = [lost] }, To));
        Assert.Equal("1 visit did not move", notice.Title);
        Assert.Contains("Annual CT survey", notice.Detail);
        Assert.Contains("messages drafted for the sites may show the wrong date", notice.Detail);

        // Moved again here: settled.
        h.As(b, () => DayReschedule.Apply(DayReschedule.Preview(adminB, From.AddDays(1), To, adminB), adminB), adminB);
        Assert.Empty(Lost(b));
    }

    [Fact]
    public async Task Two_notes_written_for_one_time_off_become_one_row()
    {
        using var h = new SyncHarness();
        var a = await FirstAsync(h);
        var admin = Person(h, a, SyncHarness.AdminUsername);
        var off = h.As(a, () => TimeOffStore.Save(0, admin.UserId!.Value, From, To, null, admin), admin);
        await h.SyncAsync(a);
        var b = await h.AddAsync("B");
        await h.SyncAsync(b);
        var adminB = Person(h, b, SyncHarness.AdminUsername);
        h.As(a, () => TimeOffStore.Save(off, admin.UserId!.Value, From, To, "Back on Monday", admin), admin);
        await Fixtures.Later();
        h.As(b, () => TimeOffStore.Save((int)Fixtures.Count(b, "SELECT ID FROM TimeOff"), adminB.UserId!.Value, From, To, "Back on Tuesday", adminB), adminB);
        await h.SyncAllAsync(3);
        foreach (var at in new[] { a, b })
        {
            Assert.Equal(["Back on Tuesday"], Notes(at));   // the later one, as for any record changed on two computers
            Assert.Equal(0, Fixtures.Count(at, "SELECT COUNT(*) FROM SyncOutbox WHERE TableName = 'TimeOffNotes'"));
        }

        Projection.AssertConverged(a, b, "TimeOffNotes");
        h.As(b, () => TimeOffStore.Save((int)Fixtures.Count(b, "SELECT ID FROM TimeOff"), adminB.UserId!.Value, From, To, "Back on Wednesday", adminB), adminB);
        await h.SyncAllAsync();
        Assert.Equal(["Back on Wednesday"], Notes(a));
    }
}
