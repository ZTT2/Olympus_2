using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Models.Qc;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Integration;

/// <summary>Helpers shared by the delete and audit tests (sync Stage 1a).</summary>
internal static class DeleteChecks
{
    /// <summary>One query per link between tables; each counts the rows that point at something that no longer exists.</summary>
    private static readonly string[] OrphanQueries =
    [
        "SELECT COUNT(*) FROM TestSessions WHERE UnitID NOT IN (SELECT ID FROM Units)",
        "SELECT COUNT(*) FROM TestResults WHERE SessionID NOT IN (SELECT ID FROM TestSessions)",
        "SELECT COUNT(*) FROM TestSessionInstruments WHERE SessionID NOT IN (SELECT ID FROM TestSessions)",
        "SELECT COUNT(*) FROM TestIssues WHERE SessionID <> 0 AND SessionID NOT IN (SELECT ID FROM TestSessions)",
        "SELECT COUNT(*) FROM TestIssues WHERE VerificationID IS NOT NULL AND VerificationID NOT IN (SELECT ID FROM ShieldingVerifications)",
        "SELECT COUNT(*) FROM TestIssues WHERE RetestSessionID IS NOT NULL AND RetestSessionID NOT IN (SELECT ID FROM TestSessions)",
        "SELECT COUNT(*) FROM TestSessions WHERE RetestOfSessionID IS NOT NULL AND RetestOfSessionID NOT IN (SELECT ID FROM TestSessions)",
        "SELECT COUNT(*) FROM QcChecks WHERE UnitID NOT IN (SELECT ID FROM Units)",
        "SELECT COUNT(*) FROM QcRecords WHERE UnitID NOT IN (SELECT ID FROM Units) OR CheckID NOT IN (SELECT ID FROM QcChecks)",
        "SELECT COUNT(*) FROM DoseReportUnits WHERE UnitID NOT IN (SELECT ID FROM Units) OR ReportID NOT IN (SELECT ID FROM DoseReports)",
        "SELECT COUNT(*) FROM DoseReports WHERE SiteID NOT IN (SELECT ID FROM Sites)",
        "SELECT COUNT(*) FROM Units WHERE CAST(SiteID AS INTEGER) NOT IN (SELECT ID FROM Sites)",
        "SELECT COUNT(*) FROM SiteContacts WHERE SiteID NOT IN (SELECT ID FROM Sites)",
        "SELECT COUNT(*) FROM ClientSites WHERE SiteID NOT IN (SELECT ID FROM Sites) OR UserID NOT IN (SELECT ID FROM Users)",
        "SELECT COUNT(*) FROM UnitReports WHERE UnitID NOT IN (SELECT ID FROM Units)",
        "SELECT COUNT(*) FROM ShieldingDesigns WHERE UnitID NOT IN (SELECT ID FROM Units)",
        "SELECT COUNT(*) FROM ShieldingBarriers WHERE DesignID NOT IN (SELECT ID FROM ShieldingDesigns)",
        "SELECT COUNT(*) FROM ShieldingVerifications WHERE UnitID NOT IN (SELECT ID FROM Units) OR DesignID NOT IN (SELECT ID FROM ShieldingDesigns)",
        "SELECT COUNT(*) FROM ShieldingVerificationBarriers WHERE VerificationID NOT IN (SELECT ID FROM ShieldingVerifications)",
        "SELECT COUNT(*) FROM ShieldingVerificationPoints WHERE VerificationID NOT IN (SELECT ID FROM ShieldingVerifications)",
        "SELECT COUNT(*) FROM ShieldingInspectionItems WHERE VerificationID NOT IN (SELECT ID FROM ShieldingVerifications)",
        "SELECT COUNT(*) FROM ShieldingVoids WHERE VerificationID NOT IN (SELECT ID FROM ShieldingVerifications)",
        "SELECT COUNT(*) FROM ShieldingVerificationPhotos WHERE VerificationID NOT IN (SELECT ID FROM ShieldingVerifications)",
        "SELECT COUNT(*) FROM ImageSeries WHERE UnitID NOT IN (SELECT ID FROM Units)",
        "SELECT COUNT(*) FROM ImageSeriesFiles WHERE ImageSeriesID NOT IN (SELECT ID FROM ImageSeries)",
        "SELECT COUNT(*) FROM ImageSeriesTests WHERE ImageSeriesID NOT IN (SELECT ID FROM ImageSeries)",
        "SELECT COUNT(*) FROM ImageAnnotations WHERE ImageSeriesID NOT IN (SELECT ID FROM ImageSeries)",
        "SELECT COUNT(*) FROM CalendarTaskAttachments WHERE TaskID NOT IN (SELECT ID FROM CalendarTasks)",
        "SELECT COUNT(*) FROM CalendarTasks WHERE AssignedUserID NOT IN (SELECT ID FROM Users)",
    ];

