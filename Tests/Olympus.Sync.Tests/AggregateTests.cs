using Olympus_2.Models.Dosimetry;
using Olympus_2.Models.Testing;
using TestResult = Olympus_2.Models.Testing.TestResult;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus.Sync.Tests.Harness;
using static Olympus.Sync.Tests.Harness.Fixtures;

namespace Olympus.Sync.Tests;

/// <summary>
/// Records with child rows (design OLY-19 §4.2 aggregates, §8.1, §8.2, §12): a root and its children travel as one payload,
/// one version and one conflict decision; group A signatures; patient fields that stay on the installation.
/// </summary>
public sealed class AggregateTests
{
    private static readonly string[] Sessions = ["Sites", "Units", "TestSessions"];

    [Fact]
    public async Task A_session_arrives_with_its_results_and_nothing_echoes_back()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var b = await h.AddAsync("B");
        var session = h.AddSession(a, h.AddSiteAndUnit(a), "first visit", TestSession.Draft, "kvp", "mas", "hvl");
        await h.SyncAllAsync();

        Projection.AssertConverged(a, b, Sessions);
        var uid = Uid(a, "TestSessions", session);
        Assert.Equal(3, Count(b, "SELECT COUNT(*) FROM TestResults r JOIN TestSessions s ON s.ID = r.SessionID WHERE s.Uid = $u", ("$u", uid)));
        // B's results have their own row IDs, but the payload (children in sort order, links as Uids) hashes the same: the
        // echo check holds for an aggregate (§6.2, §16.4).
        Assert.Equal((0, 0), ((await h.SyncAsync(b)).Pushed, (await h.SyncAsync(a)).Pushed));

