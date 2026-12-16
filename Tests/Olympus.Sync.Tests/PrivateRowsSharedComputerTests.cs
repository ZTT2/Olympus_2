using Olympus.Sync.Contracts;
using Olympus.Sync.Tests.Harness;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Compliance;
using Olympus_2.Models.Planning;
using Olympus_2.Models.Records;
using Olympus_2.Services.Sync;

namespace Olympus.Sync.Tests;

/// <summary>
/// Two staff accounts that use one computer (one database): each gets all its own private rows back at its next sync, whatever the
/// other account's run removed, and a row not sent yet is never lost.
/// </summary>
public sealed class PrivateRowsSharedComputerTests
{
    private static readonly DateTime Soon = DateTime.Now.AddDays(3);

    public static TheoryData<string> PrivateTables() => new(SyncSchema.Tables.Where(t => t.PrivateFilter is not null).Select(t => t.Name));

    private static User Person(SyncHarness h, Installation at, string username) =>
        h.As(at, () => UserManager.GetUsers().Single(u => u.Username == username));

    /// <summary>One computer with a site, and pat and dana, who both may sign in to the service.</summary>
    internal static async Task<(Installation At, User Pat, User Dana)> SharedAsync(SyncHarness h)
    {
        var at = await h.AddAsync("A");
        var admin = Person(h, at, SyncHarness.AdminUsername);
        admin.FirstName = "Ada";
        h.As(at, () => UserManager.UpdateUser(admin), admin);
        foreach (var name in new[] { "pat", "dana" })
            h.As(at, () => UserManager.SaveAccount(new User { Username = name, FirstName = name, LastName = "X", AccessLevel = AccessLevels.Physicist }, "local-password-1", [], null, false));
        foreach (var site in new[] { "North", "South" }) h.AddSite(at, site);
        await h.SyncAllAsync();
        var accounts = h.Service<Olympus.SyncService.Accounts.AccountStore>();
        foreach (var name in new[] { "pat", "dana" })
            accounts.SetPassword(accounts.FindByUserUid(Fixtures.Scalar(at, "SELECT Uid FROM Users WHERE Username = $u", ("$u", name))!)!.AccountUid, PasswordHasher.Hash(SyncHarness.ServicePassword, 1000));
        return (at, Person(h, at, "pat"), Person(h, at, "dana"));
    }

    internal static async Task SignInAsync(SyncHarness h, Installation at, User user)
    {
        at.Context = at.Context with { Account = user.Username!, LocalAccessLevel = AccessLevels.Physicist };
        await h.SignInAsync(at, user.Username!);
        using var connection = at.Open();
        SyncStore.SetSessionAccount(connection, user.Username!);
    }

    /// <summary>Adds the account's row number <paramref name="n"/> (0 or 1) to a private table, as the app does.</summary>
    private static void AddRow(SyncHarness h, Installation at, string table, User user, int n)
    {
        var id = user.UserId!.Value;
        var site = (int)Fixtures.Count(at, $"SELECT ID FROM Sites ORDER BY ID LIMIT 1 OFFSET {n}");
        h.As(at, () =>
        {
            switch (table)
            {
                case "RecordComments": RecordComments.Add("Site", site, CommentKind.Private, $"{user.Username} {n}", user); break;
                case "Reminders": Reminders.Add(id, ReminderKind.Site, Fixtures.Uid(at, "Sites", site), $"{user.Username} {n}", Soon); break;
                case "Watches": Watches.Add(id, null, site); break;
                case "ScheduledSends": ScheduledSends.AddEmail($"{user.Username} {n}", "The report follows.", ["front.desk@example.com"], Soon); break;
                case "TimeOffNotes": TimeOffStore.Save(0, id, Soon.Date.AddDays(10 * n), Soon.Date.AddDays(10 * n + 1), $"{user.Username} {n}", user); break;
                case "PhysicistCredentials": Credentials.Save(0, id, "Licence", $"{user.Username} {n}", null, null, null, null, Soon.Date.AddDays(n), null, user); break;
                case "ContinuingEducation": Credentials.SaveEducation(0, id, DateTime.Today.AddDays(-n), $"{user.Username} {n}", 1, null, null, null, user); break;
                case "VisitExpenses": Olympus_2.Models.Money.VisitExpenses.Save(0, site, Soon.Date, Olympus_2.Models.Money.ExpenseKind.Parking, 12.5m, "USD", $"{user.Username} {n}", null); break;
                case "ProblemReports": ProblemReports.Send(user, "Dashboard", $"{user.Username} {n}", null, null, null); break;
                default: throw new InvalidOperationException($"{table} is a new private table: add its row here, and check that its owner gets it back.");
            }
        }, user);
    }

