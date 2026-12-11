using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Qc;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Integration;

/// <summary>
/// The client writes of D305 in the app: a client account acknowledges a sent report (#18), answers a told follow-up (#40), asks
/// for a visit or retest and withdraws its own request (#41), and a site technologist adds Daily QC records a physicist reviews
/// (#39). Each is limited to the account's own sites and audited under it; everything else is refused.
/// </summary>
public class ClientWritesTests
{
    private static readonly DateTime Today = DateTime.Today;

    private sealed record Seed(User Admin, int North, int South, Units NorthUnit, Units SouthUnit);

    private static Seed SeedSites(TestDatabase db)
    {
        db.SkipAdminPasswordChange();
        var admin = UserManager.GetUsers().Single(u => u.Username == "Admin");
        GlobalConfig.currentUser = admin;
        var (north, northUnit) = db.AddSiteAndUnit("North Clinic", "SN-N");
        var (south, southUnit) = db.AddSiteAndUnit("South Hospital", "SN-S");
        return new Seed(admin, north.SiteID!.Value, south.SiteID!.Value, northUnit, southUnit);
    }

    /// <summary>Adds an account (signed in as Admin) and returns it; clients get <paramref name="sites"/>.</summary>
    private static User Add(Seed seed, string username, int level, bool dailyQc = false, params int[] sites)
    {
        GlobalConfig.currentUser = seed.Admin;
        var id = UserManager.AddUser(new User { Username = username, FirstName = username, AccessLevel = level, CanEnterDailyQc = dailyQc }, "test-pass");
        if (sites.Length > 0) ClientAccess.SetSites(id, sites);
        return UserManager.GetUser(id)!;
    }

    private static int Session(Units unit, bool signed = true)
    {
        using var c = Db.Open();
        Db.Execute(c, """
                      INSERT INTO TestSessions (UnitID, UnitType, TestDate, Status, OverallResult, SignedDate)
                      VALUES ($unit, $type, $date, 'Complete', 'Pass', $signed)
                      """, ("$unit", unit.id), ("$type", unit.Modality), ("$date", Today.AddDays(-10).ToString("yyyy-MM-dd")),
            ("$signed", signed ? Today.AddDays(-9).ToString("yyyy-MM-dd") : null));
        return (int)Db.ScalarLong(c, "SELECT last_insert_rowid()");
    }

    private static int Issue(int sessionId, bool told = true)
    {
        using var c = Db.Open();
        Db.Execute(c, """
                      INSERT INTO TestIssues (SessionID, TestID, TestName, Severity, NotifiedDate, OpenedDate)
                      VALUES ($s, 'noise', 'Noise', 'Major', $told, '2026-11-30')
                      """, ("$s", sessionId), ("$told", told ? "2026-12-01" : null));
        return (int)Db.ScalarLong(c, "SELECT last_insert_rowid()");
    }

    private static string? AuditUser(string entity, int id, string field)
    {
        using var c = Db.Open();
        return Db.Query(c, "SELECT UserName FROM AuditLog WHERE Entity = $e AND EntityID = $id AND Field = $f ORDER BY ID DESC",
            r => r.Str(0), ("$e", entity), ("$id", id.ToString()), ("$f", field)).FirstOrDefault();
    }

    [Fact]
    public void A_client_acknowledges_only_a_sent_report_of_its_own_site_once()
    {
        using var db = TestDatabase.Create();
        var seed = SeedSites(db);
        var own = Session(seed.NorthUnit);
        var unsent = Session(seed.NorthUnit);
        var other = Session(seed.SouthUnit);
        ReportDeliveries.MarkSent(own, Today.AddDays(-5));
        ReportDeliveries.MarkSent(other, Today.AddDays(-5));
        Assert.Throws<UnauthorizedAccessException>(() => ReportDeliveries.AcknowledgeAsClient(own, Today));   // staff use Mark Acknowledged

        var client = Add(seed, "cli", AccessLevels.Client, sites: seed.North);
        GlobalConfig.currentUser = client;
        ReportDeliveries.AcknowledgeAsClient(own, Today);

        Assert.Equal(Today, ReportDeliveries.All()[own].AcknowledgedDate);
        Assert.Equal("cli", AuditUser("TestSession", own, "ReportAcknowledgedDate"));
        Assert.Throws<InvalidOperationException>(() => ReportDeliveries.AcknowledgeAsClient(own, Today));     // only from empty
        Assert.Throws<InvalidOperationException>(() => ReportDeliveries.AcknowledgeAsClient(unsent, Today));
        Assert.Throws<UnauthorizedAccessException>(() => ReportDeliveries.AcknowledgeAsClient(other, Today));
        Assert.Null(ReportDeliveries.All()[other].AcknowledgedDate);
    }

