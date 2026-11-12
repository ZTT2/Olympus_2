using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.Integration;

/// <summary>The service log and report deliveries, and the work states they set: Awaiting service and Report sent (ADD-010).</summary>
public class ServiceLogAndReportDeliveryTests
{
    // ------------------------------------------------------------------ precedence

    [Theory]
    [InlineData(false, false, false, false, false, WorkState.AwaitingService)]
    [InlineData(false, false, true, true, true, WorkState.AwaitingService)]      // wins over a failed test, a calendar task and a sent report
    [InlineData(true, false, false, false, false, WorkState.BeingTested)]        // a draft wins
    [InlineData(false, true, false, false, false, WorkState.ReportBeingFinalized)]
    public void An_open_service_call_is_awaiting_service(bool draft, bool unsigned, bool failed, bool task, bool sent, WorkState expected) =>
        Assert.Equal(expected, UnitWork.Of(DueState.Overdue, new SessionProgress(draft, unsigned, failed, sent), task, hasOpenServiceCall: true));

    [Theory]
    [InlineData(DueState.UpToDate, false, false, WorkState.ReportSent)]
    [InlineData(DueState.Overdue, false, false, WorkState.ReportSent)]
    [InlineData(DueState.UpToDate, true, false, WorkState.Scheduled)]            // a calendar task wins
    [InlineData(DueState.UpToDate, false, true, WorkState.AwaitingRetest)]       // so does a failed test without a retest
    public void A_sent_report_not_acknowledged_is_report_sent(DueState due, bool task, bool failed, WorkState expected) =>
        Assert.Equal(expected, UnitWork.Of(due, new SessionProgress(false, false, failed, LatestSignedReportSentNotAcknowledged: true), task));

    [Fact]
    public void The_new_states_have_their_labels_and_are_not_work_under_way()
    {
        Assert.Equal("Awaiting service", UnitWork.Text(WorkState.AwaitingService));
        Assert.Equal("Report sent", UnitWork.Text(WorkState.ReportSent));
        Assert.False(UnitWork.IsInProgress(WorkState.AwaitingService));
        Assert.False(UnitWork.IsInProgress(WorkState.ReportSent));
    }

    // ------------------------------------------------------------------ the service log

    [Fact]
    public void A_new_database_has_both_tables_in_the_sync_catalogue()
    {
        using var db = TestDatabase.Create();
        using var connection = Db.Open();
        Assert.True(Db.HasColumn(connection, "ServiceCalls", "Vendor"));
        Assert.True(Db.HasColumn(connection, "ReportDeliveries", "AcknowledgedDate"));
        Assert.Equal(SyncGroup.EditableRecords, SyncSchema.Find("ServiceCalls")!.Group);
        Assert.Equal(SyncGroup.EditableRecords, SyncSchema.Find("ReportDeliveries")!.Group);
        Assert.Equal("ServiceCalls", SyncSchema.AuditEntityTable("ServiceCall"));
    }

    [Fact]
    public void Service_calls_are_added_changed_closed_and_deleted_with_audit_entries()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit(serial: "SN-SVC");
        var id = unit.id!.Value;

        Assert.Throws<ArgumentException>(() => ServiceCalls.Add(id, new DateTime(2026, 11, 2), null, "  ", null));
        Assert.Throws<ArgumentException>(() => ServiceCalls.Add(id, new DateTime(2026, 11, 2), new DateTime(2026, 11, 1), "GE", null));

        var callId = ServiceCalls.Add(id, new DateTime(2026, 11, 2), null, " GE Healthcare ", " Tube arcing ");
        var call = Assert.Single(ServiceCalls.Get(id));
        Assert.Equal(("GE Healthcare", "Tube arcing", true), (call.Vendor, call.Description, call.IsOpen));
        Assert.Contains(id, ServiceCalls.OpenUnitIds());
        Assert.Contains("S/N SN-SVC", Assert.Single(AuditTrail.For("ServiceCall", callId.ToString()), a => a.Action == AuditTrail.Created).NewValue);

        ServiceCalls.Update(callId, new DateTime(2026, 11, 2), new DateTime(2026, 11, 5), "GE Healthcare", "Tube replaced");
        Assert.False(Assert.Single(ServiceCalls.Get(id)).IsOpen);
        Assert.DoesNotContain(id, ServiceCalls.OpenUnitIds());
        Assert.Contains(AuditTrail.For("ServiceCall", callId.ToString()), a => a.Field == "ClosedDate" && a.NewValue == "2026-11-05");

