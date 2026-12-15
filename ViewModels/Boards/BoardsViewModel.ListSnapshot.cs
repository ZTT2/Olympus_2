using Olympus_2.Models;
using Olympus_2.Models.Lists;

namespace Olympus_2.ViewModels.Boards;

// Copy (Ctrl+C) and Print (Ctrl+P) of the Boards archive list (QOL Q3, Q54).
public partial class BoardsViewModel
{
    /// <summary>The archived tasks shown, as the archive's columns say.</summary>
    public IListSnapshotSource ArchiveList => _archiveList ??= new ListSource<CalendarTask>("Archived tasks",
        ["Task", "Kind", "Board", "Site / unit", "Completed", "Assignee"],
        () => ArchivedTasks, t => [t.Name, t.KindText, t.BoardName, t.LinkText, t.CompletedAt?.ToString("yyyy-MM-dd"), t.AssignedUserName]);

    private ListSource<CalendarTask>? _archiveList;
}
