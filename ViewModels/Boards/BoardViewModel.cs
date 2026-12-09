using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models;

namespace Olympus_2.ViewModels.Boards;

/// <summary>
/// One card of a board. It knows nothing about tasks or units: its owner fills the texts, says whether it may be
/// moved and what opening it does, and keeps the thing it stands for in <see cref="Tag"/>.
/// </summary>
public sealed partial class BoardCardViewModel : ObservableObject
{
    public BoardCardViewModel(string key, string title)
    {
        Key = key;
        Title = title;
    }

    /// <summary>Identifies the card across reloads ("task:12", "unit:5"), so the selection can be restored.</summary>
    public string Key { get; }

    public string Title { get; }

    /// <summary>The line under the title: what the card is about (a unit and site, a modality and site).</summary>
    public string? Detail { get; init; }
    public bool HasDetail => !string.IsNullOrWhiteSpace(Detail);

    /// <summary>The kind pill ("Visit", "Retest", "Test due"); null for a plain task or a unit card (BRD-02).</summary>
    public string? KindText { get; init; }
    public bool HasKindText => !string.IsNullOrWhiteSpace(KindText);

    /// <summary>A visit's progress ("3 of 5 units tested"); null otherwise.</summary>
    public string? Progress { get; init; }
    public bool HasProgress => !string.IsNullOrWhiteSpace(Progress);

    /// <summary>The neutral chip: a date or a state in words.</summary>
    public string? Chip { get; init; }
    public bool HasChip => !string.IsNullOrWhiteSpace(Chip);

    /// <summary>The status chip, always a word, with one of the <c>StatusBadge</c> states.</summary>
    public string? Flag { get; init; }
    public BoardFlagKind FlagKind { get; init; }
    public bool HasFlag => !string.IsNullOrWhiteSpace(Flag);
    public bool FlagIsFail => HasFlag && FlagKind == BoardFlagKind.Fail;
    public bool FlagIsWarning => HasFlag && FlagKind == BoardFlagKind.Warning;
    public bool FlagIsPass => HasFlag && FlagKind == BoardFlagKind.Pass;
    public bool FlagIsNeutral => HasFlag && FlagKind == BoardFlagKind.Neutral;

    /// <summary>The assignee's initials and full name (tooltip); empty for a card nobody is assigned to.</summary>
    public string? Initials { get; init; }
    public string? PersonName { get; init; }
    public bool HasPerson => !string.IsNullOrWhiteSpace(Initials);

    /// <summary>A last line in secondary text (the task a unit is scheduled by).</summary>
    public string? Footnote { get; init; }
    public bool HasFootnote => !string.IsNullOrWhiteSpace(Footnote);

    /// <summary>The one action a card may carry (Approve, Schedule Task…).</summary>
    public string? ActionText { get; init; }
    public ICommand? ActionCommand { get; init; }
    public bool HasAction => ActionCommand is not null && !string.IsNullOrWhiteSpace(ActionText);

    /// <summary>Runs when the card is opened (click, Enter).</summary>
    public ICommand? OpenCommand { get; init; }

    /// <summary>False for a card the signed-in account may not move: it is not dragged and its drops are refused.</summary>
    public bool CanMove { get; init; }

    /// <summary>The card's record changed on this computer and is not on the sync service yet (the Not synced badge).</summary>
    public bool NotSynced { get; init; }

    /// <summary>What the card stands for; only its owner reads it.</summary>
    public object? Tag { get; init; }

    /// <summary>What a screen reader says for the card.</summary>
    public string AccessibleName =>
        string.Join(", ", new[] { KindText, Title, Detail, Progress, Chip, Flag, PersonName }.Where(part => !string.IsNullOrWhiteSpace(part)));
}

/// <summary>The states a card's status chip can take; they map to the <c>StatusBadge</c> classes.</summary>
public enum BoardFlagKind
{
    Neutral,
    Pass,
    Warning,
    Fail
}

