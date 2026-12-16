using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lucide.Avalonia;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Boards;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>A selectable time of day in the task editor ("9:00 AM").</summary>
public sealed record TimeOption(TimeSpan Value)
{
    public string Label => DateTime.Today.Add(Value).ToString("h:mm tt", CultureInfo.CurrentCulture);
    public override string ToString() => Label;
}

/// <summary>A board column the task can sit in, named with its board ("Practice · To do").</summary>
public sealed record BoardColumnChoice(int Id, int BoardId, string Label, BoardColumnType Type)
{
    public override string ToString() => Label;
}

/// <summary>Something a task can be linked to (a site, a unit, a follow-up); a null <see cref="Id"/> is "None".</summary>
public sealed record LinkChoice(int? Id, string Label)
{
    public static LinkChoice None { get; } = new(null, "None");
    public override string ToString() => Label;
}

/// <summary>Create/edit form for a calendar task: its text, when (or no date yet), who, its board column and its links.</summary>
public partial class TaskEditorViewModel : PageViewModel
{
    private const long MaxAttachmentBytes = 10 * 1024 * 1024;
    private static readonly TimeSpan DefaultDuration = TimeSpan.FromHours(1);

    /// <summary>Null only after sign-out; treated as a non-admin with no id.</summary>
    private static User CurrentUser => GlobalConfig.currentUser ?? new User();

    private readonly CalendarTask _task;

    /// <summary>The task in the list or on the board when editing one; <see cref="_task"/> is a copy of it, written back after the save succeeded.</summary>
    private readonly CalendarTask? _live;
    private readonly DialogManager _dialogManager;
    private readonly List<int> _removedAttachmentIds = new();
    private bool _adjustingEnd;

