using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using Lucide.Avalonia;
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

    /// <summary>More status pills under the title (labels, Blocked, card age, checklist progress), in order.</summary>
    public IReadOnlyList<CardPill> Pills { get; init; } = Array.Empty<CardPill>();
    public bool HasPills => Pills.Count > 0;

    /// <summary>More context-menu items after the standard ones (Duplicate, Mark Blocked…).</summary>
    public IReadOnlyList<CardMenuItem> MenuItems { get; init; } = Array.Empty<CardMenuItem>();
    public bool HasMenuItems => MenuItems.Count > 0;

    /// <summary>Ticked for a bulk action (Ctrl+click or Shift+click); the owner reads the ticked cards.</summary>
    [ObservableProperty] private bool _isChecked;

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

    /// <summary>The status pill's tone (standards S5): Ok, Warn, Bad or Neutral.</summary>
    public string FlagTone => FlagKind switch
    {
        BoardFlagKind.Pass => "Ok",
        BoardFlagKind.Warning => "Warn",
        BoardFlagKind.Fail => "Bad",
        _ => "Neutral"
    };

    /// <summary>
    /// False while a filter hides the card (BRD-07): the card stays in its column and is only hidden, so filtering never
    /// rebuilds the board.
    /// </summary>
    [ObservableProperty] private bool _isShown = true;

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

    /// <summary>The icon of the action's button at the card's end (BRD-09).</summary>
    public LucideIconKind ActionIcon { get; init; } = LucideIconKind.CircleCheck;

    /// <summary>Opens the card's site or unit in the Site Workspace (Ctrl+O); null for a card linked to neither (BRD-04).</summary>
    public ICommand? WorkspaceCommand { get; init; }
    public bool HasWorkspace => WorkspaceCommand is not null;

    /// <summary>The kind's own action: Start Survey for a visit, Start Test for a retest or a test due (BRD-04); null for none.</summary>
    public string? WorkText { get; init; }
    public ICommand? WorkCommand { get; init; }
    public bool HasWork => WorkCommand is not null && !string.IsNullOrWhiteSpace(WorkText);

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

/// <summary>A small status pill on a card: its text, its <c>StatusPill</c> tone and an optional tooltip.</summary>
public sealed record CardPill(string Text, string Tone, string? ToolTip = null);

/// <summary>A context-menu item a card's owner adds: the header, its command (run with the card), an icon and a key hint.</summary>
public sealed record CardMenuItem(string Header, ICommand Command, LucideIconKind Icon, string? Gesture = null);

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
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CountTone))] private bool _limitReached;

    /// <summary>The count pill's tone: Warn at the task limit, else Neutral (BRD-09).</summary>
    public string CountTone => LimitReached ? "Warn" : "Neutral";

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

    /// <summary>The lane the column belongs to when the board is grouped (BRD-06); null on a board without lanes.</summary>
    public BoardLaneViewModel? Lane { get; set; }

    public string AccessibleName => (Lane is { } lane ? $"{lane.Title}, " : "") + $"{Name}, {CountText} {Cards.Count.PluralWord("card")}";
}

/// <summary>
/// A swimlane (BRD-06): the board's columns again for one site or one person, with the lane's name, a chip and its card
/// count. Lanes fold to their header.
/// </summary>
public sealed partial class BoardLaneViewModel : ObservableObject
{
    public BoardLaneViewModel(string key, string title)
    {
        Key = key;
        Title = title;
    }

    public string Key { get; }
    public string Title { get; }

    /// <summary>A chip beside the name ("Site", "Person"); null for none.</summary>
    public string? Chip { get; init; }
    public bool HasChip => !string.IsNullOrWhiteSpace(Chip);

    /// <summary>"4 cards".</summary>
    [ObservableProperty] private string _countText = string.Empty;

    /// <summary>False when the lane is folded to its header.</summary>
    [ObservableProperty] private bool _isOpen = true;

    public BulkObservableCollection<BoardColumnViewModel> Columns { get; } = new();

    /// <summary>What the lane stands for (a site name, an account id); only its owner reads it.</summary>
    public object? Tag { get; init; }

    public string ToggleTip => IsOpen ? $"Fold {Title}" : $"Show {Title}";

    partial void OnIsOpenChanged(bool value)
    {
        OnPropertyChanged(nameof(ToggleTip));
        Folded?.Invoke(this);
    }

    /// <summary>Set by the owner: told when the lane is folded or opened, so it can remember it.</summary>
    public Action<BoardLaneViewModel>? Folded { get; set; }

    [CommunityToolkit.Mvvm.Input.RelayCommand]
    private void Toggle() => IsOpen = !IsOpen;
}

