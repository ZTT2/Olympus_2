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
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>A selectable time of day in the task editor ("9:00 AM").</summary>
public sealed record TimeOption(TimeSpan Value)
{
    public string Label => DateTime.Today.Add(Value).ToString("h:mm tt", CultureInfo.CurrentCulture);
    public override string ToString() => Label;
}

/// <summary>Create/edit form for a calendar task.</summary>
public partial class TaskEditorViewModel : PageViewModel
{
    private const long MaxAttachmentBytes = 10 * 1024 * 1024;
    private static readonly TimeSpan DefaultDuration = TimeSpan.FromHours(1);

    /// <summary>Null only after sign-out; treated as a non-admin with no id.</summary>
    private static User CurrentUser => GlobalConfig.currentUser ?? new User();

    private readonly CalendarTask _task;
    private readonly DialogManager _dialogManager;
    private readonly List<int> _removedAttachmentIds = new();
    private bool _adjustingEnd;

    [ObservableProperty] private string _name = string.Empty;
    [ObservableProperty] private string? _description;
    [ObservableProperty] private string? _notes;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowTimes))]
    private bool _isAllDay;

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
    public bool ShowTimes => !IsAllDay;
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
    {
        _dialogManager = dialogManager;
        IsNew = task is null;
        IsNameLocked = (task ?? draft)?.Name?.StartsWith(Olympus_2.Models.Testing.DueItem.TaskNamePrefix, StringComparison.Ordinal) == true;

        var currentUser = CurrentUser;
        CanChangeAssignee = currentUser.IsAdministrator;

        var baseDay = defaultDay.Date;
        _task = task ?? draft ?? new CalendarTask
        {
            StartAt = baseDay.AddHours(9),
            EndAt = baseDay.AddHours(10),
            AssignedUserId = currentUser.UserId ?? 0,
        };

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

        if (string.IsNullOrWhiteSpace(Name))
        {
            ErrorMessage = NameError = "Give the task a name.";
            return;
        }

        if (AssignedUser?.UserId is null)
        {
            ErrorMessage = AssignedUserError = "Choose who this task is assigned to.";
            return;
        }

        if (StartDate is null || EndDate is null || (!IsAllDay && (StartTime is null || EndTime is null)))
        {
            ErrorMessage = IsAllDay ? "Choose the first and last day." : "Enter both a start and an end date and time.";
            return;
        }

        DateTime start, end;
        if (IsAllDay)
        {
            start = StartDate.Value.Date;
            end = EndDate.Value.Date.AddDays(1);
            if (end <= start)
            {
                ErrorMessage = "The last day can't be before the first day.";
                return;
            }
        }
        else
        {
            start = StartDate.Value.Date + StartTime!.Value;
            end = EndDate.Value.Date + EndTime!.Value;
            if (end <= start)
            {
                ErrorMessage = "The end must be after the start.";
                return;
            }
        }

        _task.Name = Name.Trim();
        _task.Description = NullIfBlank(Description);
        _task.Notes = NullIfBlank(Notes);
        _task.StartAt = start;
        _task.EndAt = end;
        _task.AssignedUserId = AssignedUser.UserId.Value;

        var addedAttachments = Attachments.Where(a => a.Id == 0).ToList();
        ErrorMessage = Attempt(
            () => SavedTaskId = CalendarTaskRepository.SaveTask(_task, addedAttachments, _removedAttachmentIds, CurrentUser),
            "Could not save the task.");
        if (ErrorMessage is not null) return;

        SavedStartAt = start;
        _dialogManager.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel()
    {
        _dialogManager.Close(this);
    }

    private static string? NullIfBlank(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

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
