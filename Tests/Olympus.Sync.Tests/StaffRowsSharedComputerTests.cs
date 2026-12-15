using Olympus.Sync.Contracts;
using Olympus.Sync.Tests.Harness;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Planning;
using Olympus_2.Models.Testing;
using Olympus_2.Services.Sync;
using Olympus_2.ViewModels;
using static Olympus.Sync.Tests.Harness.Fixtures;

namespace Olympus.Sync.Tests;

/// <summary>
/// A computer that a physicist and a client or trainee share (one database, one pull cursor): the other account's run passes the rows
/// only staff may read, so the next staff run pulls everything from the start, once.
/// </summary>
public sealed class StaffRowsSharedComputerTests
{
    internal static async Task UseAsync(SyncHarness h, Installation at, string username, int level)
    {
        at.Context = at.Context with { Account = username, LocalAccessLevel = level };
        await h.SignInAsync(at, username);
        using var connection = at.Open();
        SyncStore.SetSessionAccount(connection, username);
    }

    /// <summary>An office computer (the administrator) and one that pat, dana and the guests share; the guests may read site North only.</summary>
    internal static async Task<(Installation Office, Installation Shared, User Admin)> TwoComputersAsync(SyncHarness h, int guestLevel)
    {
        var office = await h.AddAsync("Office");
        WithSettings(office);
        var admin = h.As(office, () => UserManager.GetUsers().Single(u => u.Username == SyncHarness.AdminUsername));
        admin.FirstName = "Ada";   // so the administrator's own record is sent too
        h.As(office, () => UserManager.UpdateUser(admin), admin);
        var north = h.AddSite(office, "North");
        var south = h.AddSite(office, "South");
        h.AddUnit(office, south, "SN-SOUTH");
        h.AddUnit(office, south, "SN-PAT");
        h.AddUnit(office, north, "SN-NORTH");
        using (var c = office.Open()) Db.Execute(c, "UPDATE Units SET WarrantyEndDate = '2031-01-01' WHERE SerialNumber = 'SN-NORTH'");
        var people = new[] { ("pat", AccessLevels.Physicist), ("dana", AccessLevels.Physicist), ("guest", guestLevel), ("guest2", guestLevel) };
        foreach (var (name, level) in people)
            h.As(office, () => UserManager.SaveAccount(new User { Username = name, FirstName = name, LastName = "X", AccessLevel = level }, "local-password-1",
                level == AccessLevels.Client ? [north] : [], null, false));
        Set(office, "Self");
        await h.SyncAsync(office);
        var accounts = h.Service<Olympus.SyncService.Accounts.AccountStore>();
        foreach (var (name, _) in people)
            accounts.SetPassword(accounts.FindByUserUid(Scalar(office, "SELECT Uid FROM Users WHERE Username = $u", ("$u", name))!)!.AccountUid,
                PasswordHasher.Hash(SyncHarness.ServicePassword, 1000));

        var shared = await h.AddAsync("Shared", username: "pat", accessLevel: AccessLevels.Physicist);
        WithSettings(shared);
        await UseAsync(h, shared, "pat", AccessLevels.Physicist);
        await h.SyncAsync(shared);
        return (office, shared, admin);
    }

    /// <summary>The office changes rows the guest may not read, then one that every account reads, which takes the guest's cursor past them.</summary>
    private static async Task ChangeStaffRowsAsync(SyncHarness h, Installation office, User admin)
    {
        var pat = h.As(office, () => UserManager.GetUsers().Single(u => u.Username == "pat").UserId!.Value);
        h.As(office, () => TimeOffStore.Save(0, pat, DateTime.Today.AddDays(5), DateTime.Today.AddDays(6), null, admin), admin);
        h.As(office, () => InstrumentManager.Save(new TestInstrument { Name = "New dose meter" }));
        Set(office, "Senior");
        using (var c = office.Open()) Db.Execute(c, "UPDATE Units SET Room = 'South 9' WHERE SerialNumber = 'SN-SOUTH'");
        h.AddSite(office, "West");
        await h.SyncAsync(office);
        Set(office, "48", "MessageAnswerDays");
        await h.SyncAsync(office);
    }

