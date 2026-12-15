using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Messages;
using Olympus_2.Models.Qc;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Integration;

/// <summary>Archive a client (Q75): the site leaves every list, count, due date and plan, keeps its records, and comes back whole.</summary>
public sealed class SiteArchiveTests
{
    private static readonly DateTime Today = DateTime.Today;

    private sealed record Seed(User Admin, Sites North, Units Unit, Sites South, int Signed, int Unsigned, int Draft);

    private static int Session(int unit, string status, string? signed, int daysAgo)
    {
        using var c = Db.Open();
        Db.Execute(c, """
                      INSERT INTO TestSessions (UnitID, UnitType, TestDate, Status, OverallResult, SignedDate, Physicist)
                      VALUES ($unit, 'CT', $date, $status, 'Pass', $signed, $by)
                      """, ("$unit", unit), ("$date", Today.AddDays(-daysAgo).ToString("yyyy-MM-dd")), ("$status", status), ("$signed", signed), ("$by", GlobalConfig.currentUser!.DisplayName));
        return (int)Db.ScalarLong(c, "SELECT last_insert_rowid()");
    }

    /// <summary>Two sites; the north one has one of everything that an archive must take off the lists.</summary>
    private static Seed Full(TestDatabase db)
    {
        db.SkipAdminPasswordChange();
        CalendarTaskRepository.EnsureTables();
        var admin = UserManager.GetUsers().Single(u => u.Username == "Admin");
        GlobalConfig.currentUser = admin;
        var (north, unit) = db.AddSiteAndUnit("North Clinic", "SN-1");
        var (south, _) = db.AddSiteAndUnit("South Hospital", "SN-2");
        var signed = Session(unit.id!.Value, TestSession.Complete, Today.AddDays(-9).ToString("yyyy-MM-dd"), 10);
        var unsigned = Session(unit.id!.Value, TestSession.Complete, null, 5);
        var draft = Session(unit.id!.Value, TestSession.Draft, null, 1);
        Db.Execute("INSERT INTO TestIssues (SessionID, TestID, TestName, Severity, NotifiedDate, OpenedDate) VALUES ($s, 'noise', 'Noise', 'Major', '2026-12-01', '2026-11-30')", ("$s", signed));
        Db.Execute("""
                   INSERT INTO CalendarTasks (Name, StartAt, EndAt, AssignedUserID, CreatedByUserID, CreatedAt, IsCompleted, IsApproved, IsScheduled, SiteID, Kind)
                   VALUES ('Visit', $a, $b, $u, $u, $a, 0, 0, 1, $s, 'Visit')
                   """, ("$a", Today.AddDays(1).AddHours(9).ToString("yyyy-MM-ddTHH:mm:ss")), ("$b", Today.AddDays(1).AddHours(12).ToString("yyyy-MM-ddTHH:mm:ss")), ("$u", admin.UserId), ("$s", north.SiteID));
        QualityControl.AddCheck(new QcCheck { UnitId = unit.id!.Value, Name = "Water", Frequency = QcCheck.Daily });
        Db.Execute("UPDATE QcChecks SET CreatedDate = $d", ("$d", Today.AddDays(-30).ToString("yyyy-MM-dd")));
        Db.Execute("INSERT INTO SiteDocuments (SiteID, Title, DocumentType, FilePath, ExpiryDate) VALUES ($s, 'License', 'Other', 'x.pdf', $d)", ("$s", north.SiteID), ("$d", Today.ToString("yyyy-MM-dd")));
        Conversations.StartAndSend(north.SiteID!.Value, "Room 2 door", "Message", null, null, "Hello", null, null, DateTime.Now);
        Reminders.Add(admin.UserId!.Value, ReminderKind.Unit, Reminders.UidOf("Units", unit.id!.Value)!, "Call them", DateTime.Now.AddMinutes(-5));
        return new Seed(admin, north, unit, south, signed, unsigned, draft);
    }

