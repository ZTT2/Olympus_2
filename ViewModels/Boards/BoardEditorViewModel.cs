using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lucide.Avalonia;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Boards;
using Olympus_2.Models.Records;
using ShadUI;

namespace Olympus_2.ViewModels.Boards;

/// <summary>A column type in the Edit columns dialog.</summary>
public sealed record ColumnTypeChoice(BoardColumnType Type, string Label)
{
    public override string ToString() => Label;
}

/// <summary>A task label tone in the Edit columns dialog ("Red" for Bad).</summary>
public sealed record LabelToneChoice(string Tone, string Label)
{
    public override string ToString() => Label;
}

/// <summary>One task label in the Edit columns dialog: its name and tone (BRD.10).</summary>
public sealed partial class BoardLabelRow(string name, LabelToneChoice tone) : ObservableObject
{
    [ObservableProperty] private string _name = name;
    [ObservableProperty] private LabelToneChoice _tone = tone;
}

/// <summary>One column in the Edit columns dialog: its name, type and task limit as typed.</summary>
public sealed partial class BoardColumnRow : ObservableObject
{
    public BoardColumnRow(TaskBoardColumn column, IReadOnlyList<ColumnTypeChoice> types)
    {
        Id = column.Id;
        _name = column.Name;
        _type = types.First(t => t.Type == column.Type);
        _limitText = column.TaskLimit?.ToString(CultureInfo.CurrentCulture) ?? string.Empty;
        _ageText = column.AgeLimitDays?.ToString(CultureInfo.CurrentCulture) ?? string.Empty;
    }

    /// <summary>The stored column's ID; 0 for a column added in the dialog.</summary>
    public int Id { get; }

    [ObservableProperty] private string _name;
    [ObservableProperty] private ColumnTypeChoice _type;

    /// <summary>The task limit as typed; empty for no limit.</summary>
    [ObservableProperty] private string _limitText;

    /// <summary>The age limit in days as typed (BRD.08); empty for no limit.</summary>
    [ObservableProperty] private string _ageText;
}

/// <summary>
/// Adds a task board or edits one (administrators): its name, how long approved tasks stay in Done, and its columns
/// (name, type, task limit, order). The rules are <see cref="BoardRules"/> and <see cref="TaskBoardManager.SaveBoard"/>;
/// the dialog shows their sentences.
/// </summary>
public partial class BoardEditorViewModel : PageViewModel
{
    private static User CurrentUser => GlobalConfig.currentUser ?? new User();

    private readonly TaskBoard _board;
    private readonly DialogManager _dialogManager;

    public BoardEditorViewModel(TaskBoard board, DialogManager dialogManager)
    {
        _board = board;
        _dialogManager = dialogManager;
        IsNew = board.Id == 0;
        _name = board.Name;
        _archiveDaysText = board.ArchiveAfterDays.ToString(CultureInfo.CurrentCulture);
        Types = BoardRules.Types.Select(t => new ColumnTypeChoice(t, BoardRules.TypeText(t))).ToList();
        TypeHelp = BoardRules.Types.Select(t => $"{BoardRules.TypeText(t)}: {BoardRules.TypeHelp(t)}").ToList();
        foreach (var column in board.Columns.OrderBy(c => c.SortOrder)) Columns.Add(new BoardColumnRow(column, Types));
        Tones = TagPalette.Tones.Select(t => new LabelToneChoice(t.Tone, t.Text)).ToList();
        foreach (var label in TaskLabels.ForBoard(board.Labels)) Labels.Add(new BoardLabelRow(label.Name, Tones.First(t => t.Tone == label.Tone)));
        InitRules();
    }

    /// <summary>The tones a task label can take (the status pill tones).</summary>
    public IReadOnlyList<LabelToneChoice> Tones { get; }

    /// <summary>The board's task labels (BRD.10), in the order the label filter offers them.</summary>
    public ObservableCollection<BoardLabelRow> Labels { get; } = new();

    [RelayCommand]
    private void AddLabel() => Labels.Add(new BoardLabelRow(string.Empty, Tones[0]));

    [RelayCommand]
    private void RemoveLabel(BoardLabelRow? row)
    {
        if (row is not null) Labels.Remove(row);
    }