    private static long Rows(Installation at, string table, User user) =>
        Fixtures.Count(at, $"SELECT COUNT(*) FROM {table} WHERE UserID = $u", ("$u", user.UserId));

    /// <summary>The next pull starts from 0 once, as after an update with a new sync schema.</summary>
    private static void PullFromTheStart(Installation at)
    {
        using var connection = at.Open();
        Db.Execute(connection, "UPDATE SyncState SET Value = $v WHERE Key = $k", ("$v", (SyncSchema.Version - 1).ToString()), ("$k", SyncEngine.CatalogueVersionKey));
    }

    [Theory]
    [MemberData(nameof(PrivateTables))]
    public async Task Each_account_gets_its_rows_back_after_the_other_ones_run(string table)
    {
        using var h = new SyncHarness();
        var (at, pat, dana) = await SharedAsync(h);
        await SignInAsync(h, at, pat);
        AddRow(h, at, table, pat, 0);
        await h.SyncAsync(at);
        AddRow(h, at, table, pat, 1);   // not sent yet when dana signs in

        await SignInAsync(h, at, dana);
        AddRow(h, at, table, dana, 0);
        PullFromTheStart(at);
        await h.SyncAsync(at);
        Assert.Equal(1, Rows(at, table, dana));
        Assert.True(Rows(at, table, pat) >= 1, "the unsent row is the only copy");

        await SignInAsync(h, at, pat);
        await h.SyncAsync(at);
        Assert.Equal(2, Rows(at, table, pat));
        await SignInAsync(h, at, dana);
        await h.SyncAsync(at);
        Assert.Equal(1, Rows(at, table, dana));

        Assert.Equal(3, h.ServiceCount($"SELECT COUNT(*) FROM Rows WHERE TableName = '{table}' AND Deleted = 0"));
        Assert.Equal(0, Fixtures.Count(at, "SELECT COUNT(*) FROM SyncDeleteMarkers"));
        Assert.Equal(0, Fixtures.Count(at, "SELECT COUNT(*) FROM SyncOutbox WHERE TableName = $t", ("$t", table)));
    }

    [Fact]
    public async Task A_run_of_the_other_account_that_stops_half_way_loses_nothing_either()
    {
        using var h = new SyncHarness();
        var (at, pat, dana) = await SharedAsync(h);
        await SignInAsync(h, at, pat);
        AddRow(h, at, "Reminders", pat, 0);
        await h.SyncAsync(at);

        await SignInAsync(h, at, dana);
        PullFromTheStart(at);
        at.Interceptor.Faults = (request, _) => request.RequestUri!.Query.Contains("table=", StringComparison.Ordinal) ? Fault.BeforeSend : Fault.None;
        await h.SyncAsync(at, expectSuccess: false);   // dana's pull removed pat's row; then the connection went
        Assert.Equal(0, Rows(at, "Reminders", pat));
        at.Interceptor.Faults = null;

        await SignInAsync(h, at, pat);
        await h.SyncAsync(at);
        Assert.Equal(1, Rows(at, "Reminders", pat));
    }

