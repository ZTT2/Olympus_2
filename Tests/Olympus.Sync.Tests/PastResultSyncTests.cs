using System.Text;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.PastResults;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services.Sync;
using Olympus.Sync.Contracts;
using Olympus.Sync.Tests.Harness;

namespace Olympus.Sync.Tests;

/// <summary>Imported past results (Q37) between real computers: what an older app gets, an undo refused whole, and the signed test that keeps what it showed.</summary>
public sealed class PastResultSyncTests
{
    private static readonly string[] Tables = ["PastResultImports", "TestSessions"];

    /// <summary>A: the administrator's computer with a unit; B: the physicist pat's. Both know the unit.</summary>
    private static async Task<(Installation A, Installation B, User Admin, User Pat)> TwoAsync(SyncHarness h)
    {
        var a = await h.AddAsync("A");
        var admin = Person(h, a, SyncHarness.AdminUsername);
        admin.FirstName = "Ada";
        h.As(a, () => UserManager.UpdateUser(admin), admin);
        h.AddSiteAndUnit(a);
        h.As(a, () => UserManager.SaveAccount(new User { Username = "pat", FirstName = "Pat", LastName = "Example", AccessLevel = AccessLevels.Physicist }, "local-password-1", [], null, false));
        await h.SyncAsync(a);
        var accounts = h.Service<Olympus.SyncService.Accounts.AccountStore>();
        accounts.SetPassword(accounts.FindByUserUid(Fixtures.Scalar(a, "SELECT Uid FROM Users WHERE Username = 'pat'")!)!.AccountUid, PasswordHasher.Hash(SyncHarness.ServicePassword, 1000));
        var b = await h.AddAsync("B", username: "pat", accessLevel: AccessLevels.Physicist);
        await h.SyncAsync(b);
        return (a, b, admin, Person(h, b, "pat"));
    }

    private static User Person(SyncHarness h, Installation at, string username) => h.As(at, () => UserManager.GetUsers().Single(u => u.Username == username));

    private static readonly SuiteTest Kvp = new() { Id = "kvp", Name = "kVp accuracy", Section = "Generator", ResultUnit = "%", Decimals = 1 };

    private static void Import(SyncHarness h, Installation at, User by, params string[] days) => ImportOn(h, at, by, "SN-1", days);

    private static void ImportOn(SyncHarness h, Installation at, User by, string serial, params string[] days) => h.As(at, () =>
    {
        var unit = EquipmentManager.GetUnits().Single(u => u.SerialNumber == serial);
        var past = new PastUnit(unit.id!.Value, Units.MakeModelLabel(unit), unit.SerialNumber, unit.LocalID, unit.Modality!);
        var plan = new PastResultPlanner([past], _ => new PastSuite([Kvp]), PastResultImports.StoredOf, past, DateTime.Today)
            .Plan(days.Select((d, i) => new PastResultLine(i + 2) { Date = d, Test = "kVp accuracy", Value = $"{i + 1}.0 %", Status = "Pass", Physicist = "R. Moss" }).ToList(), new PastResultChoices());
        PastResultImports.Import(plan, new PastResultSource(PastResultSource.Spreadsheet, "old results.csv", Encoding.UTF8.GetBytes("serial,date,test,value\r\n"), "Old Physics Ltd"));
    }, by);

    private static long Imported(Installation at) => Fixtures.Count(at, "SELECT COUNT(*) FROM TestSessions WHERE Status = 'Imported'");

    private static string Sign(SyncHarness h, Installation at, User by, int daysFromToday = 0, string serial = "SN-1")
    {
        var id = h.AddSession(at, h.UnitId(at, serial), "", TestSession.Complete, "kvp");
        h.EditSession(at, Fixtures.Uid(at, "TestSessions", id), s => s.TestDate = DateTime.Today.AddDays(daysFromToday));
        h.As(at, () => TestManager.Sign(id, by.DisplayName, "PhD"), by);
        return Fixtures.Uid(at, "TestSessions", id);
    }