    private static void AssertHasStaffRows(Installation at)
    {
        Assert.Equal("Senior", Rule(at));
        Assert.Equal(1, Count(at, "SELECT COUNT(*) FROM TimeOff"));
        Assert.Equal(1, Count(at, "SELECT COUNT(*) FROM TestInstruments WHERE Name = 'New dose meter'"));
        Assert.Equal("South 9", Scalar(at, "SELECT Room FROM Units WHERE SerialNumber = 'SN-SOUTH'"));
        Assert.Equal(1, Count(at, "SELECT COUNT(*) FROM Sites WHERE SiteName = 'West'"));
    }

    /// <summary>Counts the pulls of every table from the start.</summary>
    private static Func<int> FullPulls(Installation at, Func<string, bool>? stop = null)
    {
        var count = 0;
        at.Interceptor.Faults = (request, _) =>
        {
            var target = request.RequestUri!.PathAndQuery;
            if (!target.StartsWith("/sync/pull?", StringComparison.Ordinal) || target.Contains("table=", StringComparison.Ordinal)) return Fault.None;
            if (target.Contains("after=0&", StringComparison.Ordinal)) count++;
            return stop?.Invoke(target) == true ? Fault.BeforeSend : Fault.None;
        };
        return () => count;
    }

    [Theory]
    [InlineData(AccessLevels.Client)]
    [InlineData(AccessLevels.Trainee)]
    public async Task The_first_staff_run_after_a_guests_run_brings_every_row_the_guest_may_not_read_once(int guestLevel)
    {
        using var h = new SyncHarness();
        var (office, shared, admin) = await TwoComputersAsync(h, guestLevel);
        await ChangeStaffRowsAsync(h, office, admin);
        await UseAsync(h, shared, "guest", guestLevel);
        await h.SyncAsync(shared);
        Assert.Equal(0, Count(shared, "SELECT COUNT(*) FROM TestInstruments WHERE Name = 'New dose meter'"));

        await UseAsync(h, shared, "pat", AccessLevels.Physicist);
        var pulls = FullPulls(shared);
        await h.SyncAsync(shared);
        AssertHasStaffRows(shared);
        Assert.Equal(1, pulls());
        Assert.Equal(0, Count(shared, "SELECT COUNT(*) FROM SyncOutbox"));   // what came back is not sent again
        await h.SyncAsync(shared);
        Assert.Equal(1, pulls());
    }

    [Theory]
    [InlineData(AccessLevels.Client)]
    [InlineData(AccessLevels.Trainee)]
    public async Task Unsent_and_held_changes_stay(int guestLevel)
    {
        using var h = new SyncHarness();
        var (office, shared, admin) = await TwoComputersAsync(h, guestLevel);
        using (var c = shared.Open())
        {
            Db.Execute(c, "UPDATE Units SET Notes = 'typed by pat' WHERE SerialNumber = 'SN-PAT'");
            Db.Execute(c, "UPDATE Sites SET City = 'held' WHERE SiteName = 'South'");
            Db.Execute(c, "UPDATE SyncOutbox SET State = 'Blocked', BlockReason = 'invalid' WHERE TableName = 'Sites'");
        }

        await ChangeStaffRowsAsync(h, office, admin);
        await UseAsync(h, shared, "guest", guestLevel);
        await h.SyncAsync(shared);
        Assert.Equal(2, Count(shared, "SELECT COUNT(*) FROM SyncOutbox WHERE TableName IN ('Units', 'Sites')"));

        await UseAsync(h, shared, "pat", AccessLevels.Physicist);
        await h.SyncAsync(shared);
        await h.SyncAsync(office);
        Assert.Equal("typed by pat", Scalar(office, "SELECT Notes FROM Units WHERE SerialNumber = 'SN-PAT'"));
        Assert.Equal("held", Scalar(shared, "SELECT City FROM Sites WHERE SiteName = 'South'"));
        Assert.Equal(1, Count(shared, "SELECT COUNT(*) FROM SyncOutbox WHERE TableName = 'Sites' AND State = 'Blocked'"));
    }

