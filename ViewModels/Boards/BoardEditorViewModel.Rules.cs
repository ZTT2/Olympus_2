using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Boards;

namespace Olympus_2.ViewModels.Boards;

/// <summary>A choice of a rule's When or Then list.</summary>
public sealed record RuleChoice<T>(T Value, string Label)
{
    public override string ToString() => Label;
}

/// <summary>A board column a rule can name (only saved columns: save a new column before a rule uses it).</summary>
public sealed record RuleColumnChoice(int Id, string Name)
{
    public override string ToString() => Name;
}

/// <summary>One rule row of the board editor (BRD.15): When … (column) Then … (text, column), On.</summary>
public sealed partial class BoardRuleRow : ObservableObject
{
    public BoardRuleRow(BoardEditorViewModel owner, BoardRule rule)
    {
        Owner = owner;
        _trigger = BoardEditorViewModel.Triggers.First(t => t.Value == rule.Trigger);
        _action = BoardEditorViewModel.Actions.First(a => a.Value == rule.Action);
        _column = owner.RuleColumns.FirstOrDefault(c => c.Id == rule.ColumnId);
        _targetColumn = owner.RuleColumns.FirstOrDefault(c => c.Id == rule.TargetColumnId);
        _text = rule.Text ?? string.Empty;
        _isOn = rule.IsOn;
    }

    public BoardEditorViewModel Owner { get; }

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(NeedsColumn))] private RuleChoice<RuleTrigger> _trigger;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(NeedsText), nameof(NeedsTarget), nameof(TextWatermark))] private RuleChoice<RuleAction> _action;
    [ObservableProperty] private RuleColumnChoice? _column;
    [ObservableProperty] private RuleColumnChoice? _targetColumn;
    [ObservableProperty] private string _text;
    [ObservableProperty] private bool _isOn;

    public bool NeedsColumn => Trigger.Value == RuleTrigger.EntersColumn;
    public bool NeedsText => Action.Value != RuleAction.ClearBlocked;
    public bool NeedsTarget => Action.Value == RuleAction.AddTask;
    public string TextWatermark => Action.Value == RuleAction.AddTask ? "Task name" : "Label";

    public BoardRule ToRule(int boardId) =>
        new(0, boardId, Trigger.Value, Column?.Id, Action.Value, Text.Trim(), TargetColumn?.Id, IsOn);
}

/// <summary>Board rules (BRD.15) in the board editor: a list of When / Then rows, saved with the board.</summary>
public partial class BoardEditorViewModel
{
    public static IReadOnlyList<RuleChoice<RuleTrigger>> Triggers { get; } = new[]
    {
        new RuleChoice<RuleTrigger>(RuleTrigger.EntersColumn, "A card enters"),
        new RuleChoice<RuleTrigger>(RuleTrigger.Completed, "A task is completed"),
    };

    public static IReadOnlyList<RuleChoice<RuleAction>> Actions { get; } = new[]
    {
        new RuleChoice<RuleAction>(RuleAction.AddTask, "Add task"),
        new RuleChoice<RuleAction>(RuleAction.AddLabel, "Add label"),
        new RuleChoice<RuleAction>(RuleAction.ClearBlocked, "Clear Blocked"),
    };

    /// <summary>The board's saved columns, for the rules.</summary>
    public List<RuleColumnChoice> RuleColumns { get; private set; } = new();

    public ObservableCollection<BoardRuleRow> Rules { get; } = new();

    public bool CanEditRules => _board.Id != 0;

    /// <summary>Reads the board's rules (a new board has none until it is saved).</summary>
    private void InitRules()
    {
        RuleColumns = _board.Columns.Where(c => c.Id != 0).Select(c => new RuleColumnChoice(c.Id, c.Name)).ToList();
        if (_board.Id == 0) return;
        var rules = new List<BoardRule>();
        ErrorMessage = Attempt(() => rules = BoardAutomation.GetRules(_board.Id), "Could not read the board's rules.");
        foreach (var rule in rules) Rules.Add(new BoardRuleRow(this, rule));
    }

    [RelayCommand]
    private void AddRule()
    {
        var first = RuleColumns.FirstOrDefault();
        Rules.Add(new BoardRuleRow(this, new BoardRule(0, _board.Id, RuleTrigger.EntersColumn, first?.Id, RuleAction.AddLabel, null, first?.Id)));
    }

    [RelayCommand]
    private void RemoveRule(BoardRuleRow? row)
    {
        if (row is not null) Rules.Remove(row);
    }

    /// <summary>The rules as typed; a sentence when one is incomplete.</summary>
    private (List<BoardRule> Rules, string? Problem) ReadRules()
    {
        var rules = Rules.Select(r => r.ToRule(_board.Id)).ToList();
        return (rules, BoardAutomation.Validate(rules));
    }
}
