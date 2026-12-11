using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.Boards;

/// <summary>What a board column does to the tasks in it. Stored by name in <c>TaskBoardColumns.ColumnType</c>.</summary>
public enum BoardColumnType
{
    /// <summary>Not started. Tasks with no date can wait here.</summary>
    ToDo,

    /// <summary>Being worked on.</summary>
    InProgress,

    /// <summary>Work finished, waiting for a check before it counts as done.</summary>
    Review,

    /// <summary>Moving a task here completes it; an administrator approves it here.</summary>
    Done
}

/// <summary>One column of a task board.</summary>
public sealed class TaskBoardColumn
{
    public int Id { get; set; }
    public int BoardId { get; set; }
    public string Name { get; set; } = string.Empty;
    public BoardColumnType Type { get; set; }
    public int SortOrder { get; set; }

    /// <summary>The number of tasks the column should hold at most; null for no limit. A limit warns, it never blocks.</summary>
    public int? TaskLimit { get; set; }

    /// <summary>Days a card may stay in the column before its age shows as a warning (BRD.08); null for no limit.</summary>
    public int? AgeLimitDays { get; set; }

    public TaskBoardColumn Clone() => (TaskBoardColumn)MemberwiseClone();
}

/// <summary>A shared task board: a named set of typed columns that calendar tasks sit in.</summary>
public sealed class TaskBoard
{
    public const int DefaultArchiveAfterDays = 14;

    /// <summary>The name of the board every database starts with.</summary>
    public const string DefaultName = "Practice";

    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public int SortOrder { get; set; }

    /// <summary>Days an approved task stays in a Done column before it counts as archived.</summary>
    public int ArchiveAfterDays { get; set; } = DefaultArchiveAfterDays;

    /// <summary>A closed board is hidden from the Boards page; its tasks stay.</summary>
    public bool IsClosed { get; set; }

    /// <summary>The board every database starts with. It takes tasks added without a board and cannot be closed.</summary>
    public bool IsDefault { get; set; }

    /// <summary>The board's task labels as <see cref="Records.TagPalette"/> text (BRD.10); null when never set (the starter labels).</summary>
    public string? Labels { get; set; }

    /// <summary>The board's columns in display order.</summary>
    public List<TaskBoardColumn> Columns { get; set; } = new();

    /// <summary>The first column of <paramref name="type"/> in display order, or null when the board has none.</summary>
    public TaskBoardColumn? FirstOf(BoardColumnType type) =>
        Columns.Where(c => c.Type == type).OrderBy(c => c.SortOrder).ThenBy(c => c.Id).FirstOrDefault();

    public TaskBoardColumn? Column(int columnId) => Columns.FirstOrDefault(c => c.Id == columnId);
}