    public static long Count(TestDatabase db, string sql)
    {
        using var c = db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        return Convert.ToInt64(cmd.ExecuteScalar());
    }

    public static void Run(TestDatabase db, string sql)
    {
        using var c = db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    /// <summary>Asserts that no row in the database points at a deleted row (creating the calendar tables if the test did not).</summary>
    public static void AssertNoOrphans(TestDatabase db)
    {
        CalendarTaskRepository.EnsureTables();
        foreach (var sql in OrphanQueries) Assert.True(Count(db, sql) == 0, "Orphan rows found by: " + sql);
    }
}

/// <summary>
/// Deleting units, sites, sessions and users leaves no orphan rows, runs in one transaction and refuses to destroy
/// signed records (sync Stage 1a, board decision D-6).
/// </summary>
public class OrphanAndAtomicDeleteTests
{
    private static TestDatabase NewDatabase()
    {
        var db = TestDatabase.Create();
        CalendarTaskRepository.EnsureTables();
        return db;
    }

    private static User AddAccount(string username, int level)
    {
        var users = new UserManager();
        var id = users.AddUser(new User { Username = username, FirstName = username, LastName = "Test", AccessLevel = level }, "first-pass");
        return users.GetUser(id)!;
    }

    [Fact]
    public void Deleting_a_unit_leaves_no_row_pointing_to_it()
    {
        using var db = NewDatabase();
        var (site, unit) = db.AddSiteAndUnit();
        var u = unit.id!.Value;
        var other = TestingTestData.AddUnit(site.SiteID!.Value, Modalities.XRayRoom, "GE", "XR", "SN-2", null);
        var session = TestingTestData.CompleteSession(unit, new DateTime(2026, 3, 1));
        DeleteChecks.Run(db, $"INSERT INTO TestIssues (SessionID, TestID, TestName, OpenedDate) VALUES ({session.Id}, 't1', 'Test one', '2026-03-01')");
        var checkId = QualityControl.AddCheck(new QcCheck { UnitId = u, Name = "Daily output", Frequency = QcCheck.Daily });
        QualityControl.Record(checkId, new DateTime(2026, 3, 2), 1.0, "Tech");
        var reportId = DoseReports.Save(new DoseReport
        {
            SiteId = site.SiteID.Value, PatientMrn = "MRN1", ExamDate = new DateTime(2026, 3, 2), UnitIds = { u, other.id!.Value }
        });
        Assert.True(DeleteChecks.Count(db, "SELECT COUNT(*) FROM TestResults") > 0);

        new EquipmentManager().DeleteUnit(u);

        DeleteChecks.AssertNoOrphans(db);
        Assert.Equal(0, DeleteChecks.Count(db, "SELECT COUNT(*) FROM TestSessions"));
        Assert.Equal(0, DeleteChecks.Count(db, "SELECT COUNT(*) FROM TestIssues"));
        Assert.Equal(0, DeleteChecks.Count(db, "SELECT COUNT(*) FROM QcChecks"));
        Assert.Equal(0, DeleteChecks.Count(db, "SELECT COUNT(*) FROM QcRecords"));
        Assert.Equal(other.id.Value, Assert.Single(DoseReports.Get(reportId)!.UnitIds));   // the report stays, without the deleted unit
        var audit = AuditTrail.For("Unit", u.ToString());
        Assert.Contains(audit, e => e.Action == AuditTrail.Deleted && e.OldValue!.Contains("S/N SN-1"));
        Assert.Contains(AuditTrail.For("DoseReport", reportId.ToString()), e => e.Field == "Unit removed" && e.OldValue == "S/N SN-1");
    }

