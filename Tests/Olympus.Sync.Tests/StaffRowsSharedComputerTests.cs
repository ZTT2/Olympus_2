using Olympus.Sync.Contracts;
using Olympus.Sync.Tests.Harness;
using Olympus_2.Data;
using Olympus_2.Models;
using static Olympus.Sync.Tests.Harness.Fixtures;

namespace Olympus.Sync.Tests;

/// <summary>
/// A computer that a physicist and a client or trainee share (one database, one pull cursor): the other account's run passes the rows
/// only staff may read, and the physicist's next run still brings them.
/// </summary>
public sealed class StaffRowsSharedComputerTests
{
    private static async Task UseAsync(SyncHarness h, Installation at, string username, int level)
    {
        at.Context = at.Context with { Account = username, LocalAccessLevel = level };
        await h.SignInAsync(at, username);
        using var connection = at.Open();
        SyncStore.SetSessionAccount(connection, username);
    }

    [Theory]
    [InlineData(AccessLevels.Client)]
    [InlineData(AccessLevels.Trainee)]
    public async Task Staff_only_settings_and_tables_arrive_after_the_other_accounts_run_passed_them(int otherLevel)
    {
        using var h = new SyncHarness();
        var office = await h.AddAsync("Office");
        WithSettings(office);
        var admin = h.As(office, () => UserManager.GetUsers().Single(u => u.Username == SyncHarness.AdminUsername));
        admin.FirstName = "Ada";   // so the administrator's own record is sent too
        h.As(office, () => UserManager.UpdateUser(admin), admin);
        var site = h.AddSite(office, "North");
        foreach (var (name, level) in new[] { ("pat", AccessLevels.Physicist), ("guest", otherLevel) })
            h.As(office, () => UserManager.SaveAccount(new User { Username = name, FirstName = name, LastName = "X", AccessLevel = level }, "local-password-1",
                level == AccessLevels.Client ? [site] : [], null, false));
        Set(office, "Self");
        await h.SyncAsync(office);
        var accounts = h.Service<Olympus.SyncService.Accounts.AccountStore>();
        foreach (var name in new[] { "pat", "guest" })
            accounts.SetPassword(accounts.FindByUserUid(Scalar(office, "SELECT Uid FROM Users WHERE Username = $u", ("$u", name))!)!.AccountUid,
                PasswordHasher.Hash(SyncHarness.ServicePassword, 1000));

        var shared = await h.AddAsync("Shared", username: "pat", accessLevel: AccessLevels.Physicist);
        WithSettings(shared);
        await h.SyncAsync(shared);
        Assert.Equal("Self", Rule(shared));

        var pat = h.As(office, () => UserManager.GetUsers().Single(u => u.Username == "pat"));
        h.As(office, () => Olympus_2.Models.Planning.TimeOffStore.Save(0, pat.UserId!.Value, DateTime.Today.AddDays(5), DateTime.Today.AddDays(6), null, admin), admin);
        Set(office, "Senior");
        await h.SyncAsync(office);
        Set(office, "48", "MessageAnswerDays");   // a later row that every account reads takes the cursor past the ones above
        await h.SyncAsync(office);

        await UseAsync(h, shared, "guest", otherLevel);
        await h.SyncAsync(shared);
        Assert.NotEqual("Senior", Rule(shared));
        Assert.Equal(0, Count(shared, "SELECT COUNT(*) FROM TimeOff"));

        await UseAsync(h, shared, "pat", AccessLevels.Physicist);
        await h.SyncAsync(shared);
        Assert.Equal("Senior", Rule(shared));
        Assert.Equal(1, Count(shared, "SELECT COUNT(*) FROM TimeOff"));
        Assert.Equal(0, Count(shared, "SELECT COUNT(*) FROM SyncOutbox WHERE TableName IN ('AppSettings', 'TimeOff')"));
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

    private static string? Rule(Installation at) => Scalar(at, "SELECT Value FROM AppSettings WHERE Key = 'PeerReviewReviewers'");
}
