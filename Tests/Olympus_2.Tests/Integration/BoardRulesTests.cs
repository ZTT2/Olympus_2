using Olympus_2.Models;
using Olympus_2.Models.Boards;

namespace Olympus_2.Tests.Integration;

/// <summary>The rules of task boards that need no database: moves, archiving and column sets.</summary>
public class BoardRulesTests
{
    private static readonly User Admin = new() { UserId = 1, AccessLevel = AccessLevels.Administrator };
    private static readonly User Physicist = new() { UserId = 2, AccessLevel = AccessLevels.Physicist };
    private static readonly User Client = new() { UserId = 3, AccessLevel = AccessLevels.Client };

    [Fact]
    public void Column_types_round_trip_and_an_unknown_one_reads_as_to_do()
    {
        foreach (var type in BoardRules.Types)
            Assert.Equal(type, BoardRules.ParseType(BoardRules.TypeKey(type)));
        Assert.Equal(BoardColumnType.ToDo, BoardRules.ParseType(null));
        Assert.Equal(BoardColumnType.ToDo, BoardRules.ParseType("Sideways"));
        Assert.Equal(BoardColumnType.ToDo, BoardRules.ParseType("7"));
        Assert.Equal("In progress", BoardRules.TypeText(BoardColumnType.InProgress));
    }

    [Fact]
    public void Entering_a_done_column_completes_and_leaving_it_reopens()
    {
        Assert.Equal(MoveEffect.Complete, BoardRules.PlanMove(Physicist, 2, false, false, BoardColumnType.Done).Effect);
        Assert.Equal(MoveEffect.Reopen, BoardRules.PlanMove(Physicist, 2, true, false, BoardColumnType.ToDo).Effect);
        Assert.Equal(MoveEffect.None, BoardRules.PlanMove(Physicist, 2, false, false, BoardColumnType.Review).Effect);
        Assert.Equal(MoveEffect.None, BoardRules.PlanMove(Physicist, 2, true, false, BoardColumnType.Done).Effect);
    }

    [Fact]
    public void Physicists_move_only_their_own_tasks_administrators_any_and_clients_none()
    {
        Assert.True(BoardRules.PlanMove(Physicist, 2, false, false, BoardColumnType.InProgress).Allowed);
        var others = BoardRules.PlanMove(Physicist, 9, false, false, BoardColumnType.InProgress);
        Assert.False(others.Allowed);
        Assert.Equal(BoardRules.NotYoursRefusal, others.Refusal);
        Assert.True(BoardRules.PlanMove(Admin, 9, false, false, BoardColumnType.Done).Allowed);
        var client = BoardRules.PlanMove(Client, 3, false, false, BoardColumnType.InProgress);
        Assert.False(client.Allowed);
        Assert.Equal(BoardRules.ClientRefusal, client.Refusal);
    }

    [Fact]
    public void Only_an_administrator_reopens_an_approved_task()
    {
        var refused = BoardRules.PlanMove(Physicist, 2, true, true, BoardColumnType.ToDo);
        Assert.False(refused.Allowed);
        Assert.Equal(BoardRules.ApprovedRefusal, refused.Refusal);
        Assert.Equal(MoveEffect.Reopen, BoardRules.PlanMove(Admin, 2, true, true, BoardColumnType.ToDo).Effect);
    }

    [Fact]
    public void A_task_is_archived_once_the_archive_period_has_passed_since_it_was_finished()
    {
        var completed = new DateTime(2026, 11, 1, 9, 0, 0);
        var approved = new DateTime(2026, 11, 3, 9, 0, 0);
        Assert.False(BoardRules.IsArchived(true, false, completed, null, 14, approved.AddDays(100)));   // never approved
        Assert.False(BoardRules.IsArchived(false, false, null, null, 14, approved.AddDays(100)));
        Assert.False(BoardRules.IsArchived(true, true, completed, approved, 14, approved.AddDays(14).AddSeconds(-1)));
        Assert.True(BoardRules.IsArchived(true, true, completed, approved, 14, approved.AddDays(14)));     // from the later date
        Assert.True(BoardRules.IsArchived(true, true, completed, approved, 0, approved));
        Assert.Equal(approved.AddDays(14), BoardRules.ArchivesOn(true, true, completed, approved, 14));
        Assert.Null(BoardRules.ArchivesOn(true, false, completed, null, 14));
    }

    [Fact]
    public void A_task_limit_warns_from_the_limit_on_and_shows_in_the_count()
    {
        var limited = new TaskBoardColumn { Name = "In progress", Type = BoardColumnType.InProgress, TaskLimit = 3 };
        var free = new TaskBoardColumn { Name = "To do", Type = BoardColumnType.ToDo };
        Assert.False(BoardRules.LimitReached(limited, 2));
        Assert.True(BoardRules.LimitReached(limited, 3));
        Assert.False(BoardRules.LimitReached(free, 99));
        Assert.Equal("3 of 3", BoardRules.CountText(limited, 3));
        Assert.Equal("5", BoardRules.CountText(free, 5));
    }

    [Fact]
    public void A_board_needs_named_unique_columns_with_a_to_do_and_a_done()
    {
        Assert.Null(BoardRules.ValidateColumns(BoardRules.StarterColumns()));

        var noDone = BoardRules.StarterColumns();
        noDone.RemoveAll(c => c.Type == BoardColumnType.Done);
        Assert.Contains("at least one To do and one Done", BoardRules.ValidateColumns(noDone));

        var unnamed = BoardRules.StarterColumns();
        unnamed[0].Name = "  ";
        Assert.Contains("name", BoardRules.ValidateColumns(unnamed));

        var twins = BoardRules.StarterColumns();
        twins[1].Name = "to DO";
        Assert.Contains("Two columns", BoardRules.ValidateColumns(twins));

        var badLimit = BoardRules.StarterColumns();
        badLimit[1].TaskLimit = 0;
        Assert.Contains("task limit", BoardRules.ValidateColumns(badLimit));

        Assert.Null(BoardRules.ValidateBoard("Practice", 14));
        Assert.NotNull(BoardRules.ValidateBoard(" ", 14));
        Assert.NotNull(BoardRules.ValidateBoard("Practice", -1));
    }
}