    [Fact]
    public async Task A_queued_email_is_seen_and_cancelled_again_after_another_accounts_run()
    {
        using var h = new SyncHarness();
        var (at, pat, dana) = await SharedAsync(h);
        await SignInAsync(h, at, pat);
        AddRow(h, at, "ScheduledSends", pat, 0);
        await h.SyncAsync(at);
        await SignInAsync(h, at, dana);
        PullFromTheStart(at);
        await h.SyncAsync(at);

        await SignInAsync(h, at, pat);
        await h.SyncAsync(at);
        var queued = Assert.Single(h.As(at, () => ScheduledSends.Queue(pat.UserId!.Value), pat));
        Assert.Equal("pat 0", queued.Subject);
        h.As(at, () => ScheduledSends.Cancel(pat.UserId!.Value, queued.Id), pat);
        await h.SyncAsync(at);
        Assert.Equal(1, h.ServiceCount("SELECT COUNT(*) FROM Rows WHERE TableName = 'ScheduledSends' AND json_extract(Payload, '$.row.State') = 'Cancelled'"));
    }


    /// <summary>The account signed in on the shared computer as an administrator.</summary>
    private static async Task SignInAdministratorAsync(SyncHarness h, Installation at, User admin)
    {
        at.Context = at.Context with { Account = admin.Username!, LocalAccessLevel = AccessLevels.Administrator };
        await h.SignInAsync(at, admin.Username!);
        using var connection = at.Open();
        SyncStore.SetSessionAccount(connection, admin.Username!);
    }

    [Fact]
    public async Task Badge_doses_follow_the_right_an_administrator_gives_and_leave_the_computer_when_it_goes()
    {
        using var h = new SyncHarness();
        var (at, pat, dana) = await SharedAsync(h);
        var admin = Person(h, at, SyncHarness.AdminUsername);
        var north = (int)Fixtures.Count(at, "SELECT ID FROM Sites ORDER BY ID LIMIT 1");
        long Badges() => Fixtures.Count(at, "SELECT COUNT(*) FROM BadgeResults");

        await SignInAdministratorAsync(h, at, admin);
        h.As(at, () => BadgeResults.Add(admin, north, [new BadgeResult(0, north, new DateTime(2026, 7, 1), new DateTime(2026, 9, 30), "A. Worker", "B1", null, 1.5, null, null, null, null, null, "", null, null, null)], null, DateTime.Today), admin);
        h.As(at, () => BadgeReaders.Grant(admin, north, pat.UserId!.Value), admin);
        await h.SyncAsync(at);
        Assert.Equal(1, h.ServiceCount("SELECT COUNT(*) FROM Rows WHERE TableName = 'BadgeResults' AND Deleted = 0"));

        // Pat holds the right: the result comes to this computer for pat; dana, on the same computer, has none and it leaves.
        await SignInAsync(h, at, pat);
        PullFromTheStart(at);
        await h.SyncAsync(at);
        Assert.Equal(1, Badges());
        await SignInAsync(h, at, dana);
        await h.SyncAsync(at);
        Assert.Equal(0, Badges());
        await SignInAsync(h, at, pat);
        await h.SyncAsync(at);
        Assert.Equal(1, Badges());   // it comes back for pat

        // The administrator takes the right away: the next run of pat takes the result off the computer, with nothing left in the outbox or the conflicts.
        await SignInAdministratorAsync(h, at, admin);
        h.As(at, () => BadgeReaders.Revoke(admin, north, pat.UserId!.Value), admin);
        await h.SyncAsync(at);
        await SignInAsync(h, at, pat);
        await h.SyncAsync(at);
        Assert.Equal(0, Badges());
        Assert.Equal(0, Fixtures.Count(at, "SELECT COUNT(*) FROM SyncOutbox WHERE TableName = 'BadgeResults'"));
        Assert.Equal(0, Fixtures.Count(at, "SELECT COUNT(*) FROM SyncConflicts WHERE TableName = 'BadgeResults'"));

        // And a right given again brings it back, with no restart of the pull by hand.
        await SignInAdministratorAsync(h, at, admin);
        h.As(at, () => BadgeReaders.Grant(admin, north, pat.UserId!.Value), admin);
        await h.SyncAsync(at);
        await SignInAsync(h, at, pat);
        await h.SyncAsync(at);
        Assert.Equal(1, Badges());
    }
}