/// <summary>
/// A board: columns of cards, and the one thing a board can do, moving a card. It has no reference to the page that
/// shows it (D52): the page gives it the columns and the <see cref="Move"/> delegate.
/// </summary>
public sealed partial class BoardViewModel : ObservableObject
{
    public BulkObservableCollection<BoardColumnViewModel> Columns { get; } = new();

    /// <summary>The swimlanes when the board is grouped (BRD-06); empty for a board without lanes, which shows <see cref="Columns"/>.</summary>
    public BulkObservableCollection<BoardLaneViewModel> Lanes { get; } = new();

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasNoLanes))] private bool _hasLanes;
    public bool HasNoLanes => !HasLanes;

    /// <summary>Every column on screen: the lanes' columns when grouped, else <see cref="Columns"/>.</summary>
    public IEnumerable<BoardColumnViewModel> AllColumns => HasLanes ? Lanes.SelectMany(l => l.Columns) : Columns;

    /// <summary>The columns a card moves sideways among: its own lane's, or the board's.</summary>
    private IList<BoardColumnViewModel> SiblingsOf(BoardColumnViewModel column) => column.Lane is { } lane ? lane.Columns : Columns;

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

    public BoardColumnViewModel? ColumnOf(BoardCardViewModel card) => AllColumns.FirstOrDefault(c => c.Cards.Contains(card));

    public BoardCardViewModel? Find(string key) => AllColumns.SelectMany(c => c.Cards).FirstOrDefault(c => c.Key == key);

    // ------------------------------------------------------------------ ticked cards (BRD.11)

    /// <summary>True when the owner takes bulk actions: Ctrl+click and Shift+click then tick cards.</summary>
    public bool CanCheck { get; set; }

    /// <summary>Raised when a card is ticked or unticked.</summary>
    public event EventHandler? CheckedChanged;

    private BoardCardViewModel? _lastChecked;

    /// <summary>The ticked cards that are shown, in board order.</summary>
    public IReadOnlyList<BoardCardViewModel> CheckedCards => AllColumns.SelectMany(c => c.Cards).Where(c => c.IsChecked && c.IsShown).ToList();

    /// <summary>
    /// Ticks or unticks <paramref name="card"/>; with <paramref name="extend"/> (Shift+click) it ticks every shown card between the
    /// last ticked card and this one in the same column.
    /// </summary>
    public void ToggleChecked(BoardCardViewModel card, bool extend)
    {
        if (!CanCheck) return;
        var column = ColumnOf(card);
        if (extend && _lastChecked is { } last && column is not null && column.Cards.IndexOf(last) is var from and >= 0)
        {
            var to = column.Cards.IndexOf(card);
            for (var i = Math.Min(from, to); i <= Math.Max(from, to); i++)
                if (column.Cards[i].IsShown) column.Cards[i].IsChecked = true;
        }
        else
            card.IsChecked = !card.IsChecked;

        _lastChecked = card.IsChecked ? card : null;
        CheckedChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Unticks every card.</summary>
    public void ClearChecked()
    {
        foreach (var card in AllColumns.SelectMany(c => c.Cards).Where(c => c.IsChecked)) card.IsChecked = false;
        _lastChecked = null;
        CheckedChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Moves a card one column to the left (-1) or right (+1), to the end of that column (Ctrl+Left, Ctrl+Right).</summary>
    public bool MoveSideways(BoardCardViewModel card, int direction)
    {
        var from = ColumnOf(card);
        if (from is null) return false;
        var siblings = SiblingsOf(from);
        var index = siblings.IndexOf(from) + Math.Sign(direction);
        return index >= 0 && index < siblings.Count && Drop(card, siblings[index], -1);
    }

    /// <summary>Clears every column's drop mark (the drag left the board or ended).</summary>
    public void ClearDropTargets()
    {
        foreach (var column in AllColumns) column.IsDropTarget = false;
    }

    /// <summary>Replaces the columns in one notification; the board has no lanes.</summary>
    public void Show(IEnumerable<BoardColumnViewModel> columns)
    {
        Lanes.ReplaceAll(Array.Empty<BoardLaneViewModel>());
        HasLanes = false;
        Columns.ReplaceAll(columns);
    }

    /// <summary>
    /// Shows <paramref name="lanes"/> (BRD-06); <see cref="Columns"/> keeps the first lane's columns so the column width
    /// and the column names stay as on a board without lanes.
    /// </summary>
    public void ShowLanes(IReadOnlyList<BoardLaneViewModel> lanes)
    {
        foreach (var lane in lanes)
        foreach (var column in lane.Columns) column.Lane = lane;
        Columns.ReplaceAll(Array.Empty<BoardColumnViewModel>());
        Lanes.ReplaceAll(lanes);
        HasLanes = true;
    }

    /// <summary>The number of columns side by side (a lane's when grouped).</summary>
    public int ColumnCount => HasLanes ? Lanes.FirstOrDefault()?.Columns.Count ?? 0 : Columns.Count;
}
