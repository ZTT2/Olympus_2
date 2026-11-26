using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Qc;
using Olympus_2.Models.Shielding;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Integration;

/// <summary>
/// WP-03d (M03-1): deleting a unit or a shielding design writes one Deleted audit row for every record it removes with it,
/// in the same transaction, as deleting the same records one at a time does.
/// </summary>
public class CascadeDeleteAuditTests
{
    private static long Deleted(TestDatabase db, string entity) =>
        DeleteChecks.Count(db, $"SELECT COUNT(*) FROM AuditLog WHERE Entity = '{entity}' AND Action = 'Deleted'");

    private static int AddDesignWithVerification(Units unit)
    {
        var designId = ShieldingManager.AddDesign(new ShieldingDesign
        {
            // In Review, not Approved: an approved design can't be deleted, alone or with its unit (D127).
            UnitID = unit.id, Name = "Room", Status = "In Review", DesignType = ShieldingOptions.DesignTypes[0],
            Barriers = { new ShieldingBarrier { Name = "North", WallId = "w1", Material = "Lead", SpecifiedThickness = "1/16 in" } }
        });
        ShieldingVerificationManager.Save(new ShieldingVerification
        {
            DesignId = designId, UnitId = unit.id!.Value, Date = new DateTime(2026, 11, 7),
            Barriers = ShieldingVerificationManager.BarriersFromDesign(ShieldingManager.GetDesign(designId)!)
        });
        return designId;
    }

    private static string ReportFile()
    {
        var file = Path.Combine(TestEnvironment.Root, $"survey-{Guid.NewGuid():N}.pdf");
        File.WriteAllText(file, "%PDF-1.4");
        return file;
    }

    [Fact]
    public void Deleting_a_unit_writes_one_deleted_row_for_each_record_removed_with_it()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var u = unit.id!.Value;
        TestingTestData.CompleteSession(unit, new DateTime(2026, 3, 1), scale: 3.0);   // fails, so it opens follow-ups
        var followUps = TestIssues.Get(u).Count;
        Assert.True(followUps > 0);
        var checkId = QualityControl.AddCheck(new QcCheck { UnitId = u, Name = "Daily output", Frequency = QcCheck.Daily });
        QualityControl.Record(checkId, new DateTime(2026, 3, 2), 1.0, "Tech");
        ServiceCalls.Add(u, new DateTime(2026, 3, 3), null, "GE", "Tube arcing");
        AddDesignWithVerification(unit);
        UnitReportManager.AddReport(new UnitReport { UnitID = u, Title = "Annual survey 2026" }, ReportFile());
        var componentId = ReferenceComponents.AddComponent(new ReferenceComponent { Kind = ReferenceComponentKind.Collimator, Make = "GE", Model = "LEHR" });
        ReferenceComponents.Fit(u, componentId, "COL-1");
        Assert.Equal(0, Deleted(db, "TestSession"));

        EquipmentManager.DeleteUnit(u);

