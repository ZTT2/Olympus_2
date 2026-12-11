using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Boards;

/// <summary>When a board rule runs (BRD.15). A fixed set: the user picks one.</summary>
public enum RuleTrigger
{
    /// <summary>A card enters the rule's column.</summary>
    EntersColumn,

    /// <summary>A card enters any Done column of the board (the task is completed).</summary>
    Completed
}

/// <summary>What a board rule does (BRD.15). A fixed set: the user picks one.</summary>
public enum RuleAction
{
    /// <summary>Adds a follow-on task named by the rule's text, for the same person, site and unit, in the rule's target column.</summary>
    AddTask,

    /// <summary>Adds the rule's text as a task label to the card.</summary>
    AddLabel,

    /// <summary>Clears the card's Blocked mark.</summary>
    ClearBlocked
}

/// <summary>
/// One board rule (BRD.15): when <see cref="Trigger"/> happens (in <see cref="ColumnId"/> for <see cref="RuleTrigger.EntersColumn"/>),
/// do <see cref="Action"/> (<see cref="Text"/>: the new task's name or the label; <see cref="TargetColumnId"/>: the new task's column).
/// </summary>
public sealed record BoardRule(int Id, int BoardId, RuleTrigger Trigger, int? ColumnId, RuleAction Action, string? Text, int? TargetColumnId, bool IsOn = true)
{
    /// <summary>"When a card enters Review: add task "Write report" in To do".</summary>
    public string Describe(Func<int?, string> columnName)
    {
        var when = Trigger == RuleTrigger.Completed ? "When a task is completed" : $"When a card enters {columnName(ColumnId)}";
        var then = Action switch
        {
            RuleAction.AddTask => $"add task \"{Text}\" in {columnName(TargetColumnId)}",
            RuleAction.AddLabel => $"add label \"{Text}\"",
            _ => "clear Blocked"
        };
        return $"{when}: {then}";
    }
}

/// <summary>
/// Board rules (BRD.15): a small rule engine with a fixed set of triggers and actions, per board, in table <c>TaskBoardRules</c>
/// (synced, staff only). <see cref="CalendarTaskRepository.MoveTask"/> runs the rules in the move's own transaction; a rule's
/// own changes never run other rules, so rules cannot loop.
/// </summary>
public static class BoardAutomation
{
    public const string Table = "TaskBoardRules";