    [ObservableProperty] private string _name = string.Empty;
    [ObservableProperty] private string? _description;
    [ObservableProperty] private string? _notes;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowTimes))]
    private bool _isAllDay;

    /// <summary>False for a task with no date yet: it sits on its board only, and the When fields are hidden.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowTimes))]
    private bool _hasDate = true;

    /// <summary>The board column the task sits in. Changing it on an existing task moves its card when the task is saved.</summary>
    [ObservableProperty] private BoardColumnChoice? _selectedColumn;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanOpenInWorkspace))] private LinkChoice _selectedSite = LinkChoice.None;
    [ObservableProperty] private LinkChoice _selectedUnit = LinkChoice.None;
    [ObservableProperty] private LinkChoice _selectedFollowUp = LinkChoice.None;

    [ObservableProperty] private DateTime? _startDate;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(StartTimeOption))] private TimeSpan? _startTime;
    [ObservableProperty] private DateTime? _endDate;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(EndTimeOption))] private TimeSpan? _endTime;
    [ObservableProperty] private User? _assignedUser;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasErrorMessage))]
    private string? _errorMessage;

    // Per-field messages (<Field>Error): the footer message repeated under the field it is about; cleared when the field changes.
    [ObservableProperty] private string? _nameError;
    [ObservableProperty] private string? _assignedUserError;

    partial void OnNameChanged(string value) => NameError = null;
    partial void OnAssignedUserChanged(User? value) => AssignedUserError = null;

    /// <summary>Start of the saved task, so the dashboard can jump to its day after saving.</summary>
    public DateTime? SavedStartAt { get; private set; }

    /// <summary>Id of the saved task, so the dashboard can select it after saving.</summary>
    public int? SavedTaskId { get; private set; }

    public bool IsNew { get; }

    /// <summary>The id of the task being edited (0 for a new one).</summary>
    public int TaskId => _task.Id;

    /// <summary>
    /// True for a "Test due" task (one the Dashboard's Schedule button starts, or one of those being edited): its name cannot
    /// be changed, because the name is what marks the unit's test as scheduled.
    /// </summary>
    public bool IsNameLocked { get; }

    /// <summary>Why the name cannot be changed, shown under it when <see cref="IsNameLocked"/>.</summary>
    public string NameLockedHint => "The name ties this task to the unit's test, so it can't be changed.";
    public string Title => IsNew ? "New task" : "Edit task";
    public string Subtitle => IsNew ? "Schedule work for yourself or the team." : "Change the details, time or assignee.";
    public string SaveText => IsNew ? "Add task" : "Save changes";
    public LucideIconKind SaveIcon => IsNew ? LucideIconKind.Plus : LucideIconKind.Save;
    public bool ShowTimes => HasDate && !IsAllDay;

    /// <summary>
    /// False when the signed-in account may not change this task (a physicist looking at someone else's card on a
    /// shared board): the form is shown but not saved.
    /// </summary>
    public bool CanSave { get; }
    public string ReadOnlyHint => "Only the assignee or an administrator can change this task.";

    /// <summary>
    /// Set by a host that deletes tasks itself (the Boards page): the dialog then offers Delete Task… to an
    /// administrator, closes with <see cref="DeleteRequested"/> set, and the host asks for confirmation and deletes.
    /// </summary>
    public bool AllowDelete { get; init; }

    public bool CanDelete => AllowDelete && !IsNew && CurrentUser.IsAdministrator;

    /// <summary>True when the dialog was closed by Delete Task…: nothing was saved, and the host is to delete the task.</summary>
    public bool DeleteRequested { get; private set; }

    [RelayCommand]
    private void RequestDelete()
    {
        if (!CanDelete) return;
        DeleteRequested = true;
        CloseEditor(saved: true);
    }

    /// <summary>Set when the editor is shown in the page's side sheet (Boards) instead of as a dialog.</summary>
    public SideSheetState<TaskEditorViewModel>? Sheet { get; init; }

    /// <summary>A field changed since the editor opened: closing the side sheet asks first.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanOpenInWorkspace), nameof(HasWork))]
    [NotifyCanExecuteChangedFor(nameof(OpenInWorkspaceCommand), nameof(StartWorkCommand))]
    private bool _isDirty;

    private bool _ready;

    private static readonly HashSet<string> EditableFields = new(StringComparer.Ordinal)
    {
        nameof(Name), nameof(Description), nameof(Notes), nameof(IsAllDay), nameof(HasDate), nameof(SelectedColumn),
        nameof(SelectedSite), nameof(SelectedUnit), nameof(SelectedFollowUp), nameof(StartDate), nameof(StartTime),
        nameof(EndDate), nameof(EndTime), nameof(AssignedUser),
    };

    protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (!_ready || e.PropertyName is not { } name) return;
        if (EditableFields.Contains(name)) IsDirty = true;
        if (!_adjustingEnd && !_loadingLinks && BookingFields.Contains(name)) ShowBookingWarnings();
    }

    /// <summary>The side sheet's title: the task's name once it has one.</summary>
    public string SheetTitle => IsNew ? "New task" : _task.Name;

    /// <summary>
    /// "Open in Site Workspace" (Boards side sheet, BRD-04): shown when the task is linked to a site or unit and the shell
    /// listens; it waits for Save or Cancel while a field has changed, so no edit is left behind.
    /// </summary>
    public bool CanOpenInWorkspace => SiteWorkspaceNavigator.IsAvailable && SelectedSite?.Id is not null && !IsNew;

    /// <summary>Opens the linked unit (or site) in the Site Workspace, with a return chip back to Boards.</summary>
    [RelayCommand(CanExecute = nameof(CanOpenWorkspaceNow))]
    private void OpenInWorkspace()
    {
        if (SelectedSite?.Id is not { } siteId) return;
        var request = SelectedUnit?.Id is { } unitId ? SiteWorkspaceRequest.Unit(siteId, unitId) : SiteWorkspaceRequest.Site(siteId);
        SiteWorkspaceNavigator.Open(request with { ReturnLabel = $"Boards · {_task.Name}", BoardTaskId = _task.Id });
    }

    private bool CanOpenWorkspaceNow() => !IsDirty;

    public List<BoardColumnChoice> ColumnChoices { get; } = new();
    public bool HasColumnChoices => ColumnChoices.Count > 0;
    public BulkObservableCollection<LinkChoice> SiteChoices { get; } = new();
    public BulkObservableCollection<LinkChoice> UnitChoices { get; } = new();
    public BulkObservableCollection<LinkChoice> FollowUpChoices { get; } = new();

    /// <summary>What happened to an existing task, newest first, from the audit trail.</summary>
    public List<string> History { get; } = new();
    public bool HasHistory => History.Count > 0;

    private List<Units> _units = new();
    private bool _loadingLinks;
    public bool HasErrorMessage => !string.IsNullOrEmpty(ErrorMessage);
    public bool HasAttachments => Attachments.Count > 0;

    /// <summary>Only admins can assign a task to someone else; everyone else can only assign to themselves.</summary>
    public bool CanChangeAssignee { get; }
    public string AssigneeHint => CanChangeAssignee ? string.Empty : "Tasks you add are assigned to you.";

    public ObservableCollection<User> Users { get; }
    public ObservableCollection<TaskAttachment> Attachments { get; }

    /// <summary>Times of day in 15-minute steps (plus the task's own time if it is off that grid).</summary>
    public ObservableCollection<TimeOption> TimeOptions { get; }

    public TimeOption? StartTimeOption
    {
        get => StartTime is { } t ? TimeOptions.FirstOrDefault(o => o.Value == t) : null;
        set => StartTime = value?.Value;
    }

    public TimeOption? EndTimeOption
    {
        get => EndTime is { } t ? TimeOptions.FirstOrDefault(o => o.Value == t) : null;
        set => EndTime = value?.Value;
    }

    /// <summary>
    /// <paramref name="task"/> edits an existing task; null adds a new one. <paramref name="draft"/> (only with a null
    /// <paramref name="task"/>) pre-fills the new task's fields, e.g. the Dashboard's Schedule button; nothing is saved
    /// until Add task.
    /// </summary>
    public TaskEditorViewModel(CalendarTask? task, DateTime defaultDay, DialogManager dialogManager, CalendarTask? draft = null)
        : this(task, defaultDay, dialogManager, draft, 0, false)
    {
    }

    /// <summary>
    /// As the shorter constructor, for the Boards page: a new task starts in <paramref name="newTaskColumnId"/> (0 = the
    /// default board's first To do column) and, with <paramref name="startUndated"/>, with no date.
    /// </summary>
    public TaskEditorViewModel(CalendarTask? task, DateTime defaultDay, DialogManager dialogManager, CalendarTask? draft,
        int newTaskColumnId, bool startUndated)
    {
        _dialogManager = dialogManager;
        IsNew = task is null;
        IsNameLocked = (task ?? draft)?.Name?.StartsWith(Olympus_2.Models.Testing.DueItem.TaskNamePrefix, StringComparison.Ordinal) == true;

        var currentUser = CurrentUser;
        CanChangeAssignee = currentUser.IsAdministrator;

        var baseDay = defaultDay.Date;
        var usualStart = AccountPreferences.Work().StartOn(baseDay);   // Settings › Work defaults (SET.09)
        _live = task;
        _task = task is null ? draft ?? new CalendarTask
        {
            StartAt = usualStart,
            EndAt = usualStart.AddHours(1),
            AssignedUserId = currentUser.UserId ?? 0,
        } : new CalendarTask(task);
        if (!_task.IsScheduled)
        {
            // A task with no date holds no dates worth showing: the When fields start at the default hour, ready
            // for "On the Schedule" to be ticked.
            _task.StartAt = usualStart;
            _task.EndAt = usualStart.AddHours(1);
        }

        var users = CanChangeAssignee ? CalendarTaskRepository.GetUsers() : new List<User> { currentUser };
        if (users.All(u => u.UserId != _task.AssignedUserId) && !IsNew)
        {
            // Keep the current assignee selectable even if their account no longer qualifies.
            users.Add(new User { UserId = _task.AssignedUserId, FirstName = _task.AssignedUserName });
        }
        Users = new ObservableCollection<User>(users);
        Attachments = new ObservableCollection<TaskAttachment>(
            IsNew ? Enumerable.Empty<TaskAttachment>() : CalendarTaskRepository.GetAttachments(_task.Id));
        Attachments.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasAttachments));

        TimeOptions = new ObservableCollection<TimeOption>(
            Enumerable.Range(0, 96).Select(i => new TimeOption(TimeSpan.FromMinutes(15 * i))));
        AddTimeOption(_task.StartAt.TimeOfDay);
        AddTimeOption(_task.EndAt.TimeOfDay);

        Name = _task.Name;
        Description = _task.Description;
        Notes = _task.Notes;

        var allDay = (!IsNew || draft is not null) && _task.StartAt.TimeOfDay == TimeSpan.Zero && _task.EndAt.TimeOfDay == TimeSpan.Zero
                     && _task.EndAt > _task.StartAt;
        _adjustingEnd = true;
        IsAllDay = allDay;
        StartDate = _task.StartAt.Date;
        StartTime = _task.StartAt.TimeOfDay;
        EndDate = allDay ? _task.EndAt.Date.AddDays(-1) : _task.EndAt.Date;
        EndTime = allDay ? TimeSpan.FromHours(10) : _task.EndAt.TimeOfDay;
        _adjustingEnd = false;

        AssignedUser = Users.FirstOrDefault(u => u.UserId == _task.AssignedUserId);

        CanSave = IsNew || BoardRules.CanChange(currentUser, _task.AssignedUserId);
        HasDate = IsNew && draft is null ? !startUndated : _task.IsScheduled;
        LoadBoardsAndLinks(newTaskColumnId);
        InitKind();
        InitPlan();
        Attachments.CollectionChanged += (_, _) => IsDirty = true;
        InitBooking();
        _ready = true;
    }

    /// <summary>Fills the column and link choices and, for an existing task, its history. A failed read leaves them empty.</summary>
    private void LoadBoardsAndLinks(int newTaskColumnId)
    {
        _loadingLinks = true;
        Attempt(() =>
        {
            foreach (var board in TaskBoardManager.GetBoards())
            foreach (var column in board.Columns)
                // A new task never starts in a Done column; an existing one may be moved there (that completes it).
                if (!IsNew || column.Type != BoardColumnType.Done)
                    ColumnChoices.Add(new BoardColumnChoice(column.Id, board.Id, $"{board.Name} · {column.Name}", column.Type));
            var wanted = IsNew ? (_task.ColumnId != 0 ? _task.ColumnId : newTaskColumnId) : _task.ColumnId;
            SelectedColumn = ColumnChoices.FirstOrDefault(c => c.Id == wanted) ?? (IsNew ? ColumnChoices.FirstOrDefault() : null);

            var sites = EquipmentManager.GetSites().Where(s => s.SiteID is not null).OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            _units = EquipmentManager.GetUnits().Where(u => u.id is not null).ToList();
            SiteChoices.ReplaceAll(new[] { LinkChoice.None }.Concat(sites.Select(s => new LinkChoice(s.SiteID, s.Name ?? "Site"))));
            var unit = _units.FirstOrDefault(u => u.id == _task.UnitId);
            SelectedSite = SiteChoices.FirstOrDefault(c => c.Id == (_task.SiteId ?? unit?.SiteID)) ?? LinkChoice.None;
            FillUnits();
            SelectedUnit = UnitChoices.FirstOrDefault(c => c.Id == _task.UnitId) ?? LinkChoice.None;
            FillFollowUps();
            SelectedFollowUp = FollowUpChoices.FirstOrDefault(c => c.Id == _task.FollowUpId) ?? LinkChoice.None;

            if (!IsNew)
                History.AddRange(AuditTrail.For(CalendarTaskRepository.Entity, _task.Id.ToString(CultureInfo.InvariantCulture)).Take(25)
                    .Select(e => $"{e.At.ToLocalTime():d MMM yyyy} · {e.UserName} · {e.Summary}"));
        }, "Could not read the boards and links.");
        _loadingLinks = false;
    }

    /// <summary>The units of the chosen site (every unit when no site is chosen), each as "make model · S/N".</summary>
    private void FillUnits()
    {
        var units = _units.Where(u => SelectedSite.Id is null || u.SiteID == SelectedSite.Id)
            .OrderBy(u => ExportService.UnitLabel(u), StringComparer.CurrentCultureIgnoreCase).ThenBy(u => u.SerialNumber)
            .Select(u => new LinkChoice(u.id, string.IsNullOrWhiteSpace(u.SerialNumber)
                ? ExportService.UnitLabel(u)
                : $"{ExportService.UnitLabel(u)} · S/N {u.SerialNumber}"));
        UnitChoices.ReplaceAll(new[] { LinkChoice.None }.Concat(units));
    }

    /// <summary>The chosen unit's open follow-ups (plus the task's own follow-up, even when it is resolved).</summary>
    private void FillFollowUps()
    {
        var choices = new List<LinkChoice> { LinkChoice.None };
        if (SelectedUnit.Id is { } unitId)
            choices.AddRange(TestIssues.Get(unitId, includeResolved: true)
                .Where(i => i.IsOpen || i.Id == _task.FollowUpId)
                .Select(i => new LinkChoice(i.Id, $"{i.TestName} · {i.Severity}")));
        FollowUpChoices.ReplaceAll(choices);
    }

    partial void OnSelectedSiteChanged(LinkChoice value)
    {
        if (_loadingLinks || value is null) return;
        var keep = SelectedUnit?.Id;
        _loadingLinks = true;
        Attempt(FillUnits);
        SelectedUnit = UnitChoices.FirstOrDefault(c => c.Id == keep && keep is not null) ?? LinkChoice.None;
        Attempt(FillFollowUps);
        RefreshSkillSuggestion();
        SelectedFollowUp = LinkChoice.None;
        _loadingLinks = false;
        _visitUnitIds = null;   // another site: its due units are ticked
        FillVisitUnits();
    }

    partial void OnSelectedUnitChanged(LinkChoice value)
    {
        if (_loadingLinks || value is null) return;
        _loadingLinks = true;
        Attempt(FillFollowUps);
        RefreshSkillSuggestion();
        SelectedFollowUp = LinkChoice.None;
        _loadingLinks = false;
    }

    private void AddTimeOption(TimeSpan time)
    {
        if (TimeOptions.Any(o => o.Value == time)) return;
        var index = TimeOptions.TakeWhile(o => o.Value < time).Count();
        TimeOptions.Insert(index, new TimeOption(time));
    }

    // Moving the start keeps the task's length, so the end never ends up before the start.
    partial void OnStartDateChanging(DateTime? oldValue, DateTime? newValue) => ShiftEnd(oldValue, StartTime, newValue, StartTime);
    partial void OnStartTimeChanging(TimeSpan? oldValue, TimeSpan? newValue) => ShiftEnd(StartDate, oldValue, StartDate, newValue);

    private void ShiftEnd(DateTime? oldDate, TimeSpan? oldTime, DateTime? newDate, TimeSpan? newTime)
    {
        if (_adjustingEnd || oldDate is null || newDate is null || EndDate is null) return;

        _adjustingEnd = true;
        try
        {
            if (IsAllDay || oldTime is null || newTime is null || EndTime is null)
            {
                var days = (EndDate.Value.Date - oldDate.Value.Date).Days;
                EndDate = newDate.Value.Date.AddDays(Math.Max(0, days));
                return;
            }

            var oldStart = oldDate.Value.Date + oldTime.Value;
            var oldEnd = EndDate.Value.Date + EndTime.Value;
            var length = oldEnd > oldStart ? oldEnd - oldStart : DefaultDuration;
            var newEnd = newDate.Value.Date + newTime.Value + length;
            AddTimeOption(newEnd.TimeOfDay);
            EndDate = newEnd.Date;
            EndTime = newEnd.TimeOfDay;
        }
        finally
        {
            _adjustingEnd = false;
        }
    }

    /// <summary>Q5: an image pasted from the clipboard becomes a picture of the task (the same 10 MB limit as a picked one).</summary>
    [RelayCommand]
    private void PasteImage(PastedImage? image)
    {
        if (image is null) return;
        if (image.Png.LongLength > MaxAttachmentBytes)
        {
            ErrorMessage = $"Skipped: {image.FileName} (over 10 MB)";
            return;
        }

        var attachment = new TaskAttachment { FileName = image.FileName, ContentType = "image/png", Data = image.Png, AddedAt = DateTime.Now };
        attachment.LoadThumbnail();
        Attachments.Add(attachment);
        ErrorMessage = null;
    }

    [RelayCommand]
    private async Task AddImage(TopLevel? topLevel)
    {
        if (topLevel is null) return;

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Attach images",
            FileTypeFilter = new[] { FilePickerFileTypes.ImageAll },
            AllowMultiple = true
        });

        var skipped = new List<string>();
        foreach (var file in files)
        {
            try
            {
                var path = file.Path.LocalPath;
                var info = new FileInfo(path);
                if (info.Length > MaxAttachmentBytes)
                {
                    skipped.Add($"{info.Name} (over 10 MB)");
                    continue;
                }

                var attachment = new TaskAttachment
                {
                    FileName = info.Name,
                    ContentType = ContentTypeFor(info.Extension),
                    Data = await File.ReadAllBytesAsync(path),
                    AddedAt = DateTime.Now,
                };
                attachment.LoadThumbnail();
                Attachments.Add(attachment);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                skipped.Add($"{file.Name} ({e.Message})");
            }
        }

        ErrorMessage = skipped.Count > 0 ? $"Skipped: {string.Join(", ", skipped)}" : null;
    }

    [RelayCommand]
    private void RemoveAttachment(TaskAttachment? attachment)
    {
        if (attachment is null) return;

        Attachments.Remove(attachment);
        if (attachment.Id != 0)
        {
            _removedAttachmentIds.Add(attachment.Id); // Deleted from the database on Save.
        }
    }

    [RelayCommand]
    private void Save()
    {
        ErrorMessage = NameError = AssignedUserError = null;

        if (string.IsNullOrWhiteSpace(Name) && IsNew && SuggestedName() is { } suggested) Name = suggested;
        if (string.IsNullOrWhiteSpace(Name))
        {
            // A new visit takes its name from its site (SuggestedName), so the site is what it lacks.
            if (IsNew && Kind == TaskKind.Visit && SelectedSite?.Id is null) ErrorMessage = "Choose the site to visit.";
            else ErrorMessage = NameError = "Give the task a name.";
            return;
        }

        if (AssignedUser?.UserId is null)
        {
            ErrorMessage = AssignedUserError = "Choose who this task is assigned to.";
            return;
        }

        if (!CanSave)
        {
            ErrorMessage = ReadOnlyHint;
            return;
        }

        if (HasDate && (StartDate is null || EndDate is null || (!IsAllDay && (StartTime is null || EndTime is null))))
        {
            ErrorMessage = IsAllDay ? "Choose the first and last day." : "Enter both a start and an end date and time.";
            return;
        }

        DateTime start, end;
        if (!HasDate)
        {
            start = end = DateTime.Now;   // not read: a task with no date is on no calendar
        }
        else if (IsAllDay)
        {
            start = StartDate!.Value.Date;
            end = EndDate!.Value.Date.AddDays(1);
            if (end <= start)
            {
                ErrorMessage = "The last day can't be before the first day.";
                return;
            }
        }
        else
        {
            start = StartDate!.Value.Date + StartTime!.Value;
            end = EndDate!.Value.Date + EndTime!.Value;
            if (end <= start)
            {
                ErrorMessage = "The end must be after the start.";
                return;
            }
        }

        ShowBookingWarnings();
        if (Booking.Stops())
        {
            ErrorMessage = Planning.BookingCheck.SaveAgain;
            return;
        }

        _task.Name = Name.Trim();
        _task.Description = Description.NullIfBlank();
        _task.Notes = Notes.NullIfBlank();
        _task.StartAt = start;
        _task.EndAt = end;
        _task.AssignedUserId = AssignedUser.UserId.Value;
        _task.IsScheduled = HasDate;
        _task.UnitId = SelectedUnit?.Id;
        // A unit already says which site it is at; the site link is for a task about a site and no one unit.
        _task.SiteId = _task.UnitId is null ? SelectedSite?.Id : null;
        _task.FollowUpId = _task.UnitId is null ? null : SelectedFollowUp?.Id;
        if (ApplyPlan() is { } planProblem)
        {
            ErrorMessage = planProblem;
            return;
        }

        if (ApplyKind() is { } kindProblem)
        {
            ErrorMessage = kindProblem;
            return;
        }

        var columnBefore = _task.ColumnId;
        if (IsNew && SelectedColumn is { } startColumn) _task.ColumnId = startColumn.Id;
        // A move the rules refuse is refused before anything is saved, so the dialog never half-saves.
        if (!IsNew && SelectedColumn is { } wanted && wanted.Id != columnBefore
            && BoardRules.PlanMove(CurrentUser, _task.AssignedUserId, _task.IsCompleted, _task.IsApproved, wanted.Type) is { Allowed: false } refused)
        {
            ErrorMessage = refused.Refusal;
            return;
        }

        var addedAttachments = Attachments.Where(a => a.Id == 0).ToList();
        ErrorMessage = Attempt(
            () => SavedTaskId = CalendarTaskRepository.SaveTask(_task, addedAttachments, _removedAttachmentIds, CurrentUser),
            "Could not save the task.");
        if (ErrorMessage is not null) return;

        // The task is saved: the one in the list now shows it, whatever happens to the card move below.
        _live?.CopyFrom(_task);

        if (!IsNew && SelectedColumn is { } column && column.Id != columnBefore)
        {
            CalendarTaskRepository.MoveResult? moved = null;
            ErrorMessage = Attempt(() => moved = CalendarTaskRepository.MoveTask(_task.Id, column.Id, -1, CurrentUser),
                "The task was saved, but its card could not be moved.");
            if (ErrorMessage is null && moved is { Moved: false }) ErrorMessage = $"The task was saved, but its card was not moved. {moved.Refusal}";
            if (ErrorMessage is not null) return;
        }

        SavedStartAt = HasDate ? start : null;
        IsDirty = false;
        CloseEditor(saved: true);
    }

    [RelayCommand]
    private void Cancel() => CloseEditor(saved: false);

    /// <summary>Closes the side sheet when the editor is in one, else the dialog.</summary>
    private void CloseEditor(bool saved)
    {
        if (Sheet is { } sheet) sheet.Close(saved);
        else if (saved) _dialogManager.Close(this, new CloseDialogOptions { Success = true });
        else _dialogManager.Close(this);
    }

    private static string ContentTypeFor(string extension) => extension.ToLowerInvariant() switch
    {
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".gif" => "image/gif",
        ".bmp" => "image/bmp",
        ".webp" => "image/webp",
        _ => "application/octet-stream",
    };
}