    /// <summary>
    /// Pat signs in on the shared computer before its first staff run and edits records it first got from a guest's run: they lack what is
    /// hidden from the guest, or hold a stand-in for it. Only what pat changed may reach the others.
    /// </summary>
    [Theory]
    [InlineData(AccessLevels.Client, false)]
    [InlineData(AccessLevels.Client, true)]
    [InlineData(AccessLevels.Trainee, false)]
    public async Task An_edit_before_the_first_staff_run_keeps_what_was_hidden_from_the_guest(int guestLevel, bool stopsFirst)
    {
        using var h = new SyncHarness();
        var (office, shared, _) = await TwoComputersAsync(h, guestLevel);
        // Cleared by pat while the record here was whole: that is a change like any other.
        using (var c = shared.Open()) Db.Execute(c, "UPDATE Units SET WarrantyEndDate = NULL WHERE SerialNumber = 'SN-NORTH'");

        var north = (int)Count(office, "SELECT ID FROM Sites WHERE SiteName = 'North'");
        var unit = h.AddUnit(office, north, "SN-NEW");
        using (var c = office.Open())
        {
            Db.Execute(c, "UPDATE Units SET Features = 'dualFocus=no', WarrantyEndDate = '2030-01-01' WHERE ID = $u", ("$u", unit));
            var dana = Db.ScalarLong(c, "SELECT ID FROM Users WHERE Username = 'dana'");
            var task = SyncRows.Insert(c, SyncSchema.Find("CalendarTasks")!, new Dictionary<string, object?>
            {
                ["Name"] = "Annual survey of the new room", ["Description"] = "Bring the phantom", ["StartAt"] = "2030-02-01T08:00:00", ["EndAt"] = "2030-02-01T10:00:00",
                ["IsScheduled"] = 1L, ["IsCompleted"] = 0L, ["SiteID"] = (long)north, ["UnitID"] = (long)unit, ["AssignedUserID"] = dana,
                ["CreatedByUserID"] = dana, ["CreatedAt"] = "2030-01-01T08:00:00"
            });
            Db.Execute(c, "INSERT INTO CalendarTaskUnits (TaskID, UnitID) VALUES ($t, $u)", ("$t", task), ("$u", unit));
        }

        await h.SyncAsync(office);
        await UseAsync(h, shared, "guest", guestLevel);
        await h.SyncAsync(shared);
        Assert.Equal(guestLevel == AccessLevels.Client ? "Planned visit" : null, Scalar(shared, "SELECT Name FROM CalendarTasks WHERE StartAt LIKE '2030-02%'"));

        await UseAsync(h, shared, "pat", AccessLevels.Physicist);
        using (var c = shared.Open())
        {
            Db.Execute(c, "UPDATE Units SET Room = '12' WHERE SerialNumber = 'SN-NEW'");
            Db.Execute(c, "UPDATE CalendarTasks SET EndAt = '2030-02-01T12:00:00', Notes = 'Parking at the back' WHERE StartAt LIKE '2030-02%'");
        }

        var requests = new List<string>();
        var stopped = !stopsFirst;
        shared.Interceptor.Faults = (request, _) =>
        {
            requests.Add(request.RequestUri!.PathAndQuery);
            if (stopped || !requests[^1].StartsWith("/sync/push", StringComparison.Ordinal)) return Fault.None;
            return Fault.BeforeSend;   // after the full pull, before anything is sent
        };
        if (stopsFirst)
        {
            await h.SyncAsync(shared, expectSuccess: false);
            stopped = true;
            requests.Clear();
        }

        await h.SyncAsync(shared);
        var full = requests.FindIndex(r => r.StartsWith("/sync/pull?after=0&", StringComparison.Ordinal) && !r.Contains("table=", StringComparison.Ordinal));
        if (!stopsFirst) Assert.InRange(full, 0, requests.FindIndex(r => r.StartsWith("/sync/push", StringComparison.Ordinal)));
        Assert.Equal("", string.Join(";", NotSettled(shared)));
        await h.SyncAllAsync();
        foreach (var at in new[] { office, shared })
        {
            if (guestLevel == AccessLevels.Client)
            {
                Assert.Equal("Annual survey of the new room|Bring the phantom|dana|Parking at the back|2030-02-01T12:00:00", Scalar(at,
                    "SELECT t.Name || '|' || t.Description || '|' || u.Username || '|' || t.Notes || '|' || t.EndAt FROM CalendarTasks t JOIN Users u ON u.ID = t.AssignedUserID WHERE t.StartAt LIKE '2030-02%'"));
                Assert.Equal(1, Count(at, "SELECT COUNT(*) FROM CalendarTaskUnits"));
                Assert.Equal("12|dualFocus=no|2030-01-01", Scalar(at, "SELECT Room || '|' || COALESCE(Features, '') || '|' || COALESCE(WarrantyEndDate, '') FROM Units WHERE SerialNumber = 'SN-NEW'"));
            }
            else
                Assert.Equal("dualFocus=no|2030-01-01", Scalar(at, "SELECT COALESCE(Features, '') || '|' || COALESCE(WarrantyEndDate, '') FROM Units WHERE SerialNumber = 'SN-NEW'"));
            Assert.Null(Scalar(at, "SELECT WarrantyEndDate FROM Units WHERE SerialNumber = 'SN-NORTH'"));
        }
    }

