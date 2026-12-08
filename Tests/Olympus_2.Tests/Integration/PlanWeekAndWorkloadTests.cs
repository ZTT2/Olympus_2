using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.Integration;

/// <summary>Plan Week's Create Tasks and the Physicist Workload's counts and Reassign, against a database.</summary>
public class PlanWeekAndWorkloadTests
{
    private static Units SetOwner(Units unit, string? owner)
    {
        unit.Owner = owner;
        Assert.True(EquipmentManager.EditUnit(unit));
        return unit;
    }

    private static Units AddUnit(Sites site, string serial, string modality, string? owner)
    {
        EquipmentManager.AddUnit(new Units { SiteID = site.SiteID, Modality = modality, Make = "GE", Model = "Unit " + serial, SerialNumber = serial, Owner = owner });
        return EquipmentManager.GetUnits().Single(u => u.SerialNumber == serial);
    }

    [AvaloniaFact]
    public void Create_tasks_adds_the_site_visit_and_schedules_its_units()
    {
        var (db, site, unit) = TestUsers.Setup();
        using (db)
        {
            try
            {
                CalendarTaskRepository.EnsureTables();
                var admin = GlobalConfig.currentUser!;
                SetOwner(unit, admin.DisplayName);                                           // never tested: overdue
                var ct = AddUnit(site, "SN-CT", Modalities.CT, admin.Username!.ToUpperInvariant());
                AddUnit(site, "SN-OTHER", Modalities.MRI, "Someone Else");                    // not this physicist's

                var plan = new WeekPlanViewModel(new DialogManager(), DashboardViewModel.ReadWeekPlanInput(admin, DateTime.Today));
                var row = Assert.Single(plan.Sites);
                Assert.Equal(site.SiteID, row.Site.SiteId);
                Assert.Equal(2, row.Site.Units.Count);
                Assert.Equal(45 + 90, row.Site.Minutes);
                Assert.NotNull(row.SelectedDay.Value);                                       // Monday of next week
                Assert.Equal(WeekPlanner.MondayOf(DateTime.Today).AddDays(7), row.SelectedDay.Value);

                row.SelectedDay = row.Days[2];                                               // moved to Wednesday
                plan.CreateTasksCommand.Execute(null);

                Assert.Null(plan.ErrorMessage);
                Assert.Equal(3, plan.Result);
                var schedule = TestSchedule.GetSchedule(EquipmentManager.GetUnits(), EquipmentManager.GetSites(), DateTime.Today);
                var states = UnitWork.For(schedule);
                Assert.Equal(WorkState.Scheduled, states[unit.id!.Value]);
                Assert.Equal(WorkState.Scheduled, states[ct.id!.Value]);
                var task = Assert.Single(CalendarTaskRepository.GetTasksForUnit(ct.id!.Value, DateTime.Now));
                Assert.Equal(row.Days[2].Value, task.StartAt);
                Assert.Contains(CalendarTaskRepository.GetTasksForDay(row.Days[2].Value!.Value, admin), t => t.Name == "Site visit: Test Hospital" && t.SiteId == site.SiteID);

                // Planned units are on the calendar now: a new plan leaves them out.
                Assert.Empty(new WeekPlanViewModel(new DialogManager(), DashboardViewModel.ReadWeekPlanInput(admin, DateTime.Today)).Sites);
            }
            finally
            {
                GlobalConfig.currentUser = null;
            }
        }
    }

    [AvaloniaFact]
    public void Unticked_sites_and_next_week_get_no_tasks_and_an_administrator_can_plan_for_a_linked_physicist()
    {
        var (db, site, unit) = TestUsers.Setup();
        using (db)
        {
            try
            {
                CalendarTaskRepository.EnsureTables();
                var admin = GlobalConfig.currentUser!;
                var pat = TestUsers.AddAccount("pat", AccessLevels.Physicist);
                TestUsers.AddAccount("lee", AccessLevels.Physicist);                         // no units: not offered
                SetOwner(unit, "pat");
                db.AddSiteAndUnit("Second Clinic", "SN-2");
                SetOwner(EquipmentManager.GetUnits().Single(u => u.SerialNumber == "SN-2"), "pat");

                var input = DashboardViewModel.ReadWeekPlanInput(admin, DateTime.Today);
                Assert.Equal(new[] { admin.UserId, pat.UserId }, input.Physicists.Select(p => p.UserId));
                var plan = new WeekPlanViewModel(new DialogManager(), input);
                Assert.True(plan.CanChoosePhysicist);
                Assert.Empty(plan.Sites);                                                    // the admin has no units
                plan.Physicist = plan.Physicists[1];
                Assert.Equal(2, plan.Sites.Count);

                plan.Sites[0].IsIncluded = false;
                plan.Sites[1].SelectedDay = plan.Sites[1].Days[^1];                           // Next week
                Assert.False(plan.CreateTasksCommand.CanExecute(null));
                plan.Sites[0].IsIncluded = true;
                plan.CreateTasksCommand.Execute(null);

                Assert.Equal(2, plan.Result);                                                 // one site and its one unit
                var task = Assert.Single(CalendarTaskRepository.GetOpenUnitTasks());
                Assert.Equal(pat.UserId, task.AssignedUserId);
                Assert.Equal(plan.Sites[0].Site.Units[0].Unit.id, task.UnitId);

                // A physicist plans only for themselves.
                var own = DashboardViewModel.ReadWeekPlanInput(pat, DateTime.Today);
                Assert.Equal(pat.UserId, Assert.Single(own.Physicists).UserId);
                Assert.False(new WeekPlanViewModel(new DialogManager(), own).CanChoosePhysicist);
            }
            finally
            {
                GlobalConfig.currentUser = null;
            }
        }
    }