    /// <summary>What each page reads of the north site: every entry must be there before and gone while it is archived.</summary>
    private static Dictionary<string, int> Seen(Seed seed)
    {
        var north = seed.North.SiteID!.Value;
        var unit = seed.Unit.id!.Value;
        return new Dictionary<string, int>
        {
            ["sites"] = EquipmentManager.GetSites().Count(s => s.SiteID == north),
            ["units"] = EquipmentManager.GetUnits().Count(u => u.SiteID == north),
            ["due"] = TestSchedule.GetSchedule(EquipmentManager.GetUnits(), EquipmentManager.GetSites(), Today).Count(d => d.Unit.id == unit),
            ["follow-ups"] = TestIssues.Get().Count,
            ["drafts"] = OpenDrafts.For(seed.Admin).Count,
            ["waiting reports"] = Models.Dashboard.ReportTurnaround.Read(5, Today).Waiting.Count,
            ["unbilled"] = Models.Dashboard.UnbilledVisits.Read(Today).Count(v => v.SiteId == north),
            ["calendar"] = CalendarTaskRepository.GetTasksInRange(Today, Today.AddDays(5), seed.Admin).Count,
            ["calendar dots"] = CalendarTaskRepository.GetTaskCountsByDay(Today, Today.AddDays(5), seed.Admin).Count,
            ["my tasks"] = CalendarTaskRepository.GetTasksAssignedTo(seed.Admin.UserId!.Value, DateTime.Now).Count,
            ["visit reminders"] = VisitReminders.Due(DateTime.Now).Count,
            ["QC"] = QualityControl.Summary(Today) is var (due, missed, outside) ? due + missed + outside : 0,
            ["QC missed"] = QcMissedStreaks.Read(Today).Count,
            ["expiring documents"] = SiteDocumentManager.GetExpiring(Today).Count,
            ["conversations"] = Conversations.Read(null).Conversations.Count,
            ["reminders"] = Reminders.Notices(seed.Admin.UserId!.Value, DateTime.Now).Count,
            ["search"] = GlobalSearch.Find("SN-1").Count,
            ["tree"] = SiteWorkspaceData.ReadTree(Today).Sites.Count(s => s.SiteID == north),
        };
    }

    [Fact]
    public void An_archived_site_leaves_every_list_and_count_and_a_restore_brings_all_of_it_back()
    {
        using var db = TestDatabase.Create();
        var seed = Full(db);
        var before = Seen(seed);
        Assert.Equal("", string.Join(", ", before.Where(e => e.Value == 0).Select(e => e.Key)));   // the test proves nothing about a list that was empty

        SiteArchive.Archive(seed.North.SiteID!.Value, "The contract ended", DateTime.Now);
        Assert.Equal("", string.Join(", ", Seen(seed).Where(e => e.Value != 0).Select(e => e.Key)));
        Assert.Contains(EquipmentManager.GetSites(), s => s.SiteID == seed.South.SiteID);

        SiteArchive.Restore(seed.North.SiteID!.Value);
        Assert.Equal(before, Seen(seed));
    }

    [Fact]
    public void The_preview_counts_what_stays_and_what_stops_and_nothing_stored_changes_but_the_site()
    {
        using var db = TestDatabase.Create();
        var seed = Full(db);
        var client = UserManager.AddUser(new User { Username = "rae", FirstName = "Rae", AccessLevel = AccessLevels.Client }, "test-pass");
        ClientAccess.SetSites(client, [seed.North.SiteID!.Value]);
        var preview = SiteArchive.Preview(seed.North.SiteID!.Value, Today);
        Assert.Equal(("North Clinic", 1, 3, 1, 1, 1, 1, 1, 1), (preview.Name, preview.Units, preview.Tests, preview.SignedTests, preview.DueDates, preview.Drafts, preview.UnsignedTests, preview.OpenFollowUps, preview.PlannedVisits));
        Assert.Equal(["rae"], preview.ClientAccounts);

        string Stored() => string.Join('\n', new[] { "TestSessions", "TestIssues", "Units", "CalendarTasks", "QcChecks", "SiteDocuments", "Conversations", "Messages", "ClientSites" }
            .SelectMany(t => Db.Query($"SELECT * FROM {t}", r => string.Join('|', Enumerable.Range(0, r.FieldCount).Select(i => r.GetValue(i))))));
        var stored = Stored();
        SiteArchive.Archive(seed.North.SiteID!.Value, null, DateTime.Now);
        Assert.Equal(stored, Stored());
        Assert.Contains(Models.Audit.AuditTrail.For("Site", seed.North.SiteID!.Value.ToString()), e => e is { Field: SiteArchive.Field, NewValue: "Yes" });
    }