    private static void Child(Installation at, string sql, params (string, object?)[] values)
    {
        using var c = at.Open();
        Assert.True(Db.Execute(c, sql, values) > 0, sql);
    }

    private static long Id(Installation at, string table, string uid)
    {
        Assert.Equal((table, 1), (table, Count(at, $"SELECT COUNT(*) FROM {table} WHERE Uid = $u", ("$u", uid))));
        return Count(at, $"SELECT ID FROM {table} WHERE Uid = $u", ("$u", uid));
    }

    private const string AddNotice = "INSERT INTO DoseReportNotifications (ReportID, Recipient, NotifiedDate, Method) VALUES ($id, $v, '2030-01-01', 'Phone')",
        AddFile = "INSERT INTO CalendarTaskAttachments (TaskID, FileName, ContentType, Data, AddedAt) VALUES ($id, $v, 'image/png', x'0102', '2030-01-01')",
        AddUnit = "INSERT INTO CalendarTaskUnits (TaskID, UnitID) SELECT $id, ID FROM Units WHERE SerialNumber = $v",
        AddItem = "INSERT INTO ResourceCollectionItems (CollectionID, ResourceID, SortOrder) SELECT $id, ID, (SELECT COUNT(*) FROM ResourceCollectionItems) FROM Resources WHERE Title = $v",
        AddReading = "INSERT INTO SimMedRunReadings (RunID, ActionKey, SortOrder) VALUES ($id, $v, 5)";