    [Fact]
    public void A_unit_with_a_signed_test_is_not_deleted_and_the_message_says_why()
    {
        using var db = NewDatabase();
        var (_, unit) = db.AddSiteAndUnit();
        var u = unit.id!.Value;
        var signed = TestingTestData.CompleteSession(unit, new DateTime(2026, 3, 1));
        TestManager.Sign(signed.Id!.Value, "Tester", "PhD");
        TestingTestData.CompleteSession(unit, new DateTime(2026, 4, 1));
        var checkId = QualityControl.AddCheck(new QcCheck { UnitId = u, Name = "Daily output", Frequency = QcCheck.Daily });

        var error = Assert.Throws<InvalidOperationException>(() => new EquipmentManager().DeleteUnit(u));

        Assert.Contains("S/N SN-1", error.Message);
        Assert.Contains("1 signed test", error.Message);
        Assert.NotNull(new EquipmentManager().GetUnit(u));
        Assert.Equal(2, TestManager.GetSessions(u).Count);
        Assert.Single(QualityControl.ChecksFor(u));
        Assert.Equal(0, DeleteChecks.Count(db, "SELECT COUNT(*) FROM AuditLog WHERE Entity = 'Unit' AND Action = 'Deleted'"));
        Assert.True(checkId > 0);
    }

    [Fact]
    public void Deleting_a_unit_is_one_transaction()
    {
        using var db = NewDatabase();
        var (_, unit) = db.AddSiteAndUnit();
        var u = unit.id!.Value;
        TestingTestData.CompleteSession(unit, new DateTime(2026, 3, 1));
        var checkId = QualityControl.AddCheck(new QcCheck { UnitId = u, Name = "Daily output", Frequency = QcCheck.Daily });
        QualityControl.Record(checkId, new DateTime(2026, 3, 2), 1.0, "Tech");
        DeleteChecks.Run(db, "CREATE TRIGGER block_unit_delete BEFORE DELETE ON Units BEGIN SELECT RAISE(ABORT, 'blocked'); END");

        Assert.Throws<SqliteException>(() => new EquipmentManager().DeleteUnit(u));

        Assert.Equal(1, DeleteChecks.Count(db, "SELECT COUNT(*) FROM TestSessions"));
        Assert.True(DeleteChecks.Count(db, "SELECT COUNT(*) FROM TestResults") > 0);
        Assert.Equal(1, DeleteChecks.Count(db, "SELECT COUNT(*) FROM QcChecks"));
        Assert.Equal(1, DeleteChecks.Count(db, "SELECT COUNT(*) FROM QcRecords"));
        Assert.Equal(0, DeleteChecks.Count(db, "SELECT COUNT(*) FROM AuditLog WHERE Entity = 'Unit' AND Action = 'Deleted'"));

        DeleteChecks.Run(db, "DROP TRIGGER block_unit_delete");
        new EquipmentManager().DeleteUnit(u);
        DeleteChecks.AssertNoOrphans(db);
    }

    [Fact]
    public void Deleting_a_session_removes_its_follow_ups_and_clears_retest_links()
    {
        using var db = NewDatabase();
        var (_, unit) = db.AddSiteAndUnit();
        var first = TestingTestData.CompleteSession(unit, new DateTime(2026, 3, 1), status: TestSession.Draft);
        var retest = TestingTestData.CompleteSession(unit, new DateTime(2026, 3, 8));
        var s = first.Id!.Value;
        DeleteChecks.Run(db, $"INSERT INTO TestIssues (SessionID, TestID, TestName, OpenedDate) VALUES ({s}, 't1', 'Test one', '2026-03-01')");
        DeleteChecks.Run(db, $"INSERT INTO TestIssues (SessionID, TestID, TestName, OpenedDate, RetestSessionID) VALUES ({retest.Id}, 't2', 'Test two', '2026-03-08', {s})");
        DeleteChecks.Run(db, $"UPDATE TestSessions SET RetestOfSessionID = {s} WHERE ID = {retest.Id}");

        TestManager.DeleteSession(s);

        DeleteChecks.AssertNoOrphans(db);
        Assert.Equal(1, DeleteChecks.Count(db, "SELECT COUNT(*) FROM TestIssues"));          // the other session's follow-up stays
        Assert.NotNull(TestManager.GetSession(retest.Id!.Value));
        var entry = Assert.Single(AuditTrail.For("TestSession", s.ToString()), e => e.Action == AuditTrail.Deleted);
        Assert.StartsWith("Unit S/N SN-1,", entry.OldValue);
    }

