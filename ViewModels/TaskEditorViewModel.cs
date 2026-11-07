using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>Create/edit form for a calendar task. Only admins open this dialog.</summary>
public partial class TaskEditorViewModel : PageViewModel
{
    private const long MaxAttachmentBytes = 10 * 1024 * 1024;

    /// <summary>Null only after sign-out; treated as a non-admin with no id.</summary>
    private static User CurrentUser => GlobalConfig.currentUser ?? new User();

    private readonly CalendarTask _task;
    private readonly DialogManager _dialogManager;
    private readonly List<int> _removedAttachmentIds = new();

    [ObservableProperty] private string _name = string.Empty;
    [ObservableProperty] private string? _description;
    [ObservableProperty] private string? _notes;
    [ObservableProperty] private DateTimeOffset? _startDate;
    [ObservableProperty] private TimeSpan? _startTime;
    [ObservableProperty] private DateTimeOffset? _endDate;
    [ObservableProperty] private TimeSpan? _endTime;
    [ObservableProperty] private User? _assignedUser;
    [ObservableProperty] private string? _errorMessage;

    /// <summary>Start of the saved task, so the dashboard can jump to its day after saving.</summary>
    public DateTime? SavedStartAt { get; private set; }

    public bool IsNew { get; }
    public string Title => IsNew ? "New Task" : "Edit Task";

    /// <summary>Only admins can assign a task to someone else; everyone else can only assign to themselves.</summary>
    public bool CanChangeAssignee { get; }

    public ObservableCollection<User> Users { get; }
    public ObservableCollection<TaskAttachment> Attachments { get; }

    public TaskEditorViewModel(CalendarTask? task, DateTime defaultDay, DialogManager dialogManager)
    {
        _dialogManager = dialogManager;
        IsNew = task is null;

        var currentUser = CurrentUser;
        CanChangeAssignee = currentUser.IsAdministrator;

        var baseDay = defaultDay.Date;
        _task = task ?? new CalendarTask
        {
            StartAt = baseDay.AddHours(9),
            EndAt = baseDay.AddHours(10),
            AssignedUserId = currentUser.UserId ?? 0,
        };

        Users = new ObservableCollection<User>(CanChangeAssignee
            ? CalendarTaskRepository.GetUsers()
            : new[] { currentUser });
        Attachments = new ObservableCollection<TaskAttachment>(
            IsNew ? Enumerable.Empty<TaskAttachment>() : CalendarTaskRepository.GetAttachments(_task.Id));

        Name = _task.Name;
        Description = _task.Description;
        Notes = _task.Notes;
        StartDate = _task.StartAt.Date;
        StartTime = _task.StartAt.TimeOfDay;
        EndDate = _task.EndAt.Date;
        EndTime = _task.EndAt.TimeOfDay;
        AssignedUser = Users.FirstOrDefault(u => u.UserId == _task.AssignedUserId);
    }

    [RelayCommand]
    private async Task AddImage(Avalonia.Controls.Window window)
    {
        var files = await window.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Attach Images",
            FileTypeFilter = new[] { FilePickerFileTypes.ImageAll },
            AllowMultiple = true
        });

        var skipped = new List<string>();
        foreach (var file in files)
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

        if (skipped.Count > 0)
        {
            ErrorMessage = $"Skipped: {string.Join(", ", skipped)}";
        }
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
        ErrorMessage = null;

        if (string.IsNullOrWhiteSpace(Name))
        {
            ErrorMessage = "Give the task a name.";
            return;
        }

        if (AssignedUser?.UserId is null)
        {
            ErrorMessage = "Choose who this task is assigned to.";
            return;
        }

        if (StartDate is null || StartTime is null || EndDate is null || EndTime is null)
        {
            ErrorMessage = "Enter both a start and an end date and time.";
            return;
        }

        var start = StartDate.Value.Date + StartTime.Value;
        var end = EndDate.Value.Date + EndTime.Value;
        if (end <= start)
        {
            ErrorMessage = "The end must be after the start.";
            return;
        }

        _task.Name = Name.Trim();
        _task.Description = NullIfBlank(Description);
        _task.Notes = NullIfBlank(Notes);
        _task.StartAt = start;
        _task.EndAt = end;
        _task.AssignedUserId = AssignedUser.UserId.Value;

        var addedAttachments = Attachments.Where(a => a.Id == 0).ToList();
        try
        {
            CalendarTaskRepository.SaveTask(_task, addedAttachments, _removedAttachmentIds, CurrentUser);
        }
        catch (SqliteException ex)
        {
            ErrorMessage = $"Could not save the task: {ex.Message}";
            return;
        }
        catch (UnauthorizedAccessException ex)
        {
            ErrorMessage = ex.Message;
            return;
        }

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
