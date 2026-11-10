using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using static Olympus_2.Tests.Suites.SuiteTestHelpers;

namespace Olympus_2.Tests.Suites;

/// <summary>The <c>UserReleaseNotices</c> table: its migration, the seen-notice reads and writes, the effective release, and deletion with the user (spec B5).</summary>
public class ReleaseNoticeTests
{
    private static List<string> ColumnsOf(TestDatabase db)
    {
        using var c = db.Open();
        return Db.Query(c, "PRAGMA table_info(UserReleaseNotices)", r => r.GetString(1));
    }

    /// <summary>Publishes a second release (a copy of the practice default's items) and returns it.</summary>
    private static Release PublishedCopy(ReleaseManager releases, string name)
    {
        var first = releases.DefaultRelease()!;
        var draft = releases.CreateDraftRelease(name, "notes", null);
        releases.SaveDraftRelease(draft.Id, draft.Name, draft.Notes, draft.ReportTemplate, releases.GetItems(first.Id));
        Assert.True(releases.PublishRelease(draft.Id).Published);
        return releases.GetRelease(draft.Id)!;
    }

    [Fact]
    public void The_suite_schema_step_creates_the_notice_table_with_its_columns_and_no_Uid_as_a_child_table()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        using (var c = db.Open()) Db.Execute(c, "DROP TABLE UserReleaseNotices");
        Assert.False(HasTable(db, "UserReleaseNotices"));

        using (var c = db.Open()) SuiteSeeder.CreateSuiteSchema(c);

        Assert.True(HasTable(db, "UserReleaseNotices"));
        Assert.Equal(new[] { "ReleaseID", "SeenDate", "UserID" }, ColumnsOf(db).OrderBy(n => n, StringComparer.Ordinal));

        // Child tables of Users get no Uid (aggregate children, sync design §4.1), so the sync step adds none here.
        SyncStore.EnsureSchema();
        Assert.False(HasColumn(db, "UserReleaseNotices", "Uid"));
    }

    [Fact]
    public void A_notice_round_trips_and_a_second_one_replaces_the_first()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var releases = new ReleaseManager();
        var first = releases.DefaultRelease()!;
        var second = PublishedCopy(releases, "Notice release");
        const int userId = 7;

        Assert.Null(releases.GetNotice(userId));

        releases.SetNoticeSeen(userId, first.Id);
        var notice = releases.GetNotice(userId)!;
        Assert.Equal(first.Id, notice.ReleaseId);
        Assert.NotNull(notice.SeenDate);

        releases.SetNoticeSeen(userId, second.Id);
        Assert.Equal(second.Id, releases.GetNotice(userId)!.ReleaseId);
        Assert.Equal(1, Scalar(db, $"SELECT COUNT(*) FROM UserReleaseNotices WHERE UserID = {userId}"));
    }

    [Fact]
    public void A_physicist_who_is_not_an_administrator_can_record_the_notice_they_saw()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var releases = new ReleaseManager();
        var release = releases.DefaultRelease()!;
        GlobalConfig.currentUser = new User { Username = "phys", AccessLevel = AccessLevels.Physicist };

        releases.SetNoticeSeen(8, release.Id);

        Assert.Equal(release.Id, releases.GetNotice(8)!.ReleaseId);
    }

    [Fact]
    public void Deleting_a_user_deletes_their_notice_and_keeps_other_users_notices()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var gone = UserManager.AddUser(new User { Username = "seen", FirstName = "S", LastName = "S", AccessLevel = AccessLevels.Physicist }, "first-pass");
        var kept = UserManager.AddUser(new User { Username = "kept", FirstName = "K", LastName = "K", AccessLevel = AccessLevels.Physicist }, "first-pass");
        var releases = new ReleaseManager();
        var release = releases.DefaultRelease()!;
        releases.SetNoticeSeen(gone, release.Id);
        releases.SetNoticeSeen(kept, release.Id);

        UserManager.DeleteUser(gone, signedInUserId: null);

        Assert.Null(UserManager.GetUser(gone));
        Assert.Null(releases.GetNotice(gone));
        Assert.NotNull(releases.GetNotice(kept));
    }

    [Fact]
    public void The_effective_release_is_the_pinned_published_release_then_the_practice_default()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        GlobalConfig.currentUser = new User { Username = "root", AccessLevel = AccessLevels.Administrator };
        var releases = new ReleaseManager();
        var defaultRelease = releases.DefaultRelease()!;
        var pinnedRelease = PublishedCopy(releases, "Pinned release");
        const int userId = 9;

        Assert.Equal(defaultRelease.Id, releases.EffectiveRelease(userId)!.Id);

        releases.SetPin(userId, pinnedRelease.Id);
        Assert.Equal(pinnedRelease.Id, releases.EffectiveRelease(userId)!.Id);

        Assert.True(releases.RetireRelease(pinnedRelease.Id, confirmedPinnedUsers: true).Retired);
        Assert.Equal(defaultRelease.Id, releases.EffectiveRelease(userId)!.Id);
    }

    [Fact]
    public void The_effective_release_is_null_when_there_is_no_pin_and_no_default()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        using (var c = db.Open()) AppSettings.Remove(c, AppSettings.DefaultReleaseId);

        Assert.Null(new ReleaseManager().EffectiveRelease(10));
    }

    [Fact]
    public void Without_the_table_the_notice_reads_answer_null_and_writes_do_not_throw()
    {
        using var db = TestDatabase.Create(includeSuites: false);
        Assert.False(HasTable(db, "UserReleaseNotices"));

        var releases = new ReleaseManager();
        Assert.Null(releases.GetNotice(1));
        releases.SetNoticeSeen(1, 1);
        Assert.Null(releases.EffectiveRelease(1));
        Assert.False(HasTable(db, "UserReleaseNotices"));
    }

    [Fact]
    public void The_sync_catalogue_lists_UserReleaseNotices_as_a_child_of_Users_with_the_real_columns()
    {
        using var db = TestDatabase.Create(includeSuites: true);

        var def = SyncSchema.Find("UserReleaseNotices");

        Assert.NotNull(def);
        Assert.True(def!.IsChild);
        Assert.Equal("Users", def.Parent);
        Assert.Equal(new[] { "ReleaseID", "SeenDate", "UserID" }, def.Columns.Select(c => c.Name).OrderBy(n => n, StringComparer.Ordinal));
        Assert.Equal(new[] { "ReleaseID", "SeenDate", "UserID" }, ColumnsOf(db).OrderBy(n => n, StringComparer.Ordinal));
    }
}