/// <summary>One column of a board: a name, a count and its cards.</summary>
public sealed partial class BoardColumnViewModel : ObservableObject
{
    public BoardColumnViewModel(string key, string name)
    {
        Key = key;
        Name = name;
    }

    public string Key { get; }
    public string Name { get; }

    /// <summary>What kind of column it is, in words ("To do"); empty when the board has no column types.</summary>
    public string? Kind { get; init; }
    public bool HasKind => !string.IsNullOrWhiteSpace(Kind);

    public BulkObservableCollection<BoardCardViewModel> Cards { get; } = new();

    /// <summary>The number of cards, as the header shows it ("3", or "3 of 4" with a limit).</summary>
    [ObservableProperty] private string _countText = "0";

    /// <summary>True when the column holds as many cards as its limit or more: the count is shown as a warning.</summary>
    [ObservableProperty] private bool _limitReached;

    /// <summary>True while a dragged card is over the column.</summary>
    [ObservableProperty] private bool _isDropTarget;

    /// <summary>False for a column cards cannot be dropped in (a read-only board).</summary>
    public bool AcceptsDrops { get; init; } = true;

    /// <summary>Adds a card to this column; null when the column has no Add button.</summary>
    public ICommand? AddCommand { get; init; }
    public string AddText { get; init; } = "Add task";
    public bool HasAdd => AddCommand is not null;

    /// <summary>What the column stands for; only its owner reads it.</summary>
    public object? Tag { get; init; }

    public string AccessibleName => $"{Name}, {CountText} {Cards.Count.PluralWord("card")}";
}

/// <summary>
/// A board: columns of cards, and the one thing a board can do, moving a card. It has no reference to the page that
/// shows it (D52): the page gives it the columns and the <see cref="Move"/> delegate.
/// </summary>
public sealed class BoardViewModel
{
    public BulkObservableCollection<BoardColumnViewModel> Columns { get; } = new();

    /// <summary>A read-only board shows cards and opens them, and nothing is dragged.</summary>
    public bool IsReadOnly { get; set; }

    /// <summary>
    /// Moves a card to a position in a column (-1 means the end) and returns whether it moved. The owner does the
    /// work, shows the reason for a refusal, and reloads the board.
    /// </summary>
    public Func<BoardCardViewModel, BoardColumnViewModel, int, bool>? Move { get; set; }

    /// <summary>Whether <paramref name="card"/> may be dropped in <paramref name="column"/>.</summary>
    public bool CanDrop(BoardCardViewModel? card, BoardColumnViewModel? column) =>
        !IsReadOnly && card is { CanMove: true } && column is { AcceptsDrops: true } && Move is not null;

    /// <summary>Drops a card at <paramref name="index"/> of a column; false when the drop is not allowed or was refused.</summary>
    public bool Drop(BoardCardViewModel card, BoardColumnViewModel column, int index) =>
        CanDrop(card, column) && Move!(card, column, index);

    public BoardColumnViewModel? ColumnOf(BoardCardViewModel card) => Columns.FirstOrDefault(c => c.Cards.Contains(card));

    public BoardCardViewModel? Find(string key) => Columns.SelectMany(c => c.Cards).FirstOrDefault(c => c.Key == key);

    /// <summary>Moves a card one column to the left (-1) or right (+1), to the end of that column (Ctrl+Left, Ctrl+Right).</summary>
    public bool MoveSideways(BoardCardViewModel card, int direction)
    {
        var from = ColumnOf(card);
        if (from is null) return false;
        var index = Columns.IndexOf(from) + Math.Sign(direction);
        return index >= 0 && index < Columns.Count && Drop(card, Columns[index], -1);
    }

    /// <summary>Clears every column's drop mark (the drag left the board or ended).</summary>
    public void ClearDropTargets()
    {
        foreach (var column in Columns) column.IsDropTarget = false;
    }

    /// <summary>Replaces the columns in one notification.</summary>
    public void Show(IEnumerable<BoardColumnViewModel> columns) => Columns.ReplaceAll(columns);
}
