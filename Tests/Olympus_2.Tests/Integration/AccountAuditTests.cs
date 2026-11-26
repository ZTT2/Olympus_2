using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Tests.Infrastructure;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.Integration;

/// <summary>
/// WP-03d (M09-2, M04-3, M03-7, A05-02): password resets and changes, client site assignments and every profile field are audited,
/// never with the password or its hash.
/// </summary>
public class AccountAuditTests
{
    private static IReadOnlyList<AuditEntry> For(User user) => AuditTrail.For("User", user.UserId!.Value.ToString());

    private static void AssertNoSecret(TestDatabase db, params string[] secrets)
    {
        foreach (var e in AuditTrail.Recent(10000))
        foreach (var text in new[] { e.Field, e.OldValue, e.NewValue })
        foreach (var secret in secrets)
            Assert.False(text is not null && text.Contains(secret, StringComparison.Ordinal), $"Audit text holds a password: {e.Entity} {e.Field}");
        var hashes = Db.Query("SELECT Password FROM Users", r => r.Str(0)).Where(h => h is { Length: > 0 }).ToList();
        foreach (var e in AuditTrail.Recent(10000))
        foreach (var hash in hashes)
            Assert.False((e.OldValue ?? "").Contains(hash!) || (e.NewValue ?? "").Contains(hash!), "Audit text holds a password hash");
    }

    [Fact]
    public void An_administrators_password_reset_writes_one_row_naming_who_and_for_whom()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        try
        {
            var target = AddAccount("reset.me", AccessLevels.Physicist);

            UserManager.SetPassword(target.UserId, "temp-pass-1", requireChange: true);

            var row = Assert.Single(For(target), e => e.Field == "Password");
            Assert.Equal("Admin", row.UserName);
            Assert.Equal(AuditTrail.Changed, row.Action);
            Assert.Contains("reset.me", row.NewValue);
            AssertNoSecret(db, "temp-pass-1", "test-pass");
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void A_users_own_password_change_writes_one_row_in_their_name()
    {
        using var db = TestDatabase.Create();
        var user = AddAccount("own.change", AccessLevels.Physicist);
        GlobalConfig.currentUser = user;
        try
        {
            UserManager.ChangePassword(user.UserId, "test-pass", "new-pass-2");

            var row = Assert.Single(For(user), e => e.Field == "Password");
            Assert.Equal("own.change", row.UserName);
            AssertNoSecret(db, "new-pass-2", "test-pass");
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void A_forced_password_change_before_sign_in_is_recorded_in_the_accounts_name()
    {
        using var db = TestDatabase.Create();
        var user = AddAccount("forced.change", AccessLevels.Physicist);

        UserManager.ChangePassword(user.UserId, "test-pass", "new-pass-3");   // nobody signed in yet

        Assert.Equal("forced.change", Assert.Single(For(user), e => e.Field == "Password").UserName);
    }

    [Fact]
    public void Setting_client_sites_writes_one_row_with_the_site_names_on_both_paths()
    {
        using var db = TestDatabase.Create();
        var (north, _) = db.AddSiteAndUnit("North Clinic", "SN-N");
        var (south, _) = db.AddSiteAndUnit("South Clinic", "SN-S");
        var client = AddAccount("client.sites", AccessLevels.Client);

        ClientAccess.SetSites(client.UserId, [north.SiteID!.Value]);
        var first = Assert.Single(For(client), e => e.Field == "ClientSites");
        Assert.Equal("North Clinic", first.NewValue);

        UserManager.SaveAccount(client, null, [north.SiteID.Value, south.SiteID!.Value], null, pinChanged: false);
        var rows = For(client).Where(e => e.Field == "ClientSites").ToList();
        Assert.Equal(2, rows.Count);
        Assert.Equal("North Clinic", rows[0].OldValue);
        Assert.Equal("North Clinic; South Clinic", rows[0].NewValue);

        UserManager.SaveAccount(client, null, [south.SiteID.Value, north.SiteID.Value], null, pinChanged: false);   // same sites
        Assert.Equal(2, For(client).Count(e => e.Field == "ClientSites"));
    }

    [Fact]
    public void Title_and_office_number_are_audited_by_update_user_and_save_account()
    {
        using var db = TestDatabase.Create();
        var user = AddAccount("profile.fields", AccessLevels.Physicist);

        user.Title = "Chief Physicist";
        user.OfficeNumber = "B-12";
        UserManager.UpdateUser(user);
        Assert.Contains(For(user), e => e.Field == "Title" && e.NewValue == "Chief Physicist");
        Assert.Contains(For(user), e => e.Field == "OfficeNumber" && e.NewValue == "B-12");

        user.Title = "Physicist";
        user.OfficeNumber = "C-3";
        UserManager.SaveAccount(user, null, [], null, pinChanged: false);
        Assert.Contains(For(user), e => e.Field == "Title" && e.OldValue == "Chief Physicist" && e.NewValue == "Physicist");
        Assert.Contains(For(user), e => e.Field == "OfficeNumber" && e.OldValue == "B-12" && e.NewValue == "C-3");
    }
}
