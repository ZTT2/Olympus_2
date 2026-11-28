using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Integration;

/// <summary>WP-50 sweep of slice A09: the protocol null-list check, a save with a stale session id, and the calendar-task lookup.</summary>
public class A09SweepTests
{
    [Fact]
    public void A_protocol_with_a_null_test_list_or_input_list_is_reported_not_thrown()
    {
        var noTests = TestProtocolService.Parse("{\"unitType\":\"CT\",\"tests\":null}")!;
        Assert.Contains("The protocol has no tests.", noTests.Validate());

        var noInputs = TestProtocolService.Parse("{\"unitType\":\"CT\",\"tests\":[{\"id\":\"a\",\"name\":\"A\",\"inputs\":null}]}")!;
        Assert.Contains("Test \"a\" has no inputs.", noInputs.Validate());
    }

    [Fact]
    public void Saving_a_session_whose_row_was_deleted_is_refused_and_leaves_no_orphan_results()
    {
        var (db, _, unit) = TestUsers.Setup();
        using (db)
        {
            var session = TestingTestData.CompleteSession(unit, new DateTime(2026, 3, 1));
            var id = session.Id!.Value;
            TestManager.DeleteSession(id);

            var error = Assert.Throws<InvalidOperationException>(() => TestManager.SaveSession(session));
            Assert.Equal("That test no longer exists.", error.Message);
            Assert.Equal(0L, DeleteChecks.Count(db, $"SELECT COUNT(*) FROM TestResults WHERE SessionID = {id}"));
        }
    }

    [Fact]
    public void A_task_linked_to_the_unit_counts_as_on_the_schedule_whatever_its_name()
    {
        var (db, site, unit) = TestUsers.Setup();
        using (db)
        {
            var admin = GlobalConfig.currentUser!;
            var item = TestSchedule.GetSchedule([unit], [site], DateTime.Today).Single();
            Assert.False(TestSchedule.HasOpenTask(item));

            CalendarTaskRepository.SaveTask(new CalendarTask
            {
                Name = "Renamed by hand", StartAt = DateTime.Today.AddHours(9), EndAt = DateTime.Today.AddHours(10), IsScheduled = true,
                AssignedUserId = admin.UserId!.Value, UnitId = unit.id
            }, [], [], admin);

            Assert.False(TestSchedule.HasOpenTask(item.TaskName));   // the name no longer matches
            Assert.True(TestSchedule.HasOpenTask(item));             // the unit link does
        }
    }
}