    /// <summary>The days a signed test on this computer is compared with: its previous test and the points of its report's trend.</summary>
    private static string[] Shown(SyncHarness h, Installation at, string uid) => h.As(at, () =>
    {
        var id = int.Parse(Fixtures.Scalar(at, "SELECT ID FROM TestSessions WHERE Uid = $u", ("$u", uid))!);
        var signed = TestManager.GetSession(id)!;
        return TestManager.GetResults([signed.UnitId], id).Where(p => p.IsImported).Select(p => p.Date.ToString("yyyy-MM-dd"))
            .Append("previous " + TestManager.GetPreviousCompleted(signed.UnitId, id, signed.TestDate)?.TestDate.ToString("yyyy-MM-dd")).ToArray();
    });

    [Fact]
    public async Task An_older_app_gets_the_imported_tests_with_its_first_sync_after_the_update()
    {
        using var h = new SyncHarness();
        var (a, b, _, pat) = await TwoAsync(h);
        var current = a.Context;
        a.Context = current with { CatalogueVersion = 67 };
        await h.SyncAsync(a);
        Import(h, b, pat, "2021-04-03", "2022-04-03");
        await h.SyncAsync(b);
        await h.SyncAsync(a);
        await h.SyncAsync(a);
        Assert.Equal(0, Imported(a));
        Assert.Equal(0, Fixtures.Count(a, "SELECT COUNT(*) FROM PastResultImports"));
        Assert.Equal(0, Fixtures.Count(a, "SELECT COUNT(*) FROM RecordAttachments"));
        Assert.Equal(0, Fixtures.Count(a, "SELECT COUNT(*) FROM SyncInbox"));

        a.Context = current;   // the same computer after its update: its cursor passed them long ago
        await h.SyncAsync(a);
        Assert.Equal(2, Imported(a));
        Assert.Equal(1, Fixtures.Count(a, "SELECT COUNT(*) FROM RecordAttachments"));
        await h.SyncAsync(b);
        Projection.AssertConverged(a, b, Tables);
    }

    [Fact]
    public async Task An_app_updated_in_the_middle_of_its_first_pull_gets_the_imported_tests()
    {
        using var h = new SyncHarness();
        var (a, b, _, pat) = await TwoAsync(h);
        Import(h, b, pat, "2021-04-03", "2022-04-03");
        await h.SyncAsync(b);
        var current = a.Context;
        a.Context = current with { CatalogueVersion = 67 };
        await h.SyncAsync(a);
        Assert.Equal(0, Imported(a));
        // As a first pull that stopped after its last page here: the cursor is saved, the catalogue it pulled with is not yet.
        using (var connection = Db.Open(a.Context.ConnectionString))
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "DELETE FROM SyncState WHERE Key = 'CatalogueVersion'";
            Assert.Equal(1, command.ExecuteNonQuery());
        }

