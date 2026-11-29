using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Tests.Infrastructure;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.Integration;

/// <summary>
/// WP-74 (the stale-write guard WP-68 gave signing): an approval is written only while the task is still completed and
/// not approved, as the administrator saw it; a task approved or changed elsewhere gets a clear refusal and nothing is written.
/// </summary>
public class TaskApproveStaleWriteTests
{
    private static CalendarTask NewTask(User assignee) => new()
    {
        Name = "Check linac output", StartAt = DateTime.Today.AddHours(9), EndAt = DateTime.Today.AddHours(10),
        AssignedUserId = assignee.UserId!.Value,
    };

    private static int ApprovedAuditRows(int id) =>
        AuditTrail.For(CalendarTaskRepository.Entity, id.ToString()).Count(e => e.Field == "Approved" && e.NewValue == "Yes");

    [Fact]
    public void A_task_approved_elsewhere_is_refused_and_the_first_approval_is_kept()
    {
        using var db = TestDatabase.Create();
        CalendarTaskRepository.EnsureTables();
        var first = AddAccount("stale-admin1", AccessLevels.Administrator);
        var second = AddAccount("stale-admin2", AccessLevels.Administrator);
        var id = CalendarTaskRepository.SaveTask(NewTask(first), [], [], first);
        CalendarTaskRepository.MarkComplete(id, first.UserId!.Value);
        Assert.True(CalendarTaskRepository.Approve(id, first));          // the other administrator's approval, made meanwhile
        var before = CalendarTaskRepository.GetTask(id)!;

        var refused = Assert.Throws<InvalidOperationException>(() => CalendarTaskRepository.Approve(id, second));

        Assert.Equal(CalendarTaskRepository.ApprovedElsewhere, refused.Message);
        var after = CalendarTaskRepository.GetTask(id)!;
        Assert.Equal(first.UserId, after.ApprovedByUserId);
        Assert.Equal(before.ApprovedAt, after.ApprovedAt);
        Assert.Equal(1, ApprovedAuditRows(id));
    }

    [Fact]
    public void A_task_deleted_elsewhere_is_refused()
    {
        using var db = TestDatabase.Create();
        CalendarTaskRepository.EnsureTables();
        var admin = AddAccount("stale-admin3", AccessLevels.Administrator);
        var id = CalendarTaskRepository.SaveTask(NewTask(admin), [], [], admin);
        CalendarTaskRepository.MarkComplete(id, admin.UserId!.Value);
        CalendarTaskRepository.DeleteTask(id, admin);

        var refused = Assert.Throws<InvalidOperationException>(() => CalendarTaskRepository.Approve(id, admin));

        Assert.Equal(CalendarTaskRepository.TaskGone, refused.Message);
        Assert.Null(CalendarTaskRepository.GetTask(id));
    }

    [Fact]
    public void The_refusal_reaches_the_screen_as_written()
    {
        using var db = TestDatabase.Create();
        CalendarTaskRepository.EnsureTables();
        var admin = AddAccount("stale-admin4", AccessLevels.Administrator);
        var id = CalendarTaskRepository.SaveTask(NewTask(admin), [], [], admin);
        CalendarTaskRepository.MarkComplete(id, admin.UserId!.Value);
        CalendarTaskRepository.Approve(id, admin);

        var refused = Assert.Throws<InvalidOperationException>(() => CalendarTaskRepository.Approve(id, admin));

        Assert.Equal(CalendarTaskRepository.ApprovedElsewhere, Olympus_2.ViewModels.UserMessages.For(refused, "Could not approve the task."));
    }
}