    public bool IsNew { get; }
    public string Title => IsNew ? "New board" : $"Edit columns: {_board.Name}";
    public string Subtitle => "Name the columns as you like. The type decides what a column does.";
    public string SaveText => IsNew ? "Add board" : "Save";
    public LucideIconKind SaveIcon => IsNew ? LucideIconKind.Plus : LucideIconKind.Save;

    /// <summary>The saved board's ID, so the page can open its tab.</summary>
    public int? SavedBoardId { get; private set; }

    [ObservableProperty] private string _name;
    [ObservableProperty] private string _archiveDaysText;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasErrorMessage))]
    private string? _errorMessage;

    public bool HasErrorMessage => !string.IsNullOrEmpty(ErrorMessage);

    public IReadOnlyList<ColumnTypeChoice> Types { get; }

    /// <summary>What each column type does, one line each.</summary>
    public IReadOnlyList<string> TypeHelp { get; }

    public ObservableCollection<BoardColumnRow> Columns { get; } = new();

    [RelayCommand]
    private void AddColumn() =>
        Columns.Add(new BoardColumnRow(new TaskBoardColumn { Name = string.Empty, Type = BoardColumnType.InProgress }, Types));

    /// <summary>Takes the column out of the list. Removing a stored column that still holds tasks is refused on Save.</summary>
    [RelayCommand]
    private void RemoveColumn(BoardColumnRow? row)
    {
        if (row is not null) Columns.Remove(row);
    }

    [RelayCommand]
    private void MoveColumnUp(BoardColumnRow? row) => MoveColumn(row, -1);

    [RelayCommand]
    private void MoveColumnDown(BoardColumnRow? row) => MoveColumn(row, 1);

    private void MoveColumn(BoardColumnRow? row, int step)
    {
        if (row is null) return;
        var index = Columns.IndexOf(row);
        var target = index + step;
        if (index < 0 || target < 0 || target >= Columns.Count) return;
        Columns.Move(index, target);
    }

    [RelayCommand]
    private void Save()
    {
        ErrorMessage = null;
        if (!int.TryParse(ArchiveDaysText?.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out var days))
        {
            ErrorMessage = "Archive approved tasks after a whole number of days.";
            return;
        }

        var columns = new List<TaskBoardColumn>();
        foreach (var row in Columns)
        {
            int? limit = null;
            if (!string.IsNullOrWhiteSpace(row.LimitText))
            {
                if (!int.TryParse(row.LimitText.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out var typed))
                {
                    ErrorMessage = "A task limit is a whole number from 1 to 999, or empty for no limit.";
                    return;
                }

                limit = typed;
            }

            int? age = null;
            if (!string.IsNullOrWhiteSpace(row.AgeText))
            {
                if (!int.TryParse(row.AgeText.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out var typedAge) || typedAge is < 1 or > 365)
                {
                    ErrorMessage = "An age limit is a whole number of days from 1 to 365, or empty for no limit.";
                    return;
                }

                age = typedAge;
            }

            columns.Add(new TaskBoardColumn
            {
                Id = row.Id, BoardId = _board.Id, Name = row.Name ?? string.Empty, Type = row.Type.Type, TaskLimit = limit, AgeLimitDays = age
            });
        }

        var labels = Labels.Select(l => new TagDefinition(l.Name?.Trim() ?? string.Empty, l.Tone.Tone)).ToList();
        var (rules, ruleProblem) = ReadRules();
        ErrorMessage = BoardRules.ValidateBoard(Name, days) ?? BoardRules.ValidateColumns(columns) ?? TagPalette.Validate(labels) ?? ruleProblem;
        if (ErrorMessage is not null) return;

        var board = new TaskBoard
        {
            Id = _board.Id, Name = Name.Trim(), ArchiveAfterDays = days, IsDefault = _board.IsDefault, SortOrder = _board.SortOrder, Columns = columns,
            Labels = TagPalette.Format(labels),
        };
        // The manager's own sentences (a column that still holds tasks, a name already in use) are shown as they are.
        ErrorMessage = Attempt(() => SavedBoardId = TaskBoardManager.SaveBoard(board, CurrentUser), "Could not save the board.");
        if (ErrorMessage is null && CanEditRules && CurrentUser.IsAdministrator)
            ErrorMessage = Attempt(() => BoardAutomation.SaveRules(_board.Id, rules, CurrentUser), "Could not save the board's rules.");
        if (ErrorMessage is not null) return;

        _dialogManager.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialogManager.Close(this);
}
