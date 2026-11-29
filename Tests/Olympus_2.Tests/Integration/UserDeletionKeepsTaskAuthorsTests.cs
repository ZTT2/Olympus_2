using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Boards;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels.Boards;

namespace Olympus_2.Tests.Integration;

/// <summary>
/// WP-70 (A05-07): deleting an account keeps who created and approved its archived tasks as stored. The
/// creator and approver IDs are not rewritten to the administrator who deletes the account; only the assignee passes on.
/// </summary>
public class UserDeletionKeepsTaskAuthorsTests
{
    private static User AddAccount(string username, int level)
    {
        var id = UserManager.AddUser(new User { Username = username, FirstName = username, LastName = "Test", AccessLevel = level }, "first-pass");
        return UserManager.GetUser(id)!;
    }

    private static (User Deleter, User Author, User Assignee, int TaskId) ArchivedTaskByAuthor()
    {
        var deleter = AddAccount("wp70-admin", AccessLevels.Administrator);
        var author = AddAccount("wp70-author", AccessLevels.Administrator);
        var assignee = AddAccount("wp70-phys", AccessLevels.Physicist);
        var day = DateTime.Today;
        var taskId = CalendarTaskRepository.SaveTask(new CalendarTask
        {
            Name = "Check output", StartAt = day.AddHours(9), EndAt = day.AddHours(10), AssignedUserId = assignee.UserId!.Value
        }, [], [], author);
        CalendarTaskRepository.MarkComplete(taskId, assignee.UserId.Value);
        Assert.True(CalendarTaskRepository.Approve(taskId, author));
        var board = TaskBoardManager.GetDefaultBoard()!;
        board.ArchiveAfterDays = 0;
        TaskBoardManager.SaveBoard(board, deleter);
        return (deleter, author, assignee, taskId);
    }

    [Fact]
    public void Deleting_the_author_keeps_the_created_by_and_approved_by_ids_of_its_archived_tasks()
    {
        using var db = TestDatabase.Create();
        var (deleter, author, _, taskId) = ArchivedTaskByAuthor();

        UserManager.DeleteUser(author.UserId, deleter.UserId);

        Assert.Null(UserManager.GetUser(author.UserId));
        using var c = Db.Open();
        Assert.Equal((long)author.UserId!.Value, Db.ScalarLong(c, $"SELECT CreatedByUserID FROM CalendarTasks WHERE ID = {taskId}"));
        Assert.Equal((long)author.UserId!.Value, Db.ScalarLong(c, $"SELECT ApprovedByUserID FROM CalendarTasks WHERE ID = {taskId}"));
    }

    [Fact]
    public void The_archived_task_of_a_deleted_author_still_loads_and_shows_its_assignee()
    {
        using var db = TestDatabase.Create();
        var (deleter, author, assignee, taskId) = ArchivedTaskByAuthor();

        UserManager.DeleteUser(author.UserId, deleter.UserId);

        var archived = Assert.Single(CalendarTaskRepository.GetArchivedTasks(null, null, DateTime.Now), t => t.Id == taskId);
        Assert.Equal(assignee.UserId, archived.AssignedUserId);
        Assert.True(archived.IsFinished);
        var card = TaskCards.Create(archived, deleter, showBoard: true, open: null, approve: null);
        Assert.StartsWith("wp70-phys", card.PersonName);
        Assert.Equal("Approved", card.Flag);
    }
}
