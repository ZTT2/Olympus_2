using Avalonia.Headless.XUnit;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Boards;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.Integration;

/// <summary>
/// WP-05: a save that writes several tables commits all of it or none of it. The account editor saves the account, its client
/// sites and its release pin in one transaction (<c>UserManager.SaveAccount</c>, A20-03), and a task saved before its
/// card move failed is not saved twice (A19-01).
/// </summary>
public class OneTransactionSaveTests
{
    private const string BlockClientSites = "CREATE TRIGGER block_client_site BEFORE INSERT ON ClientSites BEGIN SELECT RAISE(ABORT, 'blocked'); END";

    private static long UserAuditRows(TestDatabase db, string action) =>
        DeleteChecks.Count(db, $"SELECT COUNT(*) FROM AuditLog WHERE Entity = 'User' AND Action = '{action}'");

    [AvaloniaFact]
    public void A_failed_site_write_leaves_no_new_account_and_saving_again_creates_it_once()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit();
        var created = UserAuditRows(db, AuditTrail.Created);
        var editor = new UserEditorViewModel(new DialogManager(), null)
        {
            Username = "client.retry", FirstName = "Casey", Password = "secret-1", ConfirmPassword = "secret-1", AccessLevelName = "Client"
        };
        editor.SiteChoices.Single(c => c.SiteId == site.SiteID).IsSelected = true;

        DeleteChecks.Run(db, BlockClientSites);
        editor.SaveCommand.Execute(null);
        Assert.NotNull(editor.ValidationMessage);
        Assert.DoesNotContain(UserManager.GetUsers(), u => u.Username == "client.retry");   // before WP-05: saved without its sites
        Assert.Equal(created, UserAuditRows(db, AuditTrail.Created));
        DeleteChecks.Run(db, "DROP TRIGGER block_client_site");

        editor.SaveCommand.Execute(null);

        Assert.Null(editor.ValidationMessage);
        var saved = Assert.Single(UserManager.GetUsers(), u => u.Username == "client.retry");
        Assert.Equal(saved.UserId, editor.Result!.UserId);
        Assert.Equal(new HashSet<int> { site.SiteID!.Value }, ClientAccess.GetSiteIds(saved.UserId));
        Assert.Equal(created + 1, UserAuditRows(db, AuditTrail.Created));
    }

    [AvaloniaFact]
    public void A_task_saved_before_its_card_move_failed_keeps_one_attachment_when_saved_again()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("ots-admin", AccessLevels.Administrator);
        GlobalConfig.currentUser = admin;
        try
        {
            var board = TaskBoardManager.GetDefaultBoard()!;
            var id = CalendarTaskRepository.SaveTask(new CalendarTask
            {
                Name = "Move me", StartAt = DateTime.Today.AddHours(9), EndAt = DateTime.Today.AddHours(10), IsScheduled = true,
                AssignedUserId = admin.UserId!.Value, ColumnId = board.FirstOf(BoardColumnType.ToDo)!.Id
            }, [], [], admin);
            var editor = new TaskEditorViewModel(CalendarTaskRepository.GetTask(id), DateTime.Today, new DialogManager());
            editor.Attachments.Add(new TaskAttachment { FileName = "notes.txt", ContentType = "text/plain", Data = new byte[] { 1 } });
            editor.SelectedColumn = editor.ColumnChoices.Single(c => c.Label == "Practice · In progress");

            DeleteChecks.Run(db, "CREATE TRIGGER block_move BEFORE UPDATE OF ColumnID ON CalendarTasks BEGIN SELECT RAISE(ABORT, 'blocked'); END");
            editor.SaveCommand.Execute(null);
            Assert.StartsWith("The task was saved, but its card", editor.ErrorMessage);
            DeleteChecks.Run(db, "DROP TRIGGER block_move");

            editor.SaveCommand.Execute(null);

            Assert.Null(editor.ErrorMessage);
            Assert.Single(CalendarTaskRepository.GetAttachments(id));    // before WP-05: inserted again on the second Save
            Assert.Equal(1, DeleteChecks.Count(db,
                $"SELECT COUNT(*) FROM AuditLog WHERE Entity = 'CalendarTask' AND EntityID = '{id}' AND Field = 'Attachment added'"));
            Assert.Equal(BoardColumnType.InProgress, CalendarTaskRepository.GetTask(id)!.ColumnType);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void Saving_a_task_gives_each_added_attachment_its_id_only_once_committed()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("ots-admin2", AccessLevels.Administrator);
        var task = new CalendarTask { Name = "Ids", StartAt = DateTime.Today.AddHours(9), EndAt = DateTime.Today.AddHours(10), AssignedUserId = admin.UserId!.Value };
        var first = new TaskAttachment { FileName = "a.txt", ContentType = "text/plain", Data = new byte[] { 1 } };
        var second = new TaskAttachment { FileName = "b.txt", ContentType = "text/plain", Data = new byte[] { 2 } };

        DeleteChecks.Run(db, "CREATE TRIGGER block_second BEFORE INSERT ON CalendarTaskAttachments WHEN NEW.FileName = 'b.txt' BEGIN SELECT RAISE(ABORT, 'blocked'); END");
        Assert.Throws<SqliteException>(() => CalendarTaskRepository.SaveTask(task, [first, second], [], admin));
        Assert.Equal(0, first.Id);                                    // its insert was rolled back
        DeleteChecks.Run(db, "DROP TRIGGER block_second");

        var id = CalendarTaskRepository.SaveTask(task, [first, second], [], admin);

        var stored = CalendarTaskRepository.GetAttachments(id);
        Assert.Equal(stored.Single(a => a.FileName == "a.txt").Id, first.Id);
        Assert.Equal(stored.Single(a => a.FileName == "b.txt").Id, second.Id);
        Assert.Equal(id, first.TaskId);
    }
}
