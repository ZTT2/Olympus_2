using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Boards;
using Olympus_2.Models.Records;

namespace Olympus_2.ViewModels;

/// <summary>One checklist item in the task editor (BRD.01).</summary>
public sealed partial class ChecklistRow(string text, bool isDone) : ObservableObject
{
    [ObservableProperty] private string _text = text;
    [ObservableProperty] private bool _isDone = isDone;
}

/// <summary>One task label of the task's board in the editor, ticked when the task carries it (BRD.10).</summary>
public sealed partial class LabelToggle(string name, string tone, bool isOn) : ObservableObject
{
    public string Name { get; } = name;
    public string Tone { get; } = tone;
    [ObservableProperty] private bool _isOn = isOn;
}

/// <summary>A repeat interval in the editor ("Every year").</summary>
public sealed record RepeatChoice(int? Months, string Label)
{
    public override string ToString() => Label;
}

/// <summary>A task the edited task can wait on (BRD.13); <see cref="None"/> for none.</summary>
public sealed record WaitingChoice(int? TaskId, string Label)
{
    public static WaitingChoice None { get; } = new(null, "Nothing");
    public override string ToString() => Label;
}

/// <summary>A comment kind the editor offers for a new comment (BRD.12).</summary>
public sealed record CommentKindChoice(CommentKind Kind, string Label)
{
    public override string ToString() => Label;
}

/// <summary>
/// The planning parts of the task editor (ideas wave BRD): the checklist, Repeats, task labels, the estimate, Blocked and Waiting
/// on, and the comment thread with mentions (saved at once, not with the task).
/// </summary>
public partial class TaskEditorViewModel
{
    public const string NotBlocked = "Not blocked";

    public ObservableCollection<ChecklistRow> Checklist { get; } = new();
    [ObservableProperty] private string _newChecklistText = string.Empty;
    public string? ChecklistProgress => TaskChecklist.ProgressText(Checklist.Select(r => new ChecklistItem(r.Text, r.IsDone)).ToList());