        ServiceCalls.Delete(callId);
        Assert.Empty(ServiceCalls.Get(id));
        Assert.Contains(AuditTrail.For("ServiceCall", callId.ToString()), a => a.Action == AuditTrail.Deleted);
        Assert.Throws<InvalidOperationException>(() => ServiceCalls.Update(callId, DateTime.Today, null, "GE", null));
    }

    [Fact]
    public void Deleting_a_unit_removes_its_service_log()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        ServiceCalls.Add(unit.id!.Value, DateTime.Today, null, "Vendor", null);
        EquipmentManager.DeleteUnit(unit.id!.Value);
        Assert.Equal(0, Db.ScalarLong(Db.Open(), "SELECT COUNT(*) FROM ServiceCalls"));
    }

    // ------------------------------------------------------------------ report deliveries

    [Fact]
    public void Only_a_signed_test_can_be_marked_sent_and_only_a_sent_one_acknowledged()
    {
        using var db = TestDatabase.Create();
        var unit = TestingTestData.AddUnit(TestingTestData.AddSite("Delivery Site"), Modalities.XRayRoom, "Siemens", "Ysio", "SN-DEL", null);
        var session = TestingTestData.CompleteSession(unit, new DateTime(2026, 10, 1));
        var id = session.Id!.Value;

        Assert.Throws<InvalidOperationException>(() => ReportDeliveries.MarkSent(id, new DateTime(2026, 10, 3)));   // not signed
        TestManager.Sign(id, "Tester", "PhD");
        Assert.Throws<InvalidOperationException>(() => ReportDeliveries.MarkAcknowledged(id, new DateTime(2026, 10, 3)));   // not sent

        ReportDeliveries.MarkSent(id, new DateTime(2026, 10, 3));
        Assert.Throws<ArgumentException>(() => ReportDeliveries.MarkAcknowledged(id, new DateTime(2026, 10, 2)));   // before it was sent
        var sent = ReportDeliveries.ForUnit(unit.id!.Value)[id];
        Assert.True(sent.IsAwaitingAcknowledgement);
        Assert.Equal(new DateTime(2026, 10, 3), sent.SentDate);

        ReportDeliveries.MarkAcknowledged(id, new DateTime(2026, 10, 9));
        Assert.Equal(new DateTime(2026, 10, 9), ReportDeliveries.All()[id].AcknowledgedDate);
        var audit = AuditTrail.For("TestSession", id.ToString());
        Assert.Contains(audit, a => a.Field == "ReportSentDate" && a.NewValue == "2026-10-03");
        Assert.Contains(audit, a => a.Field == "ReportAcknowledgedDate" && a.NewValue == "2026-10-09");
        Assert.Equal(1, TestManager.GetSession(id)!.Version);                                    // the signed test itself is unchanged
    }

    // ------------------------------------------------------------------ work states from the database

    [AvaloniaFact]
    public void Work_states_are_read_from_the_service_log_and_report_deliveries()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        CalendarTaskRepository.EnsureTables();
        var site = TestingTestData.AddSite("State Site");
        Units Add(string serial) => TestingTestData.AddUnit(site, Modalities.XRayRoom, "Siemens", "Ysio", serial, null);
        var today = DateTime.Today;

        Units Signed(string serial)
        {
            var unit = Add(serial);
            TestManager.Sign(TestingTestData.CompleteSession(unit, today.AddMonths(-1)).Id!.Value, "Tester", "PhD");
            return unit;
        }

        var inService = Signed("SN-SERVICE");
        ServiceCalls.Add(inService.id!.Value, today.AddDays(-3), null, "Siemens", "Generator fault");
        var serviced = Signed("SN-SERVICED");
        ServiceCalls.Add(serviced.id!.Value, today.AddDays(-9), today.AddDays(-2), "Siemens", null);
        var sent = Signed("SN-SENT");
        ReportDeliveries.MarkSent(TestManager.GetSessions(sent.id!.Value).Single().Id!.Value, today);
        var acknowledged = Signed("SN-ACK");
        var ackSession = TestManager.GetSessions(acknowledged.id!.Value).Single().Id!.Value;
        ReportDeliveries.MarkSent(ackSession, today.AddDays(-5));
        ReportDeliveries.MarkAcknowledged(ackSession, today);

        var units = EquipmentManager.GetUnits();
        var states = UnitWork.For(TestSchedule.GetSchedule(units, EquipmentManager.GetSites(), today));
        WorkState Of(Units unit) => states[unit.id!.Value];

        Assert.Equal(WorkState.AwaitingService, Of(inService));
        Assert.Equal(WorkState.Done, Of(serviced));                                              // the call is closed
        Assert.Equal(WorkState.ReportSent, Of(sent));
        Assert.Equal(WorkState.Done, Of(acknowledged));
    }

    // ------------------------------------------------------------------ the Testing tab and the Service Log tab

    [AvaloniaFact]
    public void Mark_Sent_and_Mark_Acknowledged_follow_the_selected_test()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        try
        {
            var site = TestingTestData.AddSite("Tab Site");
            var unit = TestingTestData.AddUnit(site, Modalities.XRayRoom, "Siemens", "Ysio", "SN-TAB", null);
            var session = TestingTestData.CompleteSession(unit, DateTime.Today.AddDays(-2));
            var tab = new UnitTestingViewModel(new DialogManager(), readOnly: false, (_, _, _) => { });
            var sites = EquipmentManager.GetSites();
            tab.Load(EquipmentManager.GetUnits().Single(u => u.id == unit.id), sites.Single(s => s.SiteID == site));

            tab.SelectedSession = tab.Sessions.Single();
            Assert.False(tab.CanMarkSent);                                                       // not signed yet
            TestManager.Sign(session.Id!.Value, "Tester", "PhD");
            tab.Load(EquipmentManager.GetUnits().Single(u => u.id == unit.id), sites.Single(s => s.SiteID == site));
            tab.SelectedSession = tab.Sessions.Single();
            Assert.True(tab.CanMarkSent);
            Assert.False(tab.CanMarkAcknowledged);

            tab.MarkSentCommand.Execute(null);
            tab.SelectedSession = tab.Sessions.Single();
            Assert.StartsWith("Sent ", tab.SelectedSession!.DeliveryDisplay);
            Assert.False(tab.CanMarkSent);
            Assert.True(tab.CanMarkAcknowledged);

            tab.MarkAcknowledgedCommand.Execute(null);
            tab.SelectedSession = tab.Sessions.Single();
            Assert.StartsWith("Acknowledged ", tab.SelectedSession!.DeliveryDisplay);
            Assert.False(tab.CanMarkAcknowledged);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void The_service_log_tab_lists_the_units_calls_and_the_editor_saves_them()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var dialog = new DialogManager();

        var editor = new ServiceCallEditorViewModel(dialog, unit, null) { Vendor = " " };
        editor.SaveCommand.Execute(null);
        Assert.Equal("Enter the vendor.", editor.ValidationMessage);
        editor.Vendor = "Philips";
        editor.ClosedDate = DateTime.Today.AddDays(-1);
        editor.OpenedDate = DateTime.Today;
        editor.SaveCommand.Execute(null);
        Assert.Equal("The closed date can't be before the opened date.", editor.ValidationMessage);
        editor.ClosedDate = null;
        editor.SaveCommand.Execute(null);
        Assert.Null(editor.ValidationMessage);

        var tab = new UnitServiceLogViewModel(dialog, readOnly: false, (_, _, _) => { });
        tab.SetUnit(unit);
        Assert.Empty(tab.Calls);                                                                 // read only when the tab is shown
        tab.EnsureLoaded();
        var call = Assert.Single(tab.Calls);
        Assert.Equal(("Philips", "Open"), (call.Vendor, call.ClosedDisplay));
        Assert.False(tab.ShowNoCalls);

        var edit = new ServiceCallEditorViewModel(dialog, unit, call) { ClosedDate = DateTime.Today };
        Assert.Equal("Edit Service Call", edit.DialogTitle);
        edit.SaveCommand.Execute(null);
        tab.Load(unit);
        Assert.False(Assert.Single(tab.Calls).IsOpen);

        tab.SetUnit(null);
        Assert.Empty(tab.Calls);
        Assert.False(tab.UnitSelected);
    }
}