    [Fact]
    public void A_site_with_units_or_dose_reports_is_not_deleted()
    {
        using var db = NewDatabase();
        var (site, unit) = db.AddSiteAndUnit();
        var equipment = new EquipmentManager();

        var withUnit = Assert.Throws<InvalidOperationException>(() => equipment.DeleteSite(site.SiteID));
        Assert.Contains("Test Hospital", withUnit.Message);
        Assert.Contains("1 unit", withUnit.Message);

        equipment.DeleteUnit(unit.id);
        var reportId = DoseReports.Save(new DoseReport { SiteId = site.SiteID!.Value, PatientMrn = "MRN1", ExamDate = new DateTime(2026, 3, 2) });
        var withReport = Assert.Throws<InvalidOperationException>(() => equipment.DeleteSite(site.SiteID));
        Assert.Contains("1 dose report", withReport.Message);
        Assert.NotNull(equipment.GetSite(site.SiteID.Value));

        DoseReports.Delete(reportId);
        equipment.DeleteSite(site.SiteID);
        Assert.Null(equipment.GetSite(site.SiteID.Value));
        DeleteChecks.AssertNoOrphans(db);
    }

    [Fact]
    public void Deleting_a_site_removes_its_contacts_and_client_access_in_one_transaction()
    {
        using var db = NewDatabase();
        var (site, unit) = db.AddSiteAndUnit();
        var equipment = new EquipmentManager();
        equipment.DeleteUnit(unit.id);
        var contact = SiteContacts.Save(new SiteContact { SiteId = site.SiteID!.Value, Name = "Cara" });
        var client = AddAccount("client-1", AccessLevels.Client);
        new ClientAccess().SetSites(client.UserId, [site.SiteID.Value]);
        DeleteChecks.Run(db, "CREATE TRIGGER block_client_sites BEFORE DELETE ON ClientSites BEGIN SELECT RAISE(ABORT, 'blocked'); END");

        Assert.Throws<SqliteException>(() => equipment.DeleteSite(site.SiteID));
        Assert.NotNull(equipment.GetSite(site.SiteID.Value));                      // the last step failed: nothing was removed
        Assert.Single(SiteContacts.ForSite(site.SiteID.Value));

        DeleteChecks.Run(db, "DROP TRIGGER block_client_sites");
        equipment.DeleteSite(site.SiteID);
        DeleteChecks.AssertNoOrphans(db);
        Assert.Empty(SiteContacts.ForSite(site.SiteID.Value));
        Assert.Contains(AuditTrail.For("SiteContact", contact.ToString()), e => e.Action == AuditTrail.Deleted && e.OldValue == "Cara");
        Assert.Contains(AuditTrail.For("Site", site.SiteID.Value.ToString()), e => e.Action == AuditTrail.Deleted && e.OldValue == "Test Hospital");
    }

