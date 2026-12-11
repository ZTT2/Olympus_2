using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Boards;
using Olympus_2.Models.Planning;
using Olympus_2.Models.Records;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Integration;

/// <summary>The planning parts of calendar tasks (ideas wave BRD) and the shared record tags and comments, against a database.</summary>
public class BoardPlanningTests
{
    private static int Save(CalendarTask task, User actor) => CalendarTaskRepository.SaveTask(task, [], [], actor);

    private static CalendarTask NewTask(User owner, string name, DateTime? start = null) => new()
    {
        Name = name, AssignedUserId = owner.UserId!.Value, IsScheduled = start is not null,
        StartAt = start ?? DateTime.Now, EndAt = (start ?? DateTime.Now).AddHours(2)
    };

    [Fact]
    public void Planning_fields_and_labels_are_saved_read_and_audited()
    {
        using var db = TestDatabase.Create();
        CalendarTaskRepository.EnsureTables();
        var admin = TestUsers.AddAccount("brd-admin", AccessLevels.Administrator);
        GlobalConfig.currentUser = admin;
        try
        {
            var task = NewTask(admin, "Annual survey", new DateTime(2026, 3, 2, 9, 0, 0));
            task.Checklist = TaskChecklist.Format([new ChecklistItem("Pack meter", true), new ChecklistItem("Book room", false)]);
            task.Labels = "Urgent;Parts";
            task.BlockedReason = "Parts";
            task.BlockedNote = "back order";
            task.EstimateHours = 3.5;
            var id = Save(task, admin);

            var read = CalendarTaskRepository.GetTask(id)!;
            Assert.Equal("1 of 2", read.ChecklistText);
            Assert.Equal(["Urgent", "Parts"], read.LabelNames);
            Assert.Equal("Blocked: Parts (back order)", read.BlockedText);
            Assert.Equal(3.5, read.EstimateHours);
            Assert.NotNull(read.ColumnSince);
            Assert.Equal(["Urgent", "Parts"], RecordTags.Get(TaskLabels.Entity, id));

            read.Labels = "Parts";
            read.BlockedReason = null;
            Save(read, admin);
            var again = CalendarTaskRepository.GetTask(id)!;
            Assert.Equal(["Parts"], again.LabelNames);
            Assert.False(again.IsBlocked);
            Assert.Null(again.BlockedNote);
            Assert.Contains(Models.Audit.AuditTrail.For(CalendarTaskRepository.Entity, id.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                e => e.Field == "Blocked");

            CalendarTaskRepository.DeleteTask(id, admin);
            Assert.Empty(RecordTags.Get(TaskLabels.Entity, id));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void Duplicate_copies_labels_and_starts_the_checklist_again_and_copy_to_next_week_moves_the_dates()
    {
        using var db = TestDatabase.Create();
        CalendarTaskRepository.EnsureTables();
        var admin = TestUsers.AddAccount("brd-admin", AccessLevels.Administrator);
        var start = new DateTime(2026, 5, 4, 9, 0, 0);
        var task = NewTask(admin, "MR annual", start);
        task.Checklist = "[x] Phantom";
        task.Labels = "Urgent";
        task.RepeatMonths = 12;
        var id = Save(task, admin);

        var copy = CalendarTaskRepository.GetTask(CalendarTaskRepository.DuplicateTask(id, 0, admin))!;
        Assert.Equal("MR annual", copy.Name);
        Assert.Equal("0 of 1", copy.ChecklistText);
        Assert.Equal(["Urgent"], copy.LabelNames);
        Assert.Null(copy.RepeatMonths);
        Assert.Equal(start, copy.StartAt);

        var nextWeek = CalendarTaskRepository.GetTask(CalendarTaskRepository.DuplicateTask(id, 7, admin))!;
        Assert.Equal(start.AddDays(7), nextWeek.StartAt);
    }

    [Fact]
    public void Approving_a_repeating_task_makes_the_next_card_once()
    {
        using var db = TestDatabase.Create();
        CalendarTaskRepository.EnsureTables();
        var admin = TestUsers.AddAccount("brd-admin", AccessLevels.Administrator);
        var start = new DateTime(2026, 1, 12, 9, 0, 0);
        var task = NewTask(admin, "Fluoro annual", start);
        task.RepeatMonths = 12;
        var id = Save(task, admin);

        CalendarTaskRepository.MarkComplete(id, admin.UserId!.Value);
        Assert.True(CalendarTaskRepository.Approve(id, admin, out var nextId));
        var next = CalendarTaskRepository.GetTask(nextId!.Value)!;
        Assert.Equal(start.AddYears(1), next.StartAt);
        Assert.Equal(12, next.RepeatMonths);
        Assert.False(next.IsCompleted);
        Assert.Null(CalendarTaskRepository.GetTask(id)!.RepeatMonths);
    }

    [Fact]
    public void A_waiting_task_gets_no_date_until_the_task_it_waits_on_is_completed()
    {
        using var db = TestDatabase.Create();
        CalendarTaskRepository.EnsureTables();
        var admin = TestUsers.AddAccount("brd-admin", AccessLevels.Administrator);
        var first = Save(NewTask(admin, "Shielding plan"), admin);
        var waiting = NewTask(admin, "Shielding survey");
        waiting.WaitingOnTaskId = first;
        var id = Save(waiting, admin);

        var read = CalendarTaskRepository.GetTask(id)!;
        Assert.True(read.IsWaiting);
        Assert.Equal("Waiting on: Shielding plan", read.WaitingText);
        Assert.Throws<InvalidOperationException>(() => CalendarTaskRepository.SetSchedule(id, DateTime.Today, DateTime.Today.AddHours(1), admin));
        Assert.DoesNotContain(CalendarTaskRepository.GetUndatedTasks(admin), t => t.Id == id);

        var loop = CalendarTaskRepository.GetTask(first)!;
        loop.WaitingOnTaskId = id;
        Assert.Throws<InvalidOperationException>(() => Save(loop, admin));

        CalendarTaskRepository.MarkComplete(first, admin.UserId!.Value);
        Assert.False(CalendarTaskRepository.GetTask(id)!.IsWaiting);
        CalendarTaskRepository.SetSchedule(id, DateTime.Today, DateTime.Today.AddHours(1), admin);
    }

    [Fact]
    public void Comments_keep_private_notes_to_their_author_and_find_mentions()
    {
        using var db = TestDatabase.Create();
        CalendarTaskRepository.EnsureTables();
        var admin = TestUsers.AddAccount("brd-admin", AccessLevels.Administrator);
        var dana = TestUsers.AddAccount("dana", AccessLevels.Physicist);
        var id = Save(NewTask(admin, "Visit"), admin);

        RecordComments.Add(TaskLabels.Entity, id, CommentKind.Comment, $"@{dana.DisplayName} can you bring the meter?", admin);
        RecordComments.Add(TaskLabels.Entity, id, CommentKind.Private, "Call the site first", admin);
        RecordComments.Add(TaskLabels.Entity, id, CommentKind.Pinned, "Door code 1234", dana);

        var forAdmin = RecordComments.Get(TaskLabels.Entity, id, admin.UserId);
        Assert.Equal(3, forAdmin.Count);
        Assert.True(forAdmin[0].IsPinned);
        Assert.Equal(2, RecordComments.Get(TaskLabels.Entity, id, dana.UserId).Count);

        var mention = Assert.Single(RecordComments.MentionsOf(dana, DateTime.Now.AddDays(-1)));
        Assert.Equal(id, mention.EntityId);
        Assert.Empty(RecordComments.MentionsOf(admin, DateTime.Now.AddDays(-1)));

        CalendarTaskRepository.DeleteTask(id, admin);
        Assert.Empty(RecordComments.Get(TaskLabels.Entity, id, admin.UserId));
    }

    [Fact]
    public void Text_helpers_parse_and_format()
    {
        Assert.Equal("[x] A\n[ ] B", TaskChecklist.Format(TaskChecklist.Parse("[x] A\r\n\r\nB")));
        Assert.Equal("[ ] A", TaskChecklist.Reset("[x] A"));
        var tags = TagPalette.Parse("Urgent=Bad;Parts=Nope;urgent=Ok", TaskLabels.StarterLabels);
        Assert.Equal([new TagDefinition("Urgent", "Bad"), new TagDefinition("Parts", "Neutral")], tags);
        Assert.Equal(TaskLabels.StarterLabels, TaskLabels.ForBoard(null));
        Assert.Equal("Two labels are named \"A\".", TagPalette.Validate([new("A", "Ok"), new("a", "Bad")]));
        Assert.True(RecordComments.Mentions("hi @Dana Lee.", "Dana Lee"));
        Assert.False(RecordComments.Mentions("hi @Dana Leeds", "Dana Lee"));
        Assert.Equal("Da", RecordComments.MentionPrefix("hi @Da", 6));
        Assert.Null(RecordComments.MentionPrefix("mail@Da", 7));
        Assert.Equal(5, CardAge.DaysIn(new DateTime(2026, 1, 1, 18, 0, 0), default, new DateTime(2026, 1, 6, 8, 0, 0)));
        Assert.True(CardAge.IsStale(5, 3));
        Assert.False(CardAge.IsStale(5, null));
    }

    [Fact]
    public void Work_load_shares_hours_over_days_and_flags_overbooking()
    {
        var monday = new DateTime(2026, 3, 2);
        var items = new List<LoadItem>
        {
            new(1, "Dana", monday.AddHours(8), monday.AddDays(2), 12),       // Monday and Tuesday: 6 h each
            new(1, "Dana", monday.AddHours(13), monday.AddHours(16), 3),     // Monday afternoon
            new(2, "Lee", monday, monday.AddDays(1), 0, IsAway: true),       // Lee away on Monday
        };
        var load = WorkLoad.For(items, monday);
        Assert.Equal(9, load.Single(l => l.PersonId == 1).Hours);
        Assert.True(WorkLoad.IsOverbooked(load.Single(l => l.PersonId == 1), 8));
        Assert.True(load.Single(l => l.PersonId == 2).IsAway);
        Assert.Equal(6, WorkLoad.For(items, monday.AddDays(1)).Single().Hours);
        Assert.Empty(WorkLoad.For(items, monday.AddDays(2)));

        var extra = new LoadItem(2, "Lee", monday.AddHours(9), monday.AddHours(10), 1);
        Assert.Single(WorkLoad.OverbookedBy(items, extra, 8));
        Assert.Equal("7.5 h", WorkLoad.HoursText(7.5));
    }

    [Fact]
    public void Board_rules_run_when_a_card_enters_a_column_and_not_on_undo()
    {
        using var db = TestDatabase.Create();
        CalendarTaskRepository.EnsureTables();
        var admin = TestUsers.AddAccount("brd-rules", AccessLevels.Administrator);
        GlobalConfig.currentUser = admin;
        try
        {
            var board = TaskBoardManager.GetDefaultBoard()!;
            var toDo = board.FirstOf(BoardColumnType.ToDo)!;
            var doing = board.FirstOf(BoardColumnType.InProgress)!;
            var done = board.FirstOf(BoardColumnType.Done)!;
            Assert.NotNull(BoardAutomation.Validate([new BoardRule(0, board.Id, RuleTrigger.EntersColumn, null, RuleAction.ClearBlocked, null, null)]));
            BoardAutomation.SaveRules(board.Id,
            [
                new BoardRule(0, board.Id, RuleTrigger.EntersColumn, doing.Id, RuleAction.AddLabel, "Started", null),
                new BoardRule(0, board.Id, RuleTrigger.Completed, null, RuleAction.AddTask, "Write report", toDo.Id),
                new BoardRule(0, board.Id, RuleTrigger.Completed, null, RuleAction.ClearBlocked, null, null),
                new BoardRule(0, board.Id, RuleTrigger.EntersColumn, toDo.Id, RuleAction.AddLabel, "Off", null, IsOn: false),
            ], admin);
            Assert.Equal(4, BoardAutomation.GetRules(board.Id).Count);

            var task = NewTask(admin, "CT survey");
            task.ColumnId = toDo.Id;
            task.BlockedReason = "Parts";
            var id = Save(task, admin);

            var first = CalendarTaskRepository.MoveTask(id, doing.Id, -1, admin);
            Assert.Equal(["added label \"Started\""], first.RulesDone);
            var second = CalendarTaskRepository.MoveTask(id, done.Id, -1, admin);
            Assert.Equal(2, second.RulesDone!.Count);
            Assert.False(CalendarTaskRepository.GetTask(id)!.IsBlocked);
            var report = CalendarTaskRepository.GetOpenBoardTasks(board.Id).Single(t => t.Name == "Write report");
            Assert.Equal(toDo.Id, report.ColumnId);
            Assert.Equal(admin.UserId, report.AssignedUserId);

            // Undo moves back without running rules (the To do rule is off anyway; the In progress label is not added twice).
            var undo = CalendarTaskRepository.MoveTask(id, doing.Id, -1, admin, runRules: false);
            Assert.Empty(undo.RulesDone!);
            Assert.Equal(["Started"], CalendarTaskRepository.GetTask(id)!.LabelNames);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void Task_templates_save_by_name_replace_a_starter_and_start_a_task()
    {
        using var db = TestDatabase.Create();
        CalendarTaskRepository.EnsureTables();
        var admin = TestUsers.AddAccount("brd-tpl", AccessLevels.Administrator);
        GlobalConfig.currentUser = admin;
        try
        {
            Assert.Equal(TaskTemplates.Starters.Count, TaskTemplates.GetAll().Count);

            var source = new CalendarTask
            {
                Name = "Annual CT survey", Kind = TaskKind.Visit, Description = "Ours",
                Checklist = TaskChecklist.Format([new ChecklistItem("Pack meter", true)]), EstimateHours = 5, Labels = "Urgent"
            };
            var id = TaskTemplates.Save(TaskTemplate.From(source), admin);
            Assert.Equal(id, TaskTemplates.Save(TaskTemplate.From(source) with { Description = "Ours, again" }, admin));

            var all = TaskTemplates.GetAll();
            Assert.Equal(TaskTemplates.Starters.Count, all.Count);   // the saved one takes the starter's place
            var saved = all.Single(t => t.Name == "Annual CT survey");
            Assert.False(saved.IsStarter);
            Assert.Equal("Ours, again", saved.Description);

            var task = new CalendarTask();
            saved.ApplyTo(task);
            Assert.Equal(TaskKind.Visit, task.Kind);
            Assert.Equal("0 of 1", task.ChecklistText);
            Assert.Equal(5, task.EstimateHours);
            Assert.Equal("Urgent", task.Labels);

            TaskTemplates.Delete(id, admin);
            Assert.True(TaskTemplates.GetAll().Single(t => t.Name == "Annual CT survey").IsStarter);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
