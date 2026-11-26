using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.Integration;

/// <summary>
/// <see cref="UserManager.SaveAccount"/> (WP-05, A20-03): administrators only, and the account, its client sites and its release
/// pin are written in one transaction, so a failure part-way leaves nothing changed.
/// </summary>
public class UserManagerSaveAccountTests
{
    private const string BlockClientSites = "CREATE TRIGGER block_client_site BEFORE INSERT ON ClientSites BEGIN SELECT RAISE(ABORT, 'blocked'); END";

    private static long UserAuditRows(TestDatabase db, string action) =>
        DeleteChecks.Count(db, $"SELECT COUNT(*) FROM AuditLog WHERE Entity = 'User' AND Action = '{action}'");

    [Fact]
    public void A_failed_save_of_a_new_account_clears_its_id_and_writes_nothing()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit();
        var users = UserManager.GetUsers().Count;
        var created = UserAuditRows(db, AuditTrail.Created);
        var user = new User { Username = "rolled.back", FirstName = "Robin", AccessLevel = AccessLevels.Client };

        DeleteChecks.Run(db, BlockClientSites);
        Assert.Throws<SqliteException>(() => UserManager.SaveAccount(user, "secret-1", [site.SiteID!.Value], null, pinChanged: false));

        Assert.Null(user.UserId);                                     // as SaveTask does for the task id
        Assert.Equal(users, UserManager.GetUsers().Count);
        Assert.Equal(created, UserAuditRows(db, AuditTrail.Created));
    }

    [Fact]
    public void A_failed_site_write_leaves_an_edited_account_as_it_was()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit();
        var id = UserManager.SaveAccount(new User { Username = "client.edit", FirstName = "Casey", AccessLevel = AccessLevels.Client },
            "secret-1", [], null, pinChanged: false);
        var edited = UserManager.GetUser(id)!;
        edited.FirstName = "Renamed";

        DeleteChecks.Run(db, BlockClientSites);
        Assert.Throws<SqliteException>(() => UserManager.SaveAccount(edited, null, [site.SiteID!.Value], null, pinChanged: false));

        Assert.Equal(id, edited.UserId);                              // an existing account keeps its id
        Assert.Equal("Casey", UserManager.GetUser(id)!.FirstName);
        Assert.Empty(ClientAccess.GetSiteIds(id));
        Assert.Equal(0, DeleteChecks.Count(db, "SELECT COUNT(*) FROM AuditLog WHERE Entity = 'User' AND Action <> 'Created'"));
    }

    [Theory]
    [InlineData(AccessLevels.Physicist)]
    [InlineData(AccessLevels.Client)]
    public void Only_an_administrator_saves_an_account_and_a_refusal_writes_nothing(int level)
    {
        using var db = TestDatabase.Create();
        var users = UserManager.GetUsers().Count;
        var me = AddAccount("not.admin", level);
        GlobalConfig.currentUser = me;
        try
        {
            Assert.Throws<UnauthorizedAccessException>(() => UserManager.SaveAccount(
                new User { Username = "newbie", FirstName = "New", AccessLevel = AccessLevels.Physicist }, "first-pass", [], null, false));
            me.FirstName = "Changed";
            Assert.Throws<UnauthorizedAccessException>(() => UserManager.SaveAccount(me, null, [], null, false));   // even your own
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }

        Assert.Equal(users + 1, UserManager.GetUsers().Count);
        Assert.Equal("not.admin", UserManager.GetUser(me.UserId)!.FirstName);
    }

    private static Release PublishedRelease(string name)
    {
        var draft = ReleaseManager.CreateDraftRelease(name, null, null);
        var version = SuiteManager.GetLatestPublished(SuiteManager.GetSuiteByModality("CT")!.Id)!.Id;
        ReleaseManager.SaveDraftRelease(draft.Id, draft.Name, draft.Notes, draft.ReportTemplate,
            new[] { new ReleaseItem { Modality = "CT", SuiteVersionId = version } });
        Assert.True(ReleaseManager.PublishRelease(draft.Id).Published);
        return ReleaseManager.GetRelease(draft.Id)!;
    }

    private static long PinAuditRows(TestDatabase db, int userId, string action) =>
        DeleteChecks.Count(db, $"SELECT COUNT(*) FROM AuditLog WHERE Entity = 'UserReleasePin' AND EntityID = '{userId}' AND Action = '{action}'");

    [Fact]
    public void A_pin_is_set_and_cleared_through_SaveAccount_and_audited()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var release = PublishedRelease("Pin S");
        var user = new User { Username = "pinned", FirstName = "Pia", AccessLevel = AccessLevels.Physicist };

        var id = UserManager.SaveAccount(user, "secret-1", [], release.Id, pinChanged: true);
        Assert.Equal(release.Id, ReleaseManager.GetPin(id)!.ReleaseId);
        Assert.Equal(1, PinAuditRows(db, id, AuditTrail.Created));

        UserManager.SaveAccount(UserManager.GetUser(id)!, null, [], release.Id, pinChanged: false);   // not changed: left alone
        Assert.Equal(release.Id, ReleaseManager.GetPin(id)!.ReleaseId);

        UserManager.SaveAccount(UserManager.GetUser(id)!, null, [], null, pinChanged: true);
        Assert.Null(ReleaseManager.GetPin(id));
        Assert.Equal(1, PinAuditRows(db, id, AuditTrail.Deleted));
    }

    [Fact]
    public void A_pin_to_an_unpublished_release_saves_nothing_of_a_new_account()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, _) = db.AddSiteAndUnit();
        var unpublished = ReleaseManager.CreateDraftRelease("Not yet", null, null);
        var users = UserManager.GetUsers().Count;
        var user = new User { Username = "no.pin", FirstName = "Noel", AccessLevel = AccessLevels.Client };

        Assert.Throws<SuiteLifecycleException>(() => UserManager.SaveAccount(user, "secret-1", [site.SiteID!.Value], unpublished.Id, pinChanged: true));

        Assert.Null(user.UserId);
        Assert.Equal(users, UserManager.GetUsers().Count);
        Assert.Equal(0, DeleteChecks.Count(db, "SELECT COUNT(*) FROM ClientSites"));
        Assert.Equal(0, DeleteChecks.Count(db, "SELECT COUNT(*) FROM UserReleasePins"));
    }

    [Fact]
    public void An_edit_through_SaveAccount_records_the_changed_fields()
    {
        using var db = TestDatabase.Create();
        var id = UserManager.SaveAccount(new User { Username = "edit.me", FirstName = "Eda", Role = "Physicist", AccessLevel = AccessLevels.Physicist },
            "secret-1", [], null, pinChanged: false);
        var edited = UserManager.GetUser(id)!;
        edited.FirstName = "Edith";
        edited.Role = "Lead physicist";

        UserManager.SaveAccount(edited, null, [], null, pinChanged: false);

        Assert.Equal("Edith", UserManager.GetUser(id)!.FirstName);
        Assert.Equal(1, DeleteChecks.Count(db,
            $"SELECT COUNT(*) FROM AuditLog WHERE Entity = 'User' AND EntityID = '{id}' AND Field = 'FirstName' AND OldValue = 'Eda' AND NewValue = 'Edith'"));
        Assert.Equal(1, DeleteChecks.Count(db,
            $"SELECT COUNT(*) FROM AuditLog WHERE Entity = 'User' AND EntityID = '{id}' AND Field = 'Role' AND OldValue = 'Physicist' AND NewValue = 'Lead physicist'"));
        Assert.Equal(0, DeleteChecks.Count(db, $"SELECT COUNT(*) FROM AuditLog WHERE Entity = 'User' AND EntityID = '{id}' AND Field = 'LastName'"));
    }

    [Fact]
    public void A_client_made_a_physicist_loses_its_client_sites()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit();
        var id = UserManager.SaveAccount(new User { Username = "was.client", FirstName = "Cleo", AccessLevel = AccessLevels.Client },
            "secret-1", [site.SiteID!.Value], null, pinChanged: false);
        Assert.Single(ClientAccess.GetSiteIds(id));
        var promoted = UserManager.GetUser(id)!;
        promoted.AccessLevel = AccessLevels.Physicist;

        UserManager.SaveAccount(promoted, null, [], null, pinChanged: false);   // the editor passes no sites for a non-client

        Assert.Equal(AccessLevels.Physicist, UserManager.GetUser(id)!.AccessLevel);
        Assert.Empty(ClientAccess.GetSiteIds(id));
    }
}
