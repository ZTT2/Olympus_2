using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Boards;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels.Boards;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.ViewModels;

/// <summary>A03-11 (WP-75): the Archive says so when its newest-N cap is hit, and says nothing below the cap.</summary>
public class ArchiveCapNoteTests
{
    [AvaloniaFact]
    public void The_archive_notes_the_cap_only_when_it_is_hit()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("cap-admin", AccessLevels.Administrator);
        GlobalConfig.currentUser = admin;
        var board = TaskBoardManager.GetDefaultBoard()!;
        board.ArchiveAfterDays = 0;
        TaskBoardManager.SaveBoard(board, admin);
        foreach (var name in new[] { "One", "Two", "Three" })
        {
            var id = CalendarTaskRepository.SaveTask(new CalendarTask
            {
                Name = name, StartAt = DateTime.Today.AddHours(9), EndAt = DateTime.Today.AddHours(11), IsScheduled = true,
                AssignedUserId = admin.UserId!.Value, ColumnId = board.FirstOf(BoardColumnType.ToDo)!.Id
            }, [], [], admin);
            CalendarTaskRepository.MarkComplete(id, admin.UserId!.Value);
            CalendarTaskRepository.Approve(id, admin);
        }

        var page = new BoardsViewModel { ArchiveLimit = 3 };
        page.SelectedTab = page.Tabs.First(t => t.Kind == BoardTabKind.Archive);
        Assert.Equal(3, page.ArchivedTasks.Count);
        Assert.True(page.ArchiveCapped);
        Assert.Equal("Showing the latest 3 tasks.", page.ArchiveCapNote);

        page.ArchiveLimit = 4;                                   // below the cap: no note
        page.ArchiveSearch = "T";                                // reloads
        page.ArchiveSearch = string.Empty;
        Assert.False(page.ArchiveCapped);
    }
}