    [Fact]
    public void Reassign_sets_every_unit_and_the_site_and_audits_each_change()
    {
        var (db, site, unit) = TestUsers.Setup();
        using (db)
        {
            try
            {
                var admin = GlobalConfig.currentUser!;
                SetOwner(unit, "Lee Wong");
                var second = AddUnit(site, "SN-2", Modalities.CT, "Pat Smith");
                var (otherSite, otherUnit) = db.AddSiteAndUnit("Other Clinic", "SN-3");
                SetOwner(otherUnit, "Lee Wong");

                Assert.Equal(1, EquipmentManager.ReassignSite(site.SiteID!.Value, " Pat Smith ", admin));

                Assert.All(EquipmentManager.GetUnits().Where(u => u.SiteID == site.SiteID), u => Assert.Equal("Pat Smith", u.Owner));
                Assert.Equal("Pat Smith", EquipmentManager.GetSite(site.SiteID!.Value)!.Owner);
                Assert.Equal("Lee Wong", EquipmentManager.GetUnits().Single(u => u.id == otherUnit.id).Owner);   // other sites keep theirs
                Assert.Contains(AuditTrail.For("Unit", unit.id!.ToString()!), a => a is { Field: "Owner", OldValue: "Lee Wong", NewValue: "Pat Smith" });
                Assert.DoesNotContain(AuditTrail.For("Unit", second.id!.ToString()!), a => a.Field == "Owner");   // already Pat Smith
                Assert.Contains(AuditTrail.For("Site", site.SiteID!.ToString()!), a => a is { Field: "Owner", NewValue: "Pat Smith" });
                Assert.Equal(0, EquipmentManager.ReassignSite(site.SiteID!.Value, "Pat Smith", admin));        // nothing left to change

                var physicist = TestUsers.AddAccount("pat", AccessLevels.Physicist);
                Assert.Throws<UnauthorizedAccessException>(() => EquipmentManager.ReassignSite(otherSite.SiteID!.Value, "Pat Smith", physicist));
                Assert.Equal("Lee Wong", EquipmentManager.GetUnits().Single(u => u.id == otherUnit.id).Owner);
            }
            finally
            {
                GlobalConfig.currentUser = null;
            }
        }
    }

    [AvaloniaFact]
    public void The_workload_dialog_counts_drafts_and_reassigns_a_site()
    {
        var (db, site, unit) = TestUsers.Setup();
        using (db)
        {
            try
            {
                var admin = GlobalConfig.currentUser!;
                SetOwner(unit, "Lee Wong");
                AddUnit(site, "SN-2", Modalities.CT, "Pat Smith");
                TestingTestData.CompleteSession(unit, DateTime.Today, status: TestSession.Draft);

                var workload = new WorkloadViewModel(new DialogManager(), admin, new[] { "Lee Wong", "Pat Smith" });
                Assert.Equal(new[] { "Lee Wong", "Pat Smith" }, workload.Rows.Select(r => r.Physicist));
                Assert.Equal(1, workload.Rows[0].OpenDrafts);
                Assert.Equal(PhysicistWorkload.Mixed, Assert.Single(workload.Sites).PhysicistText);
                Assert.True(workload.CanReassign);

                workload.StartReassignCommand.Execute(workload.Sites[0]);
                Assert.True(workload.IsReassigning);
                Assert.Null(workload.ReassignTo);                                             // Mixed: nothing chosen yet
                workload.ApplyReassignCommand.Execute(null);
                Assert.Equal("Choose the physicist.", workload.ErrorMessage);
                workload.ReassignTo = "Pat Smith";
                workload.ApplyReassignCommand.Execute(null);

                Assert.Null(workload.ErrorMessage);
                Assert.True(workload.Changed);
                Assert.False(workload.IsReassigning);
                var row = Assert.Single(workload.Rows);
                Assert.Equal(new WorkloadRow("Pat Smith", 1, 2, row.DueIn30, row.DueIn90, row.Overdue, 1, 0), row);
                Assert.Equal("Pat Smith", workload.Sites[0].PhysicistText);

                Assert.False(new WorkloadViewModel(new DialogManager(), TestUsers.AddAccount("pat", AccessLevels.Physicist), []).CanReassign);
            }
            finally
            {
                GlobalConfig.currentUser = null;
            }
        }
    }
}