    public IReadOnlyList<RepeatChoice> RepeatChoices { get; } = TaskRepeat.Choices.Select(m => new RepeatChoice(m, TaskRepeat.Text(m))).ToList();
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(RepeatHint), nameof(HasRepeatHint))] private RepeatChoice? _selectedRepeat;
    public bool HasRepeatHint => SelectedRepeat?.Months is > 0;
    public string? RepeatHint => SelectedRepeat?.Months is { } months and > 0
        ? TaskRepeat.NextCardText(HasDate, StartDate?.Date ?? DateTime.Today, months, AssignedUser?.DisplayName)
        : null;

    public ObservableCollection<LabelToggle> LabelToggles { get; } = new();
    public bool HasLabelToggles => LabelToggles.Count > 0;

    [ObservableProperty] private string _estimateText = string.Empty;

    public IReadOnlyList<string> BlockedChoices { get; } = new[] { NotBlocked }.Concat(BlockedReasons.All).ToList();
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsBlocked))] private string _selectedBlocked = NotBlocked;
    [ObservableProperty] private string? _blockedNote;
    public bool IsBlocked => SelectedBlocked != NotBlocked;

    public ObservableCollection<WaitingChoice> WaitingChoices { get; } = new() { WaitingChoice.None };
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(WaitingHint))] private WaitingChoice _selectedWaiting = WaitingChoice.None;
    public string? WaitingHint => SelectedWaiting.TaskId is null ? null
        : "This task stays undated, and out of the Needs planning tray, until that task is completed.";

    private void InitPlan()
    {
        foreach (var item in _task.ChecklistItems) AddChecklistRow(new ChecklistRow(item.Text, item.IsDone));
        Checklist.CollectionChanged += (_, _) => PlanChanged();
        SelectedRepeat = RepeatChoices.FirstOrDefault(c => c.Months == _task.RepeatMonths) ?? RepeatChoices[0];
        EstimateText = _task.EstimateHours?.ToString("0.##", CultureInfo.CurrentCulture) ?? string.Empty;
        SelectedBlocked = _task.BlockedReason is { } reason && BlockedReasons.All.Contains(reason) ? reason : NotBlocked;
        BlockedNote = _task.BlockedNote;
        FillLabels(_task.LabelNames);
        Attempt(() =>
        {
            if (SelectedColumn is { } column)
                foreach (var other in CalendarTaskRepository.GetOpenBoardTasks(column.BoardId).Where(t => t.Id != _task.Id))
                    WaitingChoices.Add(new WaitingChoice(other.Id, other.Name));
            if (_task.WaitingOnTaskId is { } id && WaitingChoices.All(c => c.TaskId != id))
                WaitingChoices.Add(new WaitingChoice(id, _task.WaitingOnName ?? "Another task"));
        });
        SelectedWaiting = WaitingChoices.FirstOrDefault(c => c.TaskId == _task.WaitingOnTaskId) ?? WaitingChoice.None;
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SelectedColumn)) FillLabels(LabelToggles.Where(l => l.IsOn).Select(l => l.Name).ToList());
            if (e.PropertyName is nameof(HasDate) or nameof(StartDate) or nameof(AssignedUser)) OnPropertyChanged(nameof(RepeatHint));
            if (e.PropertyName is nameof(SelectedRepeat) or nameof(EstimateText) or nameof(SelectedBlocked) or nameof(BlockedNote)
                or nameof(SelectedWaiting)) PlanChanged();
        };
        LoadComments();
        RefreshPacking();
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(SelectedKind) or nameof(StartDate)) RefreshPacking();
        };
    }

    // ------------------------------------------------------------------ visit packing list (BRD.04, shared block #14)

    public ObservableCollection<Models.Planning.PackingLine> PackingLines { get; } = new();
    [ObservableProperty] private string _packingSummary = string.Empty;

    /// <summary>The kits and instruments for the ticked units' modalities on the visit day; read again with Refresh.</summary>
    [RelayCommand]
    private void RefreshPacking()
    {
        PackingLines.Clear();
        if (!IsVisit) return;
        var modalities = VisitUnits.Where(u => u.IsChecked)
            .Select(u => _units.FirstOrDefault(x => x.id == u.UnitId)?.Modality).ToList();
        var day = HasDate ? StartDate?.Date ?? DateTime.Today : DateTime.Today;
        Attempt(() =>
        {
            foreach (var line in Models.Planning.VisitPackingList.Read(modalities, day, CurrentUser.UserId)) PackingLines.Add(line);
        });
        PackingSummary = modalities.Count == 0 ? "Tick the units to test to see what to pack." : Models.Planning.VisitPackingList.Summary(PackingLines);
    }

    private void PlanChanged()
    {
        OnPropertyChanged(nameof(ChecklistProgress));
        if (_ready) IsDirty = true;
    }

    /// <summary>The labels the chosen column's board defines, with the task's own ticked (a label the board dropped stays).</summary>
    private void FillLabels(IReadOnlyCollection<string> on)
    {
        IReadOnlyList<TagDefinition> defined = TaskLabels.StarterLabels;
        Attempt(() =>
        {
            if (SelectedColumn is { } column) defined = TaskLabels.ForBoard(TaskBoardManager.GetBoard(column.BoardId)?.Labels);
        });
        var names = defined.Select(d => d.Name).Concat(on).Distinct(StringComparer.CurrentCultureIgnoreCase);
        LabelToggles.Clear();
        foreach (var name in names)
        {
            var toggle = new LabelToggle(name, TagPalette.ToneOf(defined, name), on.Contains(name, StringComparer.CurrentCultureIgnoreCase));
            toggle.PropertyChanged += (_, _) => PlanChanged();
            LabelToggles.Add(toggle);
        }

        OnPropertyChanged(nameof(HasLabelToggles));
    }

    private void AddChecklistRow(ChecklistRow row)
    {
        row.PropertyChanged += (_, _) => PlanChanged();
        Checklist.Add(row);
    }

    [RelayCommand]
    private void AddChecklistItem()
    {
        var text = NewChecklistText?.Trim();
        if (string.IsNullOrEmpty(text) || Checklist.Count >= TaskChecklist.MaxItems) return;
        AddChecklistRow(new ChecklistRow(text, false));
        NewChecklistText = string.Empty;
    }

    [RelayCommand]
    private void RemoveChecklistItem(ChecklistRow? row)
    {
        if (row is not null) Checklist.Remove(row);
    }

    /// <summary>Copies the planning parts into the task; a sentence when something typed is wrong.</summary>
    private string? ApplyPlan()
    {
        double? estimate = null;
        if (!string.IsNullOrWhiteSpace(EstimateText))
        {
            if (!double.TryParse(EstimateText.Trim(), NumberStyles.Float, CultureInfo.CurrentCulture, out var hours) || hours is <= 0 or > 999)
                return "The estimate is a number of hours from 0.25 to 999, or empty for none.";
            estimate = Math.Round(hours, 2);
        }

        if (SelectedWaiting.TaskId is not null && HasDate)
            return "A task that waits on another can't have a date yet. Clear the date, or choose Nothing under Waiting on.";

        _task.Checklist = TaskChecklist.Format(Checklist.Select(r => new ChecklistItem(r.Text, r.IsDone)));
        _task.RepeatMonths = SelectedRepeat?.Months;
        _task.Labels = string.Join(";", LabelToggles.Where(l => l.IsOn).Select(l => l.Name));
        _task.EstimateHours = estimate;
        _task.BlockedReason = IsBlocked ? SelectedBlocked : null;
        _task.BlockedNote = IsBlocked ? BlockedNote.NullIfBlank() : null;
        _task.WaitingOnTaskId = SelectedWaiting.TaskId;
        _task.WaitingOnName = SelectedWaiting.TaskId is null ? null : SelectedWaiting.Label;
        return null;
    }

    /// <summary>
    /// The fields on screen as a task for Save as Template (BRD.03): name, kind, description, checklist, estimate and labels;
    /// null when the name is empty. The open task itself is not changed.
    /// </summary>
    public CalendarTask? TemplateDraft()
    {
        if (string.IsNullOrWhiteSpace(Name)) return null;
        double? estimate = double.TryParse(EstimateText?.Trim(), NumberStyles.Float, CultureInfo.CurrentCulture, out var hours) && hours > 0 ? hours : null;
        return new CalendarTask
        {
            Name = Name.Trim(),
            Kind = Kind,
            Description = Description,
            Checklist = TaskChecklist.Format(Checklist.Select(r => new ChecklistItem(r.Text, false))),
            EstimateHours = estimate,
            Labels = string.Join(";", LabelToggles.Where(l => l.IsOn).Select(l => l.Name)).NullIfBlank()
        };
    }

    // ------------------------------------------------------------------ comments (BRD.12)

    public ObservableCollection<RecordComment> Comments { get; } = new();
    public bool HasComments => Comments.Count > 0;
    public bool CanComment => !IsNew && ClientAccess.CanEdit(CurrentUser);

    public IReadOnlyList<CommentKindChoice> CommentKinds { get; } = new[]
    {
        new CommentKindChoice(CommentKind.Comment, "Comment"), new CommentKindChoice(CommentKind.Pinned, "Pinned note"),
        new CommentKindChoice(CommentKind.Private, "Private note"),
    };

    [ObservableProperty] private CommentKindChoice? _selectedCommentKind;
    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(PostCommentCommand))] private string _newComment = string.Empty;
    [ObservableProperty] private string? _commentError;

    /// <summary>The people a comment can mention; picking one adds "@Name " to the comment.</summary>
    public IReadOnlyList<string> MentionChoices => Users.Select(u => u.DisplayName).Where(n => !string.IsNullOrWhiteSpace(n)).ToList();

    [ObservableProperty] private string? _selectedMention;

    partial void OnSelectedMentionChanged(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return;
        NewComment = (NewComment.Length == 0 || NewComment.EndsWith(' ') ? NewComment : NewComment + " ") + "@" + value + " ";
        SelectedMention = null;
    }

    private void LoadComments()
    {
        SelectedCommentKind = CommentKinds[0];
        if (IsNew) return;
        Attempt(() =>
        {
            Comments.Clear();
            foreach (var comment in RecordComments.Get(TaskLabels.Entity, _task.Id, CurrentUser.UserId)) Comments.Add(comment);
        });
        OnPropertyChanged(nameof(HasComments));
    }

    private bool CanPostComment() => CanComment && !string.IsNullOrWhiteSpace(NewComment);

    /// <summary>Posts the comment at once (it is not part of Save); people it mentions see it in their notifications.</summary>
    [RelayCommand(CanExecute = nameof(CanPostComment))]
    private void PostComment()
    {
        CommentError = Attempt(() => RecordComments.Add(TaskLabels.Entity, _task.Id, SelectedCommentKind?.Kind ?? CommentKind.Comment, NewComment, CurrentUser),
            "Could not post the comment.");
        if (CommentError is not null) return;
        NewComment = string.Empty;
        LoadComments();
    }

    [RelayCommand]
    private void DeleteComment(RecordComment? comment)
    {
        if (comment is null) return;
        CommentError = Attempt(() => RecordComments.Delete(comment.Id, CurrentUser), "Could not delete the comment.");
        if (CommentError is null) LoadComments();
    }
}