        a.Context = current;
        await h.SyncAsync(a);
        Assert.Equal(2, Imported(a));
        Projection.AssertConverged(a, b, Tables);
    }

    private static string? Compared(Installation at, string uid) => Fixtures.Scalar(at, "SELECT ComparedImports FROM TestSessions WHERE Uid = $u", ("$u", uid));

    /// <summary>An app from before the column sends a change that waited through its update: its empty value says nothing.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]   // its first pull stopped on the way, so it never wrote down which catalogue it pulled with
    public async Task An_updated_apps_waiting_amendment_of_a_signed_test_keeps_its_compared_imports(bool firstPullStopped)
    {
        using var h = new SyncHarness();
        var (a, b, admin, pat) = await TwoAsync(h);
        Import(h, b, pat, "2021-04-03");
        var uid = Sign(h, b, pat);
        var compared = Compared(b, uid);
        Assert.False(string.IsNullOrEmpty(compared));
        await h.SyncAsync(b);
        var current = a.Context;
        a.Context = current with { CatalogueVersion = 67 };
        await h.SyncAsync(a);
        using (var c = a.Open())
        {
            Db.Execute(c, firstPullStopped ? "DELETE FROM SyncState WHERE Key = 'CatalogueVersion'" : "UPDATE SyncState SET Value = '67' WHERE Key = 'CatalogueVersion'");
            Db.Execute(c, "UPDATE TestSessions SET ComparedImports = NULL");   // the older app has no such column
        }

        await Fixtures.Later();
        h.As(a, () => h.EditSession(a, uid, s => { s.Notes = "amended before the update"; s.AmendmentReason = "typo"; }), admin);
        a.Context = current;
        await h.SyncAsync(a);
        await h.SyncAllAsync();
        foreach (var at in new[] { a, b })
        {
            Assert.Equal("amended before the update", Fixtures.Scalar(at, "SELECT Notes FROM TestSessions WHERE Uid = $u", ("$u", uid)));
            Assert.Equal(compared, Compared(at, uid));
            Assert.Equal(["2021-04-03", "previous 2021-04-03"], Shown(h, at, uid));
        }
    }

    /// <summary>A guest's run passes the imported tests; the next staff run pulls from the start and must name this app's catalogue, or the service leaves them out.</summary>
    [Theory]
    [InlineData(AccessLevels.Client)]
    [InlineData(AccessLevels.Trainee)]
    public async Task The_first_staff_run_on_a_shared_computer_brings_the_imported_tests_a_guest_passed(int guestLevel)
    {
        using var h = new SyncHarness();
        var (office, shared, admin) = await StaffRowsSharedComputerTests.TwoComputersAsync(h, guestLevel);
        ImportOn(h, office, admin, "SN-NORTH", "2021-04-03", "2022-04-03");
        var uid = Sign(h, office, admin, serial: "SN-NORTH");
        var compared = Compared(office, uid);
        Assert.False(string.IsNullOrEmpty(compared));
        await h.SyncAsync(office);
        var pat = Person(h, shared, "pat");
        await StaffRowsSharedComputerTests.UseAsync(h, shared, "guest", guestLevel);
        await h.SyncAsync(shared);
        Assert.Equal(0, Imported(shared));
        Assert.True(string.IsNullOrEmpty(Compared(shared, uid)));

        // pat amends the test as the client's run left it, before the first staff run. A trainee's run does not bring it.
        var amends = guestLevel == AccessLevels.Client;
        await StaffRowsSharedComputerTests.UseAsync(h, shared, "pat", AccessLevels.Physicist);
        await Fixtures.Later();
        if (amends) h.As(shared, () => h.EditSession(shared, uid, s => { s.Notes = "amended by pat"; s.AmendmentReason = "typo"; }), pat);
        var pulls = new List<string>();
        shared.Interceptor.Faults = (request, _) =>
        {
            if (request.RequestUri!.AbsolutePath == "/sync/pull") pulls.Add(request.RequestUri.Query);
            return Fault.None;
        };
        await h.SyncAsync(shared);
        Assert.Contains(pulls, q => q.Contains("after=0&", StringComparison.Ordinal));
        Assert.All(pulls, q => Assert.Contains($"catalogue={SyncSchema.Version}", q));
        await h.SyncAsync(office);
        foreach (var at in new[] { office, shared })
        {
            Assert.Equal(2, Imported(at));
            Assert.Equal(compared, Compared(at, uid));
            if (amends) Assert.Equal("amended by pat", Fixtures.Scalar(at, "SELECT Notes FROM TestSessions WHERE Uid = $u", ("$u", uid)));
        }

        Projection.AssertConverged(office, shared, Tables);
    }

    [Fact]
    public async Task An_undo_goes_to_every_computer_as_one_and_leaves_nothing_behind()
    {
        using var h = new SyncHarness();
        var (a, b, _, pat) = await TwoAsync(h);
        Import(h, b, pat, "2021-04-03", "2022-04-03");
        await h.SyncAsync(b);
        await h.SyncAllAsync();
        h.As(b, () => PastResultImports.Undo(PastResultImports.All()[0]), pat);
        await h.SyncAsync(b);
        await h.SyncAllAsync();
        foreach (var at in new[] { a, b })
        {
            Assert.Equal(0, Imported(at));
            Assert.Equal(0, Fixtures.Count(at, "SELECT COUNT(*) FROM PastResultImports"));
            Assert.Equal(0, Fixtures.Count(at, "SELECT COUNT(*) FROM RecordAttachments"));
            Assert.Equal(0, Fixtures.Count(at, "SELECT COUNT(*) FROM SyncConflicts"));
        }
    }

    [Fact]
    public async Task An_undo_the_service_refuses_comes_back_whole_with_one_line()
    {
        using var h = new SyncHarness();
        var (a, b, admin, pat) = await TwoAsync(h);
        Import(h, b, pat, "2021-04-03", "2022-04-03");
        await h.SyncAsync(b);
        await h.SyncAllAsync();
        var lastTested = Fixtures.Scalar(b, "SELECT LastTested FROM Units");
        Sign(h, a, admin);   // the administrator's test shows the imported values
        await h.SyncAsync(a);
        h.As(b, () => PastResultImports.Undo(PastResultImports.All()[0]), pat);   // pat's computer does not know that test yet
        Assert.Equal(0, Imported(b));
        await h.SyncAsync(b);

        Assert.Equal(2, Imported(b));
        Assert.NotNull(lastTested);
        // The administrator's test came with the same run: it is the unit's last one now, on both computers.
        Assert.NotEqual(lastTested, Fixtures.Scalar(b, "SELECT LastTested FROM Units"));
        Assert.Equal(Fixtures.Scalar(a, "SELECT LastTested FROM Units"), Fixtures.Scalar(b, "SELECT LastTested FROM Units"));
        Assert.Equal(1, Fixtures.Count(b, "SELECT COUNT(*) FROM SyncConflicts"));
        var conflict = Assert.Single(SyncConflictList.For(b.Context.ConnectionString, "pat", false));
        Assert.Equal(("PastResultImports", ChangeReason.ImportUsed), (conflict.TableName, conflict.Reason));
        Assert.Equal("old results.csv", SyncConflictList.Summary(conflict).Name);
        var import = Assert.Single(h.As(b, () => PastResultImports.All(), pat));
        Assert.Equal(2, import.SessionIds.Count);
        Assert.NotNull(import.Id);
        Assert.NotNull(h.As(b, () => PastResultImports.SourceOf(import), pat));
        await h.SyncAllAsync();
        Projection.AssertConverged(a, b, Tables);
        Assert.Equal(0, Fixtures.Count(b, "SELECT COUNT(*) FROM SyncDeleteMarkers"));
    }

    [Fact]
    public async Task A_signed_test_shows_the_same_on_every_computer_whatever_the_clocks_say()
    {
        using var h = new SyncHarness();
        var (a, b, admin, pat) = await TwoAsync(h);
        // pat imports and signs before the first sync: the service dates the import after the signature.
        Import(h, b, pat, "2021-04-03");
        var withImport = Sign(h, b, pat);
        string[] shown = ["2021-04-03", "previous 2021-04-03"];
        Assert.Equal(shown, Shown(h, b, withImport));
        // The administrator signs without knowing the import, after it was made.
        var without = Sign(h, a, admin, daysFromToday: 1);
        Assert.Equal(["previous "], Shown(h, a, without));
        h.Time.Advance(TimeSpan.FromHours(3));
        await h.SyncAsync(b);
        await h.SyncAllAsync();
        foreach (var at in new[] { a, b })
        {
            Assert.Equal(shown, Shown(h, at, withImport));
            Assert.DoesNotContain(Shown(h, at, without), s => s.Contains("2021"));
            var imported = Fixtures.Scalar(at, "SELECT ImportedDate FROM TestSessions WHERE Status = 'Imported'")!;
            var signed = Fixtures.Scalar(at, "SELECT SignedDate FROM TestSessions WHERE Uid = $u", ("$u", withImport))!;
            Assert.True(string.CompareOrdinal(imported, signed) > 0, $"{at}: imported {imported}, signed {signed}");
            Assert.Equal(0, Fixtures.Count(at, "SELECT COUNT(*) FROM SyncConflicts"));
        }
    }
}
