using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Integration.StoredBytes;

/// <summary>
/// WP-62 characterisation: the calendar task write paths store the same bytes after the move to the Db helpers. The
/// expected text was recorded on the code before the move. Dates stay text in the repository's own format (never DateTime
/// parameters, which <c>Db.Value</c> would write as round-trip text).
/// </summary>
public class CalendarTaskStoredBytesTests
{
    private static readonly string[] Clock = ["CreatedAt", "CompletedAt", "ApprovedAt", "AddedAt", "ColumnSince"];

    /// <summary>Recorded on the code before WP-62 (the old write path).</summary>
    private const string SavingCompletingApprovingStored = """
        -- CalendarTasks
        ID=integer:1
        Name=text:'Annual survey'
        Description=null:NULL
        StartAt=text:'2026-03-02T09:30:00'
        EndAt=text:'2026-03-02T11:00:00'
        Notes=text:'  bring the meter '
        AssignedUserID=integer:2
        CreatedByUserID=integer:2
        CreatedAt=text:'9999-99-99T99:99:99'
        IsCompleted=integer:0
        CompletedAt=null:NULL
        IsApproved=integer:0
        ApprovedByUserID=null:NULL
        ApprovedAt=null:NULL
        BoardID=integer:1
        ColumnID=integer:1
        CardOrder=integer:0
        IsScheduled=integer:1
        UnitID=integer:1
        SiteID=null:NULL
        FollowUpID=null:NULL
        AssignedUserName=null:NULL
        Kind=null:NULL
        Checklist=null:NULL
        RepeatMonths=null:NULL
        BlockedReason=null:NULL
        BlockedNote=null:NULL
        EstimateHours=null:NULL
        ColumnSince=text:'9999-99-99T99:99:99'
        WaitingOnTaskID=null:NULL
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- CalendarTaskAttachments
        ID=integer:1
        TaskID=integer:1
        FileName=text:'plan.pdf'
        ContentType=text:'application/pdf'
        Data=blob:X'000102FF'
        AddedAt=text:'9999-99-99T99:99:99'
        -- CalendarTasks
        ID=integer:1
        Name=text:'Annual survey'
        Description=text:'Room 3'
        StartAt=text:'2026-03-02T09:30:00'
        EndAt=text:'2026-03-02T12:15:30'
        Notes=null:NULL
        AssignedUserID=integer:2
        CreatedByUserID=integer:2
        CreatedAt=text:'9999-99-99T99:99:99'
        IsCompleted=integer:0
        CompletedAt=null:NULL
        IsApproved=integer:0
        ApprovedByUserID=null:NULL
        ApprovedAt=null:NULL
        BoardID=integer:1
        ColumnID=integer:1
        CardOrder=integer:0
        IsScheduled=integer:1
        UnitID=null:NULL
        SiteID=integer:1
        FollowUpID=null:NULL
        AssignedUserName=null:NULL
        Kind=null:NULL
        Checklist=null:NULL
        RepeatMonths=null:NULL
        BlockedReason=null:NULL
        BlockedNote=null:NULL
        EstimateHours=null:NULL
        ColumnSince=text:'9999-99-99T99:99:99'
        WaitingOnTaskID=null:NULL
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- CalendarTaskAttachments
        ID=integer:2
        TaskID=integer:1
        FileName=text:'notes.txt'
        ContentType=text:'text/plain'
        Data=blob:X'41'
        AddedAt=text:'9999-99-99T99:99:99'
        -- CalendarTasks
        ID=integer:1
        Name=text:'Annual survey'
        Description=text:'Room 3'
        StartAt=text:'2026-03-02T09:30:00'
        EndAt=text:'2026-03-02T12:15:30'
        Notes=null:NULL
        AssignedUserID=integer:2
        CreatedByUserID=integer:2
        CreatedAt=text:'9999-99-99T99:99:99'
        IsCompleted=integer:1
        CompletedAt=text:'9999-99-99T99:99:99'
        IsApproved=integer:1
        ApprovedByUserID=integer:2
        ApprovedAt=text:'9999-99-99T99:99:99'
        BoardID=integer:1
        ColumnID=integer:3
        CardOrder=integer:0
        IsScheduled=integer:1
        UnitID=null:NULL
        SiteID=integer:1
        FollowUpID=null:NULL
        AssignedUserName=null:NULL
        Kind=null:NULL
        Checklist=null:NULL
        RepeatMonths=null:NULL
        BlockedReason=null:NULL
        BlockedNote=null:NULL
        EstimateHours=null:NULL
        ColumnSince=text:'9999-99-99T99:99:99'
        WaitingOnTaskID=null:NULL
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- AuditLog
        ID=integer:4
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'wp62-admin'
        Entity=text:'CalendarTask'
        EntityID=text:'1'
        Action=text:'Created'
        Field=null:NULL
        OldValue=null:NULL
        NewValue=text:'Annual survey, assigned to wp62-admin'
        EntityUid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- AuditLog
        ID=integer:5
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'wp62-admin'
        Entity=text:'CalendarTask'
        EntityID=text:'1'
        Action=text:'Changed'
        Field=text:'Attachment added'
        OldValue=null:NULL
        NewValue=text:'plan.pdf'
        EntityUid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- AuditLog
        ID=integer:6
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'wp62-admin'
        Entity=text:'CalendarTask'
        EntityID=text:'1'
        Action=text:'Changed'
        Field=text:'Description'
        OldValue=null:NULL
        NewValue=text:'Room 3'
        EntityUid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- AuditLog
        ID=integer:7
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'wp62-admin'
        Entity=text:'CalendarTask'
        EntityID=text:'1'
        Action=text:'Changed'
        Field=text:'EndAt'
        OldValue=text:'2026-03-02T11:00:00'
        NewValue=text:'2026-03-02T12:15:30'
        EntityUid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- AuditLog
        ID=integer:8
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'wp62-admin'
        Entity=text:'CalendarTask'
        EntityID=text:'1'
        Action=text:'Changed'
        Field=text:'Notes'
        OldValue=text:'  bring the meter '
        NewValue=null:NULL
        EntityUid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- AuditLog
        ID=integer:9
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'wp62-admin'
        Entity=text:'CalendarTask'
        EntityID=text:'1'
        Action=text:'Changed'
        Field=text:'Unit'
        OldValue=text:'S/N SN-1'
        NewValue=null:NULL
        EntityUid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- AuditLog
        ID=integer:10
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'wp62-admin'
        Entity=text:'CalendarTask'
        EntityID=text:'1'
        Action=text:'Changed'
        Field=text:'Site'
        OldValue=null:NULL
        NewValue=text:'Test Hospital'
        EntityUid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- AuditLog
        ID=integer:11
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'wp62-admin'
        Entity=text:'CalendarTask'
        EntityID=text:'1'
        Action=text:'Changed'
        Field=text:'Attachment removed'
        OldValue=text:'plan.pdf'
        NewValue=null:NULL
        EntityUid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- AuditLog
        ID=integer:12
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'wp62-admin'
        Entity=text:'CalendarTask'
        EntityID=text:'1'
        Action=text:'Changed'
        Field=text:'Attachment added'
        OldValue=null:NULL
        NewValue=text:'notes.txt'
        EntityUid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- AuditLog
        ID=integer:13
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'wp62-admin'
        Entity=text:'CalendarTask'
        EntityID=text:'1'
        Action=text:'Changed'
        Field=text:'Completed'
        OldValue=text:'No'
        NewValue=text:'Yes'
        EntityUid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- AuditLog
        ID=integer:14
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'wp62-admin'
        Entity=text:'CalendarTask'
        EntityID=text:'1'
        Action=text:'Changed'
        Field=text:'Column'
        OldValue=text:'To do'
        NewValue=text:'Done'
        EntityUid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- AuditLog
        ID=integer:15
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'wp62-admin'
        Entity=text:'CalendarTask'
        EntityID=text:'1'
        Action=text:'Changed'
        Field=text:'Approved'
        OldValue=text:'No'
        NewValue=text:'Yes'
        EntityUid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- AuditLog
        ID=integer:16
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'wp62-admin'
        Entity=text:'CalendarTask'
        EntityID=text:'1'
        Action=text:'Deleted'
        Field=text:'Task'
        OldValue=text:'Annual survey, assigned to wp62-admin'
        NewValue=null:NULL
        EntityUid=null:xxxx
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'

        """;