        Assert.Equal(1, Deleted(db, "TestSession"));
        Assert.Equal(followUps, Deleted(db, "TestIssue"));
        Assert.Equal(1, Deleted(db, "QcCheck"));
        Assert.Equal(1, Deleted(db, "QcRecord"));
        Assert.Equal(1, Deleted(db, "ServiceCall"));
        Assert.Equal(1, Deleted(db, "ShieldingVerification"));
        Assert.Equal(1, Deleted(db, "ShieldingDesign"));
        Assert.Equal(1, Deleted(db, "UnitReport"));
        Assert.Equal(1, Deleted(db, "UnitComponent"));
        Assert.Equal(1, Deleted(db, "Unit"));
        DeleteChecks.AssertNoOrphans(db);
        // Each row was written before its record went, so it still names the record by Uid.
        foreach (var entity in new[] { "TestSession", "TestIssue", "ServiceCall", "ShieldingVerification", "UnitReport", "UnitComponent", "QcCheck", "QcRecord" })
            Assert.Equal(0, DeleteChecks.Count(db, $"SELECT COUNT(*) FROM AuditLog WHERE Entity = '{entity}' AND Action = 'Deleted' AND EntityUid IS NULL"));
    }

    [Fact]
    public void Deleting_a_retest_writes_an_unlink_row_for_each_follow_up_it_was_linked_to()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var original = TestingTestData.CompleteSession(unit, new DateTime(2026, 3, 1), scale: 3.0);
        var retest = TestingTestData.CompleteSession(unit, new DateTime(2026, 4, 1));
        DeleteChecks.Run(db, $"UPDATE TestSessions SET RetestOfSessionID = {original.Id} WHERE ID = {retest.Id}");
        TestIssues.LinkRetest(original.Id!.Value, retest.Id!.Value);
        var issues = TestIssues.Get(unit.id!.Value);

        TestManager.DeleteSession(retest.Id.Value);

        foreach (var issue in issues)
            Assert.Contains(AuditTrail.For("TestIssue", issue.Id.ToString()),
                e => e.Field == "RetestSession" && e.OldValue == "Annual survey, 2026-04-01" && e.NewValue is null);
    }

    [Fact]
    public void Deleting_the_original_of_a_retest_writes_an_unlink_row_on_the_retest()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var original = TestingTestData.CompleteSession(unit, new DateTime(2026, 3, 1), scale: 3.0);
        var retest = TestingTestData.CompleteSession(unit, new DateTime(2026, 4, 1));
        DeleteChecks.Run(db, $"UPDATE TestSessions SET RetestOfSessionID = {original.Id} WHERE ID = {retest.Id}");

        TestManager.DeleteSession(original.Id!.Value);

        Assert.Contains(AuditTrail.For("TestSession", retest.Id!.Value.ToString()),
            e => e.Field == "RetestOfSession" && e.OldValue == "Annual survey, 2026-03-01" && e.NewValue is null);
    }

    [Fact]
    public void The_transactional_session_delete_refuses_a_signed_session()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var session = TestingTestData.CompleteSession(unit, new DateTime(2026, 3, 1));
        TestManager.Sign(session.Id!.Value, "Tester", "PhD");

        using (var connection = db.Open())
        using (var transaction = connection.BeginTransaction())
            Assert.Throws<InvalidOperationException>(() => TestManager.DeleteSession(transaction, session.Id.Value));

        Assert.NotNull(TestManager.GetSession(session.Id.Value));
    }

    [Fact]
    public void The_rows_of_a_refused_unit_deletion_are_rolled_back_with_it()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        TestingTestData.CompleteSession(unit, new DateTime(2026, 3, 1));
        ServiceCalls.Add(unit.id!.Value, new DateTime(2026, 3, 3), null, "GE", null);
        // The unit row can't be deleted, so the whole deletion fails after the cascade has run.
        DeleteChecks.Run(db, "CREATE TRIGGER block_unit BEFORE DELETE ON Units BEGIN SELECT RAISE(ABORT, 'blocked'); END");

        Assert.ThrowsAny<Exception>(() => EquipmentManager.DeleteUnit(unit.id));

        Assert.Equal(0, DeleteChecks.Count(db, "SELECT COUNT(*) FROM AuditLog WHERE Action = 'Deleted'"));
        Assert.Equal(1, DeleteChecks.Count(db, "SELECT COUNT(*) FROM TestSessions"));
    }

    [Fact]
    public void Deleting_a_design_writes_a_deleted_row_for_each_unsigned_verification()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var designId = AddDesignWithVerification(unit);
        ShieldingVerificationManager.Save(new ShieldingVerification
        {
            DesignId = designId, UnitId = unit.id!.Value, Date = new DateTime(2026, 11, 8),
            Barriers = ShieldingVerificationManager.BarriersFromDesign(ShieldingManager.GetDesign(designId)!)
        });

        ShieldingManager.DeleteDesign(designId);

        Assert.Equal(2, Deleted(db, "ShieldingVerification"));
        Assert.Equal(1, Deleted(db, "ShieldingDesign"));
    }

    [Fact]
    public void Deleting_a_session_writes_a_deleted_row_for_each_of_its_follow_ups()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var session = TestingTestData.CompleteSession(unit, new DateTime(2026, 3, 1), scale: 3.0);
        var followUps = TestIssues.Get(unit.id!.Value);
        Assert.NotEmpty(followUps);

        TestManager.DeleteSession(session.Id!.Value);

        Assert.Equal(1, Deleted(db, "TestSession"));
        foreach (var issue in followUps)
            Assert.Contains(AuditTrail.For("TestIssue", issue.Id.ToString()), e => e.Action == AuditTrail.Deleted && e.OldValue == issue.TestName);
    }

    [Fact]
    public void A_unit_report_is_audited_when_added_and_deleted()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var report = new UnitReport { UnitID = unit.id, Title = "Acceptance 2026", ReportType = "Acceptance test" };
        var id = UnitReportManager.AddReport(report, ReportFile());
        Assert.Contains(AuditTrail.For("UnitReport", id.ToString()), e => e.Action == AuditTrail.Created && e.NewValue == "Acceptance 2026");

        UnitReportManager.DeleteReport(report);

        Assert.Contains(AuditTrail.For("UnitReport", id.ToString()), e => e.Action == AuditTrail.Deleted && e.OldValue == "Acceptance 2026");
    }
}
