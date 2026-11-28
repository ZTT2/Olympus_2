using Avalonia.Headless.XUnit;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;
using ShadUI;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.ViewModels;

/// <summary>WP-50 sweep of review slice A05: the small bugs of the models that a test could reproduce.</summary>
public class SweepA05Tests
{
    // A05-05: the audit row of a removed fitted component gave the catalogue row's number, not its name.
    [Fact]
    public void Removing_a_fitted_component_names_the_catalogue_entry_in_the_audit_row()
    {
        using var db = TestDatabase.Create();
        try
        {
            SignInAsAdmin(db);
            var (_, unit) = db.AddSiteAndUnit();
            var componentId = ReferenceComponents.AddComponent(new ReferenceComponent { Kind = ReferenceComponentKind.Collimator, Make = "GE", Model = "LEHR" });
            var fittedId = ReferenceComponents.Fit(unit.id!.Value, componentId, "COL-1");

            ReferenceComponents.RemoveFitted(fittedId);

            var deleted = Assert.Single(AuditTrail.For("UnitComponent", fittedId.ToString()), e => e.Action == AuditTrail.Deleted);
            Assert.Contains("component GE LEHR", deleted.OldValue);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    // A05-06: any SqliteException made "open work" read as "none"; only a missing table should.
    [Fact]
    public void Open_work_lookups_tolerate_a_missing_table_but_not_other_database_errors()
    {
        using var db = TestDatabase.Create();
        DeleteChecks.Run(db, "DROP TABLE ServiceCalls");
        Assert.Empty(ServiceCalls.OpenUnitIds());

        DeleteChecks.Run(db, "CREATE TABLE ServiceCalls (ID INTEGER PRIMARY KEY, UnitID INTEGER)");   // no ClosedDate: not "no table"
        Assert.Throws<SqliteException>(() => ServiceCalls.OpenUnitIds());
    }

    // A05-11: Clear() raises Reset with no old items, so the tracker kept listening to the removed elements.
    [Fact]
    public void The_floorplan_change_tracker_forgets_elements_removed_by_Clear()
    {
        var model = new FloorplanModel();
        var wall = new FloorplanWall { X1 = 0, Y1 = 0, X2 = 4, Y2 = 0 };
        model.Walls.Add(wall);
        var changes = 0;
        using var tracker = new FloorplanChangeTracker(model);
        tracker.Changed += () => changes++;

        model.Walls.Clear();
        var afterClear = changes;
        wall.X2 = 9;

        Assert.Equal(afterClear, changes);

        var kept = new FloorplanWall();
        model.Walls.Add(kept);
        var afterAdd = changes;
        kept.X1 = 3;
        Assert.Equal(afterAdd + 1, changes);
    }

    // A05-12: an access level the editor does not know saved the account as a physicist.
    [AvaloniaFact]
    public void The_account_editor_refuses_a_blank_access_level()
    {
        using var db = TestDatabase.Create();
        var editor = new UserEditorViewModel(new DialogManager(), null)
        {
            Username = "blanklevel", FirstName = "Bea", Password = "first-pass", ConfirmPassword = "first-pass", AccessLevelName = ""
        };

        editor.SaveCommand.Execute(null);

        Assert.Equal("Choose an access level.", editor.ValidationMessage);
        Assert.DoesNotContain(UserManager.GetUsers(), u => u.Username == "blanklevel");
    }

    // A05-17: a card named the assignee by username when the account had only one of first and last name.
    [Fact]
    public void A_task_card_names_an_assignee_who_has_only_a_first_name_by_that_name()
    {
        using var db = TestDatabase.Create();
        try
        {
            SignInAsAdmin(db);
            var admin = GlobalConfig.currentUser!;
            var id = UserManager.AddUser(new User { Username = "pia01", FirstName = "Pia", AccessLevel = AccessLevels.Physicist }, "first-pass");
            var day = new DateTime(2026, 11, 10);
            CalendarTaskRepository.SaveTask(new CalendarTask { Name = "Check", StartAt = day.AddHours(9), EndAt = day.AddHours(10), AssignedUserId = id }, [], [], admin);

            Assert.Equal("Pia", CalendarTaskRepository.GetTasksForDay(day, admin).Single().AssignedUserName);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