    /// <summary>
    /// What staff add to the lists that a guest does not get (who was told of a dose, a task's files and units, a reading list, the readings
    /// of a sim run) before the first staff run arrives next to the rows that the service has by then; nobody's row goes. Which lists are
    /// open to that depends on the guest: a client's scope reset removes the reading lists and the sim runs here, so they come back whole; a
    /// trainee gets neither dose reports nor tasks, so they come whole, but the reading lists and runs of before stay here, out of date.
    /// </summary>
    [Theory]
    [InlineData(AccessLevels.Client, false)]
    [InlineData(AccessLevels.Client, true)]
    [InlineData(AccessLevels.Trainee, false)]
    public async Task Rows_added_to_a_hidden_list_before_the_first_staff_run_join_the_ones_of_the_service(int guestLevel, bool stopsFirst)
    {
        using var h = new SyncHarness();
        var (office, shared, admin) = await TwoComputersAsync(h, guestLevel);
        var north = Count(office, "SELECT ID FROM Sites WHERE SiteName = 'North'");
        h.AddUnit(office, (int)north, "SN-NEW");
        // Records that only staff get: pat's computer has them already. Records a client gets too: it gets them first from the guest's run.
        string list, run, report, task;
        using (var c = office.Open())
        {
            foreach (var title in new[] { "doc 1", "doc 2", "doc 3" }) SyncRows.Insert(c, SyncSchema.Find("Resources")!, new Dictionary<string, object?> { ["Title"] = title });
            list = SyncRows.Uid(c, "ResourceCollections", SyncRows.Insert(c, SyncSchema.Find("ResourceCollections")!));
            run = SyncRows.Uid(c, "SimMedRuns", SyncRows.Insert(c, SyncSchema.Find("SimMedRuns")!, new Dictionary<string, object?>
                { ["ScenarioID"] = null, ["OwnerUserID"] = Db.ScalarLong(c, "SELECT ID FROM Users WHERE Username = 'pat'") }));
        }

        Child(office, AddItem, ("$id", Id(office, "ResourceCollections", list)), ("$v", "doc 1"));
        Child(office, AddReading, ("$id", Id(office, "SimMedRuns", run)), ("$v", "first"));
        await h.SyncAsync(office);
        await h.SyncAsync(shared);
        Assert.Equal("", string.Join(";", NotSettled(office).Concat(NotSettled(shared))));

        using (var c = office.Open())
        {
            report = SyncRows.Uid(c, "DoseReports", SyncRows.Insert(c, SyncSchema.Find("DoseReports")!, new Dictionary<string, object?> { ["SiteID"] = north, ["ExamDate"] = "2030-01-01" }));
            var dana = Db.ScalarLong(c, "SELECT ID FROM Users WHERE Username = 'dana'");
            task = SyncRows.Uid(c, "CalendarTasks", SyncRows.Insert(c, SyncSchema.Find("CalendarTasks")!, new Dictionary<string, object?>
            {
                ["Name"] = "Survey", ["StartAt"] = "2030-02-01T08:00:00", ["EndAt"] = "2030-02-01T10:00:00", ["IsScheduled"] = 1L, ["IsCompleted"] = 0L, ["SiteID"] = north,
                ["AssignedUserID"] = dana, ["CreatedByUserID"] = dana, ["CreatedAt"] = "2030-01-01T08:00:00"
            }));
        }

        void Add(Installation at, string who, string unit, string doc)
        {
            Child(at, AddNotice, ("$id", Id(at, "DoseReports", report)), ("$v", who));
            Child(at, AddFile, ("$id", Id(at, "CalendarTasks", task)), ("$v", who + ".png"));
            Child(at, AddUnit, ("$id", Id(at, "CalendarTasks", task)), ("$v", unit));
            if (at == office) AddStaffOnly(at, who, doc);
        }

        void AddStaffOnly(Installation at, string who, string doc)
        {
            Child(at, AddItem, ("$id", Id(at, "ResourceCollections", list)), ("$v", doc));
            Child(at, AddReading, ("$id", Id(at, "SimMedRuns", run)), ("$v", who));
        }

        Add(office, "office", "SN-NORTH", "doc 2");
        await h.SyncAsync(office);
        await UseAsync(h, shared, "guest", guestLevel);
        await h.SyncAsync(shared);
        if (guestLevel == AccessLevels.Trainee)
        {
            Assert.Equal(0, Count(shared, "SELECT (SELECT COUNT(*) FROM DoseReports) + (SELECT COUNT(*) FROM CalendarTasks)"));
            await UseAsync(h, shared, "pat", AccessLevels.Physicist);
            await Later();
            AddStaffOnly(shared, "pat", "doc 3");
        }
        else
        {
            Assert.Equal(0, Count(shared, "SELECT (SELECT COUNT(*) FROM ResourceCollections) + (SELECT COUNT(*) FROM SimMedRuns)"));
            Assert.Equal(0, Count(shared, "SELECT (SELECT COUNT(*) FROM DoseReportNotifications) + (SELECT COUNT(*) FROM CalendarTaskAttachments) + (SELECT COUNT(*) FROM CalendarTaskUnits)"));
            await UseAsync(h, shared, "pat", AccessLevels.Physicist);
            await Later();
            Add(shared, "pat", "SN-NEW", "doc 3");
        }

        if (stopsFirst)
        {
            shared.Interceptor.Faults = (request, _) => request.RequestUri!.AbsolutePath == "/sync/push" ? Fault.BeforeSend : Fault.None;
            await h.SyncAsync(shared, expectSuccess: false);
            shared.Interceptor.Faults = null;
        }

        await h.SyncAsync(shared);
        await h.SyncAllAsync();
        Assert.Equal("", string.Join(";", NotSettled(shared)));
        foreach (var at in new[] { office, shared })
        {
            string Of(string sql) { using var c = at.Open(); return string.Join("|", Db.Query(c, sql, r => r.GetString(0))); }
            var pats = guestLevel == AccessLevels.Trainee;
            Assert.Equal("doc 1|doc 2" + (pats ? "|doc 3" : ""), Of("SELECT r.Title FROM ResourceCollectionItems i JOIN Resources r ON r.ID = i.ResourceID ORDER BY r.Title"));
            Assert.Equal("first|office" + (pats ? "|pat" : ""), Of("SELECT ActionKey FROM SimMedRunReadings ORDER BY ActionKey"));
            if (guestLevel == AccessLevels.Trainee) continue;
            Assert.Equal("office|pat", Of("SELECT Recipient FROM DoseReportNotifications ORDER BY Recipient"));
            Assert.Equal("office.png|pat.png", Of("SELECT FileName FROM CalendarTaskAttachments ORDER BY FileName"));
            Assert.Equal("SN-NEW|SN-NORTH", Of("SELECT u.SerialNumber FROM CalendarTaskUnits t JOIN Units u ON u.ID = t.UnitID ORDER BY u.SerialNumber"));
            Assert.Equal("Survey", Of("SELECT Name FROM CalendarTasks"));
        }
    }

