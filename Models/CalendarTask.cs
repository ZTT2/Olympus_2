using System;
using System.IO;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Olympus_2.Models;

/// <summary>A task shown on the dashboard calendar. Deleted once it is both completed and approved.</summary>
public partial class CalendarTask : ObservableObject
{
    /// <summary>UI state only: highlighted in the dashboard agenda. Not stored.</summary>
    [ObservableProperty] private bool _isSelected;

    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public DateTime StartAt { get; set; }
    public DateTime EndAt { get; set; }
    public string? Notes { get; set; }

    public int AssignedUserId { get; set; }
    public string AssignedUserName { get; set; } = string.Empty;
    public int CreatedByUserId { get; set; }

    public bool IsCompleted { get; set; }
    public DateTime? CompletedAt { get; set; }

    public bool IsApproved { get; set; }
    public int? ApprovedByUserId { get; set; }
    public DateTime? ApprovedAt { get; set; }

    public string TimeRangeText => StartAt.Date == EndAt.Date
        ? $"{StartAt:h:mm tt} – {EndAt:h:mm tt}"
        : $"{StartAt:MMM d, h:mm tt} – {EndAt:MMM d, h:mm tt}";

    /// <summary>Not yet completed and already past its end time.</summary>
    public bool IsOverdue => !IsCompleted && EndAt < DateTime.Now;

    /// <summary>Completed by the assignee and waiting for an administrator's sign-off.</summary>
    public bool IsAwaitingApproval => IsCompleted && !IsApproved;

    /// <summary>Approved before completion: waiting for the assignee to finish.</summary>
    public bool IsApprovedPending => IsApproved && !IsCompleted;

    public bool IsOpen => !IsCompleted && !IsApproved && !IsOverdue;

    public bool HasDescription => !string.IsNullOrWhiteSpace(Description);
    public bool HasNotes => !string.IsNullOrWhiteSpace(Notes);

    public string StatusText => IsAwaitingApproval ? "Awaiting approval"
        : IsApprovedPending ? "Approved – not yet complete"
        : IsOverdue ? "Overdue"
        : "Open";

    /// <summary>Time shown on a day's agenda: "All day", a time range, or the span for multi-day tasks.</summary>
    public string ScheduleText => StartAt.Date == EndAt.Date || EndAt == StartAt.Date.AddDays(1)
        ? (StartAt.TimeOfDay == TimeSpan.Zero && EndAt == StartAt.Date.AddDays(1) ? "All day" : TimeRangeText)
        : $"{StartAt:ddd MMM d, h:mm tt} – {EndAt:ddd MMM d, h:mm tt}";

    public string AssigneeInitials
    {
        get
        {
            var parts = AssignedUserName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return parts.Length switch
            {
                0 => "?",
                1 => parts[0][..1].ToUpperInvariant(),
                _ => (parts[0][..1] + parts[^1][..1]).ToUpperInvariant(),
            };
        }
    }
}

/// <summary>An image attached to a task. The bytes live in the database, not on disk.</summary>
public class TaskAttachment
{
    public int Id { get; set; }
    public int TaskId { get; set; }
    public string FileName { get; set; } = string.Empty;
    public string ContentType { get; set; } = string.Empty;
    public byte[] Data { get; set; } = Array.Empty<byte>();
    public DateTime AddedAt { get; set; }

    /// <summary>Decoded once when loaded so the UI does not re-decode on every binding pass.</summary>
    public Bitmap? Thumbnail { get; private set; }

    public void LoadThumbnail()
    {
        try
        {
            using var stream = new MemoryStream(Data);
            Thumbnail = new Bitmap(stream);
        }
        catch (Exception)
        {
            Thumbnail = null; // Not a decodable image; the UI falls back to the file name.
        }
    }
}