    [Fact]
    public void An_account_with_calendar_tasks_is_not_deleted_until_they_are_gone()
    {
        using var db = NewDatabase();
        var admin = AddAccount("cal-admin", AccessLevels.Administrator);
        var physicist = AddAccount("cal-phys", AccessLevels.Physicist);
        var users = new UserManager();
        var day = DateTime.Today;
        var taskId = CalendarTaskRepository.SaveTask(new CalendarTask
        {
            Name = "Check output", StartAt = day.AddHours(9), EndAt = day.AddHours(10), AssignedUserId = physicist.UserId!.Value
        }, [], [], admin);

        var error = Assert.Throws<InvalidOperationException>(() => users.DeleteUser(physicist.UserId, admin.UserId));
        Assert.Contains("cal-phys", error.Message);
        Assert.Contains("1 calendar task", error.Message);
        Assert.NotNull(users.GetUser(physicist.UserId));

        CalendarTaskRepository.MarkComplete(taskId, physicist.UserId.Value);
        Assert.True(CalendarTaskRepository.Approve(taskId, admin.UserId!.Value));    // finished tasks delete themselves
        users.DeleteUser(physicist.UserId, admin.UserId);
        Assert.Null(users.GetUser(physicist.UserId));
        DeleteChecks.AssertNoOrphans(db);
    }

    [Fact]
    public void Deleting_an_account_removes_its_client_access_in_one_transaction()
    {
        using var db = NewDatabase();
        var (site, _) = db.AddSiteAndUnit();
        var client = AddAccount("client-2", AccessLevels.Client);
        var users = new UserManager();
        new ClientAccess().SetSites(client.UserId, [site.SiteID!.Value]);
        DeleteChecks.Run(db, "CREATE TRIGGER block_client_sites BEFORE DELETE ON ClientSites BEGIN SELECT RAISE(ABORT, 'blocked'); END");

        Assert.Throws<SqliteException>(() => users.DeleteUser(client.UserId, null));
        Assert.NotNull(users.GetUser(client.UserId));                              // the Users row was rolled back too

        DeleteChecks.Run(db, "DROP TRIGGER block_client_sites");
        users.DeleteUser(client.UserId, null);
        DeleteChecks.AssertNoOrphans(db);
        Assert.Contains(AuditTrail.For("User", client.UserId!.Value.ToString()), e => e.Action == AuditTrail.Deleted && e.OldValue == "client-2");
    }

    [Fact]
    public void Reference_models_instruments_and_resources_are_refused_while_used_and_leave_no_orphans()
    {
        using var db = NewDatabase();
        var (_, unit) = db.AddSiteAndUnit();
        var modelId = TestingTestData.AddReferenceModel(ModalityGroup.XRay, Modalities.XRayRoom, "Siemens", "Ysio");
        var manager = new ReferenceDataManager();
        DeleteChecks.Run(db, $"UPDATE Units SET ReferenceModelID = {modelId} WHERE ID = {unit.id}");
        Assert.Throws<InvalidOperationException>(() => manager.DeleteReferenceModel(modelId));
        Assert.NotNull(manager.GetReferenceModel(modelId));

        var meter = new TestInstrument { Name = "Chamber", Category = TestInstrument.SurveyMeterCategory, SerialNumber = "C-1" };
        InstrumentManager.Save(meter);
        var session = TestingTestData.CompleteSession(unit, new DateTime(2026, 3, 1));
        session.Instruments.Add(meter.ToSessionInstrument());
        TestManager.SaveSession(session);
        Assert.Throws<InvalidOperationException>(() => InstrumentManager.Delete(meter.Id!.Value));
        Assert.NotNull(InstrumentManager.GetInstrument(meter.Id!.Value));

        var report = new UnitReportManager();
        Assert.Empty(report.GetReports(unit.id));
        DeleteChecks.AssertNoOrphans(db);
    }
}

/// <summary>Every action that wasn't audited before is now written to the audit trail, in the transaction of the change.</summary>
public class AuditCoverageTests
{
    private static TestDatabase NewDatabase()
    {
        var db = TestDatabase.Create();
        CalendarTaskRepository.EnsureTables();
        return db;
    }

    private static User AddAccount(string username, int level)
    {
        var users = new UserManager();
        var id = users.AddUser(new User { Username = username, FirstName = username, LastName = "Test", AccessLevel = level }, "first-pass");
        return users.GetUser(id)!;
    }