    /// <summary>The service deleted the record meanwhile, so it gives nothing to join with: the rows are listed, and can be sent from there.</summary>
    [Fact]
    public async Task Rows_that_can_not_be_joined_are_listed_and_Use_This_Version_sends_them()
    {
        using var h = new SyncHarness();
        var (office, shared, _) = await TwoComputersAsync(h, AccessLevels.Client);
        string report;
        using (var c = office.Open())
            report = SyncRows.Uid(c, "DoseReports", SyncRows.Insert(c, SyncSchema.Find("DoseReports")!, new Dictionary<string, object?>
                { ["SiteID"] = Db.ScalarLong(c, "SELECT ID FROM Sites WHERE SiteName = 'North'"), ["ExamDate"] = "2030-01-01" }));
        Child(office, AddNotice, ("$id", Id(office, "DoseReports", report)), ("$v", "office"));
        await h.SyncAsync(office);
        await UseAsync(h, shared, "guest", AccessLevels.Client);
        await h.SyncAsync(shared);
        Child(office, "DELETE FROM DoseReportNotifications");
        Child(office, "DELETE FROM DoseReports WHERE Uid = $u", ("$u", report));
        await h.SyncAsync(office);

        await UseAsync(h, shared, "pat", AccessLevels.Physicist);
        await Later();
        Child(shared, AddNotice, ("$id", Id(shared, "DoseReports", report)), ("$v", "pat"));
        await h.SyncAsync(shared);
        var conflict = Assert.Single(SyncConflictList.For(shared.Context.ConnectionString, "pat", false), c => c.Kind == ChangeStatus.Lost);
        Assert.StartsWith("Not sent: rows you added", new SyncConflictRow(conflict, TimeZoneInfo.Utc, false).Explanation);
        Assert.Null(SyncConflictActions.UseThisVersion(shared.Context.ConnectionString, shared.Context.AssetsRoot, conflict));
        await h.SyncAsync(shared);
        await h.SyncAllAsync();
        foreach (var at in new[] { office, shared })
        {
            using var c = at.Open();
            Assert.Equal("office|pat", string.Join("|", Db.Query(c, "SELECT Recipient FROM DoseReportNotifications ORDER BY Recipient", r => r.GetString(0))));
        }
    }