    [Fact]
    public void A_client_answers_a_told_open_follow_up_of_its_own_site_and_it_stays_open()
    {
        using var db = TestDatabase.Create();
        var seed = SeedSites(db);
        var told = Issue(Session(seed.NorthUnit));
        var untold = Issue(Session(seed.NorthUnit), told: false);
        var other = Issue(Session(seed.SouthUnit));
        Assert.Throws<UnauthorizedAccessException>(() => TestIssues.RespondAsClient(told, ClientWrites.Fixed, Today, null));

        var client = Add(seed, "cli", AccessLevels.Client, sites: seed.North);
        GlobalConfig.currentUser = client;
        TestIssues.RespondAsClient(told, ClientWrites.ServiceBooked, Today, "Engineer on Friday");

        GlobalConfig.currentUser = seed.Admin;
        var issue = TestIssues.Get(seed.NorthUnit.id).Single(i => i.Id == told);
        Assert.Null(issue.ResolvedDate);
        Assert.Equal(ClientWrites.ServiceBooked, issue.Response!.Kind);
        Assert.Equal("Engineer on Friday", issue.Response.Note);
        Assert.Equal("cli", issue.Response.By);
        Assert.Equal("cli", AuditUser("TestIssue", told, "ClientResponse"));

        GlobalConfig.currentUser = client;
        Assert.Throws<ArgumentException>(() => TestIssues.RespondAsClient(told, "Resolved", Today, null));
        Assert.Throws<InvalidOperationException>(() => TestIssues.RespondAsClient(untold, ClientWrites.Fixed, Today, null));
        Assert.Throws<UnauthorizedAccessException>(() => TestIssues.RespondAsClient(other, ClientWrites.Fixed, Today, null));
        Assert.Throws<UnauthorizedAccessException>(() => TestIssues.Resolve(told, "Fixed by the site", DateTime.Now));
    }

    [Fact]
    public void A_client_asks_for_visits_and_retests_of_its_own_sites_and_withdraws_only_its_own()
    {
        using var db = TestDatabase.Create();
        var seed = SeedSites(db);
        var clara = Add(seed, "clara", AccessLevels.Client, sites: seed.North);
        var colin = Add(seed, "colin", AccessLevels.Client, sites: seed.North);

        GlobalConfig.currentUser = clara;
        var visit = ClientRequests.Add(seed.North, null, ClientRequests.Visit, Today.AddDays(3), Today.AddDays(5), "Morning please", DateTime.Now);
        var retest = ClientRequests.Add(seed.North, seed.NorthUnit.id, ClientRequests.Retest, null, null, null, DateTime.Now);
        var withdrawn = ClientRequests.Add(seed.North, null, ClientRequests.Visit, null, null, null, DateTime.Now);
        Assert.Equal("clara", AuditUser("ClientRequest", visit, "Kind"));
        Assert.Throws<ArgumentException>(() => ClientRequests.Add(seed.North, null, ClientRequests.Retest, null, null, null, DateTime.Now));
        Assert.Throws<ArgumentException>(() => ClientRequests.Add(seed.North, null, ClientRequests.Visit, Today.AddDays(-1), null, null, DateTime.Now));
        Assert.Throws<UnauthorizedAccessException>(() => ClientRequests.Add(seed.South, null, ClientRequests.Visit, null, null, null, DateTime.Now));
        Assert.Throws<UnauthorizedAccessException>(() =>
            ClientRequests.Add(seed.North, seed.SouthUnit.id, ClientRequests.Retest, null, null, null, DateTime.Now));
        Assert.Throws<UnauthorizedAccessException>(() => ClientRequests.Schedule(visit, clara, Today));
        ClientRequests.Withdraw(withdrawn);
        Assert.Throws<InvalidOperationException>(() => ClientRequests.Withdraw(withdrawn));

        GlobalConfig.currentUser = colin;
        Assert.Throws<UnauthorizedAccessException>(() => ClientRequests.Withdraw(visit));                  // another user's request
        Assert.Equal(ClientWrites.Open, ClientRequests.Get(visit)!.Status);

        GlobalConfig.currentUser = seed.Admin;
        Assert.Throws<UnauthorizedAccessException>(() => ClientRequests.Add(seed.North, null, ClientRequests.Visit, null, null, null, DateTime.Now));
        Assert.Equal(new[] { visit, retest }, ClientRequests.Open().Select(r => r.Id).Order());
        var task = ClientRequests.Schedule(visit, seed.Admin, Today);
        var scheduled = ClientRequests.Get(visit)!;
        Assert.Equal(ClientWrites.Scheduled, scheduled.Status);
        Assert.Equal(task, scheduled.TaskId);
        using (var c = Db.Open())
            Assert.Equal(Today.AddDays(3).ToString("yyyy-MM-dd"), Db.Query(c, "SELECT substr(StartAt, 1, 10) FROM CalendarTasks WHERE ID = $id",
                r => r.Str(0), ("$id", task)).Single());
        Assert.Throws<ArgumentException>(() => ClientRequests.Decline(retest, " ", seed.Admin, Today));
        ClientRequests.Decline(retest, "Due next month anyway", seed.Admin, Today);
        Assert.Equal("Declined: Due next month anyway", ClientRequests.Get(retest)!.StatusText);
        Assert.Empty(ClientRequests.Open());
        Assert.Equal(new[] { visit, retest, withdrawn }.Order(), ClientRequests.ForSites(new HashSet<int> { seed.North }).Select(r => r.Id).Order());
        Assert.Empty(ClientRequests.ForSites(new HashSet<int> { seed.South }));
    }