    [Fact]
    public void Sites_are_audited_when_created_edited_and_deleted()
    {
        using var db = NewDatabase();
        var equipment = new EquipmentManager();
        var site = new Sites { Name = "Audit Site", FacilityName = "Audit Health", AddressLine1 = "1 Main St", City = "Juneau", State = "Alaska", ZIP = "99801", Shortcode = "AS" };
        Assert.True(equipment.AddSite(site));
        var key = site.SiteID!.Value.ToString();
        Assert.Contains(AuditTrail.For("Site", key), e => e.Action == AuditTrail.Created && e.NewValue == "Audit Site, Juneau");

        site.City = "Sitka";
        equipment.EditSite(site);
        Assert.Contains(AuditTrail.For("Site", key), e => e.Field == "City" && e.OldValue == "Juneau" && e.NewValue == "Sitka");

        equipment.DeleteSite(site.SiteID);
        Assert.Contains(AuditTrail.For("Site", key), e => e.Action == AuditTrail.Deleted && e.OldValue == "Audit Site");
    }

    [Fact]
    public void Units_are_audited_when_created_and_edits_name_the_site_and_model_not_their_ids()
    {
        using var db = NewDatabase();
        var (site, unit) = db.AddSiteAndUnit("North", "SN-9");
        var key = unit.id!.Value.ToString();
        var created = Assert.Single(AuditTrail.For("Unit", key), e => e.Action == AuditTrail.Created);
        Assert.Equal("Siemens Ysio, S/N SN-9, site North", created.NewValue);

        var equipment = new EquipmentManager();
        var (south, _) = db.AddSiteAndUnit("South", "SN-10");
        var modelId = TestingTestData.AddReferenceModel(ModalityGroup.XRay, Modalities.XRayRoom, "Siemens", "Ysio");
        unit.SiteID = south.SiteID;
        unit.ReferenceModelID = modelId;
        equipment.EditUnit(unit);
        var audit = AuditTrail.For("Unit", key);
        Assert.Contains(audit, e => e.Field == "Site" && e.OldValue == "North" && e.NewValue == "South");
        Assert.Contains(audit, e => e.Field == "ReferenceModel" && e.NewValue == "Siemens Ysio");
        Assert.DoesNotContain(audit, e => e.Field is "SiteID" or "ReferenceModelID");
        Assert.True(site.SiteID > 0);
    }

    [Fact]
    public void Accounts_are_audited_when_created_and_deleted()
    {
        using var db = NewDatabase();
        var account = AddAccount("audited-user", AccessLevels.Physicist);
        var key = account.UserId!.Value.ToString();
        Assert.Contains(AuditTrail.For("User", key), e => e.Action == AuditTrail.Created && e.NewValue!.StartsWith("audited-user, "));

        new UserManager().DeleteUser(account.UserId, null);
        Assert.Contains(AuditTrail.For("User", key), e => e.Action == AuditTrail.Deleted && e.OldValue == "audited-user");
    }

    [Fact]
    public void Reference_models_are_audited_when_added_changed_and_deleted()
    {
        using var db = NewDatabase();
        var manager = new ReferenceDataManager();
        var id = TestingTestData.AddReferenceModel(ModalityGroup.CT, Modalities.CT, "GE", "Revolution");
        var key = id.ToString();
        Assert.Contains(AuditTrail.For("ReferenceModel", key), e => e.Action == AuditTrail.Created && e.NewValue!.StartsWith("GE Revolution"));

        var model = manager.GetReferenceModel(id)!;
        model.Model = "Revolution EVO";
        model.Notes = "Updated notes";
        manager.UpdateReferenceModel(model);
        var audit = AuditTrail.For("ReferenceModel", key);
        Assert.Contains(audit, e => e.Field == "Model" && e.OldValue == "Revolution" && e.NewValue == "Revolution EVO");
        Assert.Contains(audit, e => e.Field == "Notes" && e.NewValue == "Updated notes");

        manager.DeleteReferenceModel(id);
        Assert.Contains(AuditTrail.For("ReferenceModel", key), e => e.Action == AuditTrail.Deleted && e.OldValue!.StartsWith("GE Revolution EVO"));
    }