        // A save through the manager stamps ModifiedDate and writes an audit entry: those two records, and nothing else, go out.
        h.EditSession(b, uid, _ => { });
        Assert.Equal(["AuditLog", "TestSessions"], Db.Query(b.Open(), "SELECT TableName FROM SyncOutbox ORDER BY TableName", r => r.GetString(0)));
        await h.SyncAllAsync();
        Projection.AssertConverged(a, b, Sessions);
        Assert.Equal(3, Count(a, "SELECT COUNT(*) FROM TestResults r JOIN TestSessions s ON s.ID = r.SessionID WHERE s.Uid = $u", ("$u", uid)));
    }

    [Fact]
    public async Task A_sessions_peer_review_content_hash_is_the_same_on_every_installation_and_the_service()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var b = await h.AddAsync("B");
        var session = h.AddSession(a, h.AddSiteAndUnit(a), "reviewed", TestSession.Complete, "kvp", "mas", "hvl");
        await h.SyncAllAsync();
        var uid = Uid(a, "TestSessions", session);

        // D306: an approval made on B (from its own rows) is checked on A (from A's rows); the service computes it from the record.
        string? HashOn(Installation at) => h.As(at, () =>
        {
            using var connection = Db.Open();
            using var transaction = connection.BeginTransaction();
            return TestReviews.ContentHash(transaction, (int)Count(at, "SELECT ID FROM TestSessions WHERE Uid = $u", ("$u", uid)));
        });
        var onA = HashOn(a);
        Assert.StartsWith(ReviewContent.Prefix, onA);
        Assert.Equal(onA, HashOn(b));
        var stored = h.Service<Olympus.SyncService.Data.IRowStore>().Find(uid)!;
        Assert.Equal(onA, ReviewContent.Hash(System.Text.Json.Nodes.JsonNode.Parse(stored.Payload)!.AsObject()));

        h.EditSession(b, uid, s => s.Results[1].ResultValue = 7.25);
        await h.SyncAllAsync();
        Assert.NotEqual(onA, HashOn(a));
        Assert.Equal(HashOn(a), HashOn(b));
    }

    [Fact]
    public async Task A_result_added_on_B_and_notes_edited_later_on_A_the_later_aggregate_wins_whole_and_the_loser_is_kept()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var b = await h.AddAsync("B");
        var session = h.AddSession(a, h.AddSiteAndUnit(a), "notes", TestSession.Draft, "kvp");
        await h.SyncAllAsync();
        var uid = Uid(a, "TestSessions", session);

        h.EditSession(b, uid, s => s.Results.Add(new TestResult { TestId = "mas", TestName = "mAs", ResultValue = 2, SortOrder = 1 }));
        await Later();
        h.EditSession(a, uid, s => s.Notes = "notes, edited later on A");
        await h.SyncAsync(b);
        await h.SyncAsync(a);
        await h.SyncAllAsync();

        // Whole-aggregate last write wins (rev. 2 U2): A's later save had one result, so B's added result is not merged in.
        Projection.AssertConverged(a, b, Sessions);
        Assert.Equal("notes, edited later on A", Scalar(b, "SELECT Notes FROM TestSessions WHERE Uid = $u", ("$u", uid)));
        Assert.Equal(1, Count(b, "SELECT COUNT(*) FROM TestResults r JOIN TestSessions s ON s.ID = r.SessionID WHERE s.Uid = $u", ("$u", uid)));
        // B's version, with its result, is kept for the physicist: in the server's conflicts and history (§8.1).
        Assert.Equal(1, h.ServiceCount("SELECT COUNT(*) FROM Conflicts WHERE Uid = $u AND LoserPayload LIKE '%\"mas\"%'", ("$u", uid)));
    }

    [Fact]
    public async Task Both_installations_sign_the_same_draft_offline_and_the_second_signature_goes_to_the_conflicts()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var b = await h.AddAsync("B");
        var session = h.AddSession(a, h.AddSiteAndUnit(a), "to sign", TestSession.Complete, "kvp");
        await h.SyncAllAsync();
        var uid = Uid(a, "TestSessions", session);

        h.SignSession(a, uid, "Dr A");
        h.SignSession(b, uid, "Dr B");
        await h.SyncAsync(a);
        await h.SyncAsync(b);
        await h.SyncAllAsync();

        // §8.2: nothing signed is overwritten silently. A's signature reached the service first; B's is rejected as a signed
        // conflict, B takes A's signed version, and B's own signed version is kept in its conflicts list.
        Projection.AssertConverged(a, b, Sessions);
        Assert.Equal("Dr A", Scalar(b, "SELECT SignedBy FROM TestSessions WHERE Uid = $u", ("$u", uid)));
        Assert.Equal(1, Count(b, "SELECT COUNT(*) FROM SyncConflicts WHERE RowUid = $u AND Kind = 'rejected' AND Reason = $r AND LocalPayload LIKE '%Dr B%'",
            ("$u", uid), ("$r", ChangeReason.SignedConflict)));
        Assert.Equal(0, Count(b, "SELECT COUNT(*) FROM SyncOutbox"));
    }

    [Fact]
    public async Task A_draft_edit_of_a_session_signed_elsewhere_loses_and_the_signed_version_stays()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var b = await h.AddAsync("B");
        var session = h.AddSession(a, h.AddSiteAndUnit(a), "draft", TestSession.Complete, "kvp");
        await h.SyncAllAsync();
        var uid = Uid(a, "TestSessions", session);

        h.SignSession(a, uid, "Dr A");
        await h.SyncAsync(a);
        await Later();
        h.EditSession(b, uid, s => s.Notes = "a later draft edit");   // later, but unsigned
        await h.SyncAllAsync();

        Projection.AssertConverged(a, b, Sessions);
        Assert.Equal("Dr A", Scalar(b, "SELECT SignedBy FROM TestSessions WHERE Uid = $u", ("$u", uid)));
        Assert.Equal("draft", Scalar(b, "SELECT Notes FROM TestSessions WHERE Uid = $u", ("$u", uid)));
        Assert.Equal(1, Count(b, "SELECT COUNT(*) FROM SyncConflicts WHERE RowUid = $u AND LocalPayload LIKE '%a later draft edit%'", ("$u", uid)));
    }

    [Fact]
    public async Task Patient_fields_stay_on_the_installation_and_the_exam_date_travels_as_its_year()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var b = await h.AddAsync("B");
        var site = h.AddSite(a, "North Clinic");
        var report = h.As(a, () => DoseReports.Save(new DoseReport
        {
            SiteId = site, PatientMrn = "MRN-0042", PatientName = "Jane Roe", PatientDob = new DateTime(1980, 3, 4),
            ExamType = DoseReport.Ct, ExamDate = new DateTime(2026, 8, 28), Physicist = "Dr A", Notes = "patient notes"
        }));
        await h.SyncAllAsync();
        var uid = Uid(a, "DoseReports", report);

        // The service never holds the patient fields or the exact date (D-1 option A).
        var stored = h.Service<Olympus.SyncService.Data.IRowStore>().Find(uid)!.Payload;
        Assert.DoesNotContain("MRN-0042", stored);
        Assert.DoesNotContain("Jane Roe", stored);
        Assert.DoesNotContain("1980", stored);
        Assert.DoesNotContain("patient notes", stored);
        Assert.DoesNotContain("2026-08-28", stored);
        Assert.Contains("\"2026\"", stored);
        Assert.Equal("2026-01-01", Scalar(b, "SELECT ExamDate FROM DoseReports WHERE Uid = $u", ("$u", uid)));
        Assert.Null(Scalar(b, "SELECT PatientName FROM DoseReports WHERE Uid = $u", ("$u", uid)));

        // B changes the method; A's patient fields and exact date survive the push and the pull.
        h.As(b, () =>
        {
            var r = DoseReports.Get((int)Count(b, "SELECT ID FROM DoseReports WHERE Uid = $u", ("$u", uid)))!;
            r.Method = "Monte Carlo";
            r.PatientMrn = "unknown";   // B never knew it: its placeholder stays local
            DoseReports.Save(r);
        });
        await h.SyncAllAsync();

        Assert.Equal("Monte Carlo", Scalar(a, "SELECT Method FROM DoseReports WHERE Uid = $u", ("$u", uid)));
        Assert.Equal("MRN-0042", Scalar(a, "SELECT PatientMRN FROM DoseReports WHERE Uid = $u", ("$u", uid)));
        Assert.Equal("Jane Roe", Scalar(a, "SELECT PatientName FROM DoseReports WHERE Uid = $u", ("$u", uid)));
        Assert.Equal("2026-08-28", Scalar(a, "SELECT ExamDate FROM DoseReports WHERE Uid = $u", ("$u", uid)));
        Assert.Equal(0, Count(a, "SELECT COUNT(*) FROM SyncOutbox") + Count(b, "SELECT COUNT(*) FROM SyncOutbox"));
    }

    [Fact]
    public async Task A_pulled_account_never_overwrites_the_installations_own_last_sign_in()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var b = await h.AddAsync("B");
        await h.SyncAllAsync();
        using (var connection = b.Open()) Db.Execute(connection, "UPDATE Users SET LastLoggedIn = '2026-12-01 08:00:00' WHERE Username = 'Admin'");
        using (var connection = a.Open()) Db.Execute(connection, "UPDATE Users SET Email = 'admin@example.org', LastLoggedIn = '2026-12-02 09:00:00' WHERE Username = 'Admin'");

        await h.SyncAllAsync();

        Assert.Equal("admin@example.org", Scalar(b, "SELECT Email FROM Users WHERE Username = 'Admin'"));
        Assert.Equal("2026-12-01 08:00:00", Scalar(b, "SELECT LastLoggedIn FROM Users WHERE Username = 'Admin'"));
    }

    [Fact]
    public async Task A_full_exam_date_in_a_push_is_refused_by_the_service()
    {
        var table = SyncSchema.Find("DoseReports")!;
        var column = table.Column("ExamDate")!;
        Assert.True(SyncTransform.IsValidWire(column.Transform, System.Text.Json.Nodes.JsonValue.Create("2026")));
        Assert.False(SyncTransform.IsValidWire(column.Transform, System.Text.Json.Nodes.JsonValue.Create("2026-08-28")));
        Assert.Equal("2026-08-28", SyncTransform.FromWire(column.Transform, "2026", "2026-08-28"));
        Assert.Equal("2025-01-01", SyncTransform.FromWire(column.Transform, "2025", "2026-08-28"));
        await Task.CompletedTask;
    }
}