    [Fact]
    public void Saving_completing_approving_and_deleting_a_task_store_the_same_bytes()
    {
        using var db = TestDatabase.Create();
        CalendarTaskRepository.EnsureTables();
        var admin = TestUsers.AddAccount("wp62-admin", AccessLevels.Administrator);
        GlobalConfig.currentUser = admin;
        var (site, unit) = db.AddSiteAndUnit();
        var task = new CalendarTask
        {
            Name = "Annual survey", Description = null, Notes = "  bring the meter ", StartAt = new DateTime(2026, 3, 2, 9, 30, 0),
            EndAt = new DateTime(2026, 3, 2, 11, 0, 0), IsScheduled = true, AssignedUserId = admin.UserId!.Value, UnitId = unit.id
        };
        var attachment = new TaskAttachment { FileName = "plan.pdf", ContentType = "application/pdf", Data = [0, 1, 2, 255] };
        var id = CalendarTaskRepository.SaveTask(task, [attachment], [], admin);
        var stored = StoredRows.Dump("CalendarTasks", $"ID = {id}", clock: Clock) + StoredRows.Dump("CalendarTaskAttachments", $"TaskID = {id}", clock: Clock);

        task.Description = "Room 3";
        task.Notes = null;
        task.SiteId = site.SiteID;
        task.UnitId = null;
        task.EndAt = new DateTime(2026, 3, 2, 12, 15, 30);
        var second = new TaskAttachment { FileName = "notes.txt", ContentType = "text/plain", Data = [65] };
        CalendarTaskRepository.SaveTask(task, [second], [attachment.Id], admin);
        stored += StoredRows.Dump("CalendarTasks", $"ID = {id}", clock: Clock) + StoredRows.Dump("CalendarTaskAttachments", $"TaskID = {id}", clock: Clock);

        Assert.False(CalendarTaskRepository.MarkComplete(id, admin.UserId!.Value));
        Assert.True(CalendarTaskRepository.Approve(id, admin));
        stored += StoredRows.Dump("CalendarTasks", $"ID = {id}", clock: Clock);
        Assert.Equal("Annual survey", CalendarTaskRepository.GetTask(id)!.Name);
        Assert.Contains(CalendarTaskRepository.GetUsers(), u => u.UserId == admin.UserId);

        CalendarTaskRepository.DeleteTask(id, admin);
        stored += StoredRows.Dump("CalendarTasks", $"ID = {id}") + StoredRows.Dump("CalendarTaskAttachments", $"TaskID = {id}");

        GlobalConfig.currentUser = null;
        StoredRows.Same(SavingCompletingApprovingStored, stored + StoredRows.Audit(CalendarTaskRepository.Entity, id));
    }

    [Fact]
    public void Reading_tasks_by_day_and_counts_by_day_is_unchanged()
    {
        using var db = TestDatabase.Create();
        CalendarTaskRepository.EnsureTables();
        var admin = TestUsers.AddAccount("wp62-reader", AccessLevels.Administrator);
        var id = CalendarTaskRepository.SaveTask(new CalendarTask
        {
            Name = "Two days", StartAt = new DateTime(2026, 4, 1, 22, 0, 0), EndAt = new DateTime(2026, 4, 3, 0, 0, 0),
            IsScheduled = true, AssignedUserId = admin.UserId!.Value
        }, [], [], admin);

        Assert.Equal([id], CalendarTaskRepository.GetTasksForDay(new DateTime(2026, 4, 2), admin).Select(t => t.Id));
        Assert.Empty(CalendarTaskRepository.GetTasksForDay(new DateTime(2026, 4, 3), admin));
        var counts = CalendarTaskRepository.GetTaskCountsByDay(new DateTime(2026, 4, 1), new DateTime(2026, 4, 30), admin);
        Assert.Equal([new DateTime(2026, 4, 1), new DateTime(2026, 4, 2)], counts.Keys.Order());
        Assert.Empty(CalendarTaskRepository.GetAttachments(id));
    }
}