    [Fact]
    public void Resources_are_audited_when_added_changed_and_deleted()
    {
        using var db = NewDatabase();
        var manager = new ReferenceDataManager();
        var item = new ResourceItem { Title = "NCRP 147", SubType = "Publication", Modality = ModalityGroup.XRay, Url = "https://example.org/ncrp147" };
        var id = manager.AddResource(item);
        var key = id.ToString();
        Assert.Contains(AuditTrail.For("Resource", key), e => e.Action == AuditTrail.Created && e.NewValue!.StartsWith("NCRP 147"));

        item.Title = "NCRP Report 147";
        manager.UpdateResource(item);
        Assert.Contains(AuditTrail.For("Resource", key), e => e.Field == "Title" && e.OldValue == "NCRP 147" && e.NewValue == "NCRP Report 147");

        manager.DeleteResource(item);
        Assert.Contains(AuditTrail.For("Resource", key), e => e.Action == AuditTrail.Deleted && e.OldValue == "NCRP Report 147");
    }

    [Fact]
    public void Shielding_designs_are_audited_when_added_changed_and_deleted()
    {
        using var db = NewDatabase();
        var (_, unit) = db.AddSiteAndUnit("Design Site", "SN-D");
        var manager = new ShieldingManager();
        var id = manager.AddDesign(new ShieldingDesign
        {
            UnitID = unit.id, Name = "Rad Room", Revision = 1, Status = "Draft", DesignType = ShieldingOptions.DesignTypes[0],
            Barriers = { new ShieldingBarrier { Name = "North", Material = "Lead" } }
        });
        var key = id.ToString();
        Assert.Contains(AuditTrail.For("ShieldingDesign", key), e => e.Action == AuditTrail.Created && e.NewValue == "Rad Room Rev 1, unit S/N SN-D");

        var design = manager.GetDesign(id)!;
        design.Status = "Approved";
        design.Revision = 2;
        manager.UpdateDesign(design);
        var audit = AuditTrail.For("ShieldingDesign", key);
        Assert.Contains(audit, e => e.Field == "Status" && e.OldValue == "Draft" && e.NewValue == "Approved");
        Assert.Contains(audit, e => e.Field == "Revision" && e.OldValue == "1" && e.NewValue == "2");

        manager.DeleteDesign(id);
        Assert.Contains(AuditTrail.For("ShieldingDesign", key), e => e.Action == AuditTrail.Deleted && e.OldValue == "Rad Room Rev 2");
    }

    [Fact]
    public void Instruments_are_audited_when_added_changed_and_deleted()
    {
        using var db = NewDatabase();
        var meter = new TestInstrument { Name = "Chamber", Category = TestInstrument.SurveyMeterCategory, SerialNumber = "C-1" };
        InstrumentManager.Save(meter);
        var key = meter.Id!.Value.ToString();
        Assert.Contains(AuditTrail.For(InstrumentManager.Entity, key), e => e.Action == AuditTrail.Created && e.NewValue!.StartsWith("Chamber, S/N C-1"));

        meter.CalibrationDue = new DateTime(2027, 5, 1);
        meter.IsRetired = true;
        InstrumentManager.Save(meter);
        var audit = AuditTrail.For(InstrumentManager.Entity, key);
        Assert.Contains(audit, e => e.Field == "CalibrationDue" && e.OldValue is null or "" && e.NewValue == "2027-05-01");
        Assert.Contains(audit, e => e.Field == "Retired" && e.OldValue == "No" && e.NewValue == "Yes");

        InstrumentManager.Delete(meter.Id.Value);
        Assert.Contains(AuditTrail.For(InstrumentManager.Entity, key), e => e.Action == AuditTrail.Deleted && e.OldValue == "Chamber, S/N C-1");
    }