    [Fact]
    public void A_site_technologist_adds_Daily_QC_for_its_own_sites_awaiting_review_and_a_physicist_reviews_it()
    {
        using var db = TestDatabase.Create();
        var seed = SeedSites(db);
        var north = QualityControl.AddCheck(new QcCheck { UnitId = seed.NorthUnit.id!.Value, Name = "Noise", LowLimit = 0, HighLimit = 5 });
        var south = QualityControl.AddCheck(new QcCheck { UnitId = seed.SouthUnit.id!.Value, Name = "Noise", LowLimit = 0, HighLimit = 5 });
        var staffRecord = QualityControl.Record(north, Today, 1, "Admin");
        Assert.Null(staffRecord.ReviewState);
        var tech = Add(seed, "tech", AccessLevels.Client, dailyQc: true, seed.North);
        var plain = Add(seed, "plain", AccessLevels.Client, sites: seed.North);
        Assert.True(tech.IsDailyQcTechnologist);
        Assert.False(plain.IsDailyQcTechnologist);

        GlobalConfig.currentUser = tech;
        var record = QualityControl.Record(north, Today, 2, null, "Morning check");
        Assert.Equal(ClientWrites.AwaitingReview, record.ReviewState);
        Assert.Equal("tech", AuditUser("QcRecord", record.Id, "Value"));
        Assert.Throws<UnauthorizedAccessException>(() => QualityControl.Record(south, Today, 2, null));
        Assert.Throws<UnauthorizedAccessException>(() => QualityControl.Review(record.Id, QualityControl.Reviewed, null, DateTime.Now));
        Assert.Throws<UnauthorizedAccessException>(() => QualityControl.AddCheck(new QcCheck { UnitId = seed.NorthUnit.id!.Value, Name = "Extra" }));
        // QC.08 / QC.14: closed days and holds are staff writes; a client only reads them.
        Assert.Throws<UnauthorizedAccessException>(() => QcUnitStatus.SetHold(seed.NorthUnit.id!.Value, "Hold", "tech", Today));
        Assert.Throws<UnauthorizedAccessException>(() => QcUnitStatus.AddClosed(seed.NorthUnit.id!.Value, Today, Today, QcClosedRange.Holiday, null, "tech"));

        GlobalConfig.currentUser = plain;
        Assert.Throws<UnauthorizedAccessException>(() => QualityControl.Record(north, Today, 2, null));

        GlobalConfig.currentUser = seed.Admin;
        Assert.Equal(1, QualityControl.AwaitingReviewCount(seed.North));
        Assert.Throws<ArgumentException>(() => QualityControl.Review(record.Id, QualityControl.Rejected, null, DateTime.Now));
        Assert.Throws<InvalidOperationException>(() => QualityControl.Review(staffRecord.Id, QualityControl.Reviewed, null, DateTime.Now));
        QualityControl.Review(record.Id, QualityControl.Rejected, "Wrong phantom", DateTime.Now);
        var history = QualityControl.History(north).Single(r => r.Id == record.Id);
        Assert.True(history.IsRejected);
        Assert.Equal("Wrong phantom", history.ReviewNote);
        QualityControl.Review(record.Id, QualityControl.Reviewed, null, DateTime.Now);                  // the newest review counts
        Assert.Equal(QualityControl.Reviewed, QualityControl.History(north).Single(r => r.Id == record.Id).ReviewState);
        Assert.Equal(0, QualityControl.AwaitingReviewCount(seed.North));
    }