    [Fact]
    public async Task A_full_pull_that_stops_half_way_is_done_again()
    {
        using var h = new SyncHarness();
        var (office, shared, admin) = await TwoComputersAsync(h, AccessLevels.Client);
        await ChangeStaffRowsAsync(h, office, admin);
        await UseAsync(h, shared, "guest", AccessLevels.Client);
        await h.SyncAsync(shared);

        await UseAsync(h, shared, "pat", AccessLevels.Physicist);
        shared.Context = shared.Context with { PullPageSize = 3 };
        var pages = 0;
        var stopped = FullPulls(shared, _ => ++pages > 2);
        await h.SyncAsync(shared, expectSuccess: false);
        Assert.Equal(1, stopped());

        // The guest again before staff: its run takes the cursor to the end once more.
        shared.Interceptor.Faults = null;
        await UseAsync(h, shared, "guest", AccessLevels.Client);
        await h.SyncAsync(shared);
        await UseAsync(h, shared, "dana", AccessLevels.Physicist);
        var again = FullPulls(shared);
        await h.SyncAsync(shared);
        AssertHasStaffRows(shared);
        Assert.Equal(1, again());
    }

    [Fact]
    public async Task Half_way_and_then_the_same_account_starts_from_the_start_too()
    {
        using var h = new SyncHarness();
        var (office, shared, admin) = await TwoComputersAsync(h, AccessLevels.Client);
        await ChangeStaffRowsAsync(h, office, admin);
        await UseAsync(h, shared, "guest", AccessLevels.Client);
        await h.SyncAsync(shared);
        await UseAsync(h, shared, "pat", AccessLevels.Physicist);
        shared.Context = shared.Context with { PullPageSize = 3 };
        var pages = 0;
        FullPulls(shared, _ => ++pages > 2);
        await h.SyncAsync(shared, expectSuccess: false);
        var again = FullPulls(shared);
        await h.SyncAsync(shared);
        AssertHasStaffRows(shared);
        Assert.Equal(1, again());
    }

    [Fact]
    public async Task Staff_after_staff_and_a_guest_after_a_guest_pull_only_what_is_new()
    {
        using var h = new SyncHarness();
        var (_, shared, _) = await TwoComputersAsync(h, AccessLevels.Trainee);
        var pulls = FullPulls(shared);
        await UseAsync(h, shared, "dana", AccessLevels.Physicist);
        await h.SyncAsync(shared);
        await UseAsync(h, shared, SyncHarness.AdminUsername, AccessLevels.Administrator);
        await h.SyncAsync(shared);
        foreach (var guest in new[] { "guest", "guest2" })
        {
            await UseAsync(h, shared, guest, AccessLevels.Trainee);
            await h.SyncAsync(shared);
        }

        Assert.Equal(0, pulls());
    }

    /// <summary>The app makes AppSettings with the suites; the test template has none.</summary>
    private static void WithSettings(Installation at)
    {
        using var connection = at.Open();
        Db.Execute(connection, AppSettings.TableSql);
        SyncStore.EnsureSchema(connection);
    }

    private static void Set(Installation at, string value, string key = "PeerReviewReviewers")
    {
        using var connection = at.Open();
        AppSettings.Set(connection, key, value);
    }

    private static List<string> NotSettled(Installation at)
    {
        using var c = at.Open();
        return Db.Query(c, "SELECT TableName || ' ' || Kind || ' ' || COALESCE(Reason, '') || COALESCE(LocalPayload,'') FROM SyncConflicts UNION ALL SELECT TableName || ' waits ' || State || COALESCE(BlockReason, '') FROM SyncOutbox", r => r.GetString(0));
    }

    private static string? Rule(Installation at) => Scalar(at, "SELECT Value FROM AppSettings WHERE Key = 'PeerReviewReviewers'");
}