    [Fact]
    public void Archived_sites_are_found_with_the_filter_and_the_archived_operator_and_their_record_is_never_due()
    {
        using var db = TestDatabase.Create();
        var seed = Full(db);
        SiteArchive.Archive(seed.North.SiteID!.Value, null, DateTime.Now);

        Assert.Equal([SearchHit.Site, SearchHit.Unit], GlobalSearch.Find("archived: s: north").Concat(GlobalSearch.Find("archived:SN-1 u:")).Select(h => h.Kind));
        Assert.DoesNotContain(GlobalSearch.Find("archived:south"), h => h.Kind == SearchHit.Site);

        var tree = SiteWorkspaceData.ReadTree(Today, archived: true);
        Assert.Equal(["North Clinic"], tree.Sites.Select(s => s.Name));
        Assert.All(tree.Due, d => Assert.Equal((DueState.NotScheduled, null), (d.State, d.NextDue)));
        var record = SiteWorkspaceData.ReadRecord(seed.North.SiteID!.Value, null, Today, SitesAndUnits(false))!;
        Assert.Equal(2, record.Sessions.Count);   // its history opens, whatever the tree read last
        Assert.All(record.Units, d => Assert.False(d.NeedsAttention));
    }

    private static Olympus_2.Services.SitesAndUnits SitesAndUnits(bool archived) => archived ? Olympus_2.Services.SitesAndUnits.ReadArchived() : Olympus_2.Services.SitesAndUnits.Read();

    [Fact]
    public void A_client_of_an_archived_site_still_reads_its_signed_reports_and_can_send_nothing()
    {
        using var db = TestDatabase.Create();
        var seed = Full(db);
        var north = seed.North.SiteID!.Value;
        var id = UserManager.AddUser(new User { Username = "rae", FirstName = "Rae", AccessLevel = AccessLevels.Client }, "test-pass");
        ClientAccess.SetSites(id, [north]);
        SiteArchive.Archive(north, null, DateTime.Now);
        GlobalConfig.currentUser = UserManager.GetUser(id);

        var data = ClientDashboard.Load(ClientAccess.VisibleSiteIds(GlobalConfig.currentUser), null, Today);
        Assert.Equal([seed.Signed], data.Reports.Select(r => r.SessionId));
        Assert.False(data.Reports[0].CanAcknowledge);
        Assert.Equal((0, 0, 0, 0), (data.Sites.Count, data.Units.Count, data.Visits.Count, data.FollowUps.Count));
        Assert.Equal(["North Clinic"], data.ArchivedSites);
        Assert.Empty(Conversations.Read(ClientAccess.VisibleSiteIds(GlobalConfig.currentUser)).Conversations);

        Assert.Equal(SiteArchive.ArchivedMessage, Assert.Throws<InvalidOperationException>(() => ClientRequests.Add(north, null, ClientRequests.Visit, null, null, "Come", DateTime.Now)).Message);
        Assert.Throws<InvalidOperationException>(() => Conversations.StartAndSend(north, "Hello", "Message", null, null, "Hello", null, null, DateTime.Now));
        Assert.Throws<UnauthorizedAccessException>(() => SiteArchive.Restore(north));
        Assert.Throws<UnauthorizedAccessException>(() => SiteArchive.Archive(seed.South.SiteID!.Value, null, DateTime.Now));
    }

    [Fact]
    public void Only_a_site_in_use_is_archived_and_a_scheduled_report_of_it_says_why_it_is_not_made()
    {
        using var db = TestDatabase.Create();
        var seed = Full(db);
        var north = seed.North.SiteID!.Value;
        Assert.Throws<InvalidOperationException>(() => SiteArchive.Restore(north));
        SiteArchive.Archive(north, null, DateTime.Now);
        Assert.Throws<InvalidOperationException>(() => SiteArchive.Archive(north, null, DateTime.Now));
        var report = new ExportSchedule { Source = ExportSource.SiteAnnualSummary, SiteId = north };
        Assert.Contains("archived", Assert.Throws<ArgumentException>(() => ExportSchedules.MakeFile(report, DateTime.Now)).Message);
        GlobalConfig.currentUser = new User { UserId = 900, Username = "t", AccessLevel = AccessLevels.Trainee };
        Assert.Throws<UnauthorizedAccessException>(() => SiteArchive.Restore(north));
        Assert.Throws<UnauthorizedAccessException>(() => SiteArchive.Preview(north, Today));
    }
}