    /// <summary>The most rules a board keeps.</summary>
    public const int MaxRules = 20;

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS TaskBoardRules (
                                   ID              INTEGER PRIMARY KEY AUTOINCREMENT,
                                   BoardID         INTEGER NOT NULL REFERENCES TaskBoards(ID),
                                   SortOrder       INTEGER NOT NULL DEFAULT 0,
                                   TriggerKind     TEXT NOT NULL,
                                   ColumnID        INTEGER,
                                   ActionKind      TEXT NOT NULL,
                                   Text            TEXT,
                                   TargetColumnID  INTEGER,
                                   IsOn            INTEGER NOT NULL DEFAULT 1);
                               """);
    }

    public static List<BoardRule> GetRules(int boardId)
    {
        using var connection = Db.Open();
        if (!Db.TableExists(connection, Table)) return new List<BoardRule>();
        return Db.Query(connection, "SELECT ID, BoardID, TriggerKind, ColumnID, ActionKind, Text, TargetColumnID, IsOn FROM TaskBoardRules WHERE BoardID = $b ORDER BY SortOrder, ID",
            ReadRule, ("$b", boardId));
    }

    private static BoardRule ReadRule(SqliteDataReader r) =>
        new(r.GetInt32(0), r.GetInt32(1), Enum.TryParse<RuleTrigger>(r.GetString(2), out var t) ? t : RuleTrigger.EntersColumn, r.Int(3),
            Enum.TryParse<RuleAction>(r.GetString(4), out var a) ? a : RuleAction.AddLabel, r.Str(5), r.Int(6), r.GetInt32(7) == 1);

    /// <summary>A sentence when a rule is incomplete, else null.</summary>
    public static string? Validate(IReadOnlyList<BoardRule> rules)
    {
        if (rules.Count > MaxRules) return $"A board keeps at most {MaxRules} rules.";
        foreach (var rule in rules)
        {
            if (rule.Trigger == RuleTrigger.EntersColumn && rule.ColumnId is null) return "Choose the column each rule watches.";
            if (rule.Action is RuleAction.AddTask or RuleAction.AddLabel && string.IsNullOrWhiteSpace(rule.Text))
                return rule.Action == RuleAction.AddTask ? "Give the task a rule adds a name." : "Give the label a rule adds.";
            if (rule.Action == RuleAction.AddTask && rule.TargetColumnId is null) return "Choose the column a rule's new task goes in.";
            if (rule.Action == RuleAction.AddTask && rule.Trigger == RuleTrigger.EntersColumn && rule.TargetColumnId == rule.ColumnId)
                return "A rule's new task can't go in the column the rule watches.";
        }

        return null;
    }

    /// <summary>Replaces the board's rules (administrators), with one audit line.</summary>
    public static void SaveRules(int boardId, IReadOnlyList<BoardRule> rules, User actor)
    {
        if (!actor.IsAdministrator) throw new UnauthorizedAccessException("Only an administrator can change a board's rules.");
        if (Validate(rules) is { } problem) throw new ArgumentException(problem);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var columns = Db.Query(transaction, "SELECT ID FROM TaskBoardColumns WHERE BoardID = $b", r => r.GetInt32(0), ("$b", boardId)).ToHashSet();
        if (rules.Any(r => r.ColumnId is { } c && !columns.Contains(c) || r.TargetColumnId is { } t && !columns.Contains(t)))
            throw new ArgumentException("A rule names a column that is not on this board.");
        var before = Db.ScalarLong(transaction, "SELECT COUNT(*) FROM TaskBoardRules WHERE BoardID = $b", ("$b", boardId));
        Db.Execute(transaction, "DELETE FROM TaskBoardRules WHERE BoardID = $b", ("$b", boardId));
        for (var i = 0; i < rules.Count; i++)
        {
            var rule = rules[i];
            Db.Execute(transaction, """
                                    INSERT INTO TaskBoardRules (BoardID, SortOrder, TriggerKind, ColumnID, ActionKind, Text, TargetColumnID, IsOn)
                                    VALUES ($b, $o, $t, $c, $a, $x, $tc, $on)
                                    """,
                ("$b", boardId), ("$o", i), ("$t", rule.Trigger.ToString()), ("$c", rule.Trigger == RuleTrigger.EntersColumn ? rule.ColumnId : null),
                ("$a", rule.Action.ToString()), ("$x", rule.Action == RuleAction.ClearBlocked ? null : rule.Text?.Trim()),
                ("$tc", rule.Action == RuleAction.AddTask ? rule.TargetColumnId : null), ("$on", rule.IsOn ? 1 : 0));
        }

        if (before != rules.Count || rules.Count > 0)
            AuditTrail.Record(transaction, "TaskBoard", boardId.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed, "Rules",
                before.ToString(CultureInfo.InvariantCulture), rules.Count.ToString(CultureInfo.InvariantCulture));
        transaction.Commit();
    }

    /// <summary>The rules that fire when a card enters <paramref name="columnId"/> (of type <paramref name="type"/>) on <paramref name="boardId"/>.</summary>
    public static List<BoardRule> Matching(IEnumerable<BoardRule> rules, int columnId, BoardColumnType type) =>
        rules.Where(r => r.IsOn && (r.Trigger == RuleTrigger.EntersColumn && r.ColumnId == columnId
                                    || r.Trigger == RuleTrigger.Completed && type == BoardColumnType.Done)).ToList();

    private static bool HasTable(SqliteTransaction transaction) =>
        Db.ScalarLong(transaction, "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = $t", ("$t", Table)) > 0;

    /// <summary>Removes the rules that name a column being removed (inside the board's save transaction).</summary>
    internal static void ForgetColumn(SqliteTransaction transaction, int columnId)
    {
        if (HasTable(transaction))
            Db.Execute(transaction, "DELETE FROM TaskBoardRules WHERE ColumnID = $c OR TargetColumnID = $c", ("$c", columnId));
    }

    internal static List<BoardRule> GetRules(SqliteTransaction transaction, int boardId) =>
        HasTable(transaction)
            ? Db.Query(transaction, "SELECT ID, BoardID, TriggerKind, ColumnID, ActionKind, Text, TargetColumnID, IsOn FROM TaskBoardRules WHERE BoardID = $b ORDER BY SortOrder, ID",
                ReadRule, ("$b", boardId))
            : new List<BoardRule>();
}