    [Fact]
    public void Calendar_tasks_are_audited_through_their_life()
    {
        using var db = NewDatabase();
        var admin = AddAccount("audit-admin", AccessLevels.Administrator);
        var worker = AddAccount("audit-worker", AccessLevels.Physicist);
        var day = DateTime.Today;
        var task = new CalendarTask { Name = "Check output", StartAt = day.AddHours(9), EndAt = day.AddHours(10), AssignedUserId = worker.UserId!.Value };
        var id = CalendarTaskRepository.SaveTask(task, [], [], admin);
        var key = id.ToString();
        Assert.Contains(AuditTrail.For(CalendarTaskRepository.Entity, key), e => e.Action == AuditTrail.Created && e.NewValue == "Check output, assigned to audit-worker");

        task.Name = "Check linac output";
        task.AssignedUserId = admin.UserId!.Value;
        CalendarTaskRepository.SaveTask(task, [], [], admin);
        var audit = AuditTrail.For(CalendarTaskRepository.Entity, key);
        Assert.Contains(audit, e => e.Field == "Name" && e.OldValue == "Check output" && e.NewValue == "Check linac output");
        Assert.Contains(audit, e => e.Field == "AssignedTo" && e.OldValue == "audit-worker" && e.NewValue == "audit-admin");

        CalendarTaskRepository.MarkComplete(id, admin.UserId.Value);
        Assert.Contains(AuditTrail.For(CalendarTaskRepository.Entity, key), e => e.Field == "Completed" && e.NewValue == "Yes");
        Assert.True(CalendarTaskRepository.Approve(id, admin.UserId.Value));
        audit = AuditTrail.For(CalendarTaskRepository.Entity, key);
        Assert.Contains(audit, e => e.Field == "Approved" && e.NewValue == "Yes");
        Assert.Contains(audit, e => e.Action == AuditTrail.Deleted);

        var second = CalendarTaskRepository.SaveTask(new CalendarTask { Name = "Second", StartAt = day.AddHours(11), EndAt = day.AddHours(12), AssignedUserId = worker.UserId.Value }, [], [], admin);
        CalendarTaskRepository.DeleteTask(second, admin);
        Assert.Contains(AuditTrail.For(CalendarTaskRepository.Entity, second.ToString()), e => e.Action == AuditTrail.Deleted && e.OldValue == "Second, assigned to audit-worker");
    }

    [Fact]
    public void Audit_text_never_contains_a_local_row_id()
    {
        using var db = NewDatabase();
        // Burn some row IDs so that an ID can't match by luck.
        for (var i = 0; i < 3; i++) db.AddSiteAndUnit($"Filler {i}", $"FILL-{i}");
        var (site, unit) = db.AddSiteAndUnit("Scan Site", "SN-SCAN");
        var meter = new TestInstrument { Name = "Scan chamber", Category = TestInstrument.SurveyMeterCategory, SerialNumber = "SC-1" };
        InstrumentManager.Save(meter);
        var session = TestingTestData.CompleteSession(unit, new DateTime(2026, 3, 1));
        session.Instruments.Add(meter.ToSessionInstrument());
        TestManager.SaveSession(session);
        var draft = TestingTestData.CompleteSession(unit, new DateTime(2026, 4, 1), status: TestSession.Draft);
        TestManager.DeleteSession(draft.Id!.Value);
        var modelId = TestingTestData.AddReferenceModel(ModalityGroup.XRay, Modalities.XRayRoom, "Siemens", "Ysio");
        unit.ReferenceModelID = modelId;
        new EquipmentManager().EditUnit(unit);
        new ShieldingManager().AddDesign(new ShieldingDesign { UnitID = unit.id, Name = "Room", Revision = 1, Status = "Draft", DesignType = ShieldingOptions.DesignTypes[0] });
        var (other, spare) = db.AddSiteAndUnit("Spare Site", "SN-SPARE");
        new EquipmentManager().DeleteUnit(spare.id);
        new EquipmentManager().DeleteSite(other.SiteID);

        var idText = new Regex(@"\b(Unit|Site|User|Design|Session|Instrument|Model|ID)\s*#?\d+\b", RegexOptions.IgnoreCase);
        var entries = AuditTrail.Recent(10000);
        Assert.NotEmpty(entries);
        foreach (var e in entries)
        {
            Assert.False(e.Field is not null && (e.Field.EndsWith("ID", StringComparison.Ordinal) || e.Field.EndsWith("Id", StringComparison.Ordinal)),
                $"Audit field names a row ID: {e.Entity} {e.Field}");
            foreach (var text in new[] { e.OldValue, e.NewValue })
                Assert.False(text is not null && idText.IsMatch(text), $"Audit text contains a row ID: {e.Entity} {e.Field}: {text}");
        }

        Assert.True(site.SiteID > 0);
    }
}
