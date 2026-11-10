using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using static Olympus_2.Tests.Suites.SuiteTestHelpers;

namespace Olympus_2.Tests.Suites;

/// <summary>The suite tables, their rules, and the reads that must never throw before the suites are set up.</summary>
public class SuiteStorageTests
{
    private static SuiteVersion Version(int suiteId, string state, int? number = null) => new()
    {
        SuiteId = suiteId, State = state, VersionNumber = number, Definition = new SuiteDefinition().ToJson(), CreatedDate = DateTime.UtcNow
    };

    private static int Insert(TestDatabase db, SuiteVersion version)
    {
        using var c = db.Open();
        using var t = c.BeginTransaction();
        var id = SuiteManager.InsertVersion(t, version);
        t.Commit();
        return id;
    }

    [Fact]
    public void The_database_allows_one_draft_per_suite()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var suites = new SuiteManager().GetSuites();
        var ct = suites.Single(s => s.Modality == Modalities.CT).Id;
        var mri = suites.Single(s => s.Modality == Modalities.MRI).Id;

        Insert(db, Version(ct, SuiteStates.Draft));
        Assert.Throws<SqliteException>(() => Insert(db, Version(ct, SuiteStates.Draft)));   // the partial unique index
        Insert(db, Version(mri, SuiteStates.Draft));                                        // another suite is fine
        Insert(db, Version(ct, SuiteStates.Published, 2));                                  // a draft beside published versions is fine

        Assert.NotNull(new SuiteManager().GetDraft(ct));
        Assert.Equal(new[] { SuiteStates.Draft, SuiteStates.Published, SuiteStates.Published }, new SuiteManager().GetVersions(ct).Select(v => v.State));
    }

    [Fact]
    public void A_version_number_is_unique_within_a_suite_and_a_modality_has_one_suite()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var ct = new SuiteManager().GetSuiteByModality("CT")!;
        Assert.Throws<SqliteException>(() => Insert(db, Version(ct.Id, SuiteStates.Published, 1)));   // v1 exists

        using var c = db.Open();
        using var t = c.BeginTransaction();
        Assert.Throws<SqliteException>(() => SuiteManager.InsertSuite(t, new TestSuite { Modality = "CT", Name = "Second CT" }));
    }

    [Fact]
    public void Suite_reads_answer_empty_while_the_suite_tables_do_not_exist()
    {
        using var db = TestDatabase.Create(includeSuites: false);
        Assert.False(HasTable(db, "TestSuites"));

        var suites = new SuiteManager();
        Assert.Empty(suites.GetSuites());
        Assert.Null(suites.GetSuiteByModality(Modalities.CT));
        Assert.Empty(suites.GetVersions(1));
        Assert.Null(suites.GetVersion(1));
        Assert.Null(suites.GetDraft(1));

        var releases = new ReleaseManager();
        Assert.Empty(releases.GetReleases());
        Assert.Null(releases.GetRelease(1));
        Assert.Empty(releases.GetItems(1));
        Assert.Null(releases.DefaultRelease());
        Assert.Null(releases.GetPin(1));
        Assert.Null(AppSettings.Get(AppSettings.SuiteSeedCompleted));
    }

    [Fact]
    public void Deleting_a_user_deletes_their_release_pin_in_the_same_step()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var pinned = UserManager.AddUser(new User { Username = "pinned", FirstName = "P", LastName = "P", AccessLevel = AccessLevels.Physicist }, "first-pass");
        var other = UserManager.AddUser(new User { Username = "other", FirstName = "O", LastName = "O", AccessLevel = AccessLevels.Physicist }, "first-pass");
        var releases = new ReleaseManager();
        var release = releases.DefaultRelease()!;
        releases.SetPin(pinned, release.Id);
        releases.SetPin(other, release.Id);
        Assert.Equal(release.Id, releases.GetPin(pinned)!.ReleaseId);

        UserManager.DeleteUser(pinned, signedInUserId: null);

        Assert.Null(UserManager.GetUser(pinned));
        Assert.Null(releases.GetPin(pinned));
        Assert.NotNull(releases.GetPin(other));
        Assert.Contains(AuditTrail.For("UserReleasePin", pinned.ToString()), e => e.Action == AuditTrail.Deleted);
    }

    [Fact]
    public void Deleting_a_user_still_works_before_the_suites_are_set_up()
    {
        using var db = TestDatabase.Create(includeSuites: false);
        var id = UserManager.AddUser(new User { Username = "plain", FirstName = "P", LastName = "P", AccessLevel = AccessLevels.Physicist }, "first-pass");
        UserManager.DeleteUser(id, signedInUserId: null);
        Assert.Null(UserManager.GetUser(id));
        Assert.False(HasTable(db, "UserReleasePins"));
    }

    [Fact]
    public void Only_an_administrator_can_pin_a_user()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = new User { Username = "phys", AccessLevel = AccessLevels.Physicist };
        Assert.Throws<UnauthorizedAccessException>(() => new ReleaseManager().SetPin(1, 1));
    }

    [Fact]
    public void Pinning_a_user_again_replaces_the_earlier_pin()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        GlobalConfig.currentUser = new User { Username = "root", AccessLevel = AccessLevels.Administrator };
        var releases = new ReleaseManager();

        var first = releases.DefaultRelease()!;
        var draft = releases.CreateDraftRelease("Second release", "notes", null);
        releases.SaveDraftRelease(draft.Id, draft.Name, draft.Notes, draft.ReportTemplate, releases.GetItems(first.Id));
        Assert.True(releases.PublishRelease(draft.Id).Published);

        releases.SetPin(7, first.Id);
        releases.SetPin(7, draft.Id);

        var pin = releases.GetPin(7)!;
        Assert.Equal(draft.Id, pin.ReleaseId);
        Assert.Equal("root", pin.PinnedBy);
        using var c = db.Open();
        Assert.Equal(1, Db.ScalarLong(c, "SELECT COUNT(*) FROM UserReleasePins WHERE UserID = 7"));
    }

    [Fact]
    public void App_settings_store_replace_and_remove_values()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        using var c = db.Open();
        AppSettings.Set(c, "Probe", "one");
        AppSettings.Set(c, "Probe", "two");
        Assert.Equal("two", AppSettings.Get(c, "Probe"));
        AppSettings.Remove(c, "Probe");
        Assert.Null(AppSettings.Get(c, "Probe"));
        Assert.Null(AppSettings.Get(c, "Never set"));
    }
}