    [Fact]
    public void Only_an_administrator_sets_Can_enter_Daily_QC_and_only_client_accounts_keep_it()
    {
        using var db = TestDatabase.Create();
        var seed = SeedSites(db);
        var physicist = Add(seed, "phys", AccessLevels.Physicist);
        var client = Add(seed, "cli", AccessLevels.Client, sites: seed.North);

        client.CanEnterDailyQc = true;
        UserManager.UpdateUser(client);                                                                   // as Admin
        Assert.True(UserManager.GetUser(client.UserId!.Value)!.CanEnterDailyQc);

        physicist.CanEnterDailyQc = true;
        UserManager.UpdateUser(physicist);
        Assert.False(UserManager.GetUser(physicist.UserId!.Value)!.CanEnterDailyQc);                     // staff never store it

        GlobalConfig.currentUser = physicist;
        var self = UserManager.GetUser(physicist.UserId!.Value)!;
        self.CanEnterDailyQc = true;
        self.AccessLevel = AccessLevels.Physicist;
        UserManager.UpdateUser(self);                                                                     // ignored: not a client
        Assert.False(UserManager.GetUser(physicist.UserId!.Value)!.CanEnterDailyQc);
    }

    [Fact]
    public void Trainees_and_staff_cannot_use_the_client_writes()
    {
        using var db = TestDatabase.Create();
        var seed = SeedSites(db);
        var session = Session(seed.NorthUnit);
        ReportDeliveries.MarkSent(session, Today);
        var issue = Issue(session);
        var trainee = Add(seed, "trainee", AccessLevels.Trainee);
        var check = QualityControl.AddCheck(new QcCheck { UnitId = seed.NorthUnit.id!.Value, Name = "Noise" });

        foreach (var user in new[] { trainee, seed.Admin })
        {
            GlobalConfig.currentUser = user;
            Assert.Throws<UnauthorizedAccessException>(() => ReportDeliveries.AcknowledgeAsClient(session, Today));
            Assert.Throws<UnauthorizedAccessException>(() => TestIssues.RespondAsClient(issue, ClientWrites.Fixed, Today, null));
            Assert.Throws<UnauthorizedAccessException>(() => ClientRequests.Add(seed.North, null, ClientRequests.Visit, null, null, null, DateTime.Now));
        }
        GlobalConfig.currentUser = trainee;
        Assert.Throws<UnauthorizedAccessException>(() => QualityControl.Record(check, Today, 1, null));
    }

    [Fact]
    public void A_clients_dates_and_names_meet_the_sync_services_rules_before_anything_is_written()
    {
        using var db = TestDatabase.Create();
        var seed = SeedSites(db);
        var session = Session(seed.NorthUnit);
        ReportDeliveries.MarkSent(session, Today.AddDays(-5));
        var issue = Issue(Session(seed.NorthUnit));   // told on 2026-12-01
        var check = QualityControl.AddCheck(new QcCheck { UnitId = seed.NorthUnit.id!.Value, Name = "Noise" });
        var tech = Add(seed, "tech", AccessLevels.Client, dailyQc: true, seed.North);

        GlobalConfig.currentUser = tech;
        Assert.Throws<ArgumentException>(() => ReportDeliveries.AcknowledgeAsClient(session, Today.AddDays(2)));   // in the future
        Assert.Null(ReportDeliveries.All()[session].AcknowledgedDate);
        Assert.Throws<ArgumentException>(() => TestIssues.RespondAsClient(issue, ClientWrites.Fixed, new DateTime(2026, 11, 30), null));   // before told
        Assert.Throws<ArgumentException>(() => TestIssues.RespondAsClient(issue, ClientWrites.Fixed, Today.AddDays(2), null));

        // The technologist's record names the signed-in account, whatever was typed (the sync service sets the same name).
        Assert.Equal("tech", QualityControl.Record(check, Today, 2, "Someone else").PerformedBy);
        var request = ClientRequests.Add(seed.North, null, ClientRequests.Visit, null, null, null, DateTime.Now);
        Assert.Equal(tech.DisplayName, ClientRequests.Get(request)!.CreatedByName);
        Assert.Equal(tech.DisplayName, ClientWrites.DisplayName(tech.FirstName, tech.LastName, tech.Username));
    }
}
